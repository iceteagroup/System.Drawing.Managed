// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;

namespace System.Drawing.Printing;

/// <summary>
/// Specifies a print controller that displays a document on a screen as a series of images.
/// </summary>
/// <remarks>
/// <para>
/// Each page is recorded into a <see cref="Metafile"/> (EMF+), as GDI+ does: the page keeps its vectors and text and
/// is drawn at any size. Its frame is the page and <see cref="PreviewPageInfo.PhysicalSize"/> is the page size in
/// hundredths of an inch. The page is transparent where nothing was drawn.
/// </para>
/// <para>
/// When the printer of the document is valid, a page is recorded against the device of the printer, as GDI+ does: the
/// graphics has the resolution of the printer, and <see cref="Image.Width"/> and <see cref="Image.Height"/> are the
/// page at that resolution (5099 x 6610 pixels for Letter on "Microsoft Print to PDF", as with GDI+). Otherwise the
/// preview needs no printer: the page is recorded against a 96 dpi display (816 x 1056 pixels for Letter), on every
/// platform, with the page settings of the document. The origin of a page is its top-left corner, or the margins with
/// <see cref="PrintDocument.OriginAtMargins"/>. On Windows, <see cref="Graphics.GetHdc"/> of a page graphics returns a
/// device context whose GDI drawing (TextRenderer, for example) is recorded into the page.
/// </para>
/// <para>
/// A subclass can stream the pages as they are printed by overriding <see cref="OnPageCompleted"/> and
/// <see cref="OnDocumentCompleted"/>. A controller prints one document at a time.
/// </para>
/// </remarks>
public class PreviewPrintController : PrintController
{
	private readonly List<PreviewPageInfo> pages = [];
	private Metafile? pageMetafile;
	private Graphics? pageGraphics;
	private Size openPageSize;
	private float? previewDpi;

	/// <summary>
	/// Initializes a new instance of the <see cref="PreviewPrintController"/> class.
	/// </summary>
	public PreviewPrintController()
	{
	}

	/// <summary>
	/// Gets a value indicating whether this controller is used for print preview.
	/// </summary>
	/// <value><see langword="true"/> in all cases.</value>
	public override bool IsPreview => true;

	/// <summary>
	/// Gets or sets a value indicating whether to use anti-aliasing when displaying the print preview.
	/// </summary>
	/// <value><see langword="true"/> to draw the pages with <see cref="Drawing2D.SmoothingMode.AntiAlias"/> and
	/// <see cref="Text.TextRenderingHint.AntiAlias"/>. The default is <see langword="false"/>.</value>
	public virtual bool UseAntiAlias { get; set; }

	/// <summary>
	/// Gets or sets the resolution the pages are recorded at, in dots per inch. This is an extension of
	/// System.Drawing.Managed.
	/// </summary>
	/// <value>
	/// From 24 to 2400, or <see langword="null"/> (the default) for the resolution of GDI+: the resolution of the printer
	/// when it is valid, otherwise 96 dpi. The resolution is that of the page graphics (<see cref="Graphics.DpiX"/>) and
	/// of the page images: with a valid printer the page keeps the geometry of the printer's device at that resolution;
	/// without one the image is the page in whole pixels (2550 x 3300 for Letter at 300 dpi). A server that streams the
	/// pages as images (a browser preview) chooses their size here. On .NET Framework GDI+ records against the display
	/// and the value is not used.
	/// </value>
	/// <exception cref="ArgumentOutOfRangeException">The value is not between 24 and 2400.</exception>
	public float? PreviewDpi
	{
		get => this.previewDpi;
		set
		{
			if (value is { } dpi && !(dpi >= 24F && dpi <= 2400F))
			{
				throw new ArgumentOutOfRangeException(nameof(value), value, "The resolution must be between 24 and 2400 dpi.");
			}

			this.previewDpi = value;
		}
	}

	/// <summary>
	/// Captures the pages of a document as a series of images.
	/// </summary>
	/// <returns>The pages of the last print, in order. The images belong to the caller.</returns>
	public PreviewPageInfo[] GetPreviewPageInfo() => [.. this.pages];

	/// <summary>
	/// Begins the control sequence that determines when and how to preview a print document.
	/// </summary>
	/// <param name="document">A <see cref="PrintDocument"/> that represents the document being previewed.</param>
	/// <param name="e">A <see cref="PrintEventArgs"/> that contains data about how to print the document.</param>
	/// <remarks>Unlike GDI+, a printer is not needed: the pages of the previous print are forgotten (not
	/// disposed).</remarks>
	public override void OnStartPrint(PrintDocument document, PrintEventArgs e)
	{
		base.OnStartPrint(document, e);
		this.pages.Clear();
	}

	/// <summary>
	/// Begins the control sequence that determines when and how to preview a page in a print document.
	/// </summary>
	/// <param name="document">A <see cref="PrintDocument"/> that represents the document being previewed.</param>
	/// <param name="e">A <see cref="PrintPageEventArgs"/> that contains data about how to preview a page in the
	/// print document.</param>
	/// <returns>A <see cref="Graphics"/> that records the page, in hundredths of an inch.</returns>
	public override Graphics OnStartPage(PrintDocument document, PrintPageEventArgs e)
	{
		if (e is null)
		{
			throw new ArgumentNullException(nameof(e));
		}

		base.OnStartPage(document, e);
		Metafile metafile = PrintPageGraphics.CreatePageMetafile(e.PageSettings, this.previewDpi);
		try
		{
			this.pageGraphics = PrintPageGraphics.FromImage(metafile, document, e, this.UseAntiAlias);
		}
		catch
		{
			metafile.Dispose();
			throw;
		}

		this.pageMetafile = metafile;
		this.openPageSize = e.PageBounds.Size;
		return this.pageGraphics;
	}

	/// <summary>
	/// Completes the control sequence that determines when and how to preview a page in a print document.
	/// </summary>
	/// <param name="document">A <see cref="PrintDocument"/> that represents the document being previewed.</param>
	/// <param name="e">A <see cref="PrintPageEventArgs"/> that contains data about how to preview a page in the
	/// print document.</param>
	public override void OnEndPage(PrintDocument document, PrintPageEventArgs e)
	{
		if (e is null)
		{
			throw new ArgumentNullException(nameof(e));
		}

		// Disposing the recording graphics completes the metafile.
		this.pageGraphics?.Dispose();
		this.pageGraphics = null;
		Metafile? metafile = this.pageMetafile;
		this.pageMetafile = null;
		if (metafile is not null)
		{
			PreviewPageInfo page = new(metafile, e.PageBounds.Size);
			this.pages.Add(page);
			this.OnPageCompleted(page, e.PageSettings);
		}

		base.OnEndPage(document, e);
	}

	/// <summary>
	/// Completes the control sequence that determines when and how to preview a print document.
	/// </summary>
	/// <param name="document">A <see cref="PrintDocument"/> that represents the document being previewed.</param>
	/// <param name="e">A <see cref="PrintEventArgs"/> that contains data about how to print the document.</param>
	public override void OnEndPrint(PrintDocument document, PrintEventArgs e)
	{
		// A page left open by a failing handler (OnEndPage is not called after a PrintPage handler throws) is kept, as
		// System.Drawing.Common keeps it: what was drawn until the exception.
		this.pageGraphics?.Dispose();
		this.pageGraphics = null;
		Metafile? open = this.pageMetafile;
		this.pageMetafile = null;
		if (open is not null)
		{
			this.pages.Add(new PreviewPageInfo(open, this.openPageSize));
		}

		this.OnDocumentCompleted(document, e);
		base.OnEndPrint(document, e);
	}

	/// <summary>
	/// Called when a page is complete, before the next page starts. This is an extension of System.Drawing.Managed.
	/// </summary>
	/// <param name="page">The page: its metafile and its size in hundredths of an inch. It is also returned by
	/// <see cref="GetPreviewPageInfo"/>.</param>
	/// <param name="pageSettings">The settings of the page.</param>
	protected virtual void OnPageCompleted(PreviewPageInfo page, PageSettings pageSettings)
	{
	}

	/// <summary>
	/// Called at the end of the print, after the last page (also when the print was canceled or failed). This is an
	/// extension of System.Drawing.Managed.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="e">The arguments of the print; <see cref="System.ComponentModel.CancelEventArgs.Cancel"/> tells
	/// whether it was canceled.</param>
	protected virtual void OnDocumentCompleted(PrintDocument document, PrintEventArgs e)
	{
	}
}
