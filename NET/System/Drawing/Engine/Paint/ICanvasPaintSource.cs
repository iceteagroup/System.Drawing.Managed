// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Numerics;

namespace System.Drawing.Engine.Paint;

/// <summary>
/// A paint source of a UI toolkit that draws with the engine (WPF-NT), which the GPU package can calculate itself. The
/// colours are those of <see cref="IPaintSource.GetSpan"/> to about a level.
/// </summary>
internal interface ICanvasPaintSource : IPaintSource
{
	/// <summary>Describes the colours.</summary>
	/// <returns><see langword="false"/> when only <see cref="IPaintSource.GetSpan"/> knows them.</returns>
	bool TryDescribe(out CanvasPaint paint);
}

/// <summary>The kinds of <see cref="CanvasPaint"/>.</summary>
internal enum CanvasPaintKind
{
	/// <summary>A colour of <see cref="CanvasPaint.Colors"/> by the position on a line: the x of the mapped pixel, 0 to 1.</summary>
	Line,

	/// <summary>
	/// A colour of <see cref="CanvasPaint.Colors"/> by the position between <see cref="CanvasPaint.Focus"/> (0) and the
	/// unit circle (1) on the ray through the mapped pixel.
	/// </summary>
	Circle,

	/// <summary>An image, on the unit square of the mapped pixels.</summary>
	Image,
}

/// <summary>What <see cref="CanvasPaint"/> has outside 0 to 1.</summary>
internal enum CanvasSpread
{
	/// <summary>The colours of the ends; around an image its edge.</summary>
	Pad,

	/// <summary>The colours again.</summary>
	Repeat,

	/// <summary>The colours backwards and forwards.</summary>
	Reflect,
}

/// <summary>The colours of a <see cref="ICanvasPaintSource"/>.</summary>
internal struct CanvasPaint
{
	/// <summary>The kind.</summary>
	public CanvasPaintKind Kind;

	/// <summary>The mapping of a device point: x' = x * XX + y * YX + X0, y' = x * XY + y * YY + Y0. Pixels are mapped at their centre.</summary>
	public double XX, XY, YX, YY, X0, Y0;

	/// <summary>What is outside, along x'.</summary>
	public CanvasSpread SpreadX;

	/// <summary>What is outside, along y': of an image.</summary>
	public CanvasSpread SpreadY;

	/// <summary>The premultiplied colours from 0 to 1. The array does not change.</summary>
	public uint[]? Colors;

	/// <summary>The focus of a circle.</summary>
	public Vector2 Focus;

	/// <summary>The image, 32bpp premultiplied.</summary>
	public PixelBuffer? Image;

	/// <summary>The texels of the unit square: its size and its first texel.</summary>
	public Vector2 Size, Origin;

	/// <summary>Whether the image has its texels only where the unit square of the texels lies in it.</summary>
	public bool Transparent;

	/// <summary>Whether the texels that a filter reads past an edge are those of the next tile.</summary>
	public bool Wraps;

	/// <summary>Whether a pixel is the nearest texel, not the average of four.</summary>
	public bool Nearest;

	/// <summary>The opacity of an image, 0 to 1.</summary>
	public float Opacity;
}
