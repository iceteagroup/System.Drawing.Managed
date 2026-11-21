// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Svg.Geometry;
using System.Numerics;
using Xunit;
using static System.Drawing.Svg.Tests.Geometry.GeometryTestHelpers;

namespace System.Drawing.Svg.Tests.Geometry;

public class SvgPathTests
{
	[Fact]
	public void SemicircleArcFollowsTheCircle()
	{
		SvgPath path = Parse("M 0 0 A 50 50 0 0 1 100 0");
		foreach (Vector2 p in SampleCubics(path))
		{
			Near(50f, Vector2.Distance(p, new Vector2(50, 0)), 0.01f);
		}

		// sweep-flag 1 goes in the positive angle direction: through (50, -50) in y-down space.
		Assert.Equal(-50f, path.GetBounds().Top, 2);
		Assert.Equal(new Vector2(100, 0), path.Points[path.Points.Count - 1]);

		// A small arc of 90° or less is a single cubic.
		Assert.Equal(2, Parse("M 0 0 A 10 10 0 0 1 10 10").Commands.Count);
	}

	[Theory]
	[InlineData(5f)]
	[InlineData(50f)]
	[InlineData(500f)]
	[InlineData(50000f)]
	public void LargeArcsStayWithinTolerance(float r)
	{
		var path = new SvgPath();
		path.MoveTo(new Vector2(r, 0));
		path.ArcTo(new Vector2(r, 0), r, r, 0, true, true, new Vector2(0, -r));
		foreach (Vector2 p in SampleCubics(path, 64))
		{
			Assert.True(Math.Abs(p.Length() - r) <= 0.01f + (r * 1e-6f), $"r = {r}: {p.Length()}");
		}

		// However many cubics, one arc command is one marker vertex.
		Assert.Equal(2, path.GetVertices().Count);
	}

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public void RotatedEllipticalArcMatchesTheAnalyticEllipse(bool largeArc, bool sweep)
	{
		const double rx = 40, ry = 20, phi = 30 * Math.PI / 180;
		var center = new Vector2(100, 100);
		Vector2 At(double theta)
		{
			double x = rx * Math.Cos(theta), y = ry * Math.Sin(theta);
			return center + new Vector2((float)((Math.Cos(phi) * x) - (Math.Sin(phi) * y)), (float)((Math.Sin(phi) * x) + (Math.Cos(phi) * y)));
		}

		// Two points 100° apart: the four flag combinations select the four candidate arcs, two of them on
		// this ellipse (the others lie on the mirrored ellipse through the same points).
		Vector2 from = At(10 * Math.PI / 180), to = At(110 * Math.PI / 180);
		var path = new SvgPath();
		path.MoveTo(from);
		path.ArcTo(from, (float)rx, (float)ry, 30, largeArc, sweep, to);

		// All samples must lie on an ellipse with these radii and rotation (around one of the two possible centres).
		Vector2 otherCenter = from + to - center;
		Vector2 c = largeArc == sweep ? otherCenter : center;
		foreach (Vector2 p in SampleCubics(path))
		{
			Vector2 d = p - c;
			double u = (Math.Cos(phi) * d.X) + (Math.Sin(phi) * d.Y);
			double v = (-Math.Sin(phi) * d.X) + (Math.Cos(phi) * d.Y);
			double radial = Math.Sqrt((u * u / (rx * rx)) + (v * v / (ry * ry)));
			Assert.True(Math.Abs(radial - 1) * ry <= 0.01, $"Point {p} is {Math.Abs(radial - 1) * ry} off the ellipse.");
		}

		Assert.Equal(to, path.Points[path.Points.Count - 1]);
	}

	[Fact]
	public void ArcSweepsAtMostNinetyDegreesPerCubic()
	{
		var path = new SvgPath();
		var from = new Vector2(0, 0);
		path.MoveTo(from);

		// 270° arc (large, sweep) → three cubics.
		path.ArcTo(from, 10, 10, 0, true, true, new Vector2(10, 10));
		Assert.Equal(3, path.Commands.Count - 1);
	}

	[Fact]
	public void OutOfRangeRadiiAreScaledUp()
	{
		// rx = ry = 10 cannot span 100 units: scaled to exactly 50 (a semicircle).
		SvgPath small = Parse("M 0 0 A 10 10 0 0 1 100 0");
		SamePath(Parse("M 0 0 A 50 50 0 0 1 100 0"), small, 1e-3f);

		// Non-uniform radii scale uniformly: rx:ry = 2:1 → (√2·50... ) check the samples satisfy the scaled ellipse.
		SvgPath path = Parse("M 0 0 A 4 2 0 0 1 100 0");
		double scale = 50 / 4.0;
		foreach (Vector2 p in SampleCubics(path))
		{
			double u = (p.X - 50) / (4 * scale), v = p.Y / (2 * scale);
			Assert.True(Math.Abs(Math.Sqrt((u * u) + (v * v)) - 1) * 25 < 0.01);
		}

		// Negative radii use the absolute value.
		SamePath(Parse("M 0 0 A 50 50 0 0 1 100 0"), Parse("M 0 0 A -50 -50 0 0 1 100 0"));
	}

	[Fact]
	public void TightBoundsOfACubicUseItsExtrema()
	{
		SvgPath path = Parse("M 0 0 C 0 -100 100 -100 100 0");
		RectangleF bounds = path.GetBounds();
		Near(0f, bounds.X);
		Near(-75f, bounds.Y, 1e-3f);
		Near(100f, bounds.Width);
		Near(75f, bounds.Height, 1e-3f);

		// An S-shaped cubic with interior x extrema: x(t) = 3(1-t)²t·100 + 3(1-t)t²·(-100) → ±28.87 at t = 0.5 ∓ √3/6.
		path = Parse("M 0 0 C 100 10 -100 20 0 30");
		bounds = path.GetBounds();
		Near(-28.8675f, bounds.Left, 1e-3f);
		Near(28.8675f, bounds.Right, 1e-3f);
		Near(0f, bounds.Top);
		Near(30f, bounds.Bottom);
	}

	[Fact]
	public void BoundsWithTransformAndOfCircle()
	{
		SvgPath path = Parse("M 0 0 C 0 -100 100 -100 100 0");
		RectangleF bounds = path.GetBounds(Matrix3x2.CreateRotation((float)(Math.PI / 2)));

		// Rotating by +90° maps (x, y) → (−y, x).
		Near(0f, bounds.Left, 1e-3f);
		Near(75f, bounds.Right, 1e-3f);
		Near(0f, bounds.Top, 1e-3f);
		Near(100f, bounds.Bottom, 1e-3f);

		SvgPath circle = Parse("M 60 50 A 10 10 0 0 1 40 50 A 10 10 0 0 1 60 50 Z");
		bounds = circle.GetBounds();
		Near(40f, bounds.Left, 1e-3f);
		Near(40f, bounds.Top, 1e-3f);
		Near(20f, bounds.Width, 1e-3f);
		Near(20f, bounds.Height, 1e-3f);

		Assert.Equal(RectangleF.Empty, new SvgPath().GetBounds());
	}

	[Fact]
	public void LengthOfLinesIncludesClosingSegments()
	{
		Assert.Equal(400f, Parse("M 0 0 h 100 v 100 h -100 z").GetLength(), 3);
		Assert.Equal(20f, Parse("M 0 0 h 10 M 50 50 v 10").GetLength(), 3);
		Assert.Equal(0f, new SvgPath().GetLength());
	}

	[Fact]
	public void LengthOfCircleWithinTenthOfAPercent()
	{
		SvgPath circle = Parse("M 150 100 A 50 50 0 0 1 50 100 A 50 50 0 0 1 150 100 Z");
		double expected = 2 * Math.PI * 50;
		Assert.True(Math.Abs(circle.GetLength() - expected) / expected < 0.001, $"Length {circle.GetLength()} vs {expected}");

		SvgPath arc = Parse("M 0 0 A 50 50 0 0 1 100 0");
		Assert.True(Math.Abs(arc.GetLength() - (Math.PI * 50)) / (Math.PI * 50) < 0.001);
	}

	[Fact]
	public void LengthOfCubicWithCusp()
	{
		// A cubic that goes out and back along a line: length 2 · 75 = 150 (max x = 75).
		SvgPath path = Parse("M 0 0 C 100 0 100 0 0 0");
		Near(150f, path.GetLength(), 0.15f);
	}

	[Fact]
	public void PointAtLengthOnLines()
	{
		SvgPath path = Parse("M 0 0 L 100 0 L 100 100");
		(Vector2 p, float angle) = path.GetPointAtLength(50);
		Near(new Vector2(50, 0), p);
		AngleNear(0, angle);

		(p, angle) = path.GetPointAtLength(150);
		Near(new Vector2(100, 50), p);
		AngleNear(Math.PI / 2, angle);

		// At a segment boundary, the direction is the one of the following segment.
		(p, angle) = path.GetPointAtLength(100);
		Near(new Vector2(100, 0), p);
		AngleNear(Math.PI / 2, angle);

		// Clamped to the ends.
		(p, angle) = path.GetPointAtLength(-5);
		Near(new Vector2(0, 0), p);
		AngleNear(0, angle);
		(p, angle) = path.GetPointAtLength(1000);
		Near(new Vector2(100, 100), p);
		AngleNear(Math.PI / 2, angle);
	}

	[Fact]
	public void PointAtLengthSkipsZeroLengthSegments()
	{
		SvgPath path = Parse("M 0 0 L 0 0 L 0 10 L 0 10");
		(Vector2 p, float angle) = path.GetPointAtLength(0);
		Near(Vector2.Zero, p);
		AngleNear(Math.PI / 2, angle);
		(_, angle) = path.GetPointAtLength(10);
		AngleNear(Math.PI / 2, angle);
	}

	[Fact]
	public void PointAtLengthOnCurves()
	{
		SvgPath circle = Parse("M 150 100 A 50 50 0 0 1 50 100 A 50 50 0 0 1 150 100 Z");
		float length = circle.GetLength();
		for (int i = 0; i <= 16; i++)
		{
			double fraction = i / 16.0;
			(Vector2 p, float angle) = circle.GetPointAtLength((float)(length * fraction));
			double theta = fraction * 2 * Math.PI;
			Near(new Vector2((float)(100 + (50 * Math.Cos(theta))), (float)(100 + (50 * Math.Sin(theta)))), p, 0.05f);

			// Clockwise in y-down space: the tangent is θ + 90°.
			AngleNear(theta + (Math.PI / 2), angle, 2e-3);
		}

		// A straight cubic with uneven parameter speed: the point at length is where the distance is right.
		SvgPath line = Parse("M 0 0 C 90 0 99 0 100 0");
		Near(100f, line.GetLength(), 1e-3f);
		Near(new Vector2(25, 0), line.GetPointAtLength(25).Point, 1e-3f);
		Near(new Vector2(80, 0), line.GetPointAtLength(80).Point, 1e-3f);
	}

	[Fact]
	public void PointAtLengthIsCachedAndReflectsMutations()
	{
		var path = new SvgPath();
		path.MoveTo(Vector2.Zero);
		path.LineTo(new Vector2(10, 0));
		Assert.Equal(10f, path.GetLength());
		path.LineTo(new Vector2(10, 10));
		Assert.Equal(20f, path.GetLength());
	}

	[Fact]
	public void VerticesOfAnOpenPolyline()
	{
		IReadOnlyList<SvgPathVertex> v = Parse("M 0 0 L 10 0 L 10 10").GetVertices();
		Assert.Equal(3, v.Count);
		Assert.Equal(new[] { SvgVertexKind.Start, SvgVertexKind.Mid, SvgVertexKind.End }, v.Select(x => x.Kind));
		AngleNear(0, v[0].Angle);
		AngleNear(0, v[0].InAngle);
		AngleNear(0, v[1].InAngle);
		AngleNear(Math.PI / 2, v[1].OutAngle);
		AngleNear(Math.PI / 4, v[1].Angle);
		AngleNear(Math.PI / 2, v[2].Angle);
	}

	[Fact]
	public void VerticesOfAClosedPathUseTheClosingSegment()
	{
		IReadOnlyList<SvgPathVertex> v = Parse("M 0 0 L 10 0 L 10 10 Z").GetVertices();
		Assert.Equal(4, v.Count);
		Near(Vector2.Zero, v[3].Point);

		// Closing segment (10,10) → (0,0) points at −135°; the first segment at 0°.
		AngleNear(-3 * Math.PI / 4, v[0].InAngle);
		AngleNear(0, v[0].OutAngle);
		AngleNear(-3 * Math.PI / 8, v[0].Angle);
		AngleNear(-3 * Math.PI / 8, v[3].Angle);
		Assert.Equal(SvgVertexKind.End, v[3].Kind);
		AngleNear(7 * Math.PI / 8, v[2].Angle);
	}

	[Fact]
	public void VerticesOfClosedPathWithExplicitReturnUseLastNonZeroSegment()
	{
		// The closing segment has zero length: its direction comes from the preceding segment.
		IReadOnlyList<SvgPathVertex> v = Parse("M 0 0 L 10 0 L 10 10 L 0 0 Z").GetVertices();
		Assert.Equal(5, v.Count);
		AngleNear(-3 * Math.PI / 4, v[0].InAngle);
		AngleNear(-3 * Math.PI / 8, v[0].Angle);
		AngleNear(-3 * Math.PI / 8, v[4].Angle);
	}

	[Fact]
	public void ZeroLengthSegmentsTakeDirectionsFromNeighbours()
	{
		IReadOnlyList<SvgPathVertex> v = Parse("M 0 0 L 10 0 L 10 0 L 10 10").GetVertices();
		Assert.Equal(4, v.Count);
		AngleNear(0, v[1].Angle);
		AngleNear(Math.PI / 2, v[2].InAngle);
		AngleNear(Math.PI / 2, v[2].Angle);
		AngleNear(Math.PI / 2, v[3].Angle);

		// A zero-length first segment takes the direction of the following one.
		v = Parse("M 0 0 L 0 0 L 0 10").GetVertices();
		AngleNear(Math.PI / 2, v[0].Angle);
		AngleNear(Math.PI / 2, v[1].Angle);

		// A trailing zero-length segment keeps the direction of the preceding one.
		v = Parse("M 0 0 L 10 0 L 10 0").GetVertices();
		AngleNear(0, v[2].Angle);

		// A path of zero length points along the positive x-axis.
		v = Parse("M 5 5 L 5 5").GetVertices();
		Assert.Equal(2, v.Count);
		AngleNear(0, v[0].Angle);
		AngleNear(0, v[1].Angle);
	}

	[Fact]
	public void VerticesOfCurvesUseEndTangents()
	{
		IReadOnlyList<SvgPathVertex> v = Parse("M 0 0 C 0 10 10 10 10 0").GetVertices();
		AngleNear(Math.PI / 2, v[0].Angle);
		AngleNear(-Math.PI / 2, v[1].Angle);

		// Coincident control points fall back to the next distinct one.
		v = Parse("M 0 0 C 0 0 10 10 10 0").GetVertices();
		AngleNear(Math.PI / 4, v[0].Angle);
	}

	[Fact]
	public void VerticesOfSeveralSubpaths()
	{
		// SVG 2 §13.7.2 example: two vertices on the first/last point of every closed subpath.
		IReadOnlyList<SvgPathVertex> v = Parse("M10,10 h10 v10 z m20,0 h10 v10 z m20,0 h10 v10 z").GetVertices();
		Assert.Equal(12, v.Count);
		Assert.Equal(SvgVertexKind.Start, v[0].Kind);
		Assert.Equal(SvgVertexKind.End, v[11].Kind);
		Assert.All(v.Skip(1).Take(10), x => Assert.Equal(SvgVertexKind.Mid, x.Kind));
		Near(new Vector2(30, 10), v[4].Point);
		Near(new Vector2(50, 10), v[11].Point);

		// The MoveTo implied after a ClosePath is not a vertex.
		v = Parse("M 0 0 L 10 0 Z L 0 10").GetVertices();
		Assert.Equal(4, v.Count);
		Near(new Vector2(0, 10), v[3].Point);

		// Consecutive movetos are each a vertex.
		v = Parse("M 0 0 M 10 0 L 10 10").GetVertices();
		Assert.Equal(3, v.Count);
	}

	[Fact]
	public void TransformCopiesThePath()
	{
		SvgPath path = Parse("M 0 0 L 10 0 C 10 5 5 10 0 10 Z");
		SvgPath moved = path.Transform(Matrix3x2.CreateTranslation(5, 7));
		Assert.Equal(path.Commands, moved.Commands);
		Near(new Vector2(15, 7), moved.Points[1]);
		Near(new Vector2(0, 0), path.Points[0]);
	}

	[Fact]
	public void ToGraphicsPathKeepsPointsExact()
	{
		SvgPath path = Parse("M 0.1 0.2 L 10.3 0 L 10 10 Z M 20 20 C 30 20 40 30 40 40");
		using GraphicsPath gp = path.ToGraphicsPath(FillMode.Winding);
		Assert.Equal(FillMode.Winding, gp.FillMode);
		Assert.Equal(
			new[] { new PointF(0.1f, 0.2f), new PointF(10.3f, 0), new PointF(10, 10), new PointF(20, 20), new PointF(30, 20), new PointF(40, 30), new PointF(40, 40) },
			gp.PathPoints);
		Assert.Equal(new byte[] { 0, 1, 0x81, 0, 3, 3, 3 }, gp.PathTypes);
	}

	[Fact]
	public void ToGraphicsPathKeepsRepeatedPointsAndSkipsLoneMovetos()
	{
		// A subpath starting where the previous one ended must still start a new figure.
		using GraphicsPath gp = Parse("M 10 0 L 20 0 M 20 0 L 30 0 M 5 5").ToGraphicsPath(FillMode.Alternate);
		Assert.Equal(new[] { new PointF(10, 0), new PointF(20, 0), new PointF(20, 0), new PointF(30, 0) }, gp.PathPoints);
		Assert.Equal(new byte[] { 0, 1, 0, 1 }, gp.PathTypes);

		// Zero-length segments are kept (line caps need them); "M p Z" becomes a closed zero-length figure.
		using GraphicsPath dots = Parse("M 0 0 L 0 0 M 5 5 Z").ToGraphicsPath(FillMode.Alternate);
		Assert.Equal(new[] { new PointF(0, 0), new PointF(0, 0), new PointF(5, 5), new PointF(5, 5) }, dots.PathPoints);
		Assert.Equal(new byte[] { 0, 1, 0, 0x81 }, dots.PathTypes);

		// After a close, the implied subpath restarts at the closed subpath's start.
		using GraphicsPath again = Parse("M 1 1 L 5 1 Z L 1 5").ToGraphicsPath(FillMode.Alternate);
		Assert.Equal(new[] { new PointF(1, 1), new PointF(5, 1), new PointF(1, 1), new PointF(1, 5) }, again.PathPoints);
		Assert.Equal(new byte[] { 0, 0x81, 0, 1 }, again.PathTypes);

		using GraphicsPath empty = new SvgPath().ToGraphicsPath(FillMode.Alternate);
		Assert.Equal(0, empty.PointCount);
	}

	[Fact]
	public void ToGraphicsPathFills()
	{
		SvgPath path = Parse("M 2 2 H 18 V 18 H 2 Z M 6 6 V 14 H 14 V 6 Z");
		using var bitmap = new Bitmap(20, 20);
		using (Graphics g = Graphics.FromImage(bitmap))
		using (var brush = new SolidBrush(Color.Black))
		{
			using GraphicsPath gp = path.ToGraphicsPath(FillMode.Alternate);
			g.FillPath(brush, gp);
		}

		Assert.Equal(255, bitmap.GetPixel(4, 4).A);
		Assert.Equal(0, bitmap.GetPixel(10, 10).A);
		Assert.Equal(0, bitmap.GetPixel(19, 19).A);
	}
}
