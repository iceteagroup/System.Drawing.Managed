// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging;

/// <summary>
///  Specifies available options for color-adjusting. GDI+ can adjust color data only, grayscale data only, or both.
/// </summary>
public enum ColorMatrixFlag
{
	/// <summary>
	/// All color values, including gray shades, are adjusted by the same color-adjustment matrix.
	/// </summary>
	Default = 0,

	/// <summary>
	/// All colors are adjusted, but gray shades are not adjusted. A gray shade is any color that has the same
	/// value for its red, green, and blue components.
	/// </summary>
	SkipGrays = 1,

	/// <summary>
	///  Only gray shades are adjusted.
	/// </summary>
	AltGrays = 2
}
