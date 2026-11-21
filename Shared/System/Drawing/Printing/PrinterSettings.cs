// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing.Imaging;
using System.Globalization;

namespace System.Drawing.Printing;

/// <summary>
/// Specifies information about how a document is printed, including the printer that prints it.
/// </summary>
/// <remarks>
/// <para>
/// The printers and their capabilities come from the <see cref="PrintingBackend.Current"/> backend, asked on every
/// call. With no backend (the default on .NET) the machine has no printers: <see cref="InstalledPrinters"/> is empty,
/// <see cref="PrinterName"/> is empty, <see cref="IsValid"/> is <see langword="false"/>, <see cref="PaperSizes"/> are
/// the standard sizes of <see cref="PaperKind"/>, and printing with <see cref="StandardPrintController"/> throws
/// <see cref="InvalidPrinterException"/>. Previews and PDF output work without a printer.
/// </para>
/// <para>
/// A value that was not set is the default of the printer (<see cref="PrinterCapabilities"/>), or the default of a
/// machine with no printers.
/// </para>
/// </remarks>
public partial class PrinterSettings : ICloneable
{
	private const int DefaultMaximumPage = 9999;

	/// <summary>The <see cref="PrinterName"/> when there is no default printer (System.Drawing.Common on Windows).</summary>
	internal const string NoDefaultPrinterName = "Default printer is not set.";

	private string? printerName;
	private short? copies;
	private bool? collate;
	private Duplex? duplex;
	private int fromPage;
	private int toPage;
	private int minimumPage;
	private int maximumPage = DefaultMaximumPage;
	private PrintRange printRange;
	private bool printToFile;
	private string printFileName = string.Empty;
	private PageSettings? defaultPageSettings;

	/// <summary>
	/// Initializes a new instance of the <see cref="PrinterSettings"/> class for the default printer.
	/// </summary>
	public PrinterSettings()
	{
	}

	/// <summary>
	/// Gets the names of all printers installed on the computer, from the printing backend (asked on every call).
	/// </summary>
	/// <value>The printer names; empty when there is no backend.</value>
	public static StringCollection InstalledPrinters
	{
		get
		{
			PrintingBackend? backend = PrintingBackend.Current;
			return new StringCollection(backend is null ? [] : [.. backend.GetInstalledPrinters()]);
		}
	}

	/// <summary>
	/// Gets a value indicating whether the printer supports double-sided printing.
	/// </summary>
	public bool CanDuplex => this.GetCapabilities()?.CanDuplex ?? false;

	/// <summary>
	/// Gets or sets a value indicating whether the printed document is collated.
	/// </summary>
	/// <value>The default is the printer default, <see langword="false"/> with no printer.</value>
	public bool Collate
	{
		get => this.collate ?? this.GetCapabilities()?.DefaultCollate ?? false;
		set => this.collate = value;
	}

	/// <summary>
	/// Gets or sets the number of copies of the document to print.
	/// </summary>
	/// <value>The default is the printer default, 1 with no printer.</value>
	/// <exception cref="ArgumentException">The value is less than zero.</exception>
	public short Copies
	{
		get => this.copies ?? this.GetCapabilities()?.DefaultCopies ?? 1;
		set
		{
			if (value < 0)
			{
				throw new ArgumentException($"'{value}' is not a valid value for 'value'. 'value' must be greater than or equal to 0.", nameof(value));
			}

			this.copies = value;
		}
	}

	/// <summary>
	/// Gets the default page settings for this printer.
	/// </summary>
	/// <value>
	/// The same <see cref="PageSettings"/> on every call (created at the first call), as in System.Drawing.Common: a
	/// change made to it stays, also when <see cref="PrinterName"/> changes, but does not reach a
	/// <c>new PageSettings(settings)</c>.
	/// </value>
	public PageSettings DefaultPageSettings => this.defaultPageSettings ??= new PageSettings(this);

	/// <summary>
	/// Gets or sets the printer setting for double-sided printing.
	/// </summary>
	/// <value>The default is the printer default, <see cref="Duplex.Simplex"/> with no printer or an invalid printer
	/// (as System.Drawing.Common).</value>
	/// <exception cref="InvalidEnumArgumentException">The value is not one of the <see cref="Printing.Duplex"/> values.</exception>
	public Duplex Duplex
	{
		get => this.duplex ?? this.GetCapabilities()?.DefaultDuplex ?? Duplex.Simplex;
		set
		{
			if (value is not (Duplex.Default or Duplex.Simplex or Duplex.Horizontal or Duplex.Vertical))
			{
				throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(Duplex));
			}

			this.duplex = value;
		}
	}

	/// <summary>
	/// Gets or sets the page number of the first page to print.
	/// </summary>
	/// <exception cref="ArgumentException">The value is less than zero.</exception>
	public int FromPage
	{
		get => this.fromPage;
		set => this.fromPage = CheckPage(value);
	}

	/// <summary>
	/// Gets a value indicating whether <see cref="PrinterName"/> designates the default printer.
	/// </summary>
	/// <value><see langword="true"/> while <see cref="PrinterName"/> has not been set (or was set to
	/// <see langword="null"/>), or when it was set to the name of the default printer (compared with case, as
	/// System.Drawing.Common does on Windows).</value>
	public bool IsDefaultPrinter
		=> this.printerName is null
			|| string.Equals(this.printerName, PrintingBackend.Current?.GetDefaultPrinterName(), StringComparison.Ordinal);

	/// <summary>
	/// Gets a value indicating whether the printer is a plotter.
	/// </summary>
	/// <exception cref="InvalidPrinterException"><see cref="PrinterName"/> was set to a printer that does not
	/// exist.</exception>
	public bool IsPlotter => this.GetCapabilities(throwIfNamedInvalid: true)?.IsPlotter ?? false;

	/// <summary>
	/// Gets a value indicating whether <see cref="PrinterName"/> designates a valid printer: one the printing
	/// backend knows.
	/// </summary>
	public bool IsValid => this.GetCapabilities() is not null;

	/// <summary>
	/// Gets the angle, in degrees, that the portrait orientation is rotated to produce the landscape orientation.
	/// </summary>
	/// <value>The angle of the printer, 0 with no printer.</value>
	public int LandscapeAngle => this.GetCapabilities()?.LandscapeAngle ?? 0;

	/// <summary>
	/// Gets the maximum number of copies that the printer enables the user to print at a time.
	/// </summary>
	/// <value>The maximum of the printer, 1 with no printer.</value>
	public int MaximumCopies => this.GetCapabilities()?.MaximumCopies ?? 1;

	/// <summary>
	/// Gets or sets the maximum <see cref="FromPage"/> or <see cref="ToPage"/> that can be selected in a print dialog.
	/// </summary>
	/// <value>The default is 9999.</value>
	/// <exception cref="ArgumentException">The value is less than zero.</exception>
	public int MaximumPage
	{
		get => this.maximumPage;
		set => this.maximumPage = CheckPage(value);
	}

	/// <summary>
	/// Gets or sets the minimum <see cref="FromPage"/> or <see cref="ToPage"/> that can be selected in a print dialog.
	/// </summary>
	/// <exception cref="ArgumentException">The value is less than zero.</exception>
	public int MinimumPage
	{
		get => this.minimumPage;
		set => this.minimumPage = CheckPage(value);
	}

	/// <summary>
	/// Gets the paper sizes that are supported by this printer: the sizes of the printer, or the standard sizes (one
	/// per <see cref="PaperKind"/>) with no printer; none for a printer name that does not exist.
	/// </summary>
	public PaperSizeCollection PaperSizes => new(this.IsNamedInvalid ? [] : GetPaperSizes(this.GetCapabilities()));

	/// <summary>
	/// Gets the paper source trays that are available on the printer (none for a printer without bins); a single
	/// <see cref="PaperSourceKind.FormSource"/> ("Automatically Select") with no printer; none for a printer name that
	/// does not exist.
	/// </summary>
	public PaperSourceCollection PaperSources => new(this.IsNamedInvalid ? [] : GetPaperSources(this.GetCapabilities()));

	/// <summary>
	/// Gets or sets the name of the printer to use.
	/// </summary>
	/// <value>
	/// The name that was set, otherwise the default printer of the backend (asked on every call), or
	/// "Default printer is not set." when there is no default printer (as System.Drawing.Common on Windows). Setting
	/// <see langword="null"/> goes back to the default printer.
	/// </value>
	public string PrinterName
	{
		get => this.printerName ?? PrintingBackend.Current?.GetDefaultPrinterName() ?? NoDefaultPrinterName;
		set => this.printerName = value;
	}

	/// <summary>
	/// Gets all the resolutions that are supported by this printer; the quality levels
	/// <see cref="PrinterResolutionKind.High"/>, <see cref="PrinterResolutionKind.Medium"/>,
	/// <see cref="PrinterResolutionKind.Low"/> and <see cref="PrinterResolutionKind.Draft"/> with no printer.
	/// </summary>
	public PrinterResolutionCollection PrinterResolutions => new(GetPrinterResolutions(this.GetCapabilities()));

	/// <summary>
	/// Gets or sets the file name, when printing to a file.
	/// </summary>
	public string PrintFileName
	{
		get => this.printFileName;
		set => this.printFileName = value ?? string.Empty;
	}

	/// <summary>
	/// Gets or sets the page numbers that the user has specified to be printed.
	/// </summary>
	/// <exception cref="InvalidEnumArgumentException">The value is not one of the <see cref="Printing.PrintRange"/> values.</exception>
	public PrintRange PrintRange
	{
		get => this.printRange;
		set
		{
			if (value is not (PrintRange.AllPages or PrintRange.Selection or PrintRange.SomePages or PrintRange.CurrentPage))
			{
				throw new InvalidEnumArgumentException(nameof(value), (int)value, typeof(PrintRange));
			}

			this.printRange = value;
		}
	}

	/// <summary>
	/// Gets or sets a value indicating whether the printing output is sent to a file instead of a port.
	/// </summary>
	public bool PrintToFile
	{
		get => this.printToFile;
		set => this.printToFile = value;
	}

	/// <summary>
	/// Gets a value indicating whether this printer supports color printing; <see langword="false"/> with no printer.
	/// </summary>
	public bool SupportsColor => this.GetCapabilities()?.SupportsColor ?? false;

	/// <summary>
	/// Gets or sets the number of the last page to print.
	/// </summary>
	/// <exception cref="ArgumentException">The value is less than zero.</exception>
	public int ToPage
	{
		get => this.toPage;
		set => this.toPage = CheckPage(value);
	}

	/// <summary>Gets the printer name that was set, or <see langword="null"/> for the default printer.</summary>
	internal string? ExplicitPrinterName => this.printerName;

	/// <summary>Gets the name of the printer to ask the backend about: empty when there is no default printer.</summary>
	internal string ResolvedPrinterName => this.printerName ?? PrintingBackend.Current?.GetDefaultPrinterName() ?? string.Empty;

	/// <summary>
	/// Gets a value indicating whether the settings name a printer that does not exist: <see cref="PrinterName"/> was
	/// set and the backend does not know it. Then, as in System.Drawing.Common, what needs the printer throws
	/// <see cref="InvalidPrinterException"/> (page sizes and bounds, printable area, measurement graphics, previews).
	/// With no printer named (the default printer, or none) the defaults of a machine with no printers apply instead,
	/// so previews and PDF output work without a printer.
	/// </summary>
	internal bool IsNamedInvalid => this.printerName is not null && PrintingBackend.Current is not null && this.GetCapabilities() is null;

	/// <summary>Gets the number of copies that was set, or <see langword="null"/> for the printer default.</summary>
	internal short? ExplicitCopies => this.copies;

	/// <summary>Gets the collation that was set, or <see langword="null"/> for the printer default.</summary>
	internal bool? ExplicitCollate => this.collate;

	/// <summary>Gets the duplex setting that was set, or <see langword="null"/> for the printer default.</summary>
	internal Duplex? ExplicitDuplex => this.duplex;

	/// <summary>
	/// Gets the name of the output port, for <see cref="ToString"/>.
	/// </summary>
	internal string OutputPort => this.GetCapabilities()?.OutputPort ?? string.Empty;

	/// <summary>
	/// Creates a copy of this <see cref="PrinterSettings"/>.
	/// </summary>
	/// <returns>A copy of this object.</returns>
	public object Clone()
	{
		PrinterSettings clone = (PrinterSettings)this.MemberwiseClone();
		if (this.defaultPageSettings is not null)
		{
			clone.defaultPageSettings = (PageSettings)this.defaultPageSettings.Clone();
			clone.defaultPageSettings.PrinterSettings = clone;
		}

		return clone;
	}

	/// <summary>
	/// Returns a <see cref="Graphics"/> that contains printer information that is useful when creating a
	/// <see cref="PrintDocument"/>.
	/// </summary>
	/// <returns>A <see cref="Graphics"/> in hundredths of an inch for the default page of the printer.</returns>
	/// <remarks>Without a backend the graphics measures at the resolution of the page (300 dpi for a quality
	/// level).</remarks>
	public Graphics CreateMeasurementGraphics() => this.CreateMeasurementGraphics(this.DefaultPageSettings, false);

	/// <summary>
	/// Returns a <see cref="Graphics"/> that contains printer information, optionally specifying the origin at the
	/// margins.
	/// </summary>
	/// <param name="honorOriginAtMargins"><see langword="true"/> to indicate the origin at the margins; otherwise,
	/// <see langword="false"/>.</param>
	/// <returns>A <see cref="Graphics"/> that contains printer information.</returns>
	public Graphics CreateMeasurementGraphics(bool honorOriginAtMargins)
		=> this.CreateMeasurementGraphics(this.DefaultPageSettings, honorOriginAtMargins);

	/// <summary>
	/// Returns a <see cref="Graphics"/> that contains printer information associated with the specified
	/// <see cref="PageSettings"/>.
	/// </summary>
	/// <param name="pageSettings">The <see cref="PageSettings"/> to retrieve a graphics object for.</param>
	/// <returns>A <see cref="Graphics"/> that contains printer information.</returns>
	public Graphics CreateMeasurementGraphics(PageSettings pageSettings)
		=> this.CreateMeasurementGraphics(pageSettings, false);

	/// <summary>
	/// Creates a <see cref="Graphics"/> associated with the specified page settings and optionally specifying the
	/// origin at the margins.
	/// </summary>
	/// <param name="pageSettings">The <see cref="PageSettings"/> to retrieve a graphics object for.</param>
	/// <param name="honorOriginAtMargins"><see langword="true"/> to specify the origin at the margins; otherwise,
	/// <see langword="false"/>.</param>
	/// <returns>A <see cref="Graphics"/> that contains printer information.</returns>
	public Graphics CreateMeasurementGraphics(PageSettings pageSettings, bool honorOriginAtMargins)
	{
		if (pageSettings is null)
		{
			throw new ArgumentNullException(nameof(pageSettings));
		}

		this.ThrowIfNamedInvalid();
		return PrintingBackend.Current?.CreateMeasurementGraphics(pageSettings, honorOriginAtMargins)
			?? PrintPageGraphics.CreateMeasurementGraphics(pageSettings, honorOriginAtMargins);
	}

	/// <summary>
	/// Creates a handle to a DEVMODE structure that corresponds to the printer settings.
	/// </summary>
	/// <returns>A handle to a DEVMODE structure.</returns>
	/// <exception cref="InvalidPrinterException">The printer is not valid, or the backend does not support
	/// DEVMODE.</exception>
	public IntPtr GetHdevmode() => this.GetHdevmode(this.DefaultPageSettings);

	/// <summary>
	/// Creates a handle to a DEVMODE structure that corresponds to the printer and the page settings specified
	/// through the <paramref name="pageSettings"/> parameter.
	/// </summary>
	/// <param name="pageSettings">The <see cref="PageSettings"/> object that the DEVMODE structure's handle
	/// corresponds to.</param>
	/// <returns>A handle to a DEVMODE structure.</returns>
	/// <exception cref="InvalidPrinterException">The printer is not valid, or the backend does not support
	/// DEVMODE.</exception>
	public IntPtr GetHdevmode(PageSettings pageSettings)
		=> PrintingBackend.CurrentOrNone.GetHdevmode(this, pageSettings);

	/// <summary>
	/// Creates a handle to a DEVNAMES structure that corresponds to the printer settings.
	/// </summary>
	/// <returns>A handle to a DEVNAMES structure.</returns>
	/// <exception cref="InvalidPrinterException">The printer is not valid, or the backend does not support
	/// DEVNAMES.</exception>
	public IntPtr GetHdevnames()
		=> PrintingBackend.CurrentOrNone.GetHdevnames(this);

	/// <summary>
	/// Gets a value indicating whether the printer supports printing the specified image format.
	/// </summary>
	/// <param name="imageFormat">An <see cref="ImageFormat"/> to print.</param>
	/// <returns><see langword="true"/> if the printer supports printing the specified image format; otherwise,
	/// <see langword="false"/>.</returns>
	/// <exception cref="InvalidPrinterException"><see cref="PrinterName"/> was set to a printer that does not
	/// exist.</exception>
	public bool IsDirectPrintingSupported(ImageFormat imageFormat)
	{
		this.ThrowIfNamedInvalid();
		return imageFormat is not null && PrintingBackend.Current is { } backend && this.IsValid
			&& backend.IsDirectPrintingSupported(this, imageFormat);
	}

	/// <summary>
	/// Gets a value indicating whether the printer supports printing the specified image file.
	/// </summary>
	/// <param name="image">The image to print.</param>
	/// <returns><see langword="true"/> if the printer supports printing the specified image; otherwise,
	/// <see langword="false"/>.</returns>
	public bool IsDirectPrintingSupported(Image image)
		=> image is not null && this.IsDirectPrintingSupported(image.RawFormat);

	/// <summary>
	/// Copies the relevant information out of the given handle and into the <see cref="PrinterSettings"/>.
	/// </summary>
	/// <param name="hdevmode">The handle to a Win32 DEVMODE structure.</param>
	/// <exception cref="ArgumentException">The printer handle is not valid.</exception>
	/// <exception cref="PlatformNotSupportedException">The printing backend does not support DEVMODE.</exception>
	public void SetHdevmode(IntPtr hdevmode)
		=> PrintingBackend.CurrentOrNone.SetHdevmode(this, hdevmode);

	/// <summary>
	/// Copies the relevant information out of the given handle and into the <see cref="PrinterSettings"/>.
	/// </summary>
	/// <param name="hdevnames">The handle to a Win32 DEVNAMES structure.</param>
	/// <exception cref="ArgumentException">The printer handle is invalid.</exception>
	/// <exception cref="PlatformNotSupportedException">The printing backend does not support DEVNAMES.</exception>
	public void SetHdevnames(IntPtr hdevnames)
		=> PrintingBackend.CurrentOrNone.SetHdevnames(this, hdevnames);

	/// <summary>
	/// Provides information about the <see cref="PrinterSettings"/> in string form.
	/// </summary>
	/// <returns>A string of the form <c>[PrinterSettings name Copies=1 Collate=False Duplex=Default FromPage=0
	/// LandscapeAngle=0 MaximumCopies=1 OutputPort= ToPage=0]</c>.</returns>
	public override string ToString()
		=> string.Format(
			CultureInfo.InvariantCulture,
			"[PrinterSettings {0} Copies={1} Collate={2} Duplex={3} FromPage={4} LandscapeAngle={5} MaximumCopies={6} OutputPort={7} ToPage={8}]",
			this.PrinterName,
			this.Copies,
			this.Collate,
			this.Duplex,
			this.FromPage,
			this.LandscapeAngle,
			this.MaximumCopies,
			this.OutputPort,
			this.ToPage);

	/// <summary>Returns the capabilities of the printer from the backend, or <see langword="null"/>.</summary>
	/// <param name="throwIfNamedInvalid"><see langword="true"/> to throw <see cref="InvalidPrinterException"/> when
	/// the settings name a printer that does not exist.</param>
	/// <returns>The capabilities.</returns>
	internal PrinterCapabilities? GetCapabilities(bool throwIfNamedInvalid = false)
	{
		if (PrintingBackend.Current is not { } backend)
		{
			return null;
		}

		string name = this.ResolvedPrinterName;
		PrinterCapabilities? capabilities = name.Length == 0 ? null : backend.GetPrinterCapabilities(name);
		if (capabilities is null && throwIfNamedInvalid && this.printerName is not null)
		{
			throw new InvalidPrinterException(this);
		}

		return capabilities;
	}

	/// <summary>Throws <see cref="InvalidPrinterException"/> when the settings name a printer that does not exist.</summary>
	internal void ThrowIfNamedInvalid() => this.GetCapabilities(throwIfNamedInvalid: true);

	/// <summary>Returns the paper sizes of a printer, or the standard sizes.</summary>
	/// <param name="capabilities">The capabilities, or <see langword="null"/>.</param>
	/// <returns>New paper sizes.</returns>
	internal static PaperSize[] GetPaperSizes(PrinterCapabilities? capabilities)
		=> capabilities is { PaperSizes.Count: > 0 }
			? [.. capabilities.PaperSizes.Select(p => p.Clone())]
			: StandardPaperSizes.CreateAll();

	/// <summary>Returns the paper sources of a printer (none for a printer without bins, as "Microsoft Print to PDF"
	/// in System.Drawing.Common), or the single automatic source with no printer.</summary>
	/// <param name="capabilities">The capabilities, or <see langword="null"/>.</param>
	/// <returns>New paper sources.</returns>
	internal static PaperSource[] GetPaperSources(PrinterCapabilities? capabilities)
		=> capabilities is not null
			? [.. capabilities.PaperSources.Select(p => p.Clone())]
			: [new PaperSource(PaperSourceKind.FormSource, "Automatically Select")];

	/// <summary>Returns the resolutions of a printer, or the four quality levels.</summary>
	/// <param name="capabilities">The capabilities, or <see langword="null"/>.</param>
	/// <returns>New resolutions.</returns>
	internal static PrinterResolution[] GetPrinterResolutions(PrinterCapabilities? capabilities)
		=> capabilities is { PrinterResolutions.Count: > 0 }
			? [.. capabilities.PrinterResolutions.Select(p => p.Clone())]
			:
			[
				new PrinterResolution(PrinterResolutionKind.High, -4, -1),
				new PrinterResolution(PrinterResolutionKind.Medium, -3, -1),
				new PrinterResolution(PrinterResolutionKind.Low, -2, -1),
				new PrinterResolution(PrinterResolutionKind.Draft, -1, -1),
			];

	private static int CheckPage(int value)
		=> value >= 0
			? value
			: throw new ArgumentException($"'{value}' is not a valid value for 'value'. 'value' must be greater than or equal to 0.", nameof(value));
}
