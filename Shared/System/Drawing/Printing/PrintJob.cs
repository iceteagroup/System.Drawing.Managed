// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Printing;

/// <summary>
/// A print job of a <see cref="PrintingBackend"/>: <see cref="StandardPrintController"/> starts one per
/// <see cref="PrintDocument.Print"/> and asks it for the graphics of each page. This is an extension of
/// System.Drawing.Managed.
/// </summary>
/// <remarks>
/// A raster backend can create the pages with <see cref="PrintPageGraphics.CreatePageBitmap(PageSettings, float)"/>
/// and <see cref="PrintPageGraphics.FromImage(Image, PrintDocument, PrintPageEventArgs, bool, bool)"/>
/// (with the origin at the printable area, as on a printer) to get the page geometry of GDI+.
/// </remarks>
public abstract class PrintJob : IDisposable
{
	/// <summary>
	/// Initializes a new instance of the <see cref="PrintJob"/> class.
	/// </summary>
	protected PrintJob()
	{
	}

	/// <summary>
	/// Starts a page and returns its graphics: in hundredths of an inch (<see cref="GraphicsUnit.Display"/>), with the
	/// origin at the printable area, or at the margins when <see cref="PrintDocument.OriginAtMargins"/> is set.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="e">The page: its <see cref="PrintPageEventArgs.PageSettings"/> and bounds.</param>
	/// <returns>The graphics of the page.</returns>
	public abstract Graphics StartPage(PrintDocument document, PrintPageEventArgs e);

	/// <summary>
	/// Ends a page: the graphics of <see cref="StartPage"/> is complete and is disposed by the job.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="e">The page.</param>
	public abstract void EndPage(PrintDocument document, PrintPageEventArgs e);

	/// <summary>
	/// Ends the job: sends it to the printer, or discards it when <see cref="System.ComponentModel.CancelEventArgs.Cancel"/>
	/// is set.
	/// </summary>
	/// <param name="document">The document.</param>
	/// <param name="e">The arguments of the print.</param>
	public abstract void EndJob(PrintDocument document, PrintEventArgs e);

	/// <summary>
	/// Releases the resources of the job; called after <see cref="EndJob"/>, or instead of it when the print fails.
	/// </summary>
	public void Dispose()
	{
		this.Dispose(true);
		GC.SuppressFinalize(this);
	}

	/// <summary>
	/// Releases the resources of the job.
	/// </summary>
	/// <param name="disposing"><see langword="true"/> when called from <see cref="Dispose()"/>.</param>
	protected virtual void Dispose(bool disposing)
	{
	}
}
