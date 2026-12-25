// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Pixels;

/// <summary>A Gaussian blur of a whole area of 32 bpp rows.</summary>
/// <param name="Pixels">The first pixel; premultiplied ARGB.</param>
/// <param name="Stride">The bytes from one row to the next.</param>
/// <param name="Size">The size in pixels.</param>
/// <param name="Deviation">The standard deviation in pixels.</param>
/// <param name="Edge">What the blur reads outside the area.</param>
/// <param name="Alpha">
/// Receives the blurred alpha (one byte per pixel, rows without padding) instead of the pixels, which then do not
/// change; <see langword="null"/> to blur the pixels in place.
/// </param>
internal readonly record struct BlurJob(IntPtr Pixels, int Stride, Size Size, float Deviation, BlurEdge Edge, byte[]? Alpha);
