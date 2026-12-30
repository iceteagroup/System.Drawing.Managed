// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Paint;

/// <summary>
/// Produces the colour of a brush for a run of device pixels. The compositor (stream R) asks for a span, then blends
/// it through the coverage of the shape being filled. Brushes (stream B) implement it.
/// </summary>
/// <remarks>Shared contract between streams B (producers) and R (consumer); changes go through the coordinator.</remarks>
internal interface IPaintSource
{
	/// <summary>Gets whether every colour this source produces is fully opaque (lets the compositor skip blending).</summary>
	bool IsOpaque { get; }

	/// <summary>
	/// Writes the premultiplied ARGB colours (0xAARRGGBB, colour channels already multiplied by alpha) of the device
	/// pixels (<paramref name="x"/> + i, <paramref name="y"/>) into <paramref name="destination"/>. The source samples at
	/// the pixel centre given by the pixel offset it was created with (0 for GDI+ <c>PixelOffsetMode.None</c>, 0.5 for
	/// <c>Half</c>).
	/// </summary>
	void GetSpan(int x, int y, Span<uint> destination);
}

/// <summary>A paint source that copies the pixels of a buffer.</summary>
internal interface ICopyPaintSource : IPaintSource
{
	/// <summary>
	/// Returns the buffer when its pixels are copied unchanged: the pixel (x, y) of the device is (x - dx, y - dy) there.
	/// </summary>
	bool TryGetSource(out PixelBuffer source, out int dx, out int dy);

	/// <summary>
	/// Returns the buffer as <see cref="TryGetSource"/> does when its premultiplied pixels are only multiplied by factors
	/// (<see cref="ColorTransform.TryDescribe"/>).
	/// </summary>
	bool TryGetScaled(out PixelBuffer source, out int dx, out int dy, out System.Numerics.Vector4 factors, out bool ofAlpha);
}

/// <summary>A paint source that can blend its pixels itself, faster than through a span of colours.</summary>
internal interface IBlendingPaintSource : IPaintSource
{
	/// <summary>
	/// Blends the source over premultiplied device pixels from (<paramref name="x"/>, <paramref name="y"/>) (source over,
	/// full coverage), with the result <see cref="IPaintSource.GetSpan"/> and blending would give. Returns false, having
	/// drawn nothing, when it cannot.
	/// </summary>
	bool TryBlend(int x, int y, Span<uint> destination);
}
