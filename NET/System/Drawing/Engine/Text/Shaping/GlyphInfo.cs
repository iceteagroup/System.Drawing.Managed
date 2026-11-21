// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>A glyph of the shaping buffer: its id, the character it comes from and the shaping state.</summary>
internal struct GlyphInfo
{
	/// <summary>The glyph index.</summary>
	public int Glyph;

	/// <summary>The code point the glyph was mapped from (kept through substitutions).</summary>
	public int CodePoint;

	/// <summary>The cluster: the index, in the text, of the first code unit the glyph represents.</summary>
	public int Cluster;

	/// <summary>The features enabled for the glyph (bits of the shape plan).</summary>
	public uint Mask;

	/// <summary>The id of the ligature the glyph is (or follows as a mark), 0 for none.</summary>
	public ushort LigatureId;

	/// <summary>For a ligature, its number of components; for a mark inside one, the 1-based component it follows.</summary>
	public byte LigatureComponent;

	/// <summary>The GDEF glyph class (or the class derived from the general category when the font has no GDEF).</summary>
	public byte GlyphClass;

	/// <summary>The shaper's category of the character.</summary>
	public byte Category;

	/// <summary>The shaper's position class of the character.</summary>
	public byte Position;

	/// <summary>The syllable (cluster of the shaper) number, 1-based, with the broken-cluster bit 0x8000.</summary>
	public ushort Syllable;

	/// <summary>The state bits.</summary>
	public GlyphFlags Flags;
}
