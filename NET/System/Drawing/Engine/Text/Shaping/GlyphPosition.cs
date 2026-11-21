// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>The position of a glyph of the shaping buffer, in font units.</summary>
internal struct GlyphPosition
{
	/// <summary>The horizontal advance.</summary>
	public int XAdvance;

	/// <summary>The vertical advance (y up).</summary>
	public int YAdvance;

	/// <summary>The horizontal placement offset; for an attached mark, relative to the origin of its base.</summary>
	public int XOffset;

	/// <summary>The vertical placement offset (y up); for an attached mark, relative to the origin of its base.</summary>
	public int YOffset;

	/// <summary>The index of the glyph a mark is attached to, or -1.</summary>
	public int AttachTo;

	/// <summary>The index of the glyph this glyph is attached to by a cursive attachment, or -1.</summary>
	public int CursiveParent;

	/// <summary>The vertical distance of a cursive attachment to its parent.</summary>
	public int CursiveDy;
}
