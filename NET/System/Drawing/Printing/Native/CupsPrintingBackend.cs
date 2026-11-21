// Copyright (c) Ice Tea Group LLC.

using System.Collections.Concurrent;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using static System.Drawing.Printing.Native.Cups;

namespace System.Drawing.Printing.Native;

/// <summary>
/// The printing backend of .NET on Linux and macOS: the destinations of CUPS (libcups, loaded at run time) and their
/// capabilities (media sizes and margins, input slots, resolutions, color, sides, copies), and print jobs sent as one
/// PDF document: each page is recorded by System.Drawing.Managed, rasterized in bands at the resolution of the job (at
/// most <see cref="PrintingBackend.MaxRasterDpi"/>) and written to a PDF in memory, which is streamed to the destination with the job options (copies, collate, sides, media,
/// print-color-mode, media-source, printer-resolution).
/// </summary>
/// <remarks>
/// <para>
/// With <see cref="PrinterSettings.PrintToFile"/> the PDF is written to <see cref="PrinterSettings.PrintFileName"/>
/// instead of being sent. Page ranges are not sent: as with System.Drawing.Common, the document prints the pages it
/// wants.
/// </para>
/// <para>
/// Paper sizes are the media of the destination in hundredths of an inch, with the <see cref="PaperKind"/> of the
/// standard size they match (otherwise a custom kind numbered from 257). The printable area comes from the margins of
/// the media, in portrait, as System.Drawing.Common measures it on Windows. The destination list and capabilities are
/// kept for two seconds.
/// </para>
/// </remarks>
internal sealed unsafe class CupsPrintingBackend : PrintingBackend
{
	/// <summary>The resolution of the page bitmaps when the destination reports none.</summary>
	public const float DefaultRasterDpi = 300F;

	private const long CacheLifetimeMs = 2000;
	private const int FirstCustomPaper = 257;

	private readonly Cups cups;
	private readonly ConcurrentDictionary<string, (long Time, PrinterInfo? Info)> printers = new(StringComparer.Ordinal);
	private (long Time, string[]? Names, string? Default) destinations;

	private CupsPrintingBackend(Cups cups) => this.cups = cups;

	/// <summary>Creates the backend when libcups can be loaded.</summary>
	/// <returns>The backend, or <see langword="null"/>.</returns>
	public static CupsPrintingBackend? TryCreate() => Cups.Instance is { } cups ? new CupsPrintingBackend(cups) : null;

	/// <inheritdoc/>
	public override IEnumerable<string> GetInstalledPrinters() => this.GetDestinations().Names;

	/// <inheritdoc/>
	public override string? GetDefaultPrinterName() => this.GetDestinations().Default;

	/// <inheritdoc/>
	public override PrinterCapabilities? GetPrinterCapabilities(string printerName) => this.GetPrinter(printerName)?.Capabilities;

	/// <inheritdoc/>
	public override RectangleF? GetPrintableArea(PageSettings pageSettings)
	{
		if (this.GetPrinter(pageSettings.PrinterSettings.PrinterName) is not { } printer)
		{
			return null;
		}

		PaperSize paper = pageSettings.PaperSize;
		Media? media = printer.FindMedia(paper);
		if (media is null)
		{
			return null;
		}

		// In hundredths of an inch, in portrait (as System.Drawing.Common on Windows).
		float left = media.Left / 25.4F, top = media.Top / 25.4F;
		return new RectangleF(
			left,
			top,
			paper.Width - left - (media.Right / 25.4F),
			paper.Height - top - (media.Bottom / 25.4F));
	}

	/// <inheritdoc/>
	public override PrintJob StartJob(PrintDocument document, PrintEventArgs e)
	{
		Arguments.ThrowIfNull(document);
		PrinterSettings settings = document.PrinterSettings;
		if (this.GetPrinter(settings.PrinterName) is null)
		{
			throw new InvalidPrinterException(settings);
		}

		if (settings.PrintToFile && string.IsNullOrEmpty(settings.PrintFileName))
		{
			// System.Drawing.Common on Windows: print to a file without a file name.
			throw new ArgumentNullException();
		}

		return new CupsPrintJob(this, document);
	}

	/// <summary>Converts hundredths of a millimetre to hundredths of an inch, rounded.</summary>
	/// <param name="value">Hundredths of a millimetre.</param>
	/// <returns>Hundredths of an inch.</returns>
	private static int ToHundredthsOfInch(int value) => (int)Math.Round(value / 25.4D, MidpointRounding.AwayFromZero);

	private (string[] Names, string? Default) GetDestinations()
	{
		long now = RuntimeCompat.TickCount64;
		var cached = this.destinations;
		if (cached.Names is not null && now - cached.Time < CacheLifetimeMs)
		{
			return (cached.Names, cached.Default);
		}

		int count = this.cups.GetDests(out CupsDest* dests);
		try
		{
			List<string> names = [];
			string? defaultName = null;
			for (int i = 0; i < count; i++)
			{
				CupsDest* dest = dests + i;
				if (dest->Instance is not null)
				{
					// lpoptions instances ("printer/instance") are option sets of a queue, not printers.
					continue;
				}

				string name = Marshal.PtrToStringUTF8((IntPtr)dest->Name) ?? string.Empty;
				names.Add(name);
				if (dest->IsDefault != 0)
				{
					defaultName = name;
				}
			}

			string[] result = [.. names];
			this.destinations = (now, result, defaultName);
			return (result, defaultName);
		}
		finally
		{
			this.cups.FreeDests(count, dests);
		}
	}

	private PrinterInfo? GetPrinter(string printerName)
	{
		if (string.IsNullOrEmpty(printerName))
		{
			return null;
		}

		long now = RuntimeCompat.TickCount64;
		if (this.printers.TryGetValue(printerName, out var cached) && now - cached.Time < CacheLifetimeMs)
		{
			return cached.Info;
		}

		PrinterInfo? info = this.QueryPrinter(printerName);
		this.printers[printerName] = (now, info);
		return info;
	}

	private PrinterInfo? QueryPrinter(string printerName)
	{
		int count = this.cups.GetDests(out CupsDest* dests);
		try
		{
			CupsDest* dest = this.cups.GetDest(printerName, count, dests);
			if (dest is null)
			{
				return null;
			}

			IntPtr info = this.cups.CopyDestInfo(dest);
			try
			{
				return this.QueryPrinter(dest, info);
			}
			finally
			{
				this.cups.FreeDestInfo(info);
			}
		}
		finally
		{
			this.cups.FreeDests(count, dests);
		}
	}

	private PrinterInfo QueryPrinter(CupsDest* dest, IntPtr info)
	{
		PrinterCapabilities capabilities = new() { OutputPort = string.Empty };
		List<Media> media = [];
		List<string> slotKeywords = [];
		if (info != IntPtr.Zero)
		{
			// Media: one paper size per media name (the entry with the largest margins: not a borderless variant).
			int mediaCount = this.cups.GetDestMediaCount(dest, info, 0);
			Dictionary<string, Media> byName = new(StringComparer.Ordinal);
			for (int i = 0; i < mediaCount; i++)
			{
				if (!this.cups.GetDestMediaByIndex(dest, info, i, 0, out CupsSize size) || size.Width <= 0 || size.Length <= 0)
				{
					continue;
				}

				string mediaName = size.MediaName;
				Media entry = new(mediaName, this.cups.LocalizeDestMedia(dest, info, size) ?? mediaName, size.Width, size.Length, size.Left, size.Top, size.Right, size.Bottom);
				if (!byName.TryGetValue(mediaName, out Media? existing))
				{
					byName.Add(mediaName, entry);
					media.Add(entry);
				}
				else if (entry.MarginSum > existing.MarginSum)
				{
					media[media.IndexOf(existing)] = entry;
					byName[mediaName] = entry;
				}
			}

			// A standard size has its kind, name and dimensions (as the Windows drivers report them); a custom size its
			// localized name and a kind numbered from 257. Two media of one standard size are one paper size.
			int custom = FirstCustomPaper;
			Dictionary<PaperKind, PaperSize> standard = [];
			foreach (Media entry in media)
			{
				int width = ToHundredthsOfInch(entry.Width), height = ToHundredthsOfInch(entry.Length);
				PaperKind kind = StandardKind(width, height);
				if (kind != PaperKind.Custom && StandardPaperSizes.Create(kind) is { } known)
				{
					if (standard.TryGetValue(kind, out PaperSize? same))
					{
						entry.Paper = same;
						continue;
					}

					entry.Paper = known;
					standard.Add(kind, known);
				}
				else
				{
					entry.Paper = new PaperSize((PaperKind)custom++, entry.DisplayName, width, height);
				}

				capabilities.PaperSizes.Add(entry.Paper);
			}

			if (this.cups.GetDestMediaDefault(dest, info, 0, out CupsSize defaultSize))
			{
				string name = defaultSize.MediaName;
				capabilities.DefaultPaperSize = media.FirstOrDefault(m => m.Name == name)?.Paper?.Clone()
					?? media.FirstOrDefault(m => Math.Abs(m.Width - defaultSize.Width) < 100 && Math.Abs(m.Length - defaultSize.Length) < 100)?.Paper;
			}

			// Input slots.
			IntPtr slots = this.cups.FindDestSupported(dest, info, "media-source");
			for (int i = 0, n = this.cups.GetCount(slots); i < n; i++)
			{
				string? slot = this.cups.GetString(slots, i);
				if (slot is not null)
				{
					slotKeywords.Add(slot);
					capabilities.PaperSources.Add(new PaperSource(SourceKind(slot, i), this.cups.LocalizeDestValue(dest, info, "media-source", slot) ?? slot));
				}
			}

			string? defaultSlot = this.cups.GetString(this.cups.FindDestDefault(dest, info, "media-source"), 0);
			if (defaultSlot is not null)
			{
				capabilities.DefaultPaperSource = capabilities.PaperSources.FirstOrDefault(s => s.SourceName == (this.cups.LocalizeDestValue(dest, info, "media-source", defaultSlot) ?? defaultSlot));
			}

			// Resolutions: the four quality levels, then those of the destination.
			capabilities.PrinterResolutions.Add(new PrinterResolution(PrinterResolutionKind.High, -4, -1));
			capabilities.PrinterResolutions.Add(new PrinterResolution(PrinterResolutionKind.Medium, -3, -1));
			capabilities.PrinterResolutions.Add(new PrinterResolution(PrinterResolutionKind.Low, -2, -1));
			capabilities.PrinterResolutions.Add(new PrinterResolution(PrinterResolutionKind.Draft, -1, -1));
			IntPtr resolutions = this.cups.FindDestSupported(dest, info, "printer-resolution");
			for (int i = 0, n = this.cups.GetCount(resolutions); i < n; i++)
			{
				(int x, int y) = this.cups.GetResolution(resolutions, i);
				capabilities.PrinterResolutions.Add(new PrinterResolution(PrinterResolutionKind.Custom, x, y));
			}

			IntPtr defaultResolution = this.cups.FindDestDefault(dest, info, "printer-resolution");
			if (this.cups.GetCount(defaultResolution) > 0)
			{
				(int x, int y) = this.cups.GetResolution(defaultResolution, 0);
				capabilities.DefaultPrinterResolution = new PrinterResolution(PrinterResolutionKind.Custom, x, y);
			}
			else if (capabilities.PrinterResolutions.Count > 4)
			{
				capabilities.DefaultPrinterResolution = capabilities.PrinterResolutions[4];
			}

			// Color.
			IntPtr colorModes = this.cups.FindDestSupported(dest, info, "print-color-mode");
			if (this.cups.GetCount(colorModes) > 0)
			{
				capabilities.SupportsColor = this.Values(colorModes).Any(v => v is "color" or "auto");
				capabilities.DefaultColor = this.cups.GetString(this.cups.FindDestDefault(dest, info, "print-color-mode"), 0) is not ("monochrome" or "auto-monochrome" or "process-monochrome");
			}
			else
			{
				// CUPS_PRINTER_COLOR in printer-type.
				capabilities.SupportsColor = int.TryParse(this.cups.GetDestOption(dest, "printer-type"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int type) && (type & 0x4) != 0;
			}

			// Sides.
			IntPtr sides = this.cups.FindDestSupported(dest, info, "sides");
			capabilities.CanDuplex = this.Values(sides).Any(v => v.StartsWith("two-sided", StringComparison.Ordinal));
			capabilities.DefaultDuplex = this.cups.GetString(this.cups.FindDestDefault(dest, info, "sides"), 0) switch
			{
				"two-sided-long-edge" => Duplex.Vertical,
				"two-sided-short-edge" => Duplex.Horizontal,
				_ => Duplex.Simplex,
			};

			// Copies and collation.
			IntPtr copies = this.cups.FindDestSupported(dest, info, "copies");
			capabilities.MaximumCopies = this.cups.GetCount(copies) > 0 ? MathCompat.Clamp(this.cups.GetRange(copies, 0).Upper, 1, short.MaxValue) : 1;
			IntPtr defaultCopies = this.cups.FindDestDefault(dest, info, "copies");
			capabilities.DefaultCopies = this.cups.GetCount(defaultCopies) > 0 ? (short)MathCompat.Clamp(this.cups.GetInteger(defaultCopies, 0), 1, short.MaxValue) : (short)1;
			string? handling = this.cups.GetString(this.cups.FindDestDefault(dest, info, "multiple-document-handling"), 0);
			capabilities.DefaultCollate = handling is null or "separate-documents-collated-copies";

			IntPtr orientation = this.cups.FindDestDefault(dest, info, "orientation-requested");
			capabilities.DefaultLandscape = this.cups.GetCount(orientation) > 0 && this.cups.GetInteger(orientation, 0) == 4;
			IntPtr preferred = this.cups.FindDestDefault(dest, info, "landscape-orientation-requested-preferred");
			capabilities.LandscapeAngle = this.cups.GetCount(preferred) > 0 && this.cups.GetInteger(preferred, 0) == 5 ? 270 : 90;
		}

		return new PrinterInfo(capabilities, media, slotKeywords);
	}

	private IEnumerable<string> Values(IntPtr attribute)
	{
		for (int i = 0, n = this.cups.GetCount(attribute); i < n; i++)
		{
			if (this.cups.GetString(attribute, i) is { } value)
			{
				yield return value;
			}
		}
	}

	/// <summary>Returns the standard kind of a paper size (within a hundredth of an inch), or Custom.</summary>
	/// <param name="width">The width, in hundredths of an inch.</param>
	/// <param name="height">The height, in hundredths of an inch.</param>
	/// <returns>The kind.</returns>
	private static PaperKind StandardKind(int width, int height)
	{
		foreach (PaperSize size in StandardPaperSizes.CreateAll())
		{
			if (Math.Abs(size.Width - width) <= 1 && Math.Abs(size.Height - height) <= 1)
			{
				return size.Kind;
			}
		}

		return PaperKind.Custom;
	}

	/// <summary>Returns the paper source kind of a PWG media-source keyword.</summary>
	/// <param name="slot">The keyword.</param>
	/// <param name="index">The index of the slot (custom kinds are numbered from 257).</param>
	/// <returns>The kind.</returns>
	private static PaperSourceKind SourceKind(string slot, int index) => slot switch
	{
		"auto" => PaperSourceKind.FormSource,
		"main" or "tray-1" or "top" => PaperSourceKind.Upper,
		"tray-2" or "bottom" => PaperSourceKind.Lower,
		"tray-3" or "middle" => PaperSourceKind.Middle,
		"manual" => PaperSourceKind.Manual,
		"envelope" => PaperSourceKind.Envelope,
		"by-pass-tray" or "alternate" => PaperSourceKind.ManualFeed,
		"large-capacity" => PaperSourceKind.LargeCapacity,
		_ => (PaperSourceKind)(FirstCustomPaper + index),
	};

	/// <summary>Sends a finished PDF to a destination as one job.</summary>
	/// <param name="settings">The printer and job settings.</param>
	/// <param name="page">The settings of the first page (media, color, source, resolution).</param>
	/// <param name="title">The job title.</param>
	/// <param name="pdf">The PDF.</param>
	internal void Submit(PrinterSettings settings, PageSettings page, string title, ReadOnlySpan<byte> pdf)
	{
		PrinterInfo? printer = this.GetPrinter(settings.PrinterName);
		int count = this.cups.GetDests(out CupsDest* dests);
		CupsOption* options = null;
		int optionCount = 0;
		IntPtr info = IntPtr.Zero;
		try
		{
			CupsDest* dest = this.cups.GetDest(settings.PrinterName, count, dests);
			if (dest is null || printer is null)
			{
				throw new InvalidPrinterException(settings);
			}

			info = this.cups.CopyDestInfo(dest);
			optionCount = this.cups.AddOption("copies", settings.Copies.ToString(CultureInfo.InvariantCulture), optionCount, ref options);
			optionCount = this.cups.AddOption("multiple-document-handling", settings.Collate ? "separate-documents-collated-copies" : "separate-documents-uncollated-copies", optionCount, ref options);
			if (printer.Capabilities.CanDuplex || settings.Duplex != Duplex.Simplex)
			{
				string sides = settings.Duplex switch
				{
					Duplex.Vertical => "two-sided-long-edge",
					Duplex.Horizontal => "two-sided-short-edge",
					_ => "one-sided",
				};
				optionCount = this.cups.AddOption("sides", sides, optionCount, ref options);
			}

			if (printer.FindMedia(page.PaperSize) is { } media)
			{
				optionCount = this.cups.AddOption("media", media.Name, optionCount, ref options);
			}

			if (printer.Capabilities.SupportsColor)
			{
				optionCount = this.cups.AddOption("print-color-mode", page.Color ? "color" : "monochrome", optionCount, ref options);
			}

			if (page.PaperSource.Kind != PaperSourceKind.FormSource && SourceKeyword(page.PaperSource, printer) is { } slot)
			{
				optionCount = this.cups.AddOption("media-source", slot, optionCount, ref options);
			}

			if (page.PrinterResolution is { Kind: PrinterResolutionKind.Custom, X: > 0 } resolution)
			{
				int y = resolution.Y > 0 ? resolution.Y : resolution.X;
				string value = resolution.X == y ? $"{resolution.X}dpi" : $"{resolution.X}x{y}dpi";
				optionCount = this.cups.AddOption("printer-resolution", value, optionCount, ref options);
			}

			int status = this.cups.CreateDestJob(dest, info, out int jobId, title, optionCount, options);
			if (status >= IPP_STATUS_REDIRECTION_OTHER_SITE || jobId <= 0)
			{
				throw new InvalidOperationException($"CUPS could not create a job on '{settings.PrinterName}': {this.cups.LastErrorString()}");
			}

			if (this.cups.StartDestDocument(dest, info, jobId, title, "application/pdf", 0, null, true) != HTTP_STATUS_CONTINUE)
			{
				string error = this.cups.LastErrorString();
				this.cups.CancelDestJob(dest, jobId);
				throw new InvalidOperationException($"CUPS could not start the document of job {jobId} on '{settings.PrinterName}': {error}");
			}

			const int Chunk = 1 << 16;
			fixed (byte* p = pdf)
			{
				for (int offset = 0; offset < pdf.Length; offset += Chunk)
				{
					if (this.cups.WriteRequestData(p + offset, Math.Min(Chunk, pdf.Length - offset)) != HTTP_STATUS_CONTINUE)
					{
						break;
					}
				}
			}

			if (this.cups.FinishDestDocument(dest, info) >= IPP_STATUS_REDIRECTION_OTHER_SITE)
			{
				throw new InvalidOperationException($"CUPS could not print job {jobId} on '{settings.PrinterName}': {this.cups.LastErrorString()}");
			}
		}
		finally
		{
			this.cups.FreeOptions(optionCount, options);
			this.cups.FreeDestInfo(info);
			this.cups.FreeDests(count, dests);
		}
	}

	private static string? SourceKeyword(PaperSource source, PrinterInfo printer)
	{
		int index = printer.Capabilities.PaperSources.ToList().FindIndex(s => s.RawKind == source.RawKind);
		return index >= 0 ? printer.SourceKeywords.ElementAtOrDefault(index) : null;
	}

	/// <summary>The capabilities of a destination and its media (to find margins and media names).</summary>
	private sealed class PrinterInfo(PrinterCapabilities capabilities, List<Media> media, List<string> sourceKeywords)
	{
		public PrinterCapabilities Capabilities => capabilities;

		/// <summary>Gets the media-source keywords, in the order of <see cref="PrinterCapabilities.PaperSources"/>.</summary>
		public List<string> SourceKeywords => sourceKeywords;

		/// <summary>Returns the media of a paper size: by kind, else by size; of several, the one with the largest
		/// margins (not a borderless variant).</summary>
		/// <param name="paper">The paper.</param>
		/// <returns>The media, or <see langword="null"/>.</returns>
		public Media? FindMedia(PaperSize paper)
			=> Best(media.Where(m => m.Paper?.RawKind == paper.RawKind && paper.Kind != PaperKind.Custom))
				?? Best(media.Where(m => m.Paper is { } p && Math.Abs(p.Width - paper.Width) <= 1 && Math.Abs(p.Height - paper.Height) <= 1));

		private static Media? Best(IEnumerable<Media> candidates) => candidates.OrderByDescending(m => m.MarginSum).FirstOrDefault();
	}

	/// <summary>A media size of a destination, in hundredths of a millimetre.</summary>
	private sealed record Media(string Name, string DisplayName, int Width, int Length, int Left, int Top, int Right, int Bottom)
	{
		public int MarginSum => this.Left + this.Top + this.Right + this.Bottom;

		public PaperSize? Paper { get; set; }
	}

	/// <summary>A print job: the pages are drawn on bitmaps and collected in a PDF, sent at the end.</summary>
	private sealed class CupsPrintJob : PrintJob
	{
		private readonly CupsPrintingBackend backend;
		private readonly MemoryStream pdf = new();
		private readonly PdfWriter writer;
		private PageSettings? firstPage;
		private Metafile? pageMetafile;
		private (int Width, int Height, float Dpi) pageRaster;
		private Graphics? pageGraphics;

		public CupsPrintJob(CupsPrintingBackend backend, PrintDocument document)
		{
			this.backend = backend;
			this.writer = new PdfWriter(this.pdf);
		}

		public override Graphics StartPage(PrintDocument document, PrintPageEventArgs e)
		{
			PageSettings settings = e.PageSettings;
			this.firstPage ??= (PageSettings)settings.Clone();
			PrinterResolution resolution = settings.PrinterResolution;
			float dpi = resolution.Kind == PrinterResolutionKind.Custom && resolution.X > 0
				? Math.Min(Math.Min(resolution.X, resolution.Y > 0 ? resolution.Y : resolution.X), MaxRasterDpi)
				: Math.Min(DefaultRasterDpi, MaxRasterDpi);
			dpi = MathF.Floor(dpi);

			// Recorded once, rasterized in bands when the page ends.
			Size size = PrintPageGraphics.GetPagePixelSize(settings, dpi);
			Metafile page = PageRaster.CreatePage(size.Width, size.Height, dpi);
			try
			{
				// The origin is the printable area, as on a printer: in the orientation of the page.
				Graphics g = PrintPageGraphics.FromImage(page, document, e, false, false);
				if (!document.OriginAtMargins)
				{
					RectangleF area = settings.PrintableArea;
					PointF origin = settings.Landscape ? new PointF(area.Y, area.X) : new PointF(area.X, area.Y);
					if (origin != PointF.Empty)
					{
						g.TranslateTransform(origin.X, origin.Y);
					}
				}

				this.pageGraphics = g;
			}
			catch
			{
				page.Dispose();
				throw;
			}

			this.pageMetafile = page;
			this.pageRaster = (size.Width, size.Height, dpi);
			return this.pageGraphics;
		}

		public override void EndPage(PrintDocument document, PrintPageEventArgs e)
		{
			this.pageGraphics?.Dispose();
			this.pageGraphics = null;
			Metafile? page = this.pageMetafile;
			this.pageMetafile = null;
			if (page is not null)
			{
				try
				{
					(int width, int height, float dpi) = this.pageRaster;
					PdfPrintController.WriteBandedPage(this.writer, page, width, height, dpi, e.PageBounds, e.PageSettings.Color);
				}
				finally
				{
					page.Dispose();
				}
			}
		}

		public override void EndJob(PrintDocument document, PrintEventArgs e)
		{
			if (e.Cancel || this.writer.PageCount == 0 || this.firstPage is null)
			{
				return;
			}

			this.writer.Finish(document.DocumentName);
			PrinterSettings settings = document.PrinterSettings;
			if (settings.PrintToFile)
			{
				using FileStream file = new(settings.PrintFileName, FileMode.Create, FileAccess.Write, FileShare.Read);
				this.pdf.Position = 0;
				this.pdf.CopyTo(file);
				return;
			}

			this.backend.Submit(settings, this.firstPage, document.DocumentName, this.pdf.GetBuffer().AsSpan(0, (int)this.pdf.Length));
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				this.pageGraphics?.Dispose();
				this.pageMetafile?.Dispose();
				this.pdf.Dispose();
			}

			base.Dispose(disposing);
		}
	}
}
