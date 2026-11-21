// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Numerics;

namespace System.Drawing.Engine.Text.Layout;

/// <summary>
/// A color bitmap glyph drawn by resampling its strike image (text that is rotated, skewed or clipped, or glyphs too
/// large for a mask).
/// </summary>
/// <param name="Bitmap">The color bitmap (premultiplied ARGB pixels).</param>
/// <param name="ImageToWorld">The mapping of image pixels (y down, from the top left corner) to world space.</param>
internal readonly record struct ColorGlyph(BitmapGlyph Bitmap, Matrix3x2 ImageToWorld);
