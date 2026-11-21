// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// A lookup of a GSUB or GPOS lookup list. A class (not a struct) so that the lazily filled lookup cache of a font
/// shared by several threads publishes whole objects (no torn reads).
/// </summary>
/// <param name="Type">The lookup type, with extension lookups resolved to the extended type.</param>
/// <param name="Flags">The lookup flags.</param>
/// <param name="Subtables">The absolute offsets (inside the table) of the subtables.</param>
/// <param name="MarkFilteringSet">The mark filtering set index (lookup flag <c>UseMarkFilteringSet</c>), or -1.</param>
internal sealed record LayoutLookup(int Type, int Flags, int[] Subtables, int MarkFilteringSet = -1)
{
	/// <summary>Lookup flag: cursive attachment positions the last glyph of a chain on the baseline.</summary>
	public const int RightToLeft = 0x0001;

	/// <summary>Lookup flag: skip base glyphs.</summary>
	public const int IgnoreBaseGlyphs = 0x0002;

	/// <summary>Lookup flag: skip ligatures.</summary>
	public const int IgnoreLigatures = 0x0004;

	/// <summary>Lookup flag: skip marks.</summary>
	public const int IgnoreMarks = 0x0008;

	/// <summary>Lookup flag: skip marks that are not in the mark filtering set.</summary>
	public const int UseMarkFilteringSet = 0x0010;

	/// <summary>Lookup flags: the mark attachment class marks must have (0 for any).</summary>
	public const int MarkAttachmentTypeMask = 0xFF00;
}
