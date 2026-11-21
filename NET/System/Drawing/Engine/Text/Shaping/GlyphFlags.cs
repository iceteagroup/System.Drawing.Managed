// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>State bits of a glyph in the shaping buffer.</summary>
[Flags]
internal enum GlyphFlags : byte
{
	/// <summary>No state.</summary>
	None = 0,

	/// <summary>A GSUB lookup replaced the glyph.</summary>
	Substituted = 1,

	/// <summary>The glyph is a ligature formed by a GSUB lookup.</summary>
	Ligated = 2,

	/// <summary>The glyph comes from a multiple substitution.</summary>
	Multiplied = 4,

	/// <summary>A default ignorable character: kept for the lookups, never drawn, no advance.</summary>
	Hidden = 8,

	/// <summary>Inserted by the shaper (the dotted circle of a broken cluster).</summary>
	Inserted = 16,

	/// <summary>The glyph is the base of its syllable (Indic and USE shapers).</summary>
	Base = 32,
}
