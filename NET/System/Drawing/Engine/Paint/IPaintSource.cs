// Copyright (c) Ice Tea Group LLC.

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
