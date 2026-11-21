// Copyright (c) Ice Tea Group LLC.

using System.Numerics;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Geometry;

/// <summary>
/// Flattens paths in device space: points are transformed to the device first and Béziers are subdivided there, so
/// the tolerance is in device pixels whatever the world transform (curves flattened before a large
/// scale were drawn as polygons).
/// </summary>
internal static class PathFlattener
{
	/// <summary>The default device tolerance (pixels), GDI+'s default flatness.</summary>
	public const float DefaultTolerance = 0.25f;

	/// <summary>
	/// Flattens <paramref name="path"/> after transforming it by <paramref name="toDevice"/>.
	/// </summary>
	/// <param name="path">The path.</param>
	/// <param name="toDevice">The world-to-device transform.</param>
	/// <param name="tolerance">The maximum distance between curve and polyline, in device units.</param>
	/// <param name="output">Receives the figures; a new set when null.</param>
	/// <param name="strokeHalfWidth">For strokes, half the pen width in device units: curves are flattened finer so
	/// the offset outline (whose error grows by <c>(R + w/2) / R</c> on a curve of radius R) stays within the
	/// tolerance.</param>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static Polylines ToPolylines(PathGeometry path, in Matrix3x2 toDevice, float tolerance = DefaultTolerance, Polylines? output = null, double strokeHalfWidth = 0)
	{
		output ??= new Polylines();
		double tol = BezierFlattener.ClampTolerance(tolerance);
		bool identity = toDevice.IsIdentity;
		ReadOnlySpan<PointF> pts = path.Points;
		var reader = new PathGeometry.FigureReader(pts, path.Types);
		while (reader.NextFigure(out int start, out int end, out bool closed))
		{
			output.BeginFigure();
			PointF current = identity ? pts[start] : GeometryMath.Transform(toDevice, pts[start]);
			output.Add(current);
			int i = start + 1;
			while (i <= end)
			{
				if (reader.IsBezierAt(i, end))
				{
					PointF c1 = identity ? pts[i] : GeometryMath.Transform(toDevice, pts[i]);
					PointF c2 = identity ? pts[i + 1] : GeometryMath.Transform(toDevice, pts[i + 1]);
					PointF e = identity ? pts[i + 2] : GeometryMath.Transform(toDevice, pts[i + 2]);
					BezierFlattener.Flatten(current, c1, c2, e, CurveTolerance(current, c1, c2, e, tol, strokeHalfWidth), output);
					current = e;
					i += 3;
				}
				else
				{
					current = identity ? pts[i] : GeometryMath.Transform(toDevice, pts[i]);
					output.Add(current);
					i++;
				}
			}

			output.EndFigure(closed);
		}

		return output;
	}

	/// <summary>Flattens a path for filling: every figure becomes a contour (open figures are closed implicitly, as
	/// GDI+ fills them), with the path's fill rule.</summary>
	public static Polygon ToPolygon(PathGeometry path, in Matrix3x2 toDevice, float tolerance = DefaultTolerance)
	{
		Polylines lines = ToPolylines(path, toDevice, tolerance);
		var polygon = new Polygon(path.FillRule);
		for (int i = 0; i < lines.FigureCount; i++)
		{
			ReadOnlySpan<PointF> figure = lines.GetFigure(i);
			if (figure.Length >= 3 && AllFinite(figure))
			{
				polygon.Contours.Add(figure.ToArray());
			}
		}

		return polygon;
	}

	/// <summary>Tolerance for one curve: finer for strokes, by the ratio of the curve's size to the size plus the half
	/// width (the curve size stands in for its radius of curvature).</summary>
	internal static double CurveTolerance(PointF p0, PointF p1, PointF p2, PointF p3, double tolerance, double halfWidth)
	{
		if (!(halfWidth > 0))
		{
			return tolerance;
		}

		float minX = Math.Min(Math.Min(p0.X, p1.X), Math.Min(p2.X, p3.X)), maxX = Math.Max(Math.Max(p0.X, p1.X), Math.Max(p2.X, p3.X));
		float minY = Math.Min(Math.Min(p0.Y, p1.Y), Math.Min(p2.Y, p3.Y)), maxY = Math.Max(Math.Max(p0.Y, p1.Y), Math.Max(p2.Y, p3.Y));
		double r = Math.Max((double)maxX - minX, (double)maxY - minY) / 2;
		if (!(r > 0))
		{
			return tolerance;
		}

		return Math.Max(tolerance * r / (r + halfWidth), tolerance / 64);
	}

	private static bool AllFinite(ReadOnlySpan<PointF> points)
	{
		foreach (PointF p in points)
		{
			if (!GeometryMath.IsFinite(p))
			{
				return false;
			}
		}

		return true;
	}
}

/// <summary>
/// An <see cref="IPathSink"/> that flattens what it receives straight into device-space polylines (for producers
/// such as glyph outlines that do not need a <see cref="PathGeometry"/>).
/// </summary>
internal sealed class FlatteningPathSink : IPathSink
{
	private readonly Matrix3x2 toDevice;
	private readonly double tolerance;
	private PointF start;
	private PointF current;
	private bool open;

	/// <summary>Initializes a new instance of the <see cref="FlatteningPathSink"/> class.Initializes a sink with a transform and a device tolerance.</summary>
	public FlatteningPathSink(in Matrix3x2 toDevice, float tolerance = PathFlattener.DefaultTolerance)
	{
		this.toDevice = toDevice;
		this.tolerance = BezierFlattener.ClampTolerance(tolerance);
	}

	/// <summary>Gets the figures received so far.</summary>
	public Polylines Output { get; } = new();

	/// <inheritdoc/>
	public void MoveTo(PointF point)
	{
		this.Output.EndFigure(false);
		this.current = this.start = GeometryMath.Transform(this.toDevice, point);
		this.Output.BeginFigure();
		this.Output.Add(this.current);
		this.open = true;
	}

	/// <inheritdoc/>
	public void LineTo(PointF point)
	{
		this.EnsureOpen();
		this.current = GeometryMath.Transform(this.toDevice, point);
		this.Output.Add(this.current);
	}

	/// <inheritdoc/>
	public void QuadraticTo(PointF control, PointF end)
	{
		this.EnsureOpen();
		PointF c = GeometryMath.Transform(this.toDevice, control);
		PointF e = GeometryMath.Transform(this.toDevice, end);
		PointF p0 = this.current;
		var c1 = new PointF(p0.X + (2f / 3f * (c.X - p0.X)), p0.Y + (2f / 3f * (c.Y - p0.Y)));
		var c2 = new PointF(e.X + (2f / 3f * (c.X - e.X)), e.Y + (2f / 3f * (c.Y - e.Y)));
		BezierFlattener.Flatten(p0, c1, c2, e, this.tolerance, this.Output);
		this.current = e;
	}

	/// <inheritdoc/>
	public void CubicTo(PointF control1, PointF control2, PointF end)
	{
		this.EnsureOpen();
		PointF e = GeometryMath.Transform(this.toDevice, end);
		BezierFlattener.Flatten(
			this.current,
			GeometryMath.Transform(this.toDevice, control1),
			GeometryMath.Transform(this.toDevice, control2),
			e,
			this.tolerance,
			this.Output);
		this.current = e;
	}

	/// <inheritdoc/>
	public void Close()
	{
		if (this.open)
		{
			this.Output.EndFigure(true);
			this.open = false;
			this.current = this.start;
		}
	}

	/// <summary>Returns the received figures as a polygon (open figures closed implicitly).</summary>
	public Polygon ToPolygon(FillRule fillRule)
	{
		if (this.open)
		{
			this.Output.EndFigure(false);
			this.open = false;
		}

		return this.Output.ToPolygon(fillRule);
	}

	private void EnsureOpen()
	{
		if (!this.open)
		{
			this.Output.BeginFigure();
			this.Output.Add(this.current);
			this.start = this.current;
			this.open = true;
		}
	}
}
