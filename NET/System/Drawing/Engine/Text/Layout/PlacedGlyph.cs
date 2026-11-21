// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Layout;

/// <summary>A glyph placed by the layout, in layout space (x along the line, y down, origin on the baseline).</summary>
/// <param name="FaceIndex">The index of the face in <see cref="TextLayout.Faces"/>.</param>
/// <param name="Glyph">The glyph index in the face.</param>
/// <param name="X">The pen position along the line.</param>
/// <param name="Y">The baseline position across the lines.</param>
internal readonly record struct PlacedGlyph(int FaceIndex, int Glyph, float X, float Y);
