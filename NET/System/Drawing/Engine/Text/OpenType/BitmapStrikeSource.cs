// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>The table a bitmap strike comes from.</summary>
internal enum BitmapStrikeSource
{
	/// <summary>The <c>EBLC</c>/<c>EBDT</c> tables: monochrome or grayscale bitmaps (1, 2, 4 or 8 bits per pixel).</summary>
	Ebdt,

	/// <summary>The <c>CBLC</c>/<c>CBDT</c> tables: color bitmaps (PNG images).</summary>
	Cbdt,

	/// <summary>The <c>sbix</c> table: color bitmaps (PNG images).</summary>
	Sbix,

	/// <summary>
	/// Glyphs drawn at the requested size from a <c>COLR</c> version 1 paint graph or an <c>SVG</c> document (see
	/// <see cref="PaintedGlyphs"/>): one strike per size, made for the glyph.
	/// </summary>
	Painted,
}
