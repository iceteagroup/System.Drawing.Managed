// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Numerics;
using Xunit;

namespace System.Drawing.Engine.Tests.Geometry;

public class FlattenTests
{
	private static readonly PointF[] Wide = { new(0, 0), new(1000, 0), new(1000, 1000), new(0, 1000) };

	[Theory]
	[InlineData(0.25f)]
	[InlineData(0.01f)]
	[InlineData(1e-3f)]
	public void ErrorStaysWithinTolerance(float tolerance)
	{
		var output = new Polylines();
		output.BeginFigure();
		output.Add(Wide[0]);
		BezierFlattener.Flatten(Wide[0], Wide[1], Wide[2], Wide[3], tolerance, output);
		output.EndFigure(false);
		ReadOnlySpan<PointF> line = output.GetFigure(0);
		Assert.Equal(Wide[3], line[^1]);

		double worst = 0;
		for (int i = 0; i <= 4000; i++)
		{
			PointF p = GeometryTestHelpers.Bezier(Wide[0], Wide[1], Wide[2], Wide[3], i / 4000.0);
			worst = Math.Max(worst, GeometryTestHelpers.DistanceToPolyline(line, p.X, p.Y));
		}

		// float rounding of 1000-unit coordinates adds ~1e-4.
		Assert.True(worst <= tolerance + 2e-4, $"error {worst}");

		// Not wastefully fine: within 4x of Wang's uniform count.
		double wang = BezierFlattener.WangSegments(Wide[0], Wide[1], Wide[2], Wide[3], tolerance);
		Assert.InRange(line.Length - 1, 1, 4 * wang + 1);
	}

	[Fact]
	public void TinyFlatnessNeverEmptiesThePath()
	{
		// A tiny flatness made the old recursive flattener replace the path by (0,0) points.
		foreach (float flatness in new[] { 1e-6f, 0f, -1f, float.NaN })
		{
			var path = new PathGeometry();
			path.AddBezier(Wide[0], Wide[1], Wide[2], Wide[3]);
			path.AddRectangle(new RectangleF(5, 5, 10, 10));
			path.Flatten(Matrix3x2.Identity, flatness);
			RectangleF b = path.GetBounds();
			Assert.Equal(750, b.Right, 1);
			Assert.Equal(1000, b.Bottom, 1);
			Assert.InRange(path.Count, 100, (1 << BezierFlattener.MaxDepth) + 10);
		}
	}

	[Fact]
	public void EllipseErrorAtDefaultFlatness()
	{
		var path = new PathGeometry();
		path.AddEllipse(new RectangleF(0, 0, 100, 100));
		path.Flatten(Matrix3x2.Identity);
		double worst = 0;
		ReadOnlySpan<PointF> pts = path.Points;
		for (int i = 0; i < 3600; i++)
		{
			double a = i * Math.PI / 1800;
			worst = Math.Max(worst, ClosedDistance(pts, 50 + 50 * Math.Cos(a), 50 + 50 * Math.Sin(a)));
		}

		Assert.True(worst <= 0.25 + 0.03, $"error {worst}"); // + the cubic's own deviation from the circle
	}

	[Fact]
	public void CurvesAreFlattenedInDeviceSpace()
	{
		// A circle drawn in small units under a large scale must stay round on the device.
		var path = new PathGeometry(FillRule.NonZero);
		path.AddEllipse(new RectangleF(0.05f, 0.05f, 0.4f, 0.4f));
		Polygon polygon = PathFlattener.ToPolygon(path, Matrix3x2.CreateScale(200));
		Assert.Single(polygon.Contours);
		Assert.True(polygon.Contours[0].Length > 30);
		Assert.True(GeometryTestHelpers.Covers(polygon, 76, 76));
		Assert.False(GeometryTestHelpers.Covers(polygon, 50 + 40 * 0.7072 + 0.6, 50 + 40 * 0.7072 + 0.6));
		foreach (PointF p in polygon.Contours[0])
		{
			Assert.Equal(40, Math.Sqrt((p.X - 50) * (p.X - 50) + (p.Y - 50) * (p.Y - 50)), 1);
		}
	}

	[Fact]
	public void NonFiniteCurvesBecomeChords()
	{
		var output = new Polylines();
		output.BeginFigure();
		output.Add(new PointF(0, 0));
		BezierFlattener.Flatten(new PointF(0, 0), new PointF(float.NaN, 1), new PointF(float.PositiveInfinity, 0), new PointF(5, 5), 0.25, output);
		output.EndFigure(false);
		Assert.Equal(2, output.PointCount);
	}

	[Fact]
	public void HugeCurvesAreBoundedPerCurveAndByBudget()
	{
		var output = new Polylines { PointBudget = 100_000 };
		output.BeginFigure();
		for (int i = 0; i < 50; i++)
		{
			BezierFlattener.Flatten(new PointF(-1e30f, 0), new PointF(1e30f, 1e30f), new PointF(-1e30f, -1e30f), new PointF(1e30f, 0), 0.25, output);
		}

		output.EndFigure(false);
		Assert.InRange(output.PointCount, 50, 100_000 + (1 << BezierFlattener.MaxDepth));
	}

	[Fact]
	public void FlatteningSinkMatchesPathFlattening()
	{
		var path = new PathGeometry(FillRule.NonZero);
		path.AddEllipse(new RectangleF(0, 0, 50, 30));
		path.AddBezier(new PointF(0, 0), new PointF(10, 30), new PointF(30, -30), new PointF(40, 0));
		Matrix3x2 m = Matrix3x2.CreateRotation(0.3f) * Matrix3x2.CreateScale(3);
		var sink = new FlatteningPathSink(m);
		path.Replay(sink);
		Polygon a = sink.ToPolygon(FillRule.NonZero);
		Polygon b = PathFlattener.ToPolygon(path, m);
		Assert.Equal(b.Contours.Count, a.Contours.Count);
		for (int i = 0; i < a.Contours.Count; i++)
		{
			Assert.Equal(b.Contours[i], a.Contours[i]);
		}
	}

	[Fact]
	public void QuadraticsFromTheSinkAreExact()
	{
		var sink = new FlatteningPathSink(Matrix3x2.Identity, 0.01f);
		sink.MoveTo(new PointF(0, 0));
		sink.QuadraticTo(new PointF(50, 100), new PointF(100, 0));
		sink.Close();
		ReadOnlySpan<PointF> line = sink.Output.GetFigure(0);
		for (int i = 0; i <= 100; i++)
		{
			double t = i / 100.0;
			double x = 2 * (1 - t) * t * 50 + t * t * 100, y = 2 * (1 - t) * t * 100;
			Assert.True(GeometryTestHelpers.DistanceToPolyline(line, x, y) <= 0.011);
		}
	}

	private static double ClosedDistance(ReadOnlySpan<PointF> pts, double x, double y)
	{
		double d = GeometryTestHelpers.DistanceToPolyline(pts, x, y);
		return Math.Min(d, Math.Sqrt(BezierFlattener.SegmentDistanceSquared(x, y, pts[^1].X, pts[^1].Y, pts[0].X, pts[0].Y)));
	}
}
