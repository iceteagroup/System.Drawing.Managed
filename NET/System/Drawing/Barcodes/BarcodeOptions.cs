// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Barcodes;

/// <summary>
/// The settings of <see cref="Barcode.Create(string, BarcodeFormat, BarcodeOptions?)"/>.
/// </summary>
public sealed class BarcodeOptions
{
	/// <summary>
	/// Gets or sets the least error correction of a QR Code. The default is <see cref="BarcodeErrorCorrection.Medium"/>.
	/// The code gets a higher level when that does not make it larger: see <see cref="Barcode.ErrorCorrection"/>. Use
	/// <see cref="BarcodeErrorCorrection.High"/> with a logo. The other formats have a fixed error correction.
	/// </summary>
	public BarcodeErrorCorrection ErrorCorrection { get; set; } = BarcodeErrorCorrection.Medium;

	/// <summary>
	/// Gets or sets a value indicating whether a Data Matrix is a rectangle, 8 to 16 modules high, for narrow labels. The
	/// default is <see langword="false"/>: a square. What needs more than the largest rectangle, 49 codewords or 98 digits,
	/// still gets a square.
	/// </summary>
	public bool PreferRectangle { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether Code 39 and Interleaved 2 of 5, whose check character is optional, get one
	/// (modulo 43 and modulo 10). The default is <see langword="false"/>. The other formats always have theirs.
	/// </summary>
	public bool AddCheckCharacter { get; set; }
}
