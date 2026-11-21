// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Numerics;
using Xunit;
using static System.Drawing.Engine.Tests.Geometry.GeometryTestHelpers;

namespace System.Drawing.Engine.Tests.Geometry;

public class StrokerTests
{
	private const double Margin = 0.3; // tolerance 0.25 plus float slack

	private static readonly PointF[] Zigzag =
	{
		new(10, 10), new(60, 15), new(30, 50), new(90, 70), new(95, 20), new(70, 90), new(20, 85), new(21, 84.9f),
	};

	[Fact]
	public void FlatSegmentIsARectangle()
	{
		Polygon p = Stroke(Lines(new(10, 10), new(110, 10)), new PenDescription { Width = 4 });
		Assert.Single(p.Contours);
		Assert.Equal(400, Math.Abs(ShoelaceArea(p.Contours[0])), 3);
		Assert.Equal(RectangleF.FromLTRB(10, 8, 110, 12), p.GetBounds());
	}

	[Theory]
	[InlineData((int)CapStyle.Round, 400 + Math.PI * 4, 2.0)] // inscribed arcs: within perimeter × tolerance
	[InlineData((int)CapStyle.Square, 400 + 16, 1e-3)]
	[InlineData((int)CapStyle.Triangle, 400 + 8, 1e-3)]
	public void CapsAddTheirArea(int cap, double area, double slack)
	{
		var pen = new PenDescription { Width = 4, StartCap = (CapStyle)cap, EndCap = (CapStyle)cap };
		Polygon p = Stroke(Lines(new(10, 10), new(110, 10)), pen);
		Assert.Equal(area, Math.Abs(ShoelaceArea(p.Contours[0])), slack);
	}

	[Fact]
	public void RoundJoinsAndCapsMatchTheDistanceOracle()
	{
		var pen = new PenDescription { Width = 6, LineJoin = JoinStyle.Round, StartCap = CapStyle.Round, EndCap = CapStyle.Round };
		Polygon p = Stroke(Lines(Zigzag), pen);
		var oracle = new StrokeOracle().Capsules(Zigzag, 3);
		int n = oracle.Check(p, new RectangleF(0, 0, 110, 110), 0.37, Margin);
		Assert.True(n > 50000);
	}

	[Fact]
	public void BevelJoinsAndFlatCapsMatchTheOracle()
	{
		var pen = new PenDescription { Width = 6, LineJoin = JoinStyle.Bevel };
		Polygon p = Stroke(Lines(Zigzag), pen);
		var oracle = new StrokeOracle();
		for (int i = 0; i + 1 < Zigzag.Length; i++)
		{
			oracle.Segment(Zigzag[i].X, Zigzag[i].Y, Zigzag[i + 1].X, Zigzag[i + 1].Y, 3);
		}

		oracle.Bevels(Zigzag, 3);
		Assert.True(oracle.Check(p, new RectangleF(0, 0, 110, 110), 0.37, Margin) > 50000);
	}

	[Fact]
	public void SquareCapsExtendHalfTheWidth()
	{
		var pen = new PenDescription { Width = 6, LineJoin = JoinStyle.Round, StartCap = CapStyle.Square, EndCap = CapStyle.Square };
		PointF[] pts = { new(10, 10), new(60, 30), new(100, 10) };
		Polygon p = Stroke(Lines(pts), pen);
		var oracle = new StrokeOracle()
			.Segment(10, 10, 60, 30, 3, extStart: 3)
			.Segment(60, 30, 100, 10, 3, extEnd: 3)
			.Disc(60, 30, 3);
		Assert.True(oracle.Check(p, new RectangleF(0, 0, 110, 45), 0.29, Margin) > 10000);
	}

	[Fact]
	public void MiterJoinReachesTheTip()
	{
		// A right angle: the miter tip is at (r, r) beyond the corner.
		var pen = new PenDescription { Width = 10 };
		Polygon p = Stroke(Lines(new(10, 50), new(50, 50), new(50, 90)), pen);
		Assert.True(Covers(p, 54.8, 45.2));
		Assert.False(Covers(p, 55.2, 44.8));
		var oracle = new StrokeOracle()
			.Segment(10, 50, 50, 50, 5)
			.Segment(50, 50, 50, 90, 5)
			.Convex((50, 50), (50, 45), (55, 45), (55, 50));
		Assert.True(oracle.Check(p, new RectangleF(0, 30, 70, 70), 0.31, Margin) > 5000);
	}

	[Fact]
	public void MiterIsClippedAndMiterClippedBevelsBeyondTheLimit()
	{
		// A 20-degree spike: miter ratio 1 / sin(10°) = 5.76 > limit 4.
		double a = 10 * Math.PI / 180;
		PointF[] pts = { new(0, 0), new(100, 0), new((float)(100 - 100 * Math.Cos(2 * a)), (float)(100 * Math.Sin(2 * a))) };
		double r = 2;
		double bx = Math.Cos(-a + Math.PI / 2 - Math.PI / 2), by = -Math.Sin(a); // outward bisector at the tip: (cos(-10°), sin(-10°))
		var miter = new PenDescription { Width = 4, MiterLimit = 4 };
		Polygon clipped = Stroke(Lines(pts), miter);

		// Clipped at limit × r = 8 from the vertex along the bisector.
		Assert.True(Covers(clipped, 100 + bx * 7.7, by * 7.7));
		Assert.False(Covers(clipped, 100 + bx * 8.3, by * 8.3));

		miter.LineJoin = JoinStyle.MiterClipped;
		Polygon beveled = Stroke(Lines(pts), miter);
		Assert.False(Covers(beveled, 100 + bx * (r + 0.3), by * (r + 0.3)));
		Assert.True(Covers(beveled, 100 + bx * (r * Math.Sin(a) - 0.1), by * (r * Math.Sin(a) - 0.1)));

		// Under the limit both draw the full tip (ratio 5.76 ≤ 6).
		miter.MiterLimit = 6;
		foreach (JoinStyle join in new[] { JoinStyle.Miter, JoinStyle.MiterClipped })
		{
			miter.LineJoin = join;
			Polygon full = Stroke(Lines(pts), miter);
			double tip = r / Math.Sin(a);
			Assert.True(Covers(full, 100 + bx * (tip - 0.3), by * (tip - 0.3)));
			Assert.False(Covers(full, 100 + bx * (tip + 0.3), by * (tip + 0.3)));
		}
	}

	[Theory]
	[InlineData((int)JoinStyle.Bevel, 60)]
	[InlineData((int)JoinStyle.MiterClipped, 60)]
	[InlineData((int)JoinStyle.Round, 63)]
	[InlineData((int)JoinStyle.Miter, 90)]
	public void DoublingBackKeepsTheOverlap(int join, double reach)
	{
		// (20,20) → (60,20) → (10,20) with a 6-wide pen covers 10..reach.
		var pen = new PenDescription { Width = 6, LineJoin = (JoinStyle)join };
		Polygon p = Stroke(Lines(new(20, 20), new(60, 20), new(10, 20)), pen);
		for (double x = 10.2; x < reach - 0.3; x += 0.5)
		{
			Assert.True(Covers(p, x, 20), $"x={x}");
			if (x < 60)
			{
				Assert.True(Covers(p, x, 17.3), $"x={x}");
				Assert.True(Covers(p, x, 22.7), $"x={x}");
			}
		}

		Assert.False(Covers(p, reach + 0.3, 20));
		Assert.False(Covers(p, 9.7, 20));
		Assert.False(Covers(p, 40, 23.3));
	}

	[Fact]
	public void OverlappingSegmentsNeverCancel()
	{
		// A figure crossing itself many times with tiny and reversed segments: every point near the path is covered.
		PointF[] pts =
		{
			new(10, 10), new(90, 10), new(10, 10.0001f), new(10, 10.0001f), new(50, 50), new(50, 49.9999f), new(10, 90),
			new(90, 10), new(90, 90), new(90, 90.00001f), new(10, 50), new(90, 50),
		};
		foreach (JoinStyle join in Enum.GetValues<JoinStyle>())
		{
			Polygon p = Stroke(Lines(pts), new PenDescription { Width = 4, LineJoin = join });
			var oracle = new StrokeOracle();
			for (int i = 0; i + 1 < pts.Length; i++)
			{
				if (pts[i] != pts[i + 1] && Math.Abs(pts[i].X - pts[i + 1].X) + Math.Abs(pts[i].Y - pts[i + 1].Y) > 0.01)
				{
					oracle.Segment(pts[i].X, pts[i].Y, pts[i + 1].X, pts[i + 1].Y, 2 - Margin);
				}
			}

			for (double y = 0.3; y < 100; y += 0.7)
			{
				for (double x = 0.6; x < 100; x += 0.7)
				{
					if (oracle.Classify(x, y, 0.01) > 0)
					{
						Assert.True(Covers(p, x, y), $"{join}: ({x}, {y})");
					}
				}
			}

			// The winding is never of mixed sign: all pieces have one orientation.
			int positive = 0, negative = 0;
			for (double y = 0.3; y < 100; y += 1.1)
			{
				for (double x = 0.6; x < 100; x += 1.1)
				{
					int w = PolygonHitTest.Winding(p, x, y);
					positive += w > 0 ? 1 : 0;
					negative += w < 0 ? 1 : 0;
				}
			}

			Assert.True(positive == 0 || negative == 0);
		}
	}

	[Fact]
	public void CollinearPointsAreOneSegment()
	{
		Polygon a = Stroke(Lines(new(0, 0), new(10, 0), new(20, 0), new(30, 0)), new PenDescription { Width = 2 });
		Assert.Single(a.Contours);
		Assert.Equal(60, Math.Abs(ShoelaceArea(a.Contours[0])), 3);
	}

	[Fact]
	public void ClosedFiguresJoinAtTheStartAndHaveNoCaps()
	{
		var pen = new PenDescription { Width = 10, StartCap = CapStyle.Round, EndCap = CapStyle.Round };
		var closed = new PathGeometry();
		closed.AddRectangle(new RectangleF(20, 20, 60, 60));
		Polygon p = Stroke(closed, pen);

		// Miter corners everywhere, including the start corner (20, 20); the inside is empty.
		Assert.True(Covers(p, 15.2, 15.2));
		Assert.True(Covers(p, 84.8, 84.8));
		Assert.False(Covers(p, 50, 50));
		Assert.True(Covers(p, 50, 24.8));
		Assert.Equal(70 * 70 - 50 * 50, CoveredArea(p, 0.1), 5.0);

		// The same points as an open figure: round caps, no join at the start.
		var open = Lines(new(20, 20), new(80, 20), new(80, 80), new(20, 80), new(20, 20));
		Polygon q = Stroke(open, pen);
		Assert.False(Covers(q, 15.2, 15.2));
		Assert.True(Covers(q, 84.8, 84.8));
	}

	[Fact]
	public void ZeroLengthFigures()
	{
		PathGeometry dot = Lines(new(50, 50), new(50, 50));
		var pen = new PenDescription { Width = 10, StartCap = CapStyle.Round, EndCap = CapStyle.Round };
		Assert.Empty(Stroke(dot, pen).Contours);

		pen.ZeroLengthCapsDrawDot = true;
		Polygon round = Stroke(dot, pen);
		Assert.Equal(Math.PI * 25, Math.Abs(ShoelaceArea(round.Contours[0])), 2 * Math.PI * 5 * 0.25);

		pen.StartCap = pen.EndCap = CapStyle.Square;
		Assert.Equal(100, Math.Abs(ShoelaceArea(Stroke(dot, pen).Contours[0])), 3);

		pen.StartCap = pen.EndCap = CapStyle.Flat;
		Assert.Empty(Stroke(dot, pen).Contours);
	}

	[Fact]
	public void DegenerateWidths()
	{
		PathGeometry line = Lines(new(0, 0), new(10, 0));
		Assert.Equal(20, Math.Abs(ShoelaceArea(Stroke(line, new PenDescription { Width = -2 }).Contours[0])), 3);
		Assert.True(Stroker.Stroke(line, new PenDescription { Width = float.NaN }, Matrix3x2.Identity).IsEmpty);
		Assert.True(Stroker.Stroke(line, new PenDescription { Width = 2 }, Matrix3x2.CreateScale(0, 1)).IsEmpty);
	}

	[Theory]
	[InlineData(0f, 1f, true)]
	[InlineData(0.5f, 1f, true)]
	[InlineData(1f, 1f, true)]
	[InlineData(1.01f, 1f, false)]
	[InlineData(0.05f, 10f, true)]
	[InlineData(0.2f, 10f, false)]
	public void ThinPensAreHairlines(float width, float scale, bool hairline)
	{
		// Pens at most one device pixel wide draw as one-pixel lines in every direction.
		var path = new PathGeometry();
		path.AddRectangle(new RectangleF(1, 1, 5, 5));
		var pen = new PenDescription { Width = width };
		Matrix3x2 world = Matrix3x2.CreateScale(scale);
		Assert.Equal(hairline, Stroker.IsHairline(pen, world));
		StrokeResult result = Stroker.Stroke(path, pen, world);
		Assert.Equal(hairline, result.IsHairline);
		if (hairline)
		{
			Assert.Equal(1, result.Hairlines!.FigureCount);
			Assert.True(result.Hairlines.IsClosed(0));
			Assert.Equal(4, result.Hairlines.GetFigure(0).Length);
			Assert.Equal(new PointF(6 * scale, 6 * scale), result.Hairlines.GetFigure(0)[2]);
			Assert.Empty(result.Polygon.Contours);
		}
	}

	[Fact]
	public void PenTransformStretchesTheNib()
	{
		// The pen transform scales the nib vertically by 4: a horizontal line is 8 thick, a vertical one 2.
		var pen = new PenDescription { Width = 2, Transform = Matrix3x2.CreateScale(1, 4) };
		Polygon h = Stroke(Lines(new(10, 50), new(90, 50)), pen);
		Assert.True(Covers(h, 50, 53.8));
		Assert.False(Covers(h, 50, 54.2));
		Polygon v = Stroke(Lines(new(50, 10), new(50, 90)), pen);
		Assert.True(Covers(v, 50.8, 50));
		Assert.False(Covers(v, 51.2, 50));

		// A thin pen made wide by its transform is not a hairline.
		Assert.False(Stroker.IsHairline(new PenDescription { Width = 0.5f, Transform = Matrix3x2.CreateScale(4) }, Matrix3x2.Identity));
	}

	[Fact]
	public void WorldScaleKeepsRoundJoinsRound()
	{
		// A round dot of 20 device pixels drawn with a thin world pen under a scale of 200.
		var pen = new PenDescription { Width = 0.1f, StartCap = CapStyle.Round, EndCap = CapStyle.Round };
		PathGeometry path = Lines(new(0.25f, 0.25f), new(0.2501f, 0.25f));
		StrokeResult result = Stroker.Stroke(path, pen, Matrix3x2.CreateScale(200));
		Assert.Equal(Math.PI * 100, CoveredArea(result.Polygon, 0.1), 2 * Math.PI * 10 * 0.25);
	}

	[Fact]
	public void DashesFollowThePatternInPenWidths()
	{
		// Width 2, Dash = 3 on, 1 off → 6 on, 2 off.
		var pen = new PenDescription { Width = 2, DashStyle = DashPatternStyle.Dash };
		Polygon p = Stroke(Lines(new(0, 10), new(100, 10)), pen);
		AssertDashes(p, s => s % 8 < 6, 100, s => new PointF((float)s, 10));

		pen.DashOffset = 1; // 2 units into the pattern
		p = Stroke(Lines(new(0, 10), new(100, 10)), pen);
		AssertDashes(p, s => (s + 2) % 8 < 6, 100, s => new PointF((float)s, 10));
	}

	[Fact]
	public void DeviceClipSkipsOffscreenDashesKeepingThePhase()
	{
		// 2,000,000 units of 6-on/2-off dashes: 250,000 dashes, over the per-call limit, so without a clip the line
		// is drawn solid; with the target bounds as clip only the visible dashes are made, in phase.
		var pen = new PenDescription { Width = 2, DashStyle = DashPatternStyle.Dash };
		PathGeometry line = Lines(new(-1e6f, 5), new(50, 5), new(1e6f, 5));
		StrokeResult solid = Stroker.Stroke(line, pen, Matrix3x2.Identity);
		Assert.True(Covers(solid.Polygon, 7, 5));

		StrokeResult clipped = Stroker.Stroke(line, pen, Matrix3x2.Identity, 0.25f, new RectangleF(0, 0, 100, 10));
		Assert.InRange(clipped.Polygon.Contours.Count, 12, 30);
		AssertDashes(clipped.Polygon, s => (s + 1e6) % 8 < 6, 100, s => new PointF((float)s, 5));

		// The same through a scale (the clip is in device space).
		StrokeResult scaled = Stroker.Stroke(line, pen, Matrix3x2.CreateScale(2), 0.25f, new RectangleF(0, 0, 200, 20));
		Assert.InRange(scaled.Polygon.Contours.Count, 12, 30);
		AssertDashes(scaled.Polygon, s => (s / 2 + 1e6) % 8 < 6, 200, s => new PointF((float)s, 10));
	}

	[Fact]
	public void DashPhaseContinuesAcrossSegmentsAndRestartsPerFigure()
	{
		var pen = new PenDescription { Width = 2, DashStyle = DashPatternStyle.Custom, DashPattern = new float[] { 3.5f, 1.5f } };
		var path = new PathGeometry();
		path.AddLines(new PointF[] { new(0, 0), new(5, 0), new(5, 50), new(40, 50) });
		path.StartFigure();
		path.AddLines(new PointF[] { new(0, 80), new(100, 80) });
		Polygon p = Stroke(path, pen);

		static PointF Along(double s) => s <= 5 ? new PointF((float)s, 0) : s <= 55 ? new PointF(5, (float)(s - 5)) : new PointF((float)(s - 50), 50);
		AssertDashes(p, s => s % 10 < 7, 90, Along);
		AssertDashes(p, s => s % 10 < 7, 100, s => new PointF((float)s, 80));

		// The dash 0..7 turns the corner at (5, 0) with a (miter) join.
		Assert.True(Covers(p, 5.8, -0.8));
	}

	[Fact]
	public void ClosedFigureDashThroughTheStartIsJoined()
	{
		// Perimeter 400; pattern 30 on, 10 off with offset 20: the last dash (380..400) continues into the first
		// (0..10) through the start corner, which gets a miter join, not two flat dash ends.
		var pen = new PenDescription { Width = 4, DashStyle = DashPatternStyle.Custom, DashPattern = new float[] { 7.5f, 2.5f }, DashOffset = 5 };
		var path = new PathGeometry();
		path.AddRectangle(new RectangleF(0, 0, 100, 100));
		Polygon p = Stroke(path, pen);
		Assert.True(Covers(p, -1.8, -1.8));
		Assert.True(Covers(p, 5, 0));
		Assert.True(Covers(p, 0, 5));
		Assert.False(Covers(p, 0, 25));
		Assert.False(Covers(p, 15, 0));
	}

	[Fact]
	public void DashCapsRoundTheInnerEndsOnly()
	{
		var pen = new PenDescription { Width = 4, DashStyle = DashPatternStyle.Custom, DashPattern = new float[] { 2, 2 }, DashCap = DashCapStyle.Round };
		Polygon p = Stroke(Lines(new(0, 0), new(30, 0)), pen);

		// Dash 0..8: flat start (line cap), round end bulging 2 beyond x = 8.
		Assert.True(Covers(p, 9.5, 0));
		Assert.False(Covers(p, 9.5, 1.8));
		Assert.False(Covers(p, -0.3, 0));

		pen.DashCap = DashCapStyle.Triangle;
		p = Stroke(Lines(new(0, 0), new(30, 0)), pen);
		Assert.True(Covers(p, 9.7, 0));
		Assert.False(Covers(p, 9.0, 1.3));
	}

	[Fact]
	public void ZeroLengthDashesWithRoundCapsAreDots()
	{
		var pen = new PenDescription { Width = 2, DashStyle = DashPatternStyle.Custom, DashPattern = new float[] { 0, 3 }, DashCap = DashCapStyle.Round };
		Polygon p = Stroke(Lines(new(0, 0), new(30, 0)), pen);
		Assert.True(Covers(p, 6, 0.9));
		Assert.True(Covers(p, 12, -0.9));
		Assert.False(Covers(p, 9, 0));
		Assert.Equal(5, p.Contours.Count); // dots at 0 (half: the line's flat start cap), 6, 12, 18, 24
	}

	[Fact]
	public void CompoundArrayDrawsBands()
	{
		var pen = new PenDescription { Width = 8, CompoundArray = new float[] { 0, 0.25f, 0.75f, 1 } };
		Polygon p = Stroke(Lines(new(0, 50), new(100, 50), new(100, 100)), pen);
		Assert.False(Covers(p, 50, 50));
		Assert.True(Covers(p, 50, 53.5));
		Assert.True(Covers(p, 50, 46.5));
		Assert.False(Covers(p, 50, 51.8));
		Assert.False(Covers(p, 100, 75));
		Assert.True(Covers(p, 103.5, 75));

		// The outer band's miter corner is kept, the gap between bands too.
		Assert.True(Covers(p, 103.7, 46.3));
		Assert.False(Covers(p, 101.5, 48.5));
	}

	[Fact]
	public void InsetPenStaysInsideClosedFigures()
	{
		var pen = new PenDescription { Width = 10, Alignment = PenAlign.Inset };
		foreach (bool reversed in new[] { false, true })
		{
			var path = new PathGeometry();
			path.AddRectangle(new RectangleF(0, 0, 100, 100));
			if (reversed)
			{
				path.Reverse();
			}

			Polygon p = Stroke(path, pen);
			Assert.True(Covers(p, 5, 50));
			Assert.True(Covers(p, 9.8, 50));
			Assert.False(Covers(p, 10.2, 50));
			Assert.False(Covers(p, -0.2, 50));
			Assert.True(Covers(p, 0.2, 0.2));
			Assert.Equal(100 * 100 - 80 * 80, CoveredArea(p, 0.1), 5.0);
		}

		// Open figures are centered.
		Polygon open = Stroke(Lines(new(0, 0), new(100, 0)), pen);
		Assert.True(Covers(open, 50, -4.8));
	}

	[Fact]
	public void ArrowCapShortensTheLineAndCoversTheTip()
	{
		var pen = new PenDescription
		{
			Width = 2,
			EndCap = CapStyle.Custom,
			CustomEndCap = CustomCapDescription.AdjustableArrow(3, 3),
		};
		Polygon p = Stroke(Lines(new(0, 0), new(100, 0)), pen);

		// Arrow: tip (100, 0), base at x = 94 with half width 3.
		Assert.True(Covers(p, 99.5, 0));
		Assert.True(Covers(p, 95, 2.3));
		Assert.False(Covers(p, 95, 2.8));
		Assert.False(Covers(p, 100.3, 0));
		Assert.True(Covers(p, 50, 0.8));

		// The arrow follows the line direction.
		Polygon q = Stroke(Lines(new(0, 0), new(0, -100)), pen);
		Assert.True(Covers(q, 2.3, -95));
		Assert.True(Covers(q, 0, -99.5));
	}

	[Fact]
	public void AnchorCaps()
	{
		var pen = new PenDescription { Width = 2, StartCap = CapStyle.RoundAnchor, EndCap = CapStyle.ArrowAnchor };
		Polygon p = Stroke(Lines(new(10, 10), new(90, 10)), pen);
		Assert.True(Covers(p, 10, 11.8));
		Assert.False(Covers(p, 10, 12.3));
		Assert.True(Covers(p, 8.2, 10));
		Assert.True(Covers(p, 89.5, 10));
		Assert.True(Covers(p, 86.5, 11.5));
		Assert.False(Covers(p, 90.3, 10));

		pen.StartCap = CapStyle.SquareAnchor;
		pen.EndCap = CapStyle.DiamondAnchor;
		p = Stroke(Lines(new(10, 10), new(90, 10)), pen);
		Assert.True(Covers(p, 8.2, 11.8));
		Assert.True(Covers(p, 91.8, 10));
		Assert.False(Covers(p, 91.2, 11.2));
	}

	[Fact]
	public void TriangleCapTip()
	{
		var pen = new PenDescription { Width = 4, EndCap = CapStyle.Triangle };
		Polygon p = Stroke(Lines(new(0, 0), new(10, 0)), pen);
		Assert.True(Covers(p, 11.8, 0));
		Assert.False(Covers(p, 11.2, 1.2));
	}

	[Fact]
	public void HairlineDashesUseOnePixelUnits()
	{
		var pen = new PenDescription { Width = 0, DashStyle = DashPatternStyle.Dash };
		StrokeResult result = Stroker.Stroke(Lines(new(0, 0), new(40, 0)), pen, Matrix3x2.Identity);
		Assert.True(result.IsHairline);
		Assert.Equal(10, result.Hairlines!.FigureCount);
		Assert.Equal(new PointF(3, 0), result.Hairlines.GetFigure(0)[^1]);
	}

	[Fact]
	public void HairlineKeepsCustomCaps()
	{
		var pen = new PenDescription { Width = 1, EndCap = CapStyle.Custom, CustomEndCap = CustomCapDescription.AdjustableArrow(5, 5) };
		StrokeResult result = Stroker.Stroke(Lines(new(0, 0), new(40, 0)), pen, Matrix3x2.Identity);
		Assert.True(result.IsHairline);
		Assert.Single(result.Polygon.Contours);
		Assert.True(Covers(result.Polygon, 37, 1));
		Assert.Equal(new PointF(35, 0), result.Hairlines!.GetFigure(0)[^1]);
	}

	internal static double ShoelaceArea(PointF[] contour)
	{
		double area = 0;
		for (int i = 0, j = contour.Length - 1; i < contour.Length; j = i++)
		{
			area += (double)contour[j].X * contour[i].Y - (double)contour[i].X * contour[j].Y;
		}

		return area / 2;
	}

	private static void AssertDashes(Polygon p, Func<double, bool> on, double length, Func<double, PointF> along)
	{
		for (double s = 0.25; s < length; s += 0.5)
		{
			double phase = s;
			bool nearEdge = false;
			for (double e = -0.2; e <= 0.2; e += 0.2)
			{
				nearEdge |= on(s + e) != on(s);
			}

			if (nearEdge)
			{
				continue;
			}

			PointF pt = along(s);
			Assert.True(Covers(p, pt.X, pt.Y) == on(phase), $"s={s}");
		}
	}
}
