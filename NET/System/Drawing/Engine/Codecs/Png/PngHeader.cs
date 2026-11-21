// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Png;

/// <summary>The fields of a PNG IHDR chunk.</summary>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="BitDepth">The bit depth (1, 2, 4, 8 or 16).</param>
/// <param name="ColorType">The colour type (0, 2, 3, 4 or 6).</param>
/// <param name="Interlaced">Whether the image is Adam7 interlaced.</param>
internal readonly record struct PngHeader(int Width, int Height, int BitDepth, int ColorType, bool Interlaced);
