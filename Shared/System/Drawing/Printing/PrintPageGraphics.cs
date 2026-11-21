// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace System.Drawing.Printing;

/// <summary>
/// Creates page surfaces and page graphics with the geometry of a printed page, for print controllers and printing
/// backends. This is an extension of System.Drawing.Managed.
/// </summary>
/// <remarks>
/// <para>
/// A page graphics works like the graphics GDI+ gives to <see cref="PrintDocument.PrintPage"/>: its
/// <see cref="Graphics.PageUnit"/> is <see cref="GraphicsUnit.Display"/>, which on a page is a hundredth of an inch
/// (the unit of <see cref="PrintPageEventArgs.PageBounds"/> and <see cref="PrintPageEventArgs.MarginBounds"/>),
/// whatever the resolution of the surface. Its origin is the top-left corner of the page (of the printable area for
/// a printer), or the top-left margin when <see cref="PrintDocument.OriginAtMargins"/> is set, applied as a
/// translation of the world transformation.
/// </para>
/// <para>
/// On .NET Framework, where GDI+ makes <see cref="GraphicsUnit.Display"/> a pixel on bitmaps and metafiles, the page
/// unit of the graphics is <see cref="GraphicsUnit.Inch"/> with a <see cref="Graphics.PageScale"/> of 0.01: the
/// same hundredths of an inch.
/// </para>
/// </remarks>
public static class PrintPageGraphics
{
	/// <summary>The largest page raster, in pixels (256 MB at 32 bits per pixel).</summary>
	internal const long MaxPagePixels = 1L << 26;

	/// <summary>
	/// Returns the size in pixels of a page at a resolution.
	/// </summary>
	/// <param name="pageSettings">The page: its <see cref="PageSettings.Bounds"/>, in hundredths of an inch.</param>
	/// <param name="dpi">The resolution, in dots per inch.</param>
	/// <returns>The size, rounded to whole pixels (at least 1 x 1).</returns>
	/// <exception cref="ArgumentNullException"><paramref name="pageSettings"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="dpi"/> is not positive.</exception>
	public static Size GetPagePixelSize(PageSettings pageSettings, float dpi)
	{
		if (pageSettings is null)
		{
			throw new ArgumentNullException(nameof(pageSettings));
		}

		CheckDpi(dpi);
		Rectangle bounds = pageSettings.Bounds;
		return new Size(ToPixels(bounds.Width, dpi), ToPixels(bounds.Height, dpi));
	}

	/// <summary>
	/// Creates a white 32 bpp page bitmap of the size of a page, with the resolution set to <paramref name="dpi"/>.
	/// </summary>
	/// <param name="pageSettings">The page.</param>
	/// <param name="dpi">The resolution, in dots per inch.</param>
	/// <returns>The bitmap; the caller disposes it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="pageSettings"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="dpi"/> is not positive, or the page has more than
	/// 2^26 pixels at that resolution.</exception>
	public static Bitmap CreatePageBitmap(PageSettings pageSettings, float dpi)
	{
		Size size = GetPagePixelSize(pageSettings, dpi);
		if ((long)size.Width * size.Height > MaxPagePixels)
		{
			throw new ArgumentOutOfRangeException(nameof(dpi), dpi, $"A {size.Width} x {size.Height} page raster is too large.");
		}

		Bitmap bitmap = new(size.Width, size.Height, PixelFormat.Format32bppArgb);
		try
		{
			bitmap.SetResolution(dpi, dpi);
			using Graphics g = Graphics.FromImage(bitmap);
			g.Clear(Color.White);
			return bitmap;
		}
		catch
		{
			bitmap.Dispose();
			throw;
		}
	}

	/// <summary>
	/// Creates a metafile to record a page into: EMF+ in memory, its frame the size of the page.
	/// </summary>
	/// <param name="pageSettings">The page.</param>
	/// <returns>The metafile; record into it with <see cref="FromImage(Image, PrintDocument, PrintPageEventArgs, bool)"/>,
	/// and dispose the graphics to complete it.</returns>
	/// <remarks>
	/// When the printer of the page is valid (<see cref="PrinterSettings.IsValid"/>), the page is recorded against the
	/// device of the printer, as GDI+ records a print preview: the recording graphics has the resolution of the printer
	/// and the size in pixels of the metafile is the page at the resolution of the printer (5099 x 6610 for Letter on
	/// "Microsoft Print to PDF", as with GDI+). Without a valid printer, it is recorded against a 96 dpi display (816 x
	/// 1056 for Letter). On .NET Framework, GDI+ records it against the display.
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="pageSettings"/> is <see langword="null"/>.</exception>
	public static Metafile CreatePageMetafile(PageSettings pageSettings)
		=> CreatePageMetafile(pageSettings, null);

	/// <summary>
	/// Creates a metafile to record a page into at a resolution (<see cref="PreviewPrintController.PreviewDpi"/>).
	/// </summary>
	/// <param name="pageSettings">The page.</param>
	/// <param name="dpi">The resolution, or <see langword="null"/> for the default of
	/// <see cref="CreatePageMetafile(PageSettings)"/>.</param>
	/// <returns>The metafile.</returns>
	internal static Metafile CreatePageMetafile(PageSettings pageSettings, float? dpi)
	{
		if (pageSettings is null)
		{
			throw new ArgumentNullException(nameof(pageSettings));
		}

		Rectangle bounds = pageSettings.Bounds;
		PrinterDevice? printer = pageSettings.PrinterSettings.IsValid ? PrintingBackend.CurrentOrNone.GetPrinterDevice(pageSettings) : null;
		return PrintingPlatform.CreatePageMetafile(new RectangleF(0, 0, bounds.Width / 100F, bounds.Height / 100F), printer, dpi);
	}

	/// <summary>
	/// Creates the graphics of a page on a page surface, with the origin at the top-left corner of the page (or at
	/// the margins with <see cref="PrintDocument.OriginAtMargins"/>), like the pages of
	/// <see cref="PreviewPrintController"/>.
	/// </summary>
	/// <param name="page">The surface: a bitmap of <see cref="CreatePageBitmap"/> or a metafile of
	/// <see cref="CreatePageMetafile(PageSettings)"/>.</param>
	/// <param name="document">The document.</param>
	/// <param name="e">The page.</param>
	/// <param name="antiAlias"><see langword="true"/> to anti-alias shapes and text.</param>
	/// <returns>The graphics; the caller disposes it.</returns>
	public static Graphics FromImage(Image page, PrintDocument document, PrintPageEventArgs e, bool antiAlias)
		=> FromImage(page, document, e, antiAlias, false);

	/// <summary>
	/// Creates the graphics of a page on a page surface.
	/// </summary>
	/// <param name="page">The surface: a bitmap of <see cref="CreatePageBitmap"/> or a metafile of
	/// <see cref="CreatePageMetafile(PageSettings)"/>; its top-left corner is the top-left corner of the page.</param>
	/// <param name="document">The document: its <see cref="PrintDocument.OriginAtMargins"/>.</param>
	/// <param name="e">The page: its <see cref="PrintPageEventArgs.PageSettings"/> and bounds.</param>
	/// <param name="antiAlias"><see langword="true"/> to anti-alias shapes and text
	/// (<see cref="SmoothingMode.AntiAlias"/> and <see cref="TextRenderingHint.AntiAlias"/>).</param>
	/// <param name="originAtPrintableArea"><see langword="true"/> to put the origin at the printable area
	/// (<see cref="PageSettings.HardMarginX"/>, <see cref="PageSettings.HardMarginY"/>) as on a printer;
	/// <see langword="false"/> for the corner of the page, as in a preview.</param>
	/// <returns>The graphics; the caller disposes it.</returns>
	public static Graphics FromImage(Image page, PrintDocument document, PrintPageEventArgs e, bool antiAlias, bool originAtPrintableArea)
	{
		if (page is null)
		{
			throw new ArgumentNullException(nameof(page));
		}

		if (document is null)
		{
			throw new ArgumentNullException(nameof(document));
		}

		if (e is null)
		{
			throw new ArgumentNullException(nameof(e));
		}

		PageSettings settings = e.PageSettings;
		PointF origin = document.OriginAtMargins
			? new PointF(settings.Margins.Left, settings.Margins.Top)
			: originAtPrintableArea ? new PointF(settings.HardMarginX, settings.HardMarginY) : PointF.Empty;
		return Create(page, e.PageBounds, origin, antiAlias);
	}

	/// <summary>
	/// Creates the graphics of a measurement graphics: a 1 x 1 surface at the resolution of the page.
	/// </summary>
	/// <param name="pageSettings">The page.</param>
	/// <param name="honorOriginAtMargins">Whether the origin is at the margins.</param>
	/// <returns>The graphics.</returns>
	internal static Graphics CreateMeasurementGraphics(PageSettings pageSettings, bool honorOriginAtMargins)
	{
		PrinterResolution resolution = pageSettings.PrinterResolution;
		float dpi = resolution.Kind == PrinterResolutionKind.Custom && resolution.Y > 0 ? resolution.Y : 300F;
		Bitmap bitmap = new(1, 1, PixelFormat.Format32bppArgb);
		bitmap.SetResolution(dpi, dpi);
		PointF origin = honorOriginAtMargins ? new PointF(pageSettings.Margins.Left, pageSettings.Margins.Top) : PointF.Empty;

		// The graphics keeps the bitmap alive; both are collected together.
		return Create(bitmap, pageSettings.Bounds, origin, false);
	}

	private static Graphics Create(Image page, Rectangle pageBounds, PointF origin, bool antiAlias)
	{
		Graphics g = Graphics.FromImage(page);
		try
		{
			PrintingPlatform.SetPageUnit(g);
			if (page is Metafile)
			{
				// A recording graphics has no surface: clip to the page, like the surface of a printer.
				g.SetClip(new RectangleF(pageBounds.X, pageBounds.Y, pageBounds.Width, pageBounds.Height));
			}

			if (origin != PointF.Empty)
			{
				g.TranslateTransform(origin.X, origin.Y);
			}

			if (antiAlias)
			{
				g.SmoothingMode = SmoothingMode.AntiAlias;
				g.TextRenderingHint = TextRenderingHint.AntiAlias;
			}

			return g;
		}
		catch
		{
			g.Dispose();
			throw;
		}
	}

	private static int ToPixels(int hundredths, float dpi)
		=> Math.Max(1, (int)Math.Round(hundredths * (double)dpi / 100D, MidpointRounding.AwayFromZero));

	private static void CheckDpi(float dpi)
	{
		if (!(dpi > 0F) || float.IsInfinity(dpi))
		{
			throw new ArgumentOutOfRangeException(nameof(dpi), dpi, "The resolution must be positive.");
		}
	}
}
