// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Numerics;
using Xunit;

namespace System.Drawing.Engine.Tests.Geometry;

public class PathGeometryTests
{
	private const byte S = 0, L = 1, B = 3, Close = 0x80;

	[Fact]
	public void EllipseMatchesGdiPlusPoints()
	{
		// GDI+ AddEllipse(0, 0, 100, 100): 13 points, starting at angle 0 and going clockwise (y down).
		var path = new PathGeometry();
		path.AddEllipse(new RectangleF(0, 0, 100, 100));
		float k = 77.61424f, j = 22.38576f;
		PointF[] expected =
		{
			new(100, 50), new(100, k), new(k, 100), new(50, 100), new(j, 100), new(0, k), new(0, 50),
			new(0, j), new(j, 0), new(50, 0), new(k, 0), new(100, j), new(100, 50),
		};
		AssertPoints(expected, path.Points, 1e-3f);
		Assert.Equal(new byte[] { S, B, B, B, B, B, B, B, B, B, B, B, B | Close }, path.Types.ToArray());
	}

	[Fact]
	public void QuarterArcMatchesEllipseQuadrant()
	{
		var path = new PathGeometry();
		path.AddArc(new RectangleF(0, 0, 100, 100), 0, 90);
		AssertPoints(new PointF[] { new(100, 50), new(100, 77.61424f), new(77.61424f, 100), new(50, 100) }, path.Points, 1e-3f);
		Assert.Equal(new byte[] { S, B, B, B }, path.Types.ToArray());
	}

	[Theory]
	[InlineData(0, 90, 4)]
	[InlineData(0, 100, 7)]
	[InlineData(0, 180, 7)]
	[InlineData(10, 270, 10)]
	[InlineData(30, 359, 13)]
	[InlineData(30, 360, 13)]
	[InlineData(30, 1000, 13)]
	[InlineData(0, -90, 4)]
	[InlineData(45, -200, 10)]
	public void ArcIsSplitIntoPiecesOfAtMost90Degrees(float start, float sweep, int points)
	{
		var rect = new RectangleF(10, 20, 200, 100);
		var path = new PathGeometry();
		path.AddArc(rect, start, sweep);
		Assert.Equal(points, path.Count);

		// End points lie on the ellipse at the true angles (where the ray from the center meets it).
		double clamped = Math.Clamp(sweep, -360, 360);
		AssertOnRay(rect, start, path.Points[0]);
		AssertOnRay(rect, start + clamped, path.Points[^1]);

		// Every piece's midpoint lies on the ellipse (within the cubic approximation error).
		for (int i = 0; i + 3 < path.Count; i += 3)
		{
			PointF m = GeometryTestHelpers.Bezier(path.Points[i], path.Points[i + 1], path.Points[i + 2], path.Points[i + 3], 0.5);
			double ex = (m.X - 110) / 100, ey = (m.Y - 70) / 50;
			Assert.InRange(Math.Sqrt(ex * ex + ey * ey), 0.999, 1.001);
		}
	}

	[Fact]
	public void ArcAnglesAreTrueAnglesNotParametric()
	{
		// On a 200 x 100 ellipse the 45-degree point is on the diagonal ray, not at the parametric angle 45.
		var rect = new RectangleF(0, 0, 200, 100);
		var path = new PathGeometry();
		path.AddArc(rect, 45, 10);
		PointF p = path.Points[0];
		Assert.Equal(p.X - 100, p.Y - 50, 3);
		double expected = 100 * 50 / Math.Sqrt(50 * 50 * 0.5 + 100 * 100 * 0.5);
		Assert.Equal(expected, Math.Sqrt((p.X - 100) * (p.X - 100) + (p.Y - 50) * (p.Y - 50)), 3);
	}

	[Fact]
	public void NegativeSweepGoesCounterClockwise()
	{
		var path = new PathGeometry();
		path.AddArc(new RectangleF(0, 0, 100, 100), 0, -90);
		Assert.Equal(new PointF(100, 50), path.Points[0]);
		Assert.Equal(50, path.Points[3].X, 3);
		Assert.Equal(0, path.Points[3].Y, 3);
	}

	[Fact]
	public void ArcConnectsToOpenFigure()
	{
		var path = new PathGeometry();
		path.AddLine(new PointF(0, 0), new PointF(10, 0));
		path.AddArc(new RectangleF(0, 0, 100, 100), 0, 90);
		Assert.Equal(new byte[] { S, L, L, B, B, B }, path.Types.ToArray());
	}

	[Fact]
	public void PieIsClosedFromTheCenter()
	{
		var path = new PathGeometry();
		path.AddPie(new RectangleF(0, 0, 100, 100), 0, 90);
		Assert.Equal(new byte[] { S, L, B, B, B | Close }, path.Types.ToArray());
		Assert.Equal(new PointF(50, 50), path.Points[0]);
		Assert.Equal(new PointF(100, 50), path.Points[1]);
	}

	[Fact]
	public void ConnectedLinesShareTheirEndPoint()
	{
		var path = new PathGeometry();
		path.AddLine(new PointF(0, 0), new PointF(10, 0));
		path.AddLine(new PointF(10, 0), new PointF(20, 0));
		path.AddLine(new PointF(30, 0), new PointF(40, 0));
		Assert.Equal(new byte[] { S, L, L, L, L }, path.Types.ToArray());
		path.StartFigure();
		path.AddLine(new PointF(40, 0), new PointF(50, 0));
		Assert.Equal(S, path.Types[5]);
	}

	[Fact]
	public void RectanglePolygonAndCloseFlags()
	{
		var path = new PathGeometry();
		path.AddRectangle(new RectangleF(1, 2, 3, 4));
		path.AddPolygon(new PointF[] { new(0, 0), new(5, 0), new(0, 5) });
		Assert.Equal(new byte[] { S, L, L, L | Close, S, L, L | Close }, path.Types.ToArray());
		AssertPoints(new PointF[] { new(1, 2), new(4, 2), new(4, 6), new(1, 6) }, path.Points[..4], 0);
	}

	[Fact]
	public void CardinalSplineUsesTensionOverThree()
	{
		PointF[] pts = { new(0, 0), new(30, 60), new(90, 0), new(120, 30) };
		var path = new PathGeometry();
		path.AddCurve(pts, 0.5f);
		Assert.Equal(10, path.Count);

		// Segment 1→2: control points P1 + t/3 (P2 − P0), P2 − t/3 (P3 − P1).
		float k = 0.5f / 3;
		Assert.Equal(new PointF(30 + k * 90, 60 + k * 0), path.Points[4]);
		Assert.Equal(new PointF(90 - k * 90, 0 - k * -30), path.Points[5]);

		// First segment: the missing neighbour is the end point itself.
		Assert.Equal(new PointF(k * 30, k * 60), path.Points[1]);
	}

	[Fact]
	public void ZeroTensionCurveIsStraight()
	{
		var path = new PathGeometry();
		path.AddCurve(new PointF[] { new(0, 0), new(10, 5), new(20, 0) }, 0);
		Assert.Equal(path.Points[0], path.Points[1]);
		Assert.Equal(path.Points[3], path.Points[2]);
	}

	[Fact]
	public void CurveRangeUsesNeighboursOutsideTheRange()
	{
		PointF[] pts = { new(0, 0), new(10, 10), new(20, 0), new(30, 10) };
		var path = new PathGeometry();
		path.AddCurve(pts, 1, 1, 0.5f);
		Assert.Equal(4, path.Count);
		Assert.Equal(new PointF(10, 10), path.Points[0]);
		float k = 0.5f / 3;
		Assert.Equal(new PointF(10 + k * 20, 10 + k * 0), path.Points[1]);
	}

	[Fact]
	public void ClosedCurveWrapsAround()
	{
		PointF[] pts = { new(0, 0), new(10, 0), new(10, 10), new(0, 10) };
		var path = new PathGeometry();
		path.AddClosedCurve(pts);
		Assert.Equal(13, path.Count);
		Assert.Equal((byte)(B | Close), path.Types[12]);
		Assert.Equal(pts[0], path.Points[12]);
		float k = 0.5f / 3;
		Assert.Equal(new PointF(0 + k * (10 - 0), 0 + k * (0 - 10)), path.Points[1]);
	}

	[Fact]
	public void RoundedRectangleIsFourArcs()
	{
		var path = new PathGeometry();
		path.AddRoundedRectangle(new RectangleF(10, 10, 100, 50), new SizeF(20, 20));
		Assert.Equal(16, path.Count);
		Assert.Equal(new RectangleF(10, 10, 100, 50), Round(path.GetBounds()));
		Assert.Equal(new PointF(100, 10), path.Points[0]);
		Assert.True((path.Types[^1] & Close) != 0);
	}

	[Fact]
	public void PathSinkElevatesQuadratics()
	{
		var path = new PathGeometry();
		IPathSink sink = path;
		sink.MoveTo(new PointF(0, 0));
		sink.QuadraticTo(new PointF(30, 30), new PointF(60, 0));
		sink.LineTo(new PointF(60, 10));
		sink.Close();
		Assert.Equal(new byte[] { S, B, B, B, L | Close }, path.Types.ToArray());
		Assert.Equal(new PointF(20, 20), path.Points[1]);
		Assert.Equal(new PointF(40, 20), path.Points[2]);

		var copy = new PathGeometry();
		path.Replay(copy);
		Assert.Equal(path.Points.ToArray(), copy.Points.ToArray());
		Assert.Equal(path.Types.ToArray(), copy.Types.ToArray());
	}

	[Fact]
	public void MalformedDataIsReadLeniently()
	{
		// No start point, unknown types, an incomplete Bézier group.
		var path = new PathGeometry(
			new PointF[] { new(0, 0), new(10, 0), new(10, 10), new(20, 10), new(30, 0) },
			new byte[] { 1, 7, 3, 3, 0x81 });
		path.Flatten(Matrix3x2.Identity);
		Assert.Equal(5, path.Count);
		Assert.Equal(new byte[] { S, L, L, L, L | Close }, path.Types.ToArray());
		Assert.Equal(new RectangleF(0, 0, 30, 10), path.GetBounds());
	}

	[Fact]
	public void ReverseKeepsSegmentsAndCloseFlags()
	{
		var path = new PathGeometry();
		path.AddLine(new PointF(0, 0), new PointF(10, 0));
		path.AddBezier(new PointF(10, 0), new PointF(20, 0), new PointF(20, 10), new PointF(30, 10));
		path.AddRectangle(new RectangleF(0, 0, 5, 5));
		byte[] types = path.Types.ToArray();
		PointF[] points = path.Points.ToArray();

		path.Reverse();
		Assert.Equal(new byte[] { S, L, L, L | Close, S, B, B, B, L }, path.Types.ToArray());
		Assert.Equal(new PointF(0, 5), path.Points[0]);
		Assert.Equal(new PointF(30, 10), path.Points[4]);
		Assert.Equal(new PointF(0, 0), path.Points[8]);

		path.Reverse();
		Assert.Equal(types, path.Types.ToArray());
		Assert.Equal(points, path.Points.ToArray());
	}

	[Fact]
	public void ReverseMovesMarkersBetweenTheSamePoints()
	{
		var path = new PathGeometry();
		path.AddLines(new PointF[] { new(0, 0), new(1, 0), new(2, 0), new(3, 0) });
		path.SetMarker();
		path.StartFigure();
		path.AddLines(new PointF[] { new(5, 0), new(6, 0) });
		path.Reverse();

		// Old figures [0..3]+marker, [5,6] become [6,5]+marker, [3..0].
		Assert.Equal(new PointF(6, 0), path.Points[0]);
		Assert.Equal((byte)(L | 0x20), path.Types[1]);
		path.Reverse();
		Assert.Equal((byte)(L | 0x20), path.Types[3]);
	}

	[Fact]
	public void TransformAndBoundsOfCurves()
	{
		var path = new PathGeometry();
		path.AddBezier(new PointF(0, 0), new PointF(1000, 0), new PointF(1000, 1000), new PointF(0, 1000));

		// The curve reaches x = 750, its control points 1000.
		RectangleF b = path.GetBounds();
		Assert.Equal(0, b.X, 3);
		Assert.Equal(750, b.Right, 2);
		Assert.Equal(1000, b.Bottom, 3);

		path.Transform(Matrix3x2.CreateScale(2) * Matrix3x2.CreateTranslation(5, 0));
		b = path.GetBounds();
		Assert.Equal(5, b.X, 3);
		Assert.Equal(1505, b.Right, 1);
	}

	[Fact]
	public void BoundsWithPenAreTheDocumentedLooseFit()
	{
		var path = new PathGeometry();
		path.AddLine(new PointF(0, 0), new PointF(100, 0));

		// Miter join: inflated by width × miter limit.
		RectangleF b = path.GetBounds(Matrix3x2.Identity, new PenDescription { Width = 2 });
		Assert.Equal(RectangleF.FromLTRB(-20, -20, 120, 20), b);

		// Round join: by the width.
		b = path.GetBounds(Matrix3x2.Identity, new PenDescription { Width = 2, LineJoin = JoinStyle.Round });
		Assert.Equal(RectangleF.FromLTRB(-2, -2, 102, 2), b);

		// Anchor caps reach further than the join margin.
		b = path.GetBounds(Matrix3x2.Identity, new PenDescription { Width = 2, LineJoin = JoinStyle.Round, EndCap = CapStyle.ArrowAnchor });
		Assert.True(b.Right > 104);

		Assert.Equal(RectangleF.Empty, new PathGeometry().GetBounds());
	}

	[Fact]
	public void FlattenKeepsFlagsAndMarkers()
	{
		var path = new PathGeometry();
		path.AddEllipse(new RectangleF(0, 0, 100, 100));
		path.SetMarker();
		path.AddLine(new PointF(200, 0), new PointF(300, 0));
		path.Flatten(Matrix3x2.CreateScale(2), 0.25f);

		ReadOnlySpan<byte> t = path.Types;
		int closeIndex = -1;
		for (int i = 0; i < t.Length; i++)
		{
			Assert.NotEqual((byte)3, (byte)(t[i] & 7));
			if ((t[i] & Close) != 0)
			{
				closeIndex = i;
			}
		}

		Assert.Equal(0xA1, t[closeIndex]);
		Assert.Equal(new PointF(200, 100), path.Points[closeIndex]);
		Assert.Equal(new PointF(600, 0), path.Points[^1]);
		Assert.Equal(S, t[closeIndex + 1]);
	}

	[Fact]
	public void PerspectiveWarpWithThreePointsIsAffine()
	{
		var path = new PathGeometry();
		path.AddRectangle(new RectangleF(0, 0, 10, 10));
		path.Warp(new PointF[] { new(100, 100), new(200, 110), new(90, 200) }, new RectangleF(0, 0, 10, 10), Matrix3x2.Identity);
		AssertPoints(new PointF[] { new(100, 100), new(200, 110), new(190, 210), new(90, 200) }, path.Points, 1e-3f);
		Assert.Equal(new byte[] { S, L, L, L | Close }, path.Types.ToArray());
	}

	[Fact]
	public void PerspectiveWarpMapsCornersAndCenter()
	{
		PointF[] dest = { new(0, 0), new(100, 0), new(20, 50), new(80, 50) };
		var path = new PathGeometry();
		path.AddLines(new PointF[] { new(0, 0), new(1, 0), new(1, 1), new(0, 1), new(0.5f, 0.5f) });
		path.Warp(dest, new RectangleF(0, 0, 1, 1), Matrix3x2.Identity);
		AssertPoints(new PointF[] { new(0, 0), new(100, 0), new(80, 50), new(20, 50) }, path.Points[..4], 1e-3f);

		// The center maps to the intersection of the diagonals (projective), here (50, 50·100/(100+60)).
		Assert.Equal(50, path.Points[4].X, 2);
		Assert.Equal(31.25, path.Points[4].Y, 2);
	}

	[Fact]
	public void BilinearWarpSubdividesLines()
	{
		PointF[] dest = { new(0, 0), new(100, 0), new(0, 100), new(150, 150) };
		var path = new PathGeometry();
		path.AddLine(new PointF(0, 0.5f), new PointF(1, 0.5f));
		path.AddLine(new PointF(1, 0.5f), new PointF(0.2f, 0.9f));
		path.Warp(dest, new RectangleF(0, 0, 1, 1), Matrix3x2.Identity, WarpKind.Bilinear, 0.1f);
		Assert.True(path.Count > 3);

		// End points map exactly: (u, v) = (0.2, 0.9) → (29, 99). A line of constant v stays straight (no points
		// added); the diagonal one becomes a curve and is subdivided.
		Assert.Equal(new PointF(0, 50), path.Points[0]);
		Assert.Equal(new PointF(125, 75), path.Points[1]);
		Assert.Equal(29, path.Points[^1].X, 3);
		Assert.Equal(99, path.Points[^1].Y, 3);
		for (int i = 2; i < path.Count - 1; i++)
		{
			Assert.Equal(L, path.Types[i]);
		}
	}

	[Fact]
	public void AddPathConnects()
	{
		var a = new PathGeometry();
		a.AddLine(new PointF(0, 0), new PointF(1, 0));
		var b = new PathGeometry();
		b.AddLine(new PointF(2, 0), new PointF(3, 0));
		a.AddPath(b, true);
		Assert.Equal(new byte[] { S, L, L, L }, a.Types.ToArray());
		a.AddPath(b, false);
		Assert.Equal(S, a.Types[4]);
	}

	internal static void AssertPoints(ReadOnlySpan<PointF> expected, ReadOnlySpan<PointF> actual, float tolerance)
	{
		Assert.Equal(expected.Length, actual.Length);
		for (int i = 0; i < expected.Length; i++)
		{
			Assert.True(
				Math.Abs(expected[i].X - actual[i].X) <= tolerance && Math.Abs(expected[i].Y - actual[i].Y) <= tolerance,
				$"Point {i}: expected {expected[i]}, actual {actual[i]}");
		}
	}

	private static void AssertOnRay(RectangleF rect, double degrees, PointF p)
	{
		double cx = rect.X + rect.Width / 2, cy = rect.Y + rect.Height / 2;
		double a = degrees * Math.PI / 180;
		double rx = rect.Width / 2, ry = rect.Height / 2;
		double radius = rx * ry / Math.Sqrt(Math.Pow(ry * Math.Cos(a), 2) + Math.Pow(rx * Math.Sin(a), 2));
		Assert.Equal(cx + radius * Math.Cos(a), p.X, 2);
		Assert.Equal(cy + radius * Math.Sin(a), p.Y, 2);
	}

	private static RectangleF Round(RectangleF r)
		=> RectangleF.FromLTRB(MathF.Round(r.Left, 3), MathF.Round(r.Top, 3), MathF.Round(r.Right, 3), MathF.Round(r.Bottom, 3));
}
