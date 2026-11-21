// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Drawing2D;

/// <summary>
/// Encapsulates a <see cref="Brush"/> object that fills the interior of a <see cref="GraphicsPath"/> object with a
/// gradient.
/// </summary>
/// <remarks>The <see cref="ReadOnlySpan{T}"/> constructors of System.Drawing.Common 9, forwarding to the array ones.</remarks>
public partial class PathGradientBrush
{
	/// <summary>Initializes a new instance of the <see cref="PathGradientBrush"/> class with the specified points.</summary>
	/// <param name="points">The points of the path of the brush.</param>
	public PathGradientBrush(params ReadOnlySpan<PointF> points)
		: this(points.ToArray())
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PathGradientBrush"/> class with the specified points and wrap mode.
	/// </summary>
	/// <param name="wrapMode">How fills drawn with this brush are tiled.</param>
	/// <param name="points">The points of the path of the brush.</param>
	public PathGradientBrush(WrapMode wrapMode, params ReadOnlySpan<PointF> points)
		: this(points.ToArray(), wrapMode)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="PathGradientBrush"/> class with the specified points.</summary>
	/// <param name="points">The points of the path of the brush.</param>
	public PathGradientBrush(params ReadOnlySpan<Point> points)
		: this(points.ToArray())
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="PathGradientBrush"/> class with the specified points and wrap mode.
	/// </summary>
	/// <param name="wrapMode">How fills drawn with this brush are tiled.</param>
	/// <param name="points">The points of the path of the brush.</param>
	public PathGradientBrush(WrapMode wrapMode, params ReadOnlySpan<Point> points)
		: this(points.ToArray(), wrapMode)
	{
	}
}
