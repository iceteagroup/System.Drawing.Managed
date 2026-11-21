// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Printing;

/// <summary>
/// Provides data for the <see cref="PrintDocument.PrintPage"/> event.
/// </summary>
public class PrintPageEventArgs : EventArgs
{
	private readonly Rectangle marginBounds;
	private readonly Rectangle pageBounds;
	private readonly PageSettings pageSettings;

	/// <summary>
	/// Initializes a new instance of the <see cref="PrintPageEventArgs"/> class.
	/// </summary>
	/// <param name="graphics">The <see cref="Graphics"/> used to paint the item.</param>
	/// <param name="marginBounds">The area between the margins.</param>
	/// <param name="pageBounds">The total area of the paper.</param>
	/// <param name="pageSettings">The <see cref="Printing.PageSettings"/> for the page.</param>
	public PrintPageEventArgs(Graphics? graphics, Rectangle marginBounds, Rectangle pageBounds, PageSettings pageSettings)
	{
		this.Graphics = graphics;
		this.marginBounds = marginBounds;
		this.pageBounds = pageBounds;
		this.pageSettings = pageSettings;
	}

	/// <summary>
	/// Gets or sets a value indicating whether the print job should be canceled.
	/// </summary>
	public bool Cancel { get; set; }

	/// <summary>
	/// Gets the <see cref="Drawing.Graphics"/> used to paint the page.
	/// </summary>
	/// <remarks>
	/// <see langword="null"/> while <see cref="PrintController.OnStartPage(PrintDocument, PrintPageEventArgs)"/> runs:
	/// <see cref="PrintDocument.Print"/> sets it to the graphics the controller returns. Its unit is
	/// <see cref="GraphicsUnit.Display"/>, which for a page is a hundredth of an inch, like the bounds.
	/// </remarks>
	public Graphics? Graphics { get; internal set; }

	/// <summary>
	/// Gets or sets a value indicating whether an additional page should be printed.
	/// </summary>
	public bool HasMorePages { get; set; }

	/// <summary>
	/// Gets the rectangular area that represents the portion of the page inside the margins, in hundredths of an inch.
	/// </summary>
	public Rectangle MarginBounds => this.marginBounds;

	/// <summary>
	/// Gets the rectangular area that represents the total area of the page, in hundredths of an inch.
	/// </summary>
	public Rectangle PageBounds => this.pageBounds;

	/// <summary>
	/// Gets the page settings for the current page.
	/// </summary>
	public PageSettings PageSettings => this.pageSettings;
}
