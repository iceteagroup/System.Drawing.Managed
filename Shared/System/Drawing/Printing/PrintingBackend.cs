// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Threading;

namespace System.Drawing.Printing;

/// <summary>
/// The platform side of printing: the installed printers, their capabilities and the print jobs of
/// <see cref="StandardPrintController"/>. This is an extension of System.Drawing.Managed.
/// </summary>
/// <remarks>
/// <para>
/// Everything in <see cref="System.Drawing.Printing"/> that depends on real printers goes through the
/// <see cref="Current"/> backend: <see cref="PrinterSettings.InstalledPrinters"/>, the default printer,
/// <see cref="PrinterSettings.IsValid"/>, the paper sizes, sources and resolutions of a printer, the hard margins of
/// a page, the DEVMODE/DEVNAMES handles and the print job of <see cref="StandardPrintController"/>. The default of
/// every member is the behaviour of a machine with no printers, so a backend overrides only what it supports.
/// </para>
/// <para>
/// The backend is asked on every call (nothing is cached by System.Drawing.Managed), so it can answer per user,
/// session or request; a backend caches what is expensive to query itself. Its members are called from any
/// thread and must be thread-safe.
/// </para>
/// <para>
/// The default backend is chosen once, at the first use: on .NET Framework it is the Windows printing of GDI+
/// (System.Drawing.Printing of the framework); on .NET it is the Windows spooler on Windows, CUPS on Linux and macOS
/// (when libcups loads), and none elsewhere (no printers). The AppContext switch
/// <c>System.Drawing.Managed.Printing.NativeBackend</c> set to <see langword="false"/> makes the default none on every
/// platform, so that nothing prints to the printers of a server by accident.
/// <see cref="Register(PrintingBackend?)"/> replaces the default at any time.
/// </para>
/// <para>
/// <see cref="PreviewPrintController"/> and <see cref="PdfPrintController"/> never use the backend for drawing: they
/// work on every platform without one.
/// </para>
/// </remarks>
public abstract class PrintingBackend
{
	/// <summary>
	/// The name of the AppContext switch that turns the native backend off when it is <see langword="false"/>: the
	/// default backend is then none (no printers), until <see cref="Register(PrintingBackend?)"/>.
	/// </summary>
	public const string NativeBackendSwitch = "System.Drawing.Managed.Printing.NativeBackend";

	/// <summary>
	/// The name of the AppContext value that sets the initial <see cref="MaxRasterDpi"/> (a number, in dots per inch).
	/// </summary>
	public const string MaxRasterDpiSetting = "System.Drawing.Managed.Printing.MaxRasterDpi";

	/// <summary>The default of <see cref="MaxRasterDpi"/>.</summary>
	private const float DefaultMaxRasterDpi = 600F;

	private static readonly object PlatformLock = new();
	private static volatile PrintingBackend? registered;
	private static volatile Func<PrintDocument, PrintController?>? defaultPrintControllerFactory;
	private static PrintingBackend? platform;
	private static bool platformResolved;
	private static float maxRasterDpi = ReadMaxRasterDpi();

	/// <summary>
	/// Initializes a new instance of the <see cref="PrintingBackend"/> class.
	/// </summary>
	protected PrintingBackend()
	{
	}

	/// <summary>
	/// Gets the backend in use: the registered one, otherwise the platform default (chosen once at the first use), or
	/// <see langword="null"/> when there is none (no printers).
	/// </summary>
	public static PrintingBackend? Current
	{
		get
		{
			if (registered is { } backend)
			{
				return backend;
			}

			if (!Volatile.Read(ref platformResolved))
			{
				lock (PlatformLock)
				{
					if (!platformResolved)
					{
						platform = NativeBackendEnabled ? PrintingPlatform.CreateNativeBackend() : null;
						Volatile.Write(ref platformResolved, true);
					}
				}
			}

			return platform;
		}
	}

	/// <summary>
	/// Gets or sets the highest resolution at which the native backends rasterize a page: the Windows spooler for the
	/// pages it cannot send as vectors, and CUPS for the pages of its PDF. A printer of a higher resolution receives the
	/// page at this resolution, scaled by the printer.
	/// </summary>
	/// <value>
	/// From 72 to 2400 dots per inch. The default is the AppContext value
	/// <c>System.Drawing.Managed.Printing.MaxRasterDpi</c> when it is set (for example with a
	/// <c>RuntimeHostConfigurationOption</c>), otherwise 600.
	/// </value>
	/// <remarks>
	/// A page is drawn once and rasterized in bands of at most 16 MB, so the memory of a page does not depend on the
	/// resolution; the time does (four times the pixels at twice the resolution).
	/// </remarks>
	/// <exception cref="ArgumentOutOfRangeException">The value is not between 72 and 2400.</exception>
	public static float MaxRasterDpi
	{
		get => Volatile.Read(ref maxRasterDpi);
		set
		{
			if (!(value >= 72F && value <= 2400F))
			{
				throw new ArgumentOutOfRangeException(nameof(value), value, "The resolution must be between 72 and 2400 dpi.");
			}

			Volatile.Write(ref maxRasterDpi, value);
		}
	}

	/// <summary>
	/// Gets a value indicating whether the native backend may be the default: the AppContext switch
	/// <c>System.Drawing.Managed.Printing.NativeBackend</c>, <see langword="true"/> when it is not set.
	/// </summary>
	internal static bool NativeBackendEnabled
		=> !AppContext.TryGetSwitch(NativeBackendSwitch, out bool enabled) || enabled;

	/// <summary>
	/// Gets the backend in use, or a backend with no printers when there is none.
	/// </summary>
	internal static PrintingBackend CurrentOrNone => Current ?? NoPrinters.Instance;

	/// <summary>
	/// Gets or sets a function that chooses the print controller of a <see cref="PrintDocument"/> whose
	/// <see cref="PrintDocument.PrintController"/> was not set: <see cref="PrintDocument.Print"/> calls it on every
	/// print, from the printing thread. Returning <see langword="null"/>, or no function, uses the built-in default,
	/// a <see cref="StandardPrintController"/>.
	/// </summary>
	/// <remarks>
	/// The function is called for each print and its result is not stored in the document, so a server can choose
	/// the controller per request or session (for example from an <see cref="AsyncLocal{T}"/>) and send a
	/// WinForms-style <c>document.Print()</c> to the browser. <see cref="PrintDocument.PrintController"/> keeps
	/// returning the built-in default.
	/// </remarks>
	public static Func<PrintDocument, PrintController?>? DefaultPrintControllerFactory
	{
		get => defaultPrintControllerFactory;
		set => defaultPrintControllerFactory = value;
	}

	/// <summary>
	/// Creates a new instance of the native backend of the platform, whatever the
	/// <see cref="NativeBackendSwitch"/> switch: the Windows spooler (winspool and GDI) on Windows, CUPS on Linux and
	/// macOS when libcups can be loaded, and the printing of GDI+ on .NET Framework.
	/// </summary>
	/// <returns>The backend, or <see langword="null"/> when the platform has none (Android, iOS, or no libcups).</returns>
	/// <remarks>
	/// A server that turned the native backend off by default can still print to its own printers for some users,
	/// for example from a registered backend that delegates to this one per session.
	/// </remarks>
	public static PrintingBackend? CreateNative() => PrintingPlatform.CreateNativeBackend();

	/// <summary>
	/// Registers the backend that System.Drawing.Printing uses from now on, replacing the platform default.
	/// </summary>
	/// <param name="backend">The backend, or <see langword="null"/> to go back to the platform default.</param>
	/// <remarks>
	/// To make a .NET Framework application behave as if no printer were installed, register a backend that
	/// overrides nothing, for example <c>class NoPrinters : PrintingBackend { }</c>.
	/// </remarks>
	public static void Register(PrintingBackend? backend)
	{
		registered = backend;
	}

	/// <summary>
	/// Returns the names of the installed printers (<see cref="PrinterSettings.InstalledPrinters"/>).
	/// </summary>
	/// <returns>The printer names; empty by default.</returns>
	public virtual IEnumerable<string> GetInstalledPrinters() => [];

	/// <summary>
	/// Returns the name of the default printer, used by a <see cref="PrinterSettings"/> whose
	/// <see cref="PrinterSettings.PrinterName"/> was not set.
	/// </summary>
	/// <returns>The name, or <see langword="null"/> (the default) when there is no default printer.</returns>
	public virtual string? GetDefaultPrinterName() => null;

	/// <summary>
	/// Returns the capabilities and defaults of a printer.
	/// </summary>
	/// <param name="printerName">The printer name.</param>
	/// <returns>
	/// The capabilities, or <see langword="null"/> (the default) when the printer does not exist: then
	/// <see cref="PrinterSettings.IsValid"/> is <see langword="false"/> and the settings use the defaults of a machine
	/// with no printers.
	/// </returns>
	public virtual PrinterCapabilities? GetPrinterCapabilities(string printerName) => null;

	/// <summary>
	/// Returns the printable area of a page (<see cref="PageSettings.PrintableArea"/>,
	/// <see cref="PageSettings.HardMarginX"/> and <see cref="PageSettings.HardMarginY"/>).
	/// </summary>
	/// <param name="pageSettings">The page, with its printer in <see cref="PageSettings.PrinterSettings"/>.</param>
	/// <returns>
	/// The printable area in hundredths of an inch, in the orientation of the page, or <see langword="null"/> (the
	/// default) for the whole page.
	/// </returns>
	public virtual RectangleF? GetPrintableArea(PageSettings pageSettings) => null;

	/// <summary>
	/// Returns the device of the printer of a page, which a print preview records its pages against (as GDI+ records
	/// against the device context of the printer): by default the resolution of the page (a custom resolution, else the
	/// highest resolution of the printer, else 600 dpi) over its printable area.
	/// </summary>
	/// <param name="pageSettings">The page.</param>
	/// <returns>The device, or <see langword="null"/> when the printer is not valid.</returns>
	internal virtual PrinterDevice? GetPrinterDevice(PageSettings pageSettings)
	{
		if (this.GetPrinterCapabilities(pageSettings.PrinterSettings.PrinterName) is not { } capabilities)
		{
			return null;
		}

		PrinterResolution resolution = pageSettings.PrinterResolution;
		float dpiX = 0, dpiY = 0;
		if (resolution.Kind == PrinterResolutionKind.Custom && resolution.X > 0)
		{
			dpiX = resolution.X;
			dpiY = resolution.Y > 0 ? resolution.Y : resolution.X;
		}
		else
		{
			foreach (PrinterResolution r in capabilities.PrinterResolutions)
			{
				if (r.Kind == PrinterResolutionKind.Custom && r.X > dpiX)
				{
					dpiX = r.X;
					dpiY = r.Y > 0 ? r.Y : r.X;
				}
			}
		}

		if (dpiX <= 0)
		{
			dpiX = dpiY = 600F;
		}

		// The printable area is measured in portrait: in the orientation of the page for the device.
		RectangleF area = this.GetPrintableArea(pageSettings) ?? new RectangleF(0, 0, pageSettings.PaperSize.Width, pageSettings.PaperSize.Height);
		if (pageSettings.Landscape)
		{
			area = new RectangleF(area.Y, area.X, area.Height, area.Width);
		}

		return PrinterDevice.FromArea(dpiX, dpiY, area);
	}

	/// <summary>
	/// Starts a print job for <see cref="StandardPrintController"/>.
	/// </summary>
	/// <param name="document">The document; its <see cref="PrintDocument.PrinterSettings"/> name the printer.</param>
	/// <param name="e">The arguments of the print.</param>
	/// <returns>The job, which creates the graphics of the pages.</returns>
	/// <exception cref="InvalidPrinterException">The printer is not valid (always, by default).</exception>
	public virtual PrintJob StartJob(PrintDocument document, PrintEventArgs e)
	{
		if (document is null)
		{
			throw new ArgumentNullException(nameof(document));
		}

		throw new InvalidPrinterException(document.PrinterSettings);
	}

	/// <summary>
	/// Creates the graphics of <see cref="PrinterSettings.CreateMeasurementGraphics(PageSettings, bool)"/>.
	/// </summary>
	/// <param name="pageSettings">The page.</param>
	/// <param name="honorOriginAtMargins">Whether the origin is at the margins.</param>
	/// <returns>
	/// The graphics, or <see langword="null"/> (the default) for a managed measurement graphics in hundredths of an
	/// inch at the resolution of the page.
	/// </returns>
	public virtual Graphics? CreateMeasurementGraphics(PageSettings pageSettings, bool honorOriginAtMargins) => null;

	/// <summary>
	/// Returns whether the printer prints images of a format directly
	/// (<see cref="PrinterSettings.IsDirectPrintingSupported(ImageFormat)"/>).
	/// </summary>
	/// <param name="printerSettings">The printer.</param>
	/// <param name="imageFormat">The format.</param>
	/// <returns><see langword="false"/> by default.</returns>
	public virtual bool IsDirectPrintingSupported(PrinterSettings printerSettings, ImageFormat imageFormat) => false;

	/// <summary>
	/// Creates a Windows DEVMODE handle for the printer and a page (<see cref="PrinterSettings.GetHdevmode()"/>).
	/// </summary>
	/// <param name="printerSettings">The printer.</param>
	/// <param name="pageSettings">The page, or <see langword="null"/> for the printer defaults.</param>
	/// <returns>The handle.</returns>
	/// <exception cref="InvalidPrinterException">The printer is not valid (always, by default).</exception>
	public virtual IntPtr GetHdevmode(PrinterSettings printerSettings, PageSettings? pageSettings)
		=> throw new InvalidPrinterException(printerSettings);

	/// <summary>
	/// Creates a Windows DEVNAMES handle for the printer (<see cref="PrinterSettings.GetHdevnames"/>).
	/// </summary>
	/// <param name="printerSettings">The printer.</param>
	/// <returns>The handle.</returns>
	/// <exception cref="InvalidPrinterException">The printer is not valid (always, by default).</exception>
	public virtual IntPtr GetHdevnames(PrinterSettings printerSettings)
		=> throw new InvalidPrinterException(printerSettings);

	/// <summary>
	/// Copies a Windows DEVMODE into printer settings (<see cref="PrinterSettings.SetHdevmode(IntPtr)"/>).
	/// </summary>
	/// <param name="printerSettings">The settings to change.</param>
	/// <param name="hdevmode">The handle.</param>
	/// <exception cref="ArgumentException">The handle is not valid.</exception>
	/// <exception cref="PlatformNotSupportedException">The backend does not support DEVMODE (the default).</exception>
	public virtual void SetHdevmode(PrinterSettings printerSettings, IntPtr hdevmode) => ThrowNoDevmode(hdevmode);

	/// <summary>
	/// Copies a Windows DEVNAMES into printer settings (<see cref="PrinterSettings.SetHdevnames(IntPtr)"/>).
	/// </summary>
	/// <param name="printerSettings">The settings to change.</param>
	/// <param name="hdevnames">The handle.</param>
	/// <exception cref="ArgumentException">The handle is not valid.</exception>
	/// <exception cref="PlatformNotSupportedException">The backend does not support DEVNAMES (the default).</exception>
	public virtual void SetHdevnames(PrinterSettings printerSettings, IntPtr hdevnames) => ThrowNoDevmode(hdevnames);

	/// <summary>
	/// Copies page settings into a Windows DEVMODE (<see cref="PageSettings.CopyToHdevmode(IntPtr)"/>).
	/// </summary>
	/// <param name="pageSettings">The page.</param>
	/// <param name="hdevmode">The handle.</param>
	/// <exception cref="InvalidPrinterException">The printer is not valid (always, by default).</exception>
	public virtual void CopyToHdevmode(PageSettings pageSettings, IntPtr hdevmode)
		=> throw new InvalidPrinterException(pageSettings.PrinterSettings);

	/// <summary>
	/// Copies a Windows DEVMODE into page settings (<see cref="PageSettings.SetHdevmode(IntPtr)"/>).
	/// </summary>
	/// <param name="pageSettings">The page to change.</param>
	/// <param name="hdevmode">The handle.</param>
	/// <exception cref="ArgumentException">The handle is not valid.</exception>
	/// <exception cref="PlatformNotSupportedException">The backend does not support DEVMODE (the default).</exception>
	public virtual void SetHdevmode(PageSettings pageSettings, IntPtr hdevmode) => ThrowNoDevmode(hdevmode);

	/// <summary>Reads the initial <see cref="MaxRasterDpi"/> from the AppContext.</summary>
	/// <returns>The value, or 600 when it is not set or not valid.</returns>
	private static float ReadMaxRasterDpi()
	{
		object? data = AppContext.GetData(MaxRasterDpiSetting);
		float value = data switch
		{
			float f => f,
			double d => (float)d,
			int i => i,
			long l => l,
			string text when float.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float parsed) => parsed,
			_ => DefaultMaxRasterDpi,
		};
		return value is >= 72F and <= 2400F ? value : DefaultMaxRasterDpi;
	}

	private static void ThrowNoDevmode(IntPtr handle)
	{
		if (handle == IntPtr.Zero)
		{
			// The message of System.Drawing.Common, without a parameter name.
			throw new ArgumentException($"Handle {handle} is not valid.");
		}

		throw new PlatformNotSupportedException("Windows DEVMODE and DEVNAMES handles need a printing backend that supports them (System.Drawing.Printing.PrintingBackend).");
	}

	/// <summary>The behaviour of a machine with no printers: overrides nothing.</summary>
	private sealed class NoPrinters : PrintingBackend
	{
		/// <summary>The instance.</summary>
		public static readonly NoPrinters Instance = new();
	}
}
