// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Layout;

/// <summary>How a glyph mask was rasterized (part of the cache key).</summary>
internal enum GlyphMaskMode : byte
{
	/// <summary>Aliased: pixel centres inside.</summary>
	Aliased = 0,

	/// <summary>The GDI+ 8 × 4 box filter.</summary>
	BoxFilter = 1,

	/// <summary>Exact-area antialiasing.</summary>
	ExactArea = 2,

	/// <summary>
	/// Subpixel (ClearType) coverage: exact area at three times the horizontal resolution, filtered across subpixels
	/// with the 5-tap LCD filter, three coverage values per pixel (red, green, blue subpixels from left to right).
	/// </summary>
	Subpixel = 3,
}
