// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Tiff;

/// <summary>TIFF Compression values (TIFF 6.0 section 8 and the technical notes).</summary>
internal enum TiffCompression
{
	/// <summary>No compression (1).</summary>
	None = 1,

	/// <summary>CCITT modified Huffman run lengths, byte-aligned rows (2).</summary>
	CcittRle = 2,

	/// <summary>CCITT T.4 (Group 3) 1D or 2D (3).</summary>
	CcittT4 = 3,

	/// <summary>CCITT T.6 (Group 4) (4).</summary>
	CcittT6 = 4,

	/// <summary>LZW (5).</summary>
	Lzw = 5,

	/// <summary>Old-style JPEG (6), not supported.</summary>
	OldJpeg = 6,

	/// <summary>New-style JPEG, Technical Note 2 (7).</summary>
	Jpeg = 7,

	/// <summary>Adobe Deflate (8).</summary>
	AdobeDeflate = 8,

	/// <summary>PackBits (32773).</summary>
	PackBits = 32773,

	/// <summary>The older Deflate code (32946), same data as <see cref="AdobeDeflate"/>.</summary>
	Deflate = 32946,
}
