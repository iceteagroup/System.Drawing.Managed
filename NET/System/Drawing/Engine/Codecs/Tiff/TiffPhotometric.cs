// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Tiff;

/// <summary>TIFF PhotometricInterpretation values (TIFF 6.0 sections 3-5, 16, 21, 23).</summary>
internal enum TiffPhotometric
{
	/// <summary>0 is white.</summary>
	WhiteIsZero = 0,

	/// <summary>0 is black.</summary>
	BlackIsZero = 1,

	/// <summary>RGB.</summary>
	Rgb = 2,

	/// <summary>Palette colour.</summary>
	Palette = 3,

	/// <summary>Transparency mask (ignored as a page).</summary>
	TransparencyMask = 4,

	/// <summary>Separated (CMYK with InkSet 1).</summary>
	Separated = 5,

	/// <summary>YCbCr.</summary>
	YCbCr = 6,

	/// <summary>CIE L*a*b*.</summary>
	CieLab = 8,
}
