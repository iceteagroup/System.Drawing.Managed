// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Layout;

/// <summary>A glyph mask placed on the device: the mask's anchor pixel.</summary>
/// <param name="Mask">The mask.</param>
/// <param name="X">The x coordinate of the anchor pixel.</param>
/// <param name="Y">The y coordinate of the anchor pixel.</param>
internal readonly record struct GlyphPlacement(GlyphMask Mask, int X, int Y);
