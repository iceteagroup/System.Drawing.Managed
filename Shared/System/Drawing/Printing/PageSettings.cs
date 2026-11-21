// Copyright (c) Ice Tea Group LLC.

using System.Globalization;

namespace System.Drawing.Printing;

/// <summary>
/// Specifies settings that apply to a single, printed page.
/// </summary>
/// <remarks>
/// A setting that was not set is the default of the printer of <see cref="PrinterSettings"/>, read from the printing
/// backend on every call. With no printer the defaults are: Letter paper, portrait, color, 1-inch margins, the
/// "Automatically Select" paper source and the <see cref="PrinterResolutionKind.High"/> resolution; the whole page is
/// printable (no hard margins). When <see cref="Printing.PrinterSettings.PrinterName"/> names a printer that does not
/// exist, the paper size, source, resolution, bounds and printable area throw <see cref="InvalidPrinterException"/>,
/// as in System.Drawing.Common (System.Drawing.Common also throws with no printer at all; System.Drawing.Managed uses
/// the defaults above, so previews and PDF output work on a machine without printers).
/// </remarks>
public class PageSettings : ICloneable
{
	private PrinterSettings printerSettings;
	private bool? color;
	private bool? landscape;
	private Margins margins = new();
	private PaperSize? paperSize;
	private PaperSource? paperSource;
	private PrinterResolution? printerResolution;

	/// <summary>
	/// Initializes a new instance of the <see cref="PageSettings"/> class using the default printer.
	/// </summary>
	public PageSettings()
		: this(new PrinterSettings())
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PageSettings"/> class using a specified printer.
	/// </summary>
	/// <param name="printerSettings">The <see cref="Printing.PrinterSettings"/> that describes the printer to use.</param>
	public PageSettings(PrinterSettings printerSettings)
		=> this.printerSettings = printerSettings ?? new PrinterSettings();

	/// <summary>
	/// Gets the size of the page, taking into account the page orientation specified by the <see cref="Landscape"/>
	/// property.
	/// </summary>
	/// <value>A <see cref="Rectangle"/> at (0, 0) with the width and height, in hundredths of an inch, of the
	/// page.</value>
	public Rectangle Bounds
	{
		get
		{
			PaperSize size = this.PaperSize;
			return this.Landscape ? new Rectangle(0, 0, size.Height, size.Width) : new Rectangle(0, 0, size.Width, size.Height);
		}
	}

	/// <summary>
	/// Gets or sets a value indicating whether the page should be printed in color.
	/// </summary>
	/// <value>The default is determined by the printer; <see langword="true"/> with no printer, <see langword="false"/>
	/// for a printer name that does not exist (as System.Drawing.Common).</value>
	public bool Color
	{
		get
		{
			if (this.color is { } value)
			{
				return value;
			}

			PrinterCapabilities? capabilities = this.printerSettings.GetCapabilities();
			return capabilities is null ? !this.printerSettings.IsNamedInvalid : capabilities.SupportsColor && capabilities.DefaultColor;
		}

		set => this.color = value;
	}

	/// <summary>
	/// Gets the x-coordinate, in hundredths of an inch, of the hard margin at the left of the page.
	/// </summary>
	public float HardMarginX => this.PrintableArea.X;

	/// <summary>
	/// Gets the y-coordinate, in hundredths of an inch, of the hard margin at the top of the page.
	/// </summary>
	public float HardMarginY => this.PrintableArea.Y;

	/// <summary>
	/// Gets or sets a value indicating whether the page is printed in landscape or portrait orientation.
	/// </summary>
	/// <value>The default is determined by the printer; <see langword="false"/> with no printer.</value>
	public bool Landscape
	{
		get => this.landscape ?? this.printerSettings.GetCapabilities()?.DefaultLandscape ?? false;
		set => this.landscape = value;
	}

	/// <summary>
	/// Gets or sets the margins for this page.
	/// </summary>
	/// <value>The margins, in hundredths of an inch. The default is 1-inch margins on all sides.</value>
	public Margins Margins
	{
		get => this.margins;
		set => this.margins = value ?? new Margins();
	}

	/// <summary>
	/// Gets or sets the paper size for the page.
	/// </summary>
	/// <value>The default is the printer's default paper size; Letter with no printer.</value>
	public PaperSize PaperSize
	{
		get
		{
			if (this.paperSize is { } size)
			{
				return size;
			}

			PrinterCapabilities? capabilities = this.printerSettings.GetCapabilities(throwIfNamedInvalid: true);
			return capabilities?.DefaultPaperSize?.Clone()
				?? (capabilities is { PaperSizes.Count: > 0 } ? capabilities.PaperSizes[0].Clone() : null)
				?? StandardPaperSizes.Create(PaperKind.Letter)!;
		}

		set => this.paperSize = value;
	}

	/// <summary>
	/// Gets or sets the page's paper source; for example, the printer's upper tray.
	/// </summary>
	/// <value>The default is the printer's default paper source.</value>
	public PaperSource PaperSource
	{
		get
		{
			if (this.paperSource is { } source)
			{
				return source;
			}

			PrinterCapabilities? capabilities = this.printerSettings.GetCapabilities(throwIfNamedInvalid: true);
			return capabilities?.DefaultPaperSource?.Clone()
				?? PrinterSettings.GetPaperSources(capabilities).FirstOrDefault()
				?? new PaperSource(PaperSourceKind.FormSource, "unknown");
		}

		set => this.paperSource = value;
	}

	/// <summary>
	/// Gets the bounds of the printable area of the page for the printer.
	/// </summary>
	/// <value>The printable area, in hundredths of an inch, in the orientation of the page; the whole page with no
	/// printer.</value>
	public RectangleF PrintableArea
	{
		get
		{
			this.printerSettings.ThrowIfNamedInvalid();
			if (PrintingBackend.Current is { } backend && backend.GetPrintableArea(this) is { } area)
			{
				return area;
			}

			Rectangle bounds = this.Bounds;
			return new RectangleF(0, 0, bounds.Width, bounds.Height);
		}
	}

	/// <summary>
	/// Gets or sets the printer resolution for the page.
	/// </summary>
	/// <value>The default is the printer's default resolution.</value>
	public PrinterResolution PrinterResolution
	{
		get
		{
			if (this.printerResolution is { } resolution)
			{
				return resolution;
			}

			PrinterCapabilities? capabilities = this.printerSettings.GetCapabilities(throwIfNamedInvalid: true);
			return capabilities?.DefaultPrinterResolution?.Clone() ?? PrinterSettings.GetPrinterResolutions(capabilities)[0];
		}

		set => this.printerResolution = value;
	}

	/// <summary>
	/// Gets or sets the printer settings associated with the page.
	/// </summary>
	public PrinterSettings PrinterSettings
	{
		get => this.printerSettings;
		set => this.printerSettings = value ?? new PrinterSettings();
	}

	/// <summary>Gets the color setting that was set, or <see langword="null"/> for the printer default.</summary>
	internal bool? ExplicitColor => this.color;

	/// <summary>Gets the orientation that was set, or <see langword="null"/> for the printer default.</summary>
	internal bool? ExplicitLandscape => this.landscape;

	/// <summary>Gets the paper size that was set, or <see langword="null"/> for the printer default.</summary>
	internal PaperSize? ExplicitPaperSize => this.paperSize;

	/// <summary>Gets the paper source that was set, or <see langword="null"/> for the printer default.</summary>
	internal PaperSource? ExplicitPaperSource => this.paperSource;

	/// <summary>Gets the resolution that was set, or <see langword="null"/> for the printer default.</summary>
	internal PrinterResolution? ExplicitPrinterResolution => this.printerResolution;

	/// <summary>
	/// Creates a copy of this <see cref="PageSettings"/>.
	/// </summary>
	/// <returns>A copy of this object, with its own margins, paper size, paper source and resolution, for the same
	/// <see cref="PrinterSettings"/>.</returns>
	public object Clone()
	{
		PageSettings clone = (PageSettings)this.MemberwiseClone();
		clone.margins = (Margins)this.margins.Clone();
		clone.paperSize = this.paperSize?.Clone();
		clone.paperSource = this.paperSource?.Clone();
		clone.printerResolution = this.printerResolution?.Clone();
		return clone;
	}

	/// <summary>
	/// Copies the relevant information from the <see cref="PageSettings"/> to the specified DEVMODE structure.
	/// </summary>
	/// <param name="hdevmode">The handle to a Win32 DEVMODE structure.</param>
	/// <exception cref="InvalidPrinterException">The printer does not exist, or the printing backend does not support
	/// DEVMODE.</exception>
	public void CopyToHdevmode(IntPtr hdevmode) => PrintingBackend.CurrentOrNone.CopyToHdevmode(this, hdevmode);

	/// <summary>
	/// Copies relevant information to the <see cref="PageSettings"/> from the specified DEVMODE structure.
	/// </summary>
	/// <param name="hdevmode">The handle to a Win32 DEVMODE structure.</param>
	/// <exception cref="ArgumentException">The printer handle is not valid.</exception>
	/// <exception cref="PlatformNotSupportedException">The printing backend does not support DEVMODE.</exception>
	public void SetHdevmode(IntPtr hdevmode) => PrintingBackend.CurrentOrNone.SetHdevmode(this, hdevmode);

	/// <summary>
	/// Converts the <see cref="PageSettings"/> to string form.
	/// </summary>
	/// <returns>A string of the form <c>[PageSettings: Color=True, Landscape=False, Margins=[Margins ...],
	/// PaperSize=[PaperSize ...], PaperSource=[PaperSource ...], PrinterResolution=[PrinterResolution ...]]</c>.</returns>
	public override string ToString()
		=> string.Format(
			CultureInfo.InvariantCulture,
			"[PageSettings: Color={0}, Landscape={1}, Margins={2}, PaperSize={3}, PaperSource={4}, PrinterResolution={5}]",
			this.Color,
			this.Landscape,
			this.Margins,
			this.PaperSize,
			this.PaperSource,
			this.PrinterResolution);

	/// <summary>
	/// Returns the area inside the margins, in hundredths of an inch (<see cref="PrintPageEventArgs.MarginBounds"/>).
	/// </summary>
	/// <returns>The margin bounds.</returns>
	internal Rectangle GetMarginBounds()
	{
		Rectangle bounds = this.Bounds;
		Margins m = this.margins;
		return new Rectangle(m.Left, m.Top, bounds.Width - (m.Left + m.Right), bounds.Height - (m.Top + m.Bottom));
	}
}
