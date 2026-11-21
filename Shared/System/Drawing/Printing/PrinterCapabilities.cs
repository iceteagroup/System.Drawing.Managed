// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Printing;

/// <summary>
/// The capabilities and defaults of a printer, returned by
/// <see cref="PrintingBackend.GetPrinterCapabilities(string)"/>. This is an extension of System.Drawing.Managed.
/// </summary>
/// <remarks>
/// <see cref="PrinterSettings"/> and <see cref="PageSettings"/> read these on every call; the lists are copied, so a
/// backend may return the same instance every time.
/// </remarks>
public class PrinterCapabilities
{
	/// <summary>
	/// Gets the paper sizes of the printer (<see cref="PrinterSettings.PaperSizes"/>). Empty means the standard
	/// sizes.
	/// </summary>
	public IList<PaperSize> PaperSizes { get; } = new List<PaperSize>();

	/// <summary>
	/// Gets the paper sources of the printer (<see cref="PrinterSettings.PaperSources"/>); empty for a printer without
	/// bins.
	/// </summary>
	public IList<PaperSource> PaperSources { get; } = new List<PaperSource>();

	/// <summary>
	/// Gets the resolutions of the printer (<see cref="PrinterSettings.PrinterResolutions"/>).
	/// </summary>
	public IList<PrinterResolution> PrinterResolutions { get; } = new List<PrinterResolution>();

	/// <summary>
	/// Gets or sets the default paper size; <see langword="null"/> means the first of <see cref="PaperSizes"/>.
	/// </summary>
	public PaperSize? DefaultPaperSize { get; set; }

	/// <summary>
	/// Gets or sets the default paper source; <see langword="null"/> means the first of <see cref="PaperSources"/> (or
	/// an "unknown" <see cref="PaperSourceKind.FormSource"/> when there is none).
	/// </summary>
	public PaperSource? DefaultPaperSource { get; set; }

	/// <summary>
	/// Gets or sets the default resolution; <see langword="null"/> means the first of
	/// <see cref="PrinterResolutions"/>.
	/// </summary>
	public PrinterResolution? DefaultPrinterResolution { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether pages print in landscape by default.
	/// </summary>
	public bool DefaultLandscape { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether pages print in color by default (when
	/// <see cref="SupportsColor"/>). The default is <see langword="true"/>.
	/// </summary>
	public bool DefaultColor { get; set; } = true;

	/// <summary>
	/// Gets or sets the default number of copies. The default is 1.
	/// </summary>
	public short DefaultCopies { get; set; } = 1;

	/// <summary>
	/// Gets or sets a value indicating whether copies are collated by default.
	/// </summary>
	public bool DefaultCollate { get; set; }

	/// <summary>
	/// Gets or sets the default duplex setting. The default is <see cref="Duplex.Simplex"/>.
	/// </summary>
	public Duplex DefaultDuplex { get; set; } = Duplex.Simplex;

	/// <summary>
	/// Gets or sets a value indicating whether the printer prints in color. The default is <see langword="true"/>.
	/// </summary>
	public bool SupportsColor { get; set; } = true;

	/// <summary>
	/// Gets or sets a value indicating whether the printer prints on both sides.
	/// </summary>
	public bool CanDuplex { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the printer is a plotter.
	/// </summary>
	public bool IsPlotter { get; set; }

	/// <summary>
	/// Gets or sets the angle, in degrees, that the portrait orientation is rotated to produce landscape. The default
	/// is 90.
	/// </summary>
	public int LandscapeAngle { get; set; } = 90;

	/// <summary>
	/// Gets or sets the maximum number of copies the printer prints at a time. The default is 1.
	/// </summary>
	public int MaximumCopies { get; set; } = 1;

	/// <summary>
	/// Gets or sets the output port (or URI) of the printer, shown by <see cref="PrinterSettings.ToString"/>.
	/// </summary>
	public string OutputPort { get; set; } = string.Empty;
}
