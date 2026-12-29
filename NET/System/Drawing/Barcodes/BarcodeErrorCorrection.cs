// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Barcodes;

/// <summary>
/// How much of a QR Code can be damaged or covered before it can no longer be read.
/// </summary>
public enum BarcodeErrorCorrection
{
	/// <summary>Level L: about 7 %.</summary>
	Low,

	/// <summary>Level M: about 15 %.</summary>
	Medium,

	/// <summary>Level Q: about 25 %.</summary>
	Quartile,

	/// <summary>Level H: about 30 %.</summary>
	High,
}
