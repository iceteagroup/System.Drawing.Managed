// Copyright (c) Ice Tea Group LLC.

// The constants keep the names of the Windows SDK headers; stacked fixed statements pin several buffers for one call.
#pragma warning disable SA1310, SA1503

using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Drawing.Imaging;
using System.Drawing.Imaging.Metafiles.Recording;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using static System.Drawing.Printing.Native.Win32Printing;

namespace System.Drawing.Printing.Native;

/// <summary>
/// The printing backend of .NET on Windows: the printers of the print spooler (winspool) and their capabilities
/// (DeviceCapabilities, GetDeviceCaps, DocumentProperties), and print jobs on a printer device context: each page is
/// recorded by System.Drawing.Managed, rasterized in bands at the printer resolution (at most
/// <see cref="PrintingBackend.MaxRasterDpi"/>) and sent with StretchDIBits between StartPage and EndPage.
/// </summary>
/// <remarks>
/// The values follow System.Drawing.Common on Windows (measured with "Microsoft Print to PDF"): paper sizes are
/// rounded to hundredths of an inch, the resolutions are the four quality levels and the resolutions of the driver,
/// the printable area is measured in portrait whatever the orientation of the page. The capabilities and printable
/// areas of a printer (DeviceCapabilities and information contexts, slow with some drivers) are kept for two seconds.
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed unsafe class WinspoolPrintingBackend : PrintingBackend
{
	private const long CacheLifetimeMs = 2000;

	/// <summary>
	/// The name of the AppContext switch that makes the pages raster pages when it is <see langword="false"/>: by
	/// default a page whose drawing GDI can express is sent as vectors (an EMF played into the device context).
	/// </summary>
	public const string VectorPagesSwitch = "System.Drawing.Managed.Printing.VectorPages";

	/// <summary>The largest side of a page raster, in pixels.</summary>
	private const int MaxRasterSide = 1 << 16;
	private const int PaperNameChars = 64;
	private const int BinNameChars = 24;
	private const short DMPAPER_USER = 256;

	private readonly ConcurrentDictionary<string, (long Time, PrinterCapabilities? Capabilities)> capabilities = new(StringComparer.OrdinalIgnoreCase);
	private readonly ConcurrentDictionary<string, (long Time, RectangleF? Area)> printableAreas = new(StringComparer.OrdinalIgnoreCase);
	private readonly ConcurrentDictionary<string, (long Time, PrinterDevice? Device)> devices = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets a value indicating whether pages are sent as vectors when they can be (the switch, default on).</summary>
	internal static bool VectorPagesEnabled => !AppContext.TryGetSwitch(VectorPagesSwitch, out bool enabled) || enabled;

	/// <inheritdoc/>
	public override IEnumerable<string> GetInstalledPrinters()
	{
		const uint Flags = PRINTER_ENUM_LOCAL | PRINTER_ENUM_CONNECTIONS;
		EnumPrinters(Flags, null, 4, null, 0, out uint needed, out _);
		List<string> names = [];
		for (int attempt = 0; attempt < 3 && needed > 0; attempt++)
		{
			byte[] buffer = new byte[needed];
			fixed (byte* p = buffer)
			{
				if (EnumPrinters(Flags, null, 4, p, needed, out uint more, out uint count))
				{
					PRINTER_INFO_4W* info = (PRINTER_INFO_4W*)p;
					for (int i = 0; i < count; i++)
					{
						if (info[i].PrinterName is not null)
						{
							names.Add(new string(info[i].PrinterName));
						}
					}

					return names;
				}

				// A printer was added in between: ask again with the new size.
				if (Marshal.GetLastWin32Error() != ERROR_INSUFFICIENT_BUFFER)
				{
					break;
				}

				needed = more;
			}
		}

		return names;
	}

	/// <inheritdoc/>
	public override string? GetDefaultPrinterName()
	{
		uint size = 0;
		GetDefaultPrinter(null, ref size);
		if (size == 0)
		{
			return null;
		}

		char[] buffer = new char[size];
		fixed (char* p = buffer)
		{
			return GetDefaultPrinter(p, ref size) ? new string(p) : null;
		}
	}

	/// <inheritdoc/>
	public override PrinterCapabilities? GetPrinterCapabilities(string printerName)
	{
		if (string.IsNullOrEmpty(printerName))
		{
			return null;
		}

		long now = RuntimeCompat.TickCount64;
		if (this.capabilities.TryGetValue(printerName, out var cached) && now - cached.Time < CacheLifetimeMs)
		{
			return cached.Capabilities;
		}

		PrinterCapabilities? result = QueryCapabilities(printerName);
		this.capabilities[printerName] = (now, result);
		return result;
	}

	/// <inheritdoc/>
	public override RectangleF? GetPrintableArea(PageSettings pageSettings)
	{
		string printerName = pageSettings.PrinterSettings.PrinterName;
		if (this.GetPrinterCapabilities(printerName) is null)
		{
			return null;
		}

		// Measured in portrait, as System.Drawing.Common does: the orientation of the page is not applied.
		PaperSize paper = pageSettings.PaperSize;
		PrinterResolution resolution = pageSettings.PrinterResolution;
		string key = $"{printerName}\n{paper.RawKind}\n{paper.Width}\n{paper.Height}\n{resolution.Kind}\n{resolution.X}\n{resolution.Y}";
		long now = RuntimeCompat.TickCount64;
		if (this.printableAreas.TryGetValue(key, out var cached) && now - cached.Time < CacheLifetimeMs)
		{
			return cached.Area;
		}

		RectangleF? area = null;
		DevMode? mode = CreateDevMode(pageSettings.PrinterSettings, pageSettings, portrait: true);
		if (mode is not null)
		{
			IntPtr ic = CreateInformationContext(printerName, mode);
			if (ic != IntPtr.Zero)
			{
				try
				{
					float dpiX = GetDeviceCaps(ic, LOGPIXELSX), dpiY = GetDeviceCaps(ic, LOGPIXELSY);
					if (dpiX > 0 && dpiY > 0)
					{
						area = new RectangleF(
							GetDeviceCaps(ic, PHYSICALOFFSETX) * 100F / dpiX,
							GetDeviceCaps(ic, PHYSICALOFFSETY) * 100F / dpiY,
							GetDeviceCaps(ic, HORZRES) * 100F / dpiX,
							GetDeviceCaps(ic, VERTRES) * 100F / dpiY);
					}
				}
				finally
				{
					DeleteDC(ic);
				}
			}
		}

		this.printableAreas[key] = (now, area);
		return area;
	}

	/// <summary>
	/// Returns the device of the printer for a page: the device capabilities of an information context with the
	/// settings of the page (its orientation included), as GDI+ records a print preview against the printer.
	/// </summary>
	/// <param name="pageSettings">The page.</param>
	/// <returns>The device, or <see langword="null"/> when the printer is not valid.</returns>
	internal override PrinterDevice? GetPrinterDevice(PageSettings pageSettings)
	{
		string printerName = pageSettings.PrinterSettings.PrinterName;
		if (this.GetPrinterCapabilities(printerName) is null)
		{
			return null;
		}

		PaperSize paper = pageSettings.PaperSize;
		PrinterResolution resolution = pageSettings.PrinterResolution;
		string key = $"{printerName}\n{paper.RawKind}\n{paper.Width}\n{paper.Height}\n{resolution.Kind}\n{resolution.X}\n{resolution.Y}\n{pageSettings.Landscape}";
		long now = RuntimeCompat.TickCount64;
		if (this.devices.TryGetValue(key, out var cached) && now - cached.Time < CacheLifetimeMs)
		{
			return cached.Device;
		}

		PrinterDevice? device = null;
		if (CreateDevMode(pageSettings.PrinterSettings, pageSettings, portrait: false) is { } mode)
		{
			IntPtr ic = CreateInformationContext(printerName, mode);
			if (ic != IntPtr.Zero)
			{
				try
				{
					device = ReadDevice(ic);
				}
				finally
				{
					DeleteDC(ic);
				}
			}
		}

		device ??= base.GetPrinterDevice(pageSettings);
		this.devices[key] = (now, device);
		return device;
	}

	/// <inheritdoc/>
	public override PrintJob StartJob(PrintDocument document, PrintEventArgs e)
	{
		Arguments.ThrowIfNull(document);
		PrinterSettings settings = document.PrinterSettings;
		if (settings.PrintToFile && string.IsNullOrEmpty(settings.PrintFileName))
		{
			// As System.Drawing.Common: a file printer such as "Microsoft Print to PDF" would wait for a save dialog.
			throw new ArgumentNullException();
		}

		return new WinspoolPrintJob(document);
	}

	/// <inheritdoc/>
	public override bool IsDirectPrintingSupported(PrinterSettings printerSettings, ImageFormat imageFormat)
	{
		int escape = imageFormat.Guid == ImageFormat.Jpeg.Guid ? CHECKJPEGFORMAT : imageFormat.Guid == ImageFormat.Png.Guid ? CHECKPNGFORMAT : 0;
		if (escape == 0 || CreateDevMode(printerSettings, null, false) is not { } mode)
		{
			return false;
		}

		IntPtr ic = CreateInformationContext(printerSettings.PrinterName, mode);
		if (ic == IntPtr.Zero)
		{
			return false;
		}

		try
		{
			return ExtEscape(ic, QUERYESCSUPPORT, sizeof(int), &escape, 0, null) > 0;
		}
		finally
		{
			DeleteDC(ic);
		}
	}

	/// <inheritdoc/>
	public override IntPtr GetHdevmode(PrinterSettings printerSettings, PageSettings? pageSettings)
		=> (CreateDevMode(printerSettings, pageSettings, false) ?? throw new InvalidPrinterException(printerSettings)).ToHandle();

	/// <inheritdoc/>
	public override IntPtr GetHdevnames(PrinterSettings printerSettings)
	{
		// DEVNAMES: four WORD offsets (in characters) to the driver, device and port names, then the default flag.
		string device = printerSettings.PrinterName;
		string port;
		using (PrinterHandle? printer = PrinterHandle.Open(device))
		{
			port = printer?.GetPortName() ?? string.Empty;
		}

		const string Driver = "winspool";
		int driverOffset = 4, deviceOffset = driverOffset + Driver.Length + 1, portOffset = deviceOffset + device.Length + 1;
		int chars = portOffset + port.Length + 1;
		IntPtr handle = GlobalAlloc(GMEM_MOVEABLE | GMEM_ZEROINIT, (nuint)(chars * 2));
		if (handle == IntPtr.Zero)
		{
			throw new OutOfMemoryException();
		}

		char* p = (char*)GlobalLock(handle);
		try
		{
			p[0] = (char)driverOffset;
			p[1] = (char)deviceOffset;
			p[2] = (char)portOffset;
			p[3] = (char)(string.Equals(device, this.GetDefaultPrinterName(), StringComparison.Ordinal) ? 1 : 0);
			Driver.AsSpan().CopyTo(new Span<char>(p + driverOffset, Driver.Length));
			device.AsSpan().CopyTo(new Span<char>(p + deviceOffset, device.Length));
			port.AsSpan().CopyTo(new Span<char>(p + portOffset, port.Length));
		}
		finally
		{
			GlobalUnlock(handle);
		}

		return handle;
	}

	/// <inheritdoc/>
	public override void SetHdevmode(PrinterSettings printerSettings, IntPtr hdevmode)
	{
		// The values of the DEVMODE, whatever its dmFields (drivers merge collation without the field).
		DevMode mode = DevMode.FromHandle(hdevmode);
		if (mode.Copies > 0)
		{
			printerSettings.Copies = mode.Copies;
		}

		printerSettings.Collate = mode.Collate == 1;
		if (mode.Duplex is >= 1 and <= 3)
		{
			printerSettings.Duplex = (Duplex)mode.Duplex;
		}
	}

	/// <inheritdoc/>
	public override void SetHdevnames(PrinterSettings printerSettings, IntPtr hdevnames)
	{
		char* p = hdevnames == IntPtr.Zero ? null : (char*)GlobalLock(hdevnames);
		if (p is null)
		{
			throw new ArgumentException($"Handle {hdevnames} is not valid.");
		}

		try
		{
			printerSettings.PrinterName = new string(p + p[1]);
		}
		finally
		{
			GlobalUnlock(hdevnames);
		}
	}

	/// <inheritdoc/>
	public override void CopyToHdevmode(PageSettings pageSettings, IntPtr hdevmode)
	{
		string printerName = pageSettings.PrinterSettings.PrinterName;
		if (this.GetPrinterCapabilities(printerName) is null)
		{
			throw new InvalidPrinterException(pageSettings.PrinterSettings);
		}

		DevMode mode = DevMode.FromHandle(hdevmode);
		ApplyPage(mode, pageSettings, false);
		mode.Merge(printerName);
		mode.CopyTo(hdevmode);
	}

	/// <inheritdoc/>
	public override void SetHdevmode(PageSettings pageSettings, IntPtr hdevmode)
	{
		DevMode mode = DevMode.FromHandle(hdevmode);
		PrinterCapabilities? capabilities = this.GetPrinterCapabilities(pageSettings.PrinterSettings.PrinterName);
		if (mode.Has(DevMode.DM_ORIENTATION))
		{
			pageSettings.Landscape = mode.Orientation == DevMode.DMORIENT_LANDSCAPE;
		}

		if (mode.Has(DevMode.DM_COLOR))
		{
			pageSettings.Color = mode.Color == DevMode.DMCOLOR_COLOR;
		}

		if (mode.Has(DevMode.DM_PAPERSIZE))
		{
			PaperSize? size = capabilities?.PaperSizes.FirstOrDefault(p => p.RawKind == mode.PaperSize)?.Clone();
			if (size is null && mode.Has(DevMode.DM_PAPERWIDTH) && mode.Has(DevMode.DM_PAPERLENGTH))
			{
				size = new PaperSize("Custom", TenthsOfMillimetreToHundredths(mode.PaperWidth), TenthsOfMillimetreToHundredths(mode.PaperLength)) { RawKind = mode.PaperSize };
			}

			if (size is not null)
			{
				pageSettings.PaperSize = size;
			}
		}

		if (mode.Has(DevMode.DM_DEFAULTSOURCE))
		{
			pageSettings.PaperSource = capabilities?.PaperSources.FirstOrDefault(s => s.RawKind == mode.DefaultSource)?.Clone()
				?? new PaperSource { RawKind = mode.DefaultSource, SourceName = "unknown" };
		}

		if (mode.Has(DevMode.DM_PRINTQUALITY))
		{
			pageSettings.PrinterResolution = ToResolution(mode);
		}
	}

	/// <summary>Creates the DEVMODE of a printer with settings applied and merged by the driver.</summary>
	/// <param name="printerSettings">The printer.</param>
	/// <param name="pageSettings">The page, or <see langword="null"/>.</param>
	/// <param name="portrait"><see langword="true"/> to ignore the orientation of the page.</param>
	/// <returns>The DEVMODE, or <see langword="null"/> when the printer does not exist.</returns>
	internal static DevMode? CreateDevMode(PrinterSettings printerSettings, PageSettings? pageSettings, bool portrait)
	{
		string printerName = printerSettings.PrinterName;
		DevMode? mode = DevMode.GetDefault(printerName);
		if (mode is null)
		{
			return null;
		}

		if (printerSettings.ExplicitCopies is { } copies)
		{
			mode.Copies = copies;
		}

		if (printerSettings.ExplicitCollate is { } collate)
		{
			mode.Collate = (short)(collate ? 1 : 0);
		}

		if (printerSettings.ExplicitDuplex is { } duplex and not Duplex.Default)
		{
			mode.Duplex = (short)duplex;
		}

		if (pageSettings is not null)
		{
			ApplyPage(mode, pageSettings, portrait);
		}

		mode.Merge(printerName);
		return mode;
	}

	/// <summary>Writes the settings of a page into a DEVMODE.</summary>
	/// <param name="mode">The DEVMODE.</param>
	/// <param name="page">The page.</param>
	/// <param name="portrait"><see langword="true"/> to write the portrait orientation.</param>
	internal static void ApplyPage(DevMode mode, PageSettings page, bool portrait)
	{
		mode.Orientation = !portrait && page.Landscape ? DevMode.DMORIENT_LANDSCAPE : DevMode.DMORIENT_PORTRAIT;
		mode.Color = page.Color ? DevMode.DMCOLOR_COLOR : DevMode.DMCOLOR_MONOCHROME;
		PaperSize paper = page.PaperSize;
		if (paper.RawKind is > 0 and < DMPAPER_USER || paper.RawKind > DMPAPER_USER)
		{
			mode.PaperSize = (short)paper.RawKind;
		}
		else
		{
			mode.PaperSize = DMPAPER_USER;
			mode.PaperWidth = (short)Math.Round(paper.Width * 0.254D);
			mode.PaperLength = (short)Math.Round(paper.Height * 0.254D);
		}

		PaperSource source = page.PaperSource;
		if (source.RawKind > 0)
		{
			mode.DefaultSource = (short)source.RawKind;
		}

		PrinterResolution resolution = page.PrinterResolution;
		if (resolution.Kind == PrinterResolutionKind.Custom)
		{
			if (resolution.X > 0)
			{
				mode.PrintQuality = (short)resolution.X;
				mode.YResolution = (short)(resolution.Y > 0 ? resolution.Y : resolution.X);
			}
		}
		else
		{
			mode.PrintQuality = (short)resolution.Kind;
		}
	}

	/// <summary>Creates an information context of a printer.</summary>
	/// <param name="printerName">The printer.</param>
	/// <param name="mode">The DEVMODE.</param>
	/// <returns>The context, or zero.</returns>
	internal static IntPtr CreateInformationContext(string printerName, DevMode mode)
	{
		fixed (char* name = printerName)
		fixed (byte* dm = mode.Data)
		{
			return CreateIC(null, name, null, dm);
		}
	}

	/// <summary>Reads the device of a printer device or information context.</summary>
	/// <param name="hdc">The context.</param>
	/// <returns>The device, or <see langword="null"/> when the context reports no resolution.</returns>
	internal static PrinterDevice? ReadDevice(IntPtr hdc)
	{
		int dpiX = GetDeviceCaps(hdc, LOGPIXELSX), dpiY = GetDeviceCaps(hdc, LOGPIXELSY);
		int width = GetDeviceCaps(hdc, HORZRES), height = GetDeviceCaps(hdc, VERTRES);
		if (dpiX <= 0 || dpiY <= 0 || width <= 0 || height <= 0)
		{
			return null;
		}

		int widthMm = GetDeviceCaps(hdc, HORZSIZE), heightMm = GetDeviceCaps(hdc, VERTSIZE);
		return new PrinterDevice(
			dpiX,
			dpiY,
			width,
			height,
			widthMm > 0 ? widthMm : (int)Math.Round(width * 25.4 / dpiX),
			heightMm > 0 ? heightMm : (int)Math.Round(height * 25.4 / dpiY));
	}

	/// <summary>Converts tenths of a millimetre to hundredths of an inch, rounded (as System.Drawing.Common).</summary>
	/// <param name="tenths">Tenths of a millimetre.</param>
	/// <returns>Hundredths of an inch.</returns>
	private static int TenthsOfMillimetreToHundredths(int tenths) => (int)Math.Round(tenths / 2.54D, MidpointRounding.AwayFromZero);

	private static PrinterResolution ToResolution(DevMode mode)
	{
		short quality = mode.PrintQuality;
		if (quality > 0)
		{
			return new PrinterResolution { Kind = PrinterResolutionKind.Custom, X = quality, Y = mode.Has(DevMode.DM_YRESOLUTION) && mode.YResolution > 0 ? mode.YResolution : quality };
		}

		return quality is >= -4 and <= -1
			? new PrinterResolution { Kind = (PrinterResolutionKind)quality, X = quality, Y = -1 }
			: new PrinterResolution { Kind = PrinterResolutionKind.High, X = -4, Y = -1 };
	}

	private static PrinterCapabilities? QueryCapabilities(string printerName)
	{
		DevMode? mode = DevMode.GetDefault(printerName);
		if (mode is null)
		{
			return null;
		}

		PrinterCapabilities capabilities = new();
		fixed (char* name = printerName)
		fixed (byte* dm = mode.Data)
		{
			// Papers: ids, names (64 characters each) and sizes (POINT, tenths of a millimetre).
			int papers = DeviceCapabilities(name, null, DC_PAPERS, null, dm);
			if (papers > 0)
			{
				ushort[] ids = new ushort[papers];
				char[] names = new char[papers * PaperNameChars];
				int[] sizes = new int[papers * 2];
				fixed (ushort* pi = ids)
				fixed (char* pn = names)
				fixed (int* ps = sizes)
				{
					DeviceCapabilities(name, null, DC_PAPERS, pi, dm);
					DeviceCapabilities(name, null, DC_PAPERNAMES, pn, dm);
					DeviceCapabilities(name, null, DC_PAPERSIZE, ps, dm);
				}

				for (int i = 0; i < papers; i++)
				{
					capabilities.PaperSizes.Add(new PaperSize(
						(PaperKind)ids[i],
						ReadName(names, i, PaperNameChars),
						TenthsOfMillimetreToHundredths(sizes[i * 2]),
						TenthsOfMillimetreToHundredths(sizes[(i * 2) + 1])));
				}
			}

			// Bins: ids and names (24 characters each).
			int bins = DeviceCapabilities(name, null, DC_BINS, null, dm);
			if (bins > 0)
			{
				ushort[] ids = new ushort[bins];
				char[] names = new char[bins * BinNameChars];
				fixed (ushort* pi = ids)
				fixed (char* pn = names)
				{
					DeviceCapabilities(name, null, DC_BINS, pi, dm);
					DeviceCapabilities(name, null, DC_BINNAMES, pn, dm);
				}

				for (int i = 0; i < bins; i++)
				{
					capabilities.PaperSources.Add(new PaperSource((PaperSourceKind)ids[i], ReadName(names, i, BinNameChars)));
				}
			}

			// Resolutions: the four quality levels, then the pairs of the driver.
			capabilities.PrinterResolutions.Add(new PrinterResolution(PrinterResolutionKind.High, -4, -1));
			capabilities.PrinterResolutions.Add(new PrinterResolution(PrinterResolutionKind.Medium, -3, -1));
			capabilities.PrinterResolutions.Add(new PrinterResolution(PrinterResolutionKind.Low, -2, -1));
			capabilities.PrinterResolutions.Add(new PrinterResolution(PrinterResolutionKind.Draft, -1, -1));
			int resolutions = DeviceCapabilities(name, null, DC_ENUMRESOLUTIONS, null, dm);
			if (resolutions > 0)
			{
				int[] pairs = new int[resolutions * 2];
				fixed (int* pr = pairs)
				{
					DeviceCapabilities(name, null, DC_ENUMRESOLUTIONS, pr, dm);
				}

				for (int i = 0; i < resolutions; i++)
				{
					capabilities.PrinterResolutions.Add(new PrinterResolution(PrinterResolutionKind.Custom, pairs[i * 2], pairs[(i * 2) + 1]));
				}
			}

			capabilities.CanDuplex = DeviceCapabilities(name, null, DC_DUPLEX, null, dm) == 1;
			capabilities.MaximumCopies = Math.Max(1, DeviceCapabilities(name, null, DC_COPIES, null, dm));
			capabilities.LandscapeAngle = Math.Max(0, DeviceCapabilities(name, null, DC_ORIENTATION, null, dm));
			int color = DeviceCapabilities(name, null, DC_COLORDEVICE, null, dm);
			capabilities.SupportsColor = color == 1;
			IntPtr ic = CreateIC(null, name, null, dm);
			if (ic != IntPtr.Zero)
			{
				try
				{
					capabilities.IsPlotter = GetDeviceCaps(ic, TECHNOLOGY) == DT_PLOTTER;
					if (color < 0)
					{
						// The driver does not answer DC_COLORDEVICE: the color depth of the device.
						capabilities.SupportsColor = GetDeviceCaps(ic, BITSPIXEL) * GetDeviceCaps(ic, PLANES) > 1;
					}
				}
				finally
				{
					DeleteDC(ic);
				}
			}
		}

		// The defaults of the driver.
		capabilities.DefaultCopies = mode.Has(DevMode.DM_COPIES) && mode.Copies > 0 ? mode.Copies : (short)1;
		capabilities.DefaultCollate = mode.Collate == 1;
		capabilities.DefaultDuplex = mode.Has(DevMode.DM_DUPLEX) && mode.Duplex is >= 1 and <= 3 ? (Duplex)mode.Duplex : Duplex.Simplex;
		capabilities.DefaultLandscape = mode.Has(DevMode.DM_ORIENTATION) && mode.Orientation == DevMode.DMORIENT_LANDSCAPE;
		capabilities.DefaultColor = !mode.Has(DevMode.DM_COLOR) || mode.Color == DevMode.DMCOLOR_COLOR;
		short paper = mode.PaperSize;
		capabilities.DefaultPaperSize = capabilities.PaperSizes.FirstOrDefault(p => p.RawKind == paper)
			?? (mode.Has(DevMode.DM_PAPERWIDTH) && mode.Has(DevMode.DM_PAPERLENGTH)
				? new PaperSize("Custom", TenthsOfMillimetreToHundredths(mode.PaperWidth), TenthsOfMillimetreToHundredths(mode.PaperLength)) { RawKind = paper }
				: null);
		short source = mode.DefaultSource;
		capabilities.DefaultPaperSource = capabilities.PaperSources.FirstOrDefault(s => s.RawKind == source)
			?? new PaperSource { RawKind = source, SourceName = "unknown" };
		capabilities.DefaultPrinterResolution = ToResolution(mode);
		return capabilities;
	}

	private static string ReadName(char[] names, int index, int length)
	{
		ReadOnlySpan<char> name = names.AsSpan(index * length, length);
		int end = name.IndexOf('\0');
		return (end < 0 ? name : name[..end]).ToString();
	}

	/// <summary>
	/// A print job on a printer device context: StartDoc, a raster page per StartPage/EndPage, then EndDoc (or AbortDoc
	/// when the print is canceled or fails).
	/// </summary>
	private sealed class WinspoolPrintJob : PrintJob
	{
		private readonly string printerName;
		private readonly DevMode jobMode;
		private IntPtr hdc;
		private bool docStarted;
		private byte[]? lastPageMode;
		private Metafile? pageMetafile;
		private Graphics? pageGraphics;
		private int pageWidth;
		private int pageHeight;
		private int rasterWidth;
		private int rasterHeight;
		private float rasterDpi;
		private RectangleF vectorFrame;

		public WinspoolPrintJob(PrintDocument document)
		{
			PrinterSettings settings = document.PrinterSettings;
			this.printerName = settings.PrinterName;
			this.jobMode = CreateDevMode(settings, document.DefaultPageSettings, false) ?? throw new InvalidPrinterException(settings);
			fixed (char* name = this.printerName)
			fixed (byte* dm = this.jobMode.Data)
			{
				this.hdc = CreateDC(null, name, null, dm);
			}

			if (this.hdc == IntPtr.Zero)
			{
				throw new InvalidPrinterException(settings);
			}

			this.lastPageMode = this.jobMode.Data;
			string? output = settings.PrintToFile ? settings.PrintFileName : null;
			fixed (char* docName = document.DocumentName)
			fixed (char* file = output)
			{
				DOCINFOW info = new() { CbSize = sizeof(DOCINFOW), DocName = docName, Output = string.IsNullOrEmpty(output) ? null : file };
				if (StartDoc(this.hdc, &info) <= 0)
				{
					int error = Marshal.GetLastWin32Error();
					DeleteDC(this.hdc);
					this.hdc = IntPtr.Zero;
					throw new Win32Exception(error);
				}
			}

			this.docStarted = true;
		}

		public override Graphics StartPage(PrintDocument document, PrintPageEventArgs e)
		{
			// A page with other settings than the previous one: ResetDC before StartPage.
			DevMode mode = this.jobMode.Clone();
			ApplyPage(mode, e.PageSettings, false);
			mode.Merge(this.printerName);
			if (this.lastPageMode is null || !mode.Data.AsSpan().SequenceEqual(this.lastPageMode))
			{
				fixed (byte* dm = mode.Data)
				{
					ResetDC(this.hdc, dm);
				}

				this.lastPageMode = mode.Data;
			}

			if (Win32Printing.StartPage(this.hdc) <= 0)
			{
				throw new Win32Exception(Marshal.GetLastWin32Error());
			}

			// The page covers the printable area of the device (its origin is the origin of the device context). It is
			// recorded once: as EMF+ and GDI records against the device (sent as vectors), or as EMF+ at the raster
			// resolution (rasterized in bands of bounded memory).
			int dpiX = GetDeviceCaps(this.hdc, LOGPIXELSX), dpiY = GetDeviceCaps(this.hdc, LOGPIXELSY);
			this.pageWidth = GetDeviceCaps(this.hdc, HORZRES);
			this.pageHeight = GetDeviceCaps(this.hdc, VERTRES);
			float offsetX = GetDeviceCaps(this.hdc, PHYSICALOFFSETX) * 100F / dpiX;
			float offsetY = GetDeviceCaps(this.hdc, PHYSICALOFFSETY) * 100F / dpiY;
			float dpi = MathF.Floor(Math.Min(Math.Min(dpiX, dpiY), MaxRasterDpi));
			this.rasterWidth = MathCompat.Clamp((int)Math.Round(this.pageWidth * dpi / dpiX), 1, MaxRasterSide);
			this.rasterHeight = MathCompat.Clamp((int)Math.Round(this.pageHeight * dpi / dpiY), 1, MaxRasterSide);
			this.rasterDpi = dpi;
			Metafile page;
			if (VectorPagesEnabled)
			{
				// The device of the printer, its frame its whole surface in millimeters (szlMillimeters), so that GDI maps
				// the frame onto exactly HORZRES x VERTRES pixels.
				int widthMm = Math.Max(1, GetDeviceCaps(this.hdc, HORZSIZE)), heightMm = Math.Max(1, GetDeviceCaps(this.hdc, VERTSIZE));
				MetafileReferenceDevice device = MetafileReferenceDevice.Printer(dpiX, dpiY, this.pageWidth, this.pageHeight, widthMm, heightMm);
				this.vectorFrame = new RectangleF(0, 0, widthMm * 100F * dpiX / 2540F, heightMm * 100F * dpiY / 2540F);
				page = Metafile.CreateRecording(this.vectorFrame, MetafileFrameUnit.Pixel, EmfType.EmfPlusDual, device, whitePage: true, this.hdc);
			}
			else
			{
				this.vectorFrame = RectangleF.Empty;
				page = PageRaster.CreatePage(this.rasterWidth, this.rasterHeight, dpi);
			}

			try
			{
				Graphics g = PrintPageGraphics.FromImage(page, document, e, false, false);
				if (document.OriginAtMargins && (offsetX != 0 || offsetY != 0))
				{
					// The margins are measured from the corner of the paper, the device from the printable area.
					g.TranslateTransform(-offsetX, -offsetY);
				}

				this.pageGraphics = g;
			}
			catch
			{
				page.Dispose();
				throw;
			}

			this.pageMetafile = page;
			return this.pageGraphics;
		}

		public override void EndPage(PrintDocument document, PrintPageEventArgs e)
		{
			// Disposing the recording graphics completes the page.
			this.pageGraphics?.Dispose();
			this.pageGraphics = null;
			Metafile? page = this.pageMetafile;
			this.pageMetafile = null;
			if (page is null)
			{
				return;
			}

			try
			{
				byte[]? vectors = this.vectorFrame.IsEmpty ? null : PlainEmf(page.Bytes);
				if (vectors is not null)
				{
					this.SendVectors(vectors);
				}
				else
				{
					this.SendRaster(page);
				}
			}
			finally
			{
				page.Dispose();
			}

			if (Win32Printing.EndPage(this.hdc) <= 0)
			{
				throw new Win32Exception(Marshal.GetLastWin32Error());
			}
		}

		public override void EndJob(PrintDocument document, PrintEventArgs e)
		{
			if (!this.docStarted)
			{
				return;
			}

			this.docStarted = false;
			if (e.Cancel)
			{
				AbortDoc(this.hdc);
			}
			else if (EndDoc(this.hdc) <= 0)
			{
				throw new Win32Exception(Marshal.GetLastWin32Error());
			}
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				this.pageGraphics?.Dispose();
				this.pageGraphics = null;
				this.pageMetafile?.Dispose();
				this.pageMetafile = null;
			}

			if (this.hdc != IntPtr.Zero)
			{
				if (this.docStarted)
				{
					AbortDoc(this.hdc);
					this.docStarted = false;
				}

				DeleteDC(this.hdc);
				this.hdc = IntPtr.Zero;
			}

			base.Dispose(disposing);
		}

		/// <summary>
		/// Returns the GDI records of a dual page as a plain EMF (the EMR_COMMENT records of EMF+ removed), or
		/// <see langword="null"/> when the page needs a raster: a drawing with transparency was written as an
		/// EMR_ALPHABLEND, which printer drivers do not all blend.
		/// </summary>
		/// <param name="dual">The page, an EMF+ dual metafile.</param>
		/// <returns>The plain EMF, or <see langword="null"/>.</returns>
		internal static byte[]? PlainEmf(byte[] dual)
		{
			const uint Comment = 70, AlphaBlend = 114;
			using MemoryStream plain = new(dual.Length);
			int position = 0, records = 0;
			while (position + 8 <= dual.Length)
			{
				uint type = BitConverter.ToUInt32(dual, position);
				int size = (int)BitConverter.ToUInt32(dual, position + 4);
				if (size < 8 || position + size > dual.Length)
				{
					return null;
				}

				if (type == AlphaBlend)
				{
					return null;
				}

				if (type != Comment)
				{
					plain.Write(dual, position, size);
					records++;
				}

				position += size;
			}

			byte[] bytes = plain.ToArray();
			BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(48), (uint)bytes.Length);
			BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(52), (uint)records);
			return bytes;
		}

		/// <summary>Plays a plain EMF page into the printable area of the device context.</summary>
		/// <param name="emf">The EMF.</param>
		private void SendVectors(byte[] emf)
		{
			IntPtr hemf;
			fixed (byte* p = emf)
			{
				hemf = SetEnhMetaFileBits((uint)emf.Length, p);
			}

			if (hemf == IntPtr.Zero)
			{
				throw new Win32Exception(Marshal.GetLastWin32Error());
			}

			try
			{
				RECT bounds = new() { Left = 0, Top = 0, Right = this.pageWidth, Bottom = this.pageHeight };
				if (!PlayEnhMetaFile(this.hdc, hemf, &bounds))
				{
					throw new Win32Exception(Marshal.GetLastWin32Error());
				}
			}
			finally
			{
				DeleteEnhMetaFile(hemf);
			}
		}

		/// <summary>
		/// Rasterizes a recorded page in bands and sends each band to its rows of the printable area as a 24-bit
		/// top-down DIB.
		/// </summary>
		/// <param name="page">The recorded page.</param>
		private void SendRaster(Metafile page)
		{
			int width = this.rasterWidth;
			int stride = ((width * 3) + 3) & ~3;
			double scaleY = this.pageHeight / (double)this.rasterHeight;
			byte[]? dib = null;

			// A vector page (recorded against the device) maps its frame at the raster resolution.
			float k = this.rasterWidth / (float)this.pageWidth;
			RectangleF? destination = this.vectorFrame.IsEmpty ? null : new RectangleF(0, 0, this.vectorFrame.Width * k, this.vectorFrame.Height * this.rasterHeight / this.pageHeight);
			PageRaster.Render(page, width, this.rasterHeight, this.rasterDpi, destination, PageRaster.DefaultBandBytes, (band, y0, rows) =>
			{
				dib ??= new byte[stride * band.Height];
				BitmapData data = band.LockBits(new Rectangle(0, 0, width, rows), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
				try
				{
					fixed (byte* pb = dib)
					{
						for (int r = 0; r < rows; r++)
						{
							byte* source = (byte*)data.Scan0 + ((long)r * data.Stride);
							byte* target = pb + (r * stride);
							for (int x = 0; x < width; x++)
							{
								// BGRA over white (a page pixel can be translucent where nothing opaque was drawn).
								int a = source[3];
								if (a == 255)
								{
									target[0] = source[0];
									target[1] = source[1];
									target[2] = source[2];
								}
								else
								{
									target[0] = (byte)(((source[0] * a) + (255 * (255 - a)) + 127) / 255);
									target[1] = (byte)(((source[1] * a) + (255 * (255 - a)) + 127) / 255);
									target[2] = (byte)(((source[2] * a) + (255 * (255 - a)) + 127) / 255);
								}

								source += 4;
								target += 3;
							}
						}

						BITMAPINFOHEADER header = new()
						{
							Size = (uint)sizeof(BITMAPINFOHEADER),
							Width = width,
							Height = -rows,
							Planes = 1,
							BitCount = 24,
							SizeImage = (uint)(stride * rows),
						};
						int top = (int)Math.Round(y0 * scaleY), bottom = (int)Math.Round((y0 + rows) * scaleY);
						if (StretchDIBits(this.hdc, 0, top, this.pageWidth, bottom - top, 0, 0, width, rows, pb, &header, DIB_RGB_COLORS, SRCCOPY) == 0)
						{
							throw new Win32Exception(Marshal.GetLastWin32Error());
						}
					}
				}
				finally
				{
					band.UnlockBits(data);
				}
			});
		}
	}
}
