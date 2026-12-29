// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Barcodes;

/// <summary>
/// How the dark modules of a QR Code or Data Matrix are drawn. Linear codes always have straight bars.
/// </summary>
public enum BarcodeModuleShape
{
	/// <summary>Squares, as the standards have them. The best choice for small codes.</summary>
	Square,

	/// <summary>Squares whose free corners are round, so that neighbors flow together.</summary>
	Rounded,

	/// <summary>Dots. The patterns that a reader looks for first stay solid.</summary>
	Dot,
}
