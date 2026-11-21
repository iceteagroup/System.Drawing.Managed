// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>A positioned glyph of a shaped run, in font units, x from the left edge of the run, y up.</summary>
/// <param name="Glyph">The glyph index.</param>
/// <param name="Cluster">The text index of the first code unit of the glyph's cluster.</param>
/// <param name="X">The x of the glyph origin.</param>
/// <param name="Y">The y of the glyph origin (positive: above the baseline).</param>
/// <param name="PenX">The pen position the glyph (or the base it is attached to) starts at, without offsets.</param>
/// <param name="Advance">The horizontal advance.</param>
/// <param name="Hidden">Whether the glyph is a default ignorable that is not drawn.</param>
internal readonly record struct ShapedGlyph(int Glyph, int Cluster, int X, int Y, int PenX, int Advance, bool Hidden);
