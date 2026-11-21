// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Numerics;
using Xunit;

namespace System.Drawing.Engine.Tests.Geometry;

/// <summary>
/// An analytic description of the region a stroke should cover, as a union of discs and convex polygons, written
/// independently of the stroker. Points are classified with a margin: "surely inside" (inside a piece by more than
/// the margin) or "surely outside" (outside every piece by more than the margin); points in between are not checked.
/// </summary>
internal sealed class StrokeOracle
{
	private readonly List<(double X, double Y, double R)> discs = new();
	private readonly List<(double X, double Y)[]> convex = new();

	/// <summary>Adds a disc.</summary>
	public StrokeOracle Disc(double x, double y, double r)
	{
		this.discs.Add((x, y, r));
		return this;
	}

	/// <summary>Adds a convex polygon (any orientation).</summary>
	public StrokeOracle Convex(params (double X, double Y)[] points)
	{
		this.convex.Add(points);
		return this;
	}

	/// <summary>Adds the rectangle swept by a segment with half width r, extended by ext at both ends.</summary>
	public StrokeOracle Segment(double x0, double y0, double x1, double y1, double r, double extStart = 0, double extEnd = 0)
	{
		double dx = x1 - x0, dy = y1 - y0, l = Math.Sqrt(dx * dx + dy * dy);
		dx /= l;
		dy /= l;
		double nx = -dy, ny = dx;
		double ax = x0 - dx * extStart, ay = y0 - dy * extStart, bx = x1 + dx * extEnd, by = y1 + dy * extEnd;
		return this.Convex((ax + nx * r, ay + ny * r), (bx + nx * r, by + ny * r), (bx - nx * r, by - ny * r), (ax - nx * r, ay - ny * r));
	}

	/// <summary>Adds capsules (round joins and caps) along a polyline.</summary>
	public StrokeOracle Capsules(PointF[] points, double r)
	{
		for (int i = 0; i + 1 < points.Length; i++)
		{
			this.Segment(points[i].X, points[i].Y, points[i + 1].X, points[i + 1].Y, r);
		}

		foreach (PointF p in points)
		{
			this.Disc(p.X, p.Y, r);
		}

		return this;
	}

	/// <summary>Adds the bevel triangles of a polyline's interior vertices.</summary>
	public StrokeOracle Bevels(PointF[] points, double r)
	{
		for (int i = 1; i + 1 < points.Length; i++)
		{
			(double nx0, double ny0) = Normal(points[i - 1], points[i]);
			(double nx1, double ny1) = Normal(points[i], points[i + 1]);
			double vx = points[i].X, vy = points[i].Y;
			this.Convex((vx, vy), (vx + nx0 * r, vy + ny0 * r), (vx + nx1 * r, vy + ny1 * r));
			this.Convex((vx, vy), (vx - nx0 * r, vy - ny0 * r), (vx - nx1 * r, vy - ny1 * r));
		}

		return this;
	}

	/// <summary>Returns 1 when surely inside, -1 when surely outside, 0 when within the margin of the boundary.</summary>
	public int Classify(double x, double y, double margin)
	{
		bool maybe = false;
		foreach ((double cx, double cy, double r) in this.discs)
		{
			double d = Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
			if (d < r - margin)
			{
				return 1;
			}

			maybe |= d <= r + margin;
		}

		foreach ((double X, double Y)[] poly in this.convex)
		{
			double inside = ConvexDistance(poly, x, y);
			if (inside > margin)
			{
				return 1;
			}

			maybe |= inside >= -margin;
		}

		return maybe ? 0 : -1;
	}

	/// <summary>
	/// Samples a grid over the oracle's area and checks the polygon agrees at every surely-classified point.
	/// Returns the number of points checked.
	/// </summary>
	public int Check(Polygon polygon, RectangleF area, double step, double margin)
	{
		int checkedPoints = 0;
		for (double y = area.Top + step * 0.37; y < area.Bottom; y += step)
		{
			for (double x = area.Left + step * 0.61; x < area.Right; x += step)
			{
				int expected = this.Classify(x, y, margin);
				if (expected == 0)
				{
					continue;
				}

				bool actual = PolygonHitTest.Winding(polygon, x, y) != 0;
				Assert.True(actual == (expected > 0), $"Point ({x:0.###}, {y:0.###}) expected {(expected > 0 ? "inside" : "outside")}");
				checkedPoints++;
			}
		}

		return checkedPoints;
	}

	/// <summary>Signed distance from the point to the edges of a convex polygon: positive inside (the smallest
	/// distance to an edge line), negative outside.</summary>
	private static double ConvexDistance((double X, double Y)[] poly, double x, double y)
	{
		double area = 0;
		for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
		{
			area += poly[j].X * poly[i].Y - poly[i].X * poly[j].Y;
		}

		if (area == 0)
		{
			return double.NegativeInfinity;
		}

		double sign = area > 0 ? 1 : -1;
		double min = double.PositiveInfinity;
		for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
		{
			double ex = poly[i].X - poly[j].X, ey = poly[i].Y - poly[j].Y;
			double l = Math.Sqrt(ex * ex + ey * ey);
			if (l == 0)
			{
				continue;
			}

			// Left of the edge is inside for positive area.
			double d = sign * (ex * (y - poly[j].Y) - ey * (x - poly[j].X)) / l;
			min = Math.Min(min, d);
		}

		return min;
	}

	private static (double, double) Normal(PointF a, PointF b)
	{
		double dx = b.X - a.X, dy = b.Y - a.Y, l = Math.Sqrt(dx * dx + dy * dy);
		return (-dy / l, dx / l);
	}
}

/// <summary>Shared helpers for geometry tests.</summary>
internal static class GeometryTestHelpers
{
	/// <summary>Area covered by a polygon with its fill rule, by sampling (for unions of overlapping contours).</summary>
	public static double CoveredArea(Polygon polygon, double step = 0.05)
	{
		RectangleF b = polygon.GetBounds();
		double area = 0;
		for (double y = b.Top + step / 2; y < b.Bottom; y += step)
		{
			for (double x = b.Left + step / 2; x < b.Right; x += step)
			{
				if (PolygonHitTest.Contains(polygon, new PointF((float)x, (float)y)))
				{
					area += step * step;
				}
			}
		}

		return area;
	}

	/// <summary>Whether the polygon covers the point (non-zero or its fill rule).</summary>
	public static bool Covers(Polygon polygon, double x, double y) => PolygonHitTest.Contains(polygon, new PointF((float)x, (float)y));

	/// <summary>Builds an open polyline path.</summary>
	public static PathGeometry Lines(params PointF[] points)
	{
		var path = new PathGeometry();
		path.AddLines(points);
		return path;
	}

	/// <summary>Strokes with the identity transform and returns the outline polygon.</summary>
	public static Polygon Stroke(PathGeometry path, PenDescription pen, float tolerance = 0.25f)
	{
		StrokeResult result = Stroker.Stroke(path, pen, Matrix3x2.Identity, tolerance);
		Assert.False(result.IsHairline);
		return result.Polygon;
	}

	/// <summary>Distance from a point to a polyline.</summary>
	public static double DistanceToPolyline(ReadOnlySpan<PointF> line, double x, double y)
	{
		double best = double.PositiveInfinity;
		for (int i = 0; i + 1 < line.Length; i++)
		{
			best = Math.Min(best, BezierFlattener.SegmentDistanceSquared(x, y, line[i].X, line[i].Y, line[i + 1].X, line[i + 1].Y));
		}

		return Math.Sqrt(best);
	}

	/// <summary>Evaluates a cubic Bézier.</summary>
	public static PointF Bezier(PointF p0, PointF p1, PointF p2, PointF p3, double t)
	{
		double u = 1 - t;
		double a = u * u * u, b = 3 * u * u * t, c = 3 * u * t * t, d = t * t * t;
		return new PointF((float)(a * p0.X + b * p1.X + c * p2.X + d * p3.X), (float)(a * p0.Y + b * p1.Y + c * p2.Y + d * p3.Y));
	}
}
