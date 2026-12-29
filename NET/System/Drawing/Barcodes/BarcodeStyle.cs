// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Barcodes;

/// <summary>
/// How a <see cref="Barcode"/> is drawn. The defaults are black on white with the quiet zone of the standard.
/// </summary>
public sealed class BarcodeStyle
{
	private int? quietZone;
	private int? barHeight;
	private float? logoSize;

	/// <summary>Gets or sets the color of the bars and modules, and of the text. The default is black.</summary>
	/// <remarks>Readers need a dark color on a light one. Many do not see red bars, as their light is red.</remarks>
	public Color ForeColor { get; set; } = Color.Black;

	/// <summary>
	/// Gets or sets the color behind the code and its quiet zone. The default is white; <see cref="Color.Transparent"/>
	/// draws no background.
	/// </summary>
	public Color BackColor { get; set; } = Color.White;

	/// <summary>Gets or sets the shape of the modules of a QR Code or Data Matrix.</summary>
	public BarcodeModuleShape ModuleShape { get; set; }

	/// <summary>
	/// Gets or sets the empty space on each side of the code, in modules from 0 to 100, or <see langword="null"/> (the
	/// default) for that of the standard: 4 for a QR Code, 7 to 11 beside linear codes. Codes with less may not be read.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is less than 0 or greater than 100.</exception>
	public int? QuietZone
	{
		get => this.quietZone;
		set => this.quietZone = value is null or (>= 0 and <= 100) ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The quiet zone is a number of modules from 0 to 100.");
	}

	/// <summary>
	/// Gets or sets the height of the bars that <see cref="Barcode.ToBitmap(int, BarcodeStyle?)"/> draws for a linear code,
	/// in modules from 1 to 1000, or <see langword="null"/> (the default) for the nominal height of the format.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is less than 1 or greater than 1000.</exception>
	public int? BarHeight
	{
		get => this.barHeight;
		set => this.barHeight = value is null or (>= 1 and <= 1000) ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The height of the bars is a number of modules from 1 to 1000.");
	}

	/// <summary>
	/// Gets or sets a value indicating whether the text is written under a linear code. The default is
	/// <see langword="true"/>.
	/// </summary>
	public bool ShowText { get; set; } = true;

	/// <summary>
	/// Gets or sets the font of the text, or <see langword="null"/> (the default) for the sans serif font of the system.
	/// Its size follows from the size of the code.
	/// </summary>
	public FontFamily? FontFamily { get; set; }

	/// <summary>
	/// Gets or sets a picture that is drawn over the middle of a QR Code, or <see langword="null"/> (the default). It is not
	/// disposed.
	/// </summary>
	/// <remarks>
	/// The picture hides a part of the code, which the error correction makes up for. Drawing throws an
	/// <see cref="InvalidOperationException"/> when it hides more than two thirds of what can be made up for, so that some
	/// reserve for dirt and bad light stays: make the picture smaller, or the error correction higher.
	/// </remarks>
	public Image? Logo { get; set; }

	/// <summary>
	/// Gets or sets the longer side of <see cref="Logo"/> as a part of the side of the code, from 0.05 to 0.3, or
	/// <see langword="null"/> (the default) for as much as the code can safely miss, up to 0.25.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is less than 0.05 or greater than 0.3.</exception>
	public float? LogoSize
	{
		get => this.logoSize;
		set => this.logoSize = value is null or (>= 0.05F and <= 0.3F) ? value : throw new ArgumentOutOfRangeException(nameof(value), value, "The size of the logo is a number from 0.05 to 0.3.");
	}
}
