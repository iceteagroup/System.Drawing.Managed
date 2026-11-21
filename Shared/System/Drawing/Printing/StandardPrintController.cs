// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Printing;

/// <summary>
/// Specifies a print controller that sends information to a printer.
/// </summary>
/// <remarks>
/// The printer is reached through the <see cref="PrintingBackend.Current"/> backend, which starts a
/// <see cref="PrintJob"/> per print. Without a backend, or for a printer the backend does not know,
/// <see cref="OnStartPrint"/> throws <see cref="InvalidPrinterException"/>. A controller prints one document at a
/// time.
/// </remarks>
public class StandardPrintController : PrintController
{
	private PrintJob? job;

	/// <summary>
	/// Initializes a new instance of the <see cref="StandardPrintController"/> class.
	/// </summary>
	public StandardPrintController()
	{
	}

	/// <summary>
	/// Completes the control sequence that determines when and how to print a page of a document.
	/// </summary>
	/// <param name="document">A <see cref="PrintDocument"/> that represents the document being printed.</param>
	/// <param name="e">A <see cref="PrintPageEventArgs"/> that contains data about how to print a page in the
	/// document.</param>
	public override void OnEndPage(PrintDocument document, PrintPageEventArgs e)
	{
		this.job?.EndPage(document, e);
		base.OnEndPage(document, e);
	}

	/// <summary>
	/// Completes the control sequence that determines when and how to print a document.
	/// </summary>
	/// <param name="document">A <see cref="PrintDocument"/> that represents the document being printed.</param>
	/// <param name="e">A <see cref="PrintEventArgs"/> that contains data about how to print the document.</param>
	public override void OnEndPrint(PrintDocument document, PrintEventArgs e)
	{
		PrintJob? current = this.job;
		this.job = null;
		if (current is not null)
		{
			try
			{
				current.EndJob(document, e);
			}
			finally
			{
				current.Dispose();
			}
		}

		base.OnEndPrint(document, e);
	}

	/// <summary>
	/// Begins the control sequence that determines when and how to print a page in a document.
	/// </summary>
	/// <param name="document">A <see cref="PrintDocument"/> that represents the document being printed.</param>
	/// <param name="e">A <see cref="PrintPageEventArgs"/> that contains data about how to print a page in the
	/// document.</param>
	/// <returns>A <see cref="Graphics"/> object that represents a page from a <see cref="PrintDocument"/>.</returns>
	/// <exception cref="InvalidOperationException">The print was not started with <see cref="OnStartPrint"/>.</exception>
	public override Graphics OnStartPage(PrintDocument document, PrintPageEventArgs e)
	{
		base.OnStartPage(document, e);
		PrintJob current = this.job ?? throw new InvalidOperationException("OnStartPrint was not called.");
		return current.StartPage(document, e);
	}

	/// <summary>
	/// Begins the control sequence that determines when and how to print a document.
	/// </summary>
	/// <param name="document">A <see cref="PrintDocument"/> that represents the document being printed.</param>
	/// <param name="e">A <see cref="PrintEventArgs"/> that contains data about how to print the document.</param>
	/// <exception cref="InvalidPrinterException">The printer settings are not valid: there is no printing backend, or
	/// it does not know the printer.</exception>
	public override void OnStartPrint(PrintDocument document, PrintEventArgs e)
	{
		if (document is null)
		{
			throw new ArgumentNullException(nameof(document));
		}

		base.OnStartPrint(document, e);
		PrintingBackend? backend = PrintingBackend.Current;
		if (backend is null || !document.PrinterSettings.IsValid)
		{
			throw new InvalidPrinterException(document.PrinterSettings);
		}

		this.job = backend.StartJob(document, e);
	}
}
