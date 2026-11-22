// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Layout;

/// <summary>A glyph mask placed on the device: the mask's anchor pixel.</summary>
/// <param name="Mask">The mask.</param>
/// <param name="X">The x coordinate of the anchor pixel.</param>
/// <param name="Y">The y coordinate of the anchor pixel.</param>
/// <param name="LayerColor">
/// The straight ARGB color of a color glyph layer (<c>COLR</c>) the coverage mask is filled with, or 0 for the text
/// brush (ordinary glyphs, and layers that take the text color).
/// </param>
internal readonly record struct GlyphPlacement(GlyphMask Mask, int X, int Y, uint LayerColor = 0);
