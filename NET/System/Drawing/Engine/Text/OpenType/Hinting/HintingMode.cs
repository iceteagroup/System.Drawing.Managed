// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType.Hinting;

/// <summary>
/// How TrueType glyph programs are run: not at all, for aliased (black and white) rendering, or for grayscale
/// antialiased rendering. The mode is what <c>GETINFO</c> reports to the font and part of every hinting cache key.
/// </summary>
internal enum HintingMode : byte
{
	/// <summary>No hinting: outlines are scaled only.</summary>
	None = 0,

	/// <summary>Hinting for aliased (one bit per pixel) rendering.</summary>
	Monochrome = 1,

	/// <summary>
	/// Hinting for grayscale antialiased rendering (<c>GETINFO</c> reports grayscale); outlines are hinted on a
	/// 4 × 4 oversampled grid.
	/// </summary>
	Grayscale = 2,

	/// <summary>
	/// Hinting for ClearType text drawn as grayscale: like <see cref="Grayscale"/> but at the size itself (no
	/// oversampling).
	/// </summary>
	ClearType = 3,

	/// <summary>
	/// Hinting for subpixel (ClearType) rendering: the instructions run at the size like <see cref="ClearType"/>, with
	/// <c>GETINFO</c> reporting a ClearType rasterizer (version 40), and only the vertical positions of the hinted
	/// points are kept: the horizontal positions stay those of the scaled outline (vertical-only hinting, like
	/// FreeType's v40 interpreter and DirectWrite), so glyphs keep their natural widths and can be placed at
	/// fractional horizontal positions.
	/// </summary>
	Subpixel = 4,
}
