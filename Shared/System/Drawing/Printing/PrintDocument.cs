// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;

namespace System.Drawing.Printing;

/// <summary>
/// Defines a reusable object that sends output to a printer, a preview or a PDF, depending on its
/// <see cref="PrintController"/>.
/// </summary>
/// <remarks>
/// <see cref="Print"/> runs the sequence described in <see cref="Printing.PrintController"/>. The controller is
/// the one set in <see cref="PrintController"/>; when none was set, it is the controller returned by
/// <see cref="PrintingBackend.DefaultPrintControllerFactory"/> (asked on every print), otherwise a
/// <see cref="StandardPrintController"/>. Each page gets a copy of <see cref="DefaultPageSettings"/>, which the
/// <see cref="QueryPageSettings"/> event can change for that page.
/// </remarks>
[DefaultProperty("DocumentName")]
[DefaultEvent("PrintPage")]
public class PrintDocument : Component
{
	private string documentName = "document";
	private PrintEventHandler? beginPrintHandler;
	private PrintEventHandler? endPrintHandler;
	private PrintPageEventHandler? printPageHandler;
	private QueryPageSettingsEventHandler? queryHandler;
	private PrinterSettings printerSettings = new();
	private PageSettings defaultPageSettings;
	private bool userSetPageSettings;
	private PrintController? printController;
	private PrintController? defaultController;

	/// <summary>
	/// Initializes a new instance of the <see cref="PrintDocument"/> class.
	/// </summary>
	public PrintDocument()
		=> this.defaultPageSettings = new PageSettings(this.printerSettings);

	/// <summary>
	/// Occurs when the <see cref="Print"/> method is called and before the first page of the document prints.
	/// </summary>
	public event PrintEventHandler? BeginPrint
	{
		add => this.beginPrintHandler += value;
		remove => this.beginPrintHandler -= value;
	}

	/// <summary>
	/// Occurs when the last page of the document has printed.
	/// </summary>
	public event PrintEventHandler? EndPrint
	{
		add => this.endPrintHandler += value;
		remove => this.endPrintHandler -= value;
	}

	/// <summary>
	/// Occurs when the output to print for the current page is needed.
	/// </summary>
	public event PrintPageEventHandler? PrintPage
	{
		add => this.printPageHandler += value;
		remove => this.printPageHandler -= value;
	}

	/// <summary>
	/// Occurs immediately before each <see cref="PrintPage"/> event.
	/// </summary>
	public event QueryPageSettingsEventHandler? QueryPageSettings
	{
		add => this.queryHandler += value;
		remove => this.queryHandler -= value;
	}

	/// <summary>
	/// Gets or sets page settings that are used as defaults for all pages to be printed.
	/// </summary>
	/// <value>The default page settings; until set, the page settings of <see cref="PrinterSettings"/>.</value>
	[Browsable(false)]
	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	public PageSettings DefaultPageSettings
	{
		get => this.defaultPageSettings;
		set
		{
			this.defaultPageSettings = value ?? new PageSettings(this.printerSettings);
			this.userSetPageSettings = value is not null;
		}
	}

	/// <summary>
	/// Gets or sets the document name to display (for example, in a print status dialog box or printer queue) while
	/// printing the document.
	/// </summary>
	/// <value>The default is "document".</value>
	[DefaultValue("document")]
	public string DocumentName
	{
		get => this.documentName;
		set => this.documentName = value ?? string.Empty;
	}

	/// <summary>
	/// Gets or sets a value indicating whether the position of a graphics object associated with a page is located
	/// just inside the user-specified margins or at the top-left corner of the printable area of the page.
	/// </summary>
	/// <value>The default is <see langword="false"/>.</value>
	[DefaultValue(false)]
	public bool OriginAtMargins { get; set; }

	/// <summary>
	/// Gets or sets the print controller that guides the printing process.
	/// </summary>
	/// <value>
	/// The controller that was set; otherwise the default, a <see cref="StandardPrintController"/> created once per
	/// document. Setting <see langword="null"/> goes back to the default.
	/// </value>
	/// <remarks>
	/// When no controller was set, <see cref="Print"/> first asks <see cref="PrintingBackend.DefaultPrintControllerFactory"/>
	/// and uses its controller for that print; the getter still returns the built-in default.
	/// </remarks>
	[Browsable(false)]
	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	public PrintController PrintController
	{
		get => this.printController ?? (this.defaultController ??= new StandardPrintController());
		set => this.printController = value;
	}

	/// <summary>
	/// Gets or sets the printer that prints the document.
	/// </summary>
	/// <value>The default is a <see cref="Printing.PrinterSettings"/> with its properties set to their default
	/// values.</value>
	/// <remarks>Until <see cref="DefaultPageSettings"/> is set, setting the printer also replaces the default page
	/// settings with those of the new printer.</remarks>
	[Browsable(false)]
	[DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
	public PrinterSettings PrinterSettings
	{
		get => this.printerSettings;
		set
		{
			value ??= new PrinterSettings();
			if (!this.userSetPageSettings)
			{
				this.defaultPageSettings = new PageSettings(value);
			}

			this.printerSettings = value;
		}
	}

	/// <summary>
	/// Starts the document's printing process.
	/// </summary>
	/// <exception cref="InvalidPrinterException">The printer named in the <see cref="PrinterSettings.PrinterName"/>
	/// property does not exist (with <see cref="StandardPrintController"/>).</exception>
	public void Print()
	{
		PrintController controller = this.printController
			?? PrintingBackend.DefaultPrintControllerFactory?.Invoke(this)
			?? this.PrintController;

		PrintAction action = controller.IsPreview
			? PrintAction.PrintToPreview
			: this.printerSettings.PrintToFile ? PrintAction.PrintToFile : PrintAction.PrintToPrinter;
		PrintEventArgs printArgs = new(action);

		// The sequence of System.Drawing.Common (measured on Windows): BeginPrint comes before the controller starts;
		// a handler or controller that throws before the pages starts nothing else.
		this.OnBeginPrint(printArgs);
		if (printArgs.Cancel)
		{
			this.OnEndPrint(printArgs);
			return;
		}

		controller.OnStartPrint(this, printArgs);
		if (printArgs.Cancel)
		{
			this.OnEndPrint(printArgs);
			controller.OnEndPrint(this, printArgs);
			return;
		}

		// One copy of the default page settings for the whole print: a change made for a page stays for the next.
		// Settings that name a printer that does not exist fail here, before the pages, with every controller (as
		// System.Drawing.Common, whose page settings need the printer).
		this.printerSettings.ThrowIfNamedInvalid();
		QueryPageSettingsEventArgs query = new((PageSettings)this.defaultPageSettings.Clone(), PrintAction.PrintToFile);
		bool canceled = true;
		try
		{
			canceled = !this.PrintPages(controller, query);
		}
		finally
		{
			try
			{
				// EndPrint sees the cancel of the print before the pages; OnEndPrint also sees a page that canceled
				// and a handler or controller that threw.
				this.OnEndPrint(printArgs);
			}
			finally
			{
				printArgs.Cancel |= canceled;
				controller.OnEndPrint(this, printArgs);
			}
		}
	}

	/// <summary>
	/// Provides information about the print document, in string form.
	/// </summary>
	/// <returns>A string of the form <c>[PrintDocument document]</c>.</returns>
	public override string ToString() => "[PrintDocument " + this.documentName + "]";

	/// <summary>
	/// Raises the <see cref="BeginPrint"/> event. It is called after the <see cref="Print"/> method is called and
	/// before the first page of the document prints.
	/// </summary>
	/// <param name="e">A <see cref="PrintEventArgs"/> that contains the event data.</param>
	protected internal virtual void OnBeginPrint(PrintEventArgs e) => this.beginPrintHandler?.Invoke(this, e);

	/// <summary>
	/// Raises the <see cref="EndPrint"/> event. It is called when the last page of the document has printed.
	/// </summary>
	/// <param name="e">A <see cref="PrintEventArgs"/> that contains the event data.</param>
	protected internal virtual void OnEndPrint(PrintEventArgs e) => this.endPrintHandler?.Invoke(this, e);

	/// <summary>
	/// Raises the <see cref="PrintPage"/> event. It is called before a page prints.
	/// </summary>
	/// <param name="e">A <see cref="PrintPageEventArgs"/> that contains the event data.</param>
	protected internal virtual void OnPrintPage(PrintPageEventArgs e) => this.printPageHandler?.Invoke(this, e);

	/// <summary>
	/// Raises the <see cref="QueryPageSettings"/> event. It is called immediately before each
	/// <see cref="PrintPage"/> event.
	/// </summary>
	/// <param name="e">A <see cref="QueryPageSettingsEventArgs"/> that contains the event data.</param>
	protected internal virtual void OnQueryPageSettings(QueryPageSettingsEventArgs e) => this.queryHandler?.Invoke(this, e);

	/// <summary>Prints the pages: the loop of the print sequence.</summary>
	/// <param name="controller">The controller.</param>
	/// <param name="query">The page settings query of the print, the same for every page.</param>
	/// <returns><see langword="true"/> when the last page was printed; <see langword="false"/> when a page
	/// canceled.</returns>
	private bool PrintPages(PrintController controller, QueryPageSettingsEventArgs query)
	{
		bool morePages;
		do
		{
			this.OnQueryPageSettings(query);
			if (query.Cancel)
			{
				return false;
			}

			PageSettings pageSettings = query.PageSettings;
			PrintPageEventArgs page = new(null, pageSettings.GetMarginBounds(), pageSettings.Bounds, pageSettings);
			page.Graphics = controller.OnStartPage(this, page);

			// A PrintPage handler that throws skips OnEndPage, as in System.Drawing.Common: the controller ends the
			// page in OnEndPrint.
			this.OnPrintPage(page);
			controller.OnEndPage(this, page);
			page.Graphics = null;
			if (page.Cancel)
			{
				return false;
			}

			morePages = page.HasMorePages;
		}
		while (morePages);
		return true;
	}
}
