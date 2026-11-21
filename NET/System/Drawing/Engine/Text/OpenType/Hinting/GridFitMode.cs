// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType.Hinting;

/// <summary>
/// The grid fitting a caller asks for (from the GDI+ text rendering hint); <see cref="HintingPolicy"/> turns it into a
/// <see cref="HintingMode"/> and an antialiasing decision per face and size.
/// </summary>
internal enum GridFitMode : byte
{
	/// <summary>No grid fitting (<c>SingleBitPerPixel</c>, <c>AntiAlias</c>).</summary>
	None = 0,

	/// <summary>Aliased grid-fitted text (<c>SingleBitPerPixelGridFit</c>).</summary>
	Monochrome = 1,

	/// <summary>
	/// Antialiased grid-fitted text that follows the font's <c>gasp</c> table (<c>AntiAliasGridFit</c>,
	/// <c>SystemDefault</c>): sizes the table does not smooth are drawn aliased.
	/// </summary>
	Grayscale = 2,

	/// <summary>ClearType grid-fitted text, drawn here as grayscale antialiased text (<c>ClearTypeGridFit</c>).</summary>
	ClearType = 3,

	/// <summary>
	/// ClearType grid-fitted text drawn with subpixel rendering (<c>ClearTypeGridFit</c> with
	/// <see cref="Graphics.TextSubpixelOrder"/> set): vertical-only hinting, glyphs at fractional horizontal positions.
	/// </summary>
	Subpixel = 4,
}
