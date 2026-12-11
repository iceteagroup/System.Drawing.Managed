// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Drawing2D;

/// <summary>
/// Represents a series of connected lines and curves. This class cannot be inherited.
/// </summary>
/// <remarks>
/// The <see cref="ReadOnlySpan{T}"/> and <see cref="Span{T}"/> overloads of System.Drawing.Common 9: each one forwards
/// to the array overload with a copy of the span, so it builds exactly the same path.
/// </remarks>
public sealed partial class GraphicsPath
{
	/// <summary>
	/// Initializes a new instance of the <see cref="GraphicsPath"/> class with the specified points and types.
	/// </summary>
	/// <param name="pts">The points of the path.</param>
	/// <param name="types">The <see cref="PathPointType"/> of each point.</param>
	/// <param name="fillMode">How the interior of the path is filled.</param>
	public GraphicsPath(ReadOnlySpan<PointF> pts, ReadOnlySpan<byte> types, FillMode fillMode = FillMode.Alternate)
		: this(pts.ToArray(), types.ToArray(), fillMode)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="GraphicsPath"/> class with the specified points and types.
	/// </summary>
	/// <param name="pts">The points of the path.</param>
	/// <param name="types">The <see cref="PathPointType"/> of each point.</param>
	/// <param name="fillMode">How the interior of the path is filled.</param>
	public GraphicsPath(ReadOnlySpan<Point> pts, ReadOnlySpan<byte> types, FillMode fillMode = FillMode.Alternate)
		: this(pts.ToArray(), types.ToArray(), fillMode)
	{
	}

	/// <summary>Adds a sequence of connected cubic Bézier curves to the current figure.</summary>
	/// <param name="points">The points.</param>
	public void AddBeziers(params ReadOnlySpan<PointF> points)
		=> this.AddBeziers(points.ToArray());

	/// <summary>Adds a closed curve to this path.</summary>
	/// <param name="points">The points.</param>
	public void AddClosedCurve(params ReadOnlySpan<PointF> points)
		=> this.AddClosedCurve(points.ToArray());

	/// <summary>Adds a closed curve to this path.</summary>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve.</param>
	public void AddClosedCurve(ReadOnlySpan<PointF> points, float tension)
		=> this.AddClosedCurve(points.ToArray(), tension);

	/// <summary>Adds a spline curve to the current figure.</summary>
	/// <param name="points">The points.</param>
	public void AddCurve(params ReadOnlySpan<PointF> points)
		=> this.AddCurve(points.ToArray());

	/// <summary>Adds a spline curve to the current figure.</summary>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve.</param>
	public void AddCurve(ReadOnlySpan<PointF> points, float tension)
		=> this.AddCurve(points.ToArray(), tension);

	/// <summary>Appends a series of connected line segments to the end of this path.</summary>
	/// <param name="points">The points.</param>
	public void AddLines(params ReadOnlySpan<PointF> points)
		=> this.AddLines(points.ToArray());

	/// <summary>Adds a polygon to this path.</summary>
	/// <param name="points">The points.</param>
	public void AddPolygon(params ReadOnlySpan<PointF> points)
		=> this.AddPolygon(points.ToArray());

	/// <summary>Adds a sequence of connected cubic Bézier curves to the current figure.</summary>
	/// <param name="points">The points.</param>
	public void AddBeziers(params ReadOnlySpan<Point> points)
		=> this.AddBeziers(points.ToArray());

	/// <summary>Adds a closed curve to this path.</summary>
	/// <param name="points">The points.</param>
	public void AddClosedCurve(params ReadOnlySpan<Point> points)
		=> this.AddClosedCurve(points.ToArray());

	/// <summary>Adds a closed curve to this path.</summary>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve.</param>
	public void AddClosedCurve(ReadOnlySpan<Point> points, float tension)
		=> this.AddClosedCurve(points.ToArray(), tension);

	/// <summary>Adds a spline curve to the current figure.</summary>
	/// <param name="points">The points.</param>
	public void AddCurve(ReadOnlySpan<Point> points)
		=> this.AddCurve(points.ToArray());

	/// <summary>Adds a spline curve to the current figure.</summary>
	/// <param name="points">The points.</param>
	/// <param name="tension">The tension of the curve.</param>
	public void AddCurve(ReadOnlySpan<Point> points, float tension)
		=> this.AddCurve(points.ToArray(), tension);

	/// <summary>Appends a series of connected line segments to the end of this path.</summary>
	/// <param name="points">The points.</param>
	public void AddLines(params ReadOnlySpan<Point> points)
		=> this.AddLines(points.ToArray());

	/// <summary>Adds a polygon to this path.</summary>
	/// <param name="points">The points.</param>
	public void AddPolygon(params ReadOnlySpan<Point> points)
		=> this.AddPolygon(points.ToArray());

	/// <summary>Adds a series of rectangles to this path.</summary>
	/// <param name="rects">The rectangles.</param>
	public void AddRectangles(params ReadOnlySpan<RectangleF> rects)
		=> this.AddRectangles(rects.ToArray());

	/// <summary>Adds a series of rectangles to this path.</summary>
	/// <param name="rects">The rectangles.</param>
	public void AddRectangles(params ReadOnlySpan<Rectangle> rects)
		=> this.AddRectangles(rects.ToArray());

	/// <summary>Copies the points of this path into <paramref name="destination"/>.</summary>
	/// <param name="destination">The span that receives the points.</param>
	/// <returns>The number of points copied: the point count, or 0 for an empty span.</returns>
	/// <exception cref="OutOfMemoryException">
	/// The span is not empty but shorter than the point count (GDI+ fails with InsufficientBuffer, which
	/// System.Drawing.Common reports as an <see cref="OutOfMemoryException"/>).
	/// </exception>
	public int GetPathPoints(Span<PointF> destination)
	{
		if (destination.IsEmpty)
		{
			// System.Drawing.Common returns 0 without calling GDI+ (corpus misc/span-overloads-equal-arrays).
			return 0;
		}

		PointF[] points = this.PointsView;
		ThrowIfBufferTooSmall(points.Length, destination.Length);
		points.CopyTo(destination);
		return points.Length;
	}

	/// <summary>Copies the point types of this path into <paramref name="destination"/>.</summary>
	/// <param name="destination">The span that receives the types.</param>
	/// <returns>The number of types copied: the point count, or 0 for an empty span.</returns>
	/// <exception cref="OutOfMemoryException">
	/// The span is not empty but shorter than the point count (GDI+ fails with InsufficientBuffer, which
	/// System.Drawing.Common reports as an <see cref="OutOfMemoryException"/>).
	/// </exception>
	public int GetPathTypes(Span<byte> destination)
	{
		if (destination.IsEmpty)
		{
			// As GetPathPoints: an empty span returns 0.
			return 0;
		}

		byte[] types = this.TypesView;
		ThrowIfBufferTooSmall(types.Length, destination.Length);
		types.CopyTo(destination);
		return types.Length;
	}

	/// <summary>
	/// Applies a warp transform, defined by a rectangle and a parallelogram, to this path.
	/// </summary>
	/// <param name="destPoints">The three or four points of the parallelogram the rectangle is mapped to.</param>
	/// <param name="srcRect">The rectangle that is mapped to <paramref name="destPoints"/>.</param>
	/// <param name="matrix">A transformation applied to the path too, or <see langword="null"/>.</param>
	/// <param name="warpMode">Perspective or bilinear mode.</param>
	/// <param name="flatness">The maximum error of the flattened path.</param>
	public void Warp(ReadOnlySpan<PointF> destPoints, RectangleF srcRect, Matrix? matrix = null, WarpMode warpMode = WarpMode.Perspective, float flatness = 0.25F)
		=> this.Warp(destPoints.ToArray(), srcRect, matrix, warpMode, flatness);

	/// <summary>
	/// Throws as GDI+ does when a span cannot hold every point of the path: InsufficientBuffer, reported by
	/// System.Drawing.Common as an <see cref="OutOfMemoryException"/>.
	/// </summary>
	/// <param name="count">The point count.</param>
	/// <param name="length">The length of the destination span.</param>
	private static void ThrowIfBufferTooSmall(int count, int length)
	{
		if (length < count)
		{
			throw new OutOfMemoryException("Buffer is too small (internal GDI+ error).");
		}
	}
}
