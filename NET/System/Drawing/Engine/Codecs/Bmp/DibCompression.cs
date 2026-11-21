// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Bmp;

/// <summary>DIB compression values (biCompression, Microsoft "BITMAPINFOHEADER" and wingdi.h).</summary>
internal enum DibCompression
{
	/// <summary>BI_RGB: uncompressed.</summary>
	Rgb = 0,

	/// <summary>BI_RLE8.</summary>
	Rle8 = 1,

	/// <summary>BI_RLE4.</summary>
	Rle4 = 2,

	/// <summary>BI_BITFIELDS (for OS/2 2.x headers: Huffman 1D).</summary>
	BitFields = 3,

	/// <summary>BI_JPEG (for OS/2 2.x headers: RLE24).</summary>
	Jpeg = 4,

	/// <summary>BI_PNG.</summary>
	Png = 5,

	/// <summary>BI_ALPHABITFIELDS (Windows CE).</summary>
	AlphaBitFields = 6,
}
