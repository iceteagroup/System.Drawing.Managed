// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Printing;

/// <summary>
/// Controls how a document is printed: <see cref="PrintDocument.Print"/> calls its four methods around the events of
/// the document.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="PrintDocument.Print"/> drives a controller only through these public members, so a controller
/// defined in any assembly works like the built-in ones. The sequence of one print is:
/// </para>
/// <list type="number">
/// <item><see cref="OnStartPrint"/>, then the <see cref="PrintDocument.BeginPrint"/> event;</item>
/// <item>for each page: the <see cref="PrintDocument.QueryPageSettings"/> event, <see cref="OnStartPage"/> (whose
/// graphics becomes <see cref="PrintPageEventArgs.Graphics"/>), the <see cref="PrintDocument.PrintPage"/> event and
/// <see cref="OnEndPage"/>, while <see cref="PrintPageEventArgs.HasMorePages"/> is set and the print is not
/// canceled;</item>
/// <item>the <see cref="PrintDocument.EndPrint"/> event, then <see cref="OnEndPrint"/>.</item>
/// </list>
/// <para>
/// The same <see cref="PrintEventArgs"/> goes to <see cref="OnStartPrint"/>, the begin and end events and
/// <see cref="OnEndPrint"/>; its <see cref="System.ComponentModel.CancelEventArgs.Cancel"/> is set when a handler
/// cancels the print. <see cref="OnEndPrint"/> is called whenever <see cref="OnStartPrint"/> returned, also when a
/// handler throws. The base implementations do nothing (<see cref="OnStartPage"/> returns <see langword="null"/>).
/// <see cref="PrintPageGraphics"/> creates page graphics with the geometry of the built-in controllers.
/// </para>
/// </remarks>
public abstract class PrintController
{
	/// <summary>
	/// Initializes a new instance of the <see cref="PrintController"/> class.
	/// </summary>
	protected PrintController()
	{
	}

	/// <summary>
	/// Gets a value indicating whether the <see cref="PrintController"/> is used for print preview.
	/// </summary>
	/// <value><see langword="false"/> in all cases.</value>
	public virtual bool IsPreview => false;

	/// <summary>
	/// When overridden in a derived class, completes the control sequence that determines when and how to print a
	/// page of a document.
	/// </summary>
	/// <param name="document">A <see cref="PrintDocument"/> that represents the document currently being printed.</param>
	/// <param name="e">A <see cref="PrintPageEventArgs"/> that contains the event data.</param>
	public virtual void OnEndPage(PrintDocument document, PrintPageEventArgs e)
	{
	}

	/// <summary>
	/// When overridden in a derived class, completes the control sequence that determines when and how to print a
	/// document.
	/// </summary>
	/// <param name="document">A <see cref="PrintDocument"/> that represents the document currently being printed.</param>
	/// <param name="e">A <see cref="PrintEventArgs"/> that contains the event data.</param>
	public virtual void OnEndPrint(PrintDocument document, PrintEventArgs e)
	{
	}

	/// <summary>
	/// When overridden in a derived class, begins the control sequence that determines when and how to print a page
	/// of a document.
	/// </summary>
	/// <param name="document">A <see cref="PrintDocument"/> that represents the document currently being printed.</param>
	/// <param name="e">A <see cref="PrintPageEventArgs"/> that contains the event data.</param>
	/// <returns>A <see cref="Graphics"/> that represents a page from a <see cref="PrintDocument"/>.</returns>
	public virtual Graphics? OnStartPage(PrintDocument document, PrintPageEventArgs e) => null;

	/// <summary>
	/// When overridden in a derived class, begins the control sequence that determines when and how to print a
	/// document.
	/// </summary>
	/// <param name="document">A <see cref="PrintDocument"/> that represents the document currently being printed.</param>
	/// <param name="e">A <see cref="PrintEventArgs"/> that contains the event data.</param>
	public virtual void OnStartPrint(PrintDocument document, PrintEventArgs e)
	{
	}
}
