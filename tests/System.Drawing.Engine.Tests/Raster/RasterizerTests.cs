// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Raster;
using Xunit;

namespace System.Drawing.Engine.Tests.Raster;

public class RasterizerTests
{
	private static readonly Rectangle Box = new(0, 0, 16, 16);

	[Theory]
	[InlineData(0f)]
	[InlineData(0.5f)]
	public void IntegerRectangleIsSharpWithHalfOffsetAndHalfCoveredWithoutOffset(float center)
	{
		// Rectangle (2,2)-(6,6). With centre 0.5 (Half), pixel x covers [x, x+1): pixels 2..5 fully covered.
		// With centre 0 (None), pixel x covers [x-0.5, x+0.5): pixels 2 and 6 are half covered.
		var grid = CoverageGrid.Rasterize(Shapes.Of(FillRule.NonZero, Shapes.Rect(2, 2, 4, 4)), Box, true, center);
		for (int y = 0; y < 16; y++)
		{
			for (int x = 0; x < 16; x++)
			{
				double expected = RasterReference.PixelArea(Shapes.Rect(2, 2, 4, 4), x, y, center);
				Assert.Equal((int)Math.Round(expected * 255, MidpointRounding.AwayFromZero), grid[x, y]);
			}
		}

		if (center == 0.5f)
		{
			Assert.Equal(255, grid[2, 2]);
			Assert.Equal(0, grid[6, 2]);
		}
		else
		{
			Assert.Equal(64, grid[2, 2]); // quarter pixel at the corner
			Assert.Equal(128, grid[2, 4]); // half pixel on the left edge
			Assert.Equal(128, grid[6, 4]);
			Assert.Equal(255, grid[4, 4]);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void CoverageDoesNotDependOnWhereTheBoundsStart(bool dense)
	{
		// A redraw of part of a frame (raster bounds that start inside slanted and curved shapes) must give the pixels a
		// whole redraw gives: the parts of edges left of the bounds fold into one vertical piece at the left bound
		// (WPF NT, docs/sdm-issues/rasterizer-left-fold.md). With many vertices the bands use the dense buffer.
		int segments = dense ? 4000 : 48;
		var random = new Random(7);
		for (int shape = 0; shape < 12; shape++)
		{
			double cx = 60 + (random.NextDouble() * 80), cy = 60 + (random.NextDouble() * 80);
			double rx = 20 + (random.NextDouble() * 50), ry = 20 + (random.NextDouble() * 50), turn = random.NextDouble();
			PointF[] points = new PointF[segments];
			for (int i = 0; i < segments; i++)
			{
				double a = ((i * 2 * Math.PI) / segments) + turn;
				double r = shape % 3 == 0 && i % 2 == 1 ? 0.45 : 1;
				points[i] = new PointF((float)(cx + (Math.Cos(a) * rx * r)), (float)(cy + (Math.Sin(a) * ry * r)));
			}

			foreach (float center in new[] { 0f, 0.5f })
			{
				Polygon polygon = Shapes.Of(FillRule.NonZero, points);
				CoverageGrid whole = CoverageGrid.Rasterize(polygon, new Rectangle(0, 0, 220, 220), true, center);
				for (int left = (int)(cx - rx); left < cx + rx; left += 7)
				{
					var part = new Rectangle(left, 0, 220 - left, 220);
					CoverageGrid partial = CoverageGrid.Rasterize(polygon, part, true, center);
					for (int y = 0; y < 220; y++)
					{
						for (int x = left; x < 220; x++)
						{
							if (whole[x, y] != partial[x, y])
							{
								Assert.Fail($"shape {shape}, centre {center}, bounds from x = {left}: pixel ({x}, {y}) is {partial[x, y]}, a whole redraw gives {whole[x, y]}");
							}
						}
					}
				}
			}
		}
	}

	[Theory]
	[InlineData(1.5f, 1.5f, 3f, 3f)]
	[InlineData(1.25f, 2.75f, 0.5f, 5.5f)]
	[InlineData(0.1f, 0.2f, 0.3f, 0.4f)]
	[InlineData(3.5f, 3.5f, 0.5f, 0.5f)]
	[InlineData(-4f, -4f, 8.5f, 8.5f)]
	[InlineData(10f, 10f, 20f, 20f)]
	public void RectanglesHaveExactAreaCoverage(float x, float y, float w, float h)
	{
		foreach (float center in new[] { 0f, 0.5f })
		{
			PointF[] rect = Shapes.Rect(x, y, w, h);
			var grid = CoverageGrid.Rasterize(Shapes.Of(FillRule.NonZero, rect), Box, true, center);
			AssertMatchesExactArea(grid, rect, center, 0);
		}
	}

	[Theory]
	[InlineData(1f, 1f, 12f, 3f, 5f, 13f)]
	[InlineData(0.3f, 0.7f, 15.1f, 0.2f, 7.77f, 15.9f)]
	[InlineData(8f, 0f, 16f, 16f, 0f, 16f)]
	[InlineData(2f, 2f, 2.5f, 14f, 3f, 2.1f)]
	[InlineData(-5f, 3f, 25f, 7f, 4f, 30f)]
	public void TrianglesHaveAnalyticAreaCoverage(float ax, float ay, float bx, float by, float cx, float cy)
	{
		foreach (float center in new[] { 0f, 0.5f })
		{
			PointF[] tri = Shapes.Pts(ax, ay, bx, by, cx, cy);
			var grid = CoverageGrid.Rasterize(Shapes.Of(FillRule.NonZero, tri), Box, true, center);
			AssertMatchesExactArea(grid, tri, center, 1);

			// The reverse orientation gives the same coverage.
			Array.Reverse(tri);
			var reversed = CoverageGrid.Rasterize(Shapes.Of(FillRule.EvenOdd, tri), Box, true, center);
			Assert.Equal(grid.Values, reversed.Values);
		}
	}

	[Fact]
	public void TotalCoverageEqualsPolygonArea()
	{
		PointF[] circle = Shapes.Circle(32, 32, 20.3f, 64);
		var bounds = new Rectangle(0, 0, 64, 64);
		var grid = CoverageGrid.Rasterize(Shapes.Of(FillRule.NonZero, circle), bounds, true, 0.5f);
		double area = 0;
		for (int i = 0; i < circle.Length; i++)
		{
			PointF a = circle[i], b = circle[(i + 1) % circle.Length];
			area += ((double)a.X * b.Y) - ((double)b.X * a.Y);
		}

		area = Math.Abs(area) / 2;
		double sum = grid.Values.Sum(v => v / 255.0);
		Assert.InRange(sum, area - 1, area + 1);
	}

	[Fact]
	public void PentagramCentreDependsOnFillRule()
	{
		PointF[] star = Shapes.Pentagram(32, 32, 30);
		var bounds = new Rectangle(0, 0, 64, 64);
		foreach (bool aa in new[] { true, false })
		{
			var nonZero = CoverageGrid.Rasterize(Shapes.Of(FillRule.NonZero, star), bounds, aa, 0.5f);
			var evenOdd = CoverageGrid.Rasterize(Shapes.Of(FillRule.EvenOdd, star), bounds, aa, 0.5f);
			Assert.Equal(255, nonZero[32, 33]);
			Assert.Equal(0, evenOdd[32, 33]);

			// The points of the star are filled in both.
			Assert.Equal(255, nonZero[32, 8]);
			Assert.Equal(255, evenOdd[32, 8]);
		}
	}

	[Fact]
	public void EvenOddFoldsOverlappingCoverage()
	{
		// Two overlapping squares, same orientation: the overlap is outside for even-odd, inside for non-zero.
		var polygon = Shapes.Of(FillRule.EvenOdd, Shapes.Rect(2, 2, 6, 6), Shapes.Rect(4.5f, 4.5f, 6, 6));
		var evenOdd = CoverageGrid.Rasterize(polygon, Box, true, 0.5f);
		Assert.Equal(255, evenOdd[3, 3]);
		Assert.Equal(0, evenOdd[6, 6]);
		Assert.Equal(128, evenOdd[4, 6]); // half in the first square only, half in both
		polygon.FillRule = FillRule.NonZero;
		var nonZero = CoverageGrid.Rasterize(polygon, Box, true, 0.5f);
		Assert.Equal(255, nonZero[6, 6]);
		Assert.Equal(255, nonZero[4, 6]);
	}

	[Fact]
	public void OppositeOrientationHoleIsCutForBothRules()
	{
		PointF[] hole = Shapes.Rect(5, 5, 4, 4);
		Array.Reverse(hole);
		foreach (FillRule rule in new[] { FillRule.NonZero, FillRule.EvenOdd })
		{
			var grid = CoverageGrid.Rasterize(Shapes.Of(rule, Shapes.Rect(2, 2, 10, 10), hole), Box, true, 0.5f);
			Assert.Equal(0, grid[6, 6]);
			Assert.Equal(255, grid[3, 6]);
		}
	}

	[Fact]
	public void ShapesOutsideAndLeftOfTheBoundsAreClippedCorrectly()
	{
		// A big rectangle extending far left/up/right/down: every pixel inside the bounds is fully covered.
		var grid = CoverageGrid.Rasterize(Shapes.Of(FillRule.NonZero, Shapes.Rect(-1e6f, -1e6f, 2e6f, 2e6f)), Box, true, 0f);
		Assert.All(grid.Values, v => Assert.Equal(255, v));

		// A triangle whose left part is outside: coverage inside still exact.
		PointF[] tri = Shapes.Pts(-30, 0, 10, 8, -30, 16);
		var g2 = CoverageGrid.Rasterize(Shapes.Of(FillRule.NonZero, tri), Box, true, 0.5f);
		AssertMatchesExactArea(g2, tri, 0.5, 1);

		// Entirely outside on each side.
		foreach (PointF[] outside in new[] { Shapes.Rect(-10, 2, 5, 5), Shapes.Rect(20, 2, 5, 5), Shapes.Rect(2, -10, 5, 5), Shapes.Rect(2, 20, 5, 5) })
		{
			var g = CoverageGrid.Rasterize(Shapes.Of(FillRule.NonZero, outside), Box, true, 0.5f);
			Assert.Equal(0, g.Calls);
		}
	}

	[Fact]
	public void BoundsWithNegativeOriginWork()
	{
		var bounds = new Rectangle(-20, -10, 30, 25);
		PointF[] tri = Shapes.Pts(-18.5f, -9, 7, -2, -3, 14.2f);
		foreach (bool aa in new[] { true, false })
		{
			var grid = CoverageGrid.Rasterize(Shapes.Of(FillRule.NonZero, tri), bounds, aa, 0.5f);
			if (aa)
			{
				AssertMatchesExactArea(grid, tri, 0.5, 1);
			}
			else
			{
				AssertMatchesSampling(grid, Shapes.Of(FillRule.NonZero, tri), 0.5);
			}
		}
	}

	[Fact]
	public void ZeroAreaSpikesAndDegenerateContoursProduceNothing()
	{
		var polygon = Shapes.Of(
			FillRule.NonZero,
			Shapes.Pts(1, 1, 10, 10, 1, 1),
			Shapes.Pts(2, 2, 2, 12, 2, 5),
			Shapes.Pts(3, 3, 9, 3, 6, 3),
			Shapes.Pts(4, 4, 4, 4, 4, 4),
			Shapes.Pts(5, 5, 6, 6));
		foreach (bool aa in new[] { true, false })
		{
			var grid = CoverageGrid.Rasterize(polygon, Box, aa, 0.5f);
			Assert.Equal(0, grid.Calls);
		}
	}

	[Fact]
	public void SpikeOnARectangleDoesNotChangeItsCoverage()
	{
		PointF[] spiky = Shapes.Pts(2, 2, 8, 2, 8, 5, 14, 5.3f, 8, 5, 8, 8, 2, 8);
		var a = CoverageGrid.Rasterize(Shapes.Of(FillRule.NonZero, spiky), Box, true, 0.5f);
		var b = CoverageGrid.Rasterize(Shapes.Of(FillRule.NonZero, Shapes.Rect(2, 2, 6, 6)), Box, true, 0.5f);
		Assert.Equal(b.Values, a.Values);
	}

	[Fact]
	public void NonFiniteContoursAreIgnoredOthersKept()
	{
		var polygon = Shapes.Of(
			FillRule.NonZero,
			Shapes.Pts(1, 1, float.NaN, 5, 1, 9),
			Shapes.Pts(0, 0, float.PositiveInfinity, 0, 5, 5),
			Shapes.Pts(float.NegativeInfinity, float.NegativeInfinity, 3, 3, 0, 9),
			Shapes.Rect(10, 10, 2, 2));
		foreach (bool aa in new[] { true, false })
		{
			var grid = CoverageGrid.Rasterize(polygon, Box, aa, 0.5f);
			Assert.Equal(255, grid[10, 10]);
			Assert.Equal(4 * 255, grid.Values.Sum(v => (int)v));
		}
	}

	[Fact]
	public void HugeCoordinatesAreClippedNotOverflowed()
	{
		var polygon = Shapes.Of(FillRule.NonZero, Shapes.Pts(-3e38f, 8, 3e38f, 8.5f, 3e38f, 1e38f, -3e38f, 3e38f));
		foreach (bool aa in new[] { true, false })
		{
			var grid = CoverageGrid.Rasterize(polygon, Box, aa, 0.5f);
			Assert.Equal(0, grid[5, 2]);
			Assert.Equal(255, grid[5, 12]);
		}
	}

	[Fact]
	public void ThousandsOfContoursAccumulate()
	{
		var polygon = new Polygon(FillRule.NonZero);
		for (int i = 0; i < 4096; i++)
		{
			int x = i % 64, y = i / 64;
			polygon.Contours.Add(Shapes.Rect(x + 0.25f, y + 0.25f, 0.5f, 0.5f));
		}

		var bounds = new Rectangle(0, 0, 64, 64);
		var aa = CoverageGrid.Rasterize(polygon, bounds, true, 0.5f);
		Assert.All(aa.Values, v => Assert.Equal(64, v));
		var aliased = CoverageGrid.Rasterize(polygon, bounds, false, 0.5f);
		Assert.All(aliased.Values, v => Assert.Equal(255, v));
	}

	[Fact]
	public void TallShapesCrossManyBands()
	{
		var bounds = new Rectangle(0, 0, 8, 300);
		PointF[] tri = Shapes.Pts(0.5f, 0.25f, 7.5f, 150.7f, 1.2f, 299.9f);
		var grid = CoverageGrid.Rasterize(Shapes.Of(FillRule.NonZero, tri), bounds, true, 0.5f);
		AssertMatchesExactArea(grid, tri, 0.5, 1);
	}

	[Fact]
	public void RandomConvexPolygonsMatchExactArea()
	{
		var random = new Random(1234);
		var bounds = new Rectangle(0, 0, 24, 24);
		for (int iteration = 0; iteration < 200; iteration++)
		{
			// Random convex polygon: points on a circle at sorted random angles.
			int n = random.Next(3, 9);
			double cx = (random.NextDouble() * 30) - 3, cy = (random.NextDouble() * 30) - 3, r = (random.NextDouble() * 15) + 0.2;
			double[] angles = Enumerable.Range(0, n).Select(_ => random.NextDouble() * 2 * Math.PI).OrderBy(a => a).ToArray();
			PointF[] pts = angles.Select(a => new PointF((float)(cx + (r * Math.Cos(a))), (float)(cy + (r * Math.Sin(a))))).ToArray();
			float center = (iteration & 1) == 0 ? 0f : 0.5f;
			var grid = CoverageGrid.Rasterize(Shapes.Of(FillRule.NonZero, pts), bounds, true, center);
			AssertMatchesExactArea(grid, pts, center, 1);
		}
	}

	[Fact]
	public void DenseBandsMatchSparseBands()
	{
		var random = new Random(55);
		for (int iteration = 0; iteration < 40; iteration++)
		{
			// Scribbles: many long crossing edges, so bands switch to dense accumulation.
			var pts = new PointF[random.Next(20, 200)];
			for (int i = 0; i < pts.Length; i++)
			{
				pts[i] = new PointF((float)((random.NextDouble() * 140) - 10), (float)((random.NextDouble() * 110) - 10));
			}

			var polygon = Shapes.Of((iteration & 1) == 0 ? FillRule.NonZero : FillRule.EvenOdd, pts);
			var bounds = new Rectangle(0, 0, 120, 90);
			bool aa = (iteration & 2) == 0;
			var dense = new CoverageGrid(bounds);
			new Rasterizer().Rasterize(polygon, bounds, aa, 0.5f, ref dense);
			var sparse = new CoverageGrid(bounds);
			new Rasterizer { DisableDenseBands = true }.Rasterize(polygon, bounds, aa, 0.5f, ref sparse);
			for (int i = 0; i < dense.Values.Length; i++)
			{
				Assert.InRange(dense.Values[i] - sparse.Values[i], -1, 1);
			}
		}
	}

	internal static void AssertMatchesExactArea(CoverageGrid grid, PointF[] contour, double center, int tolerance)
	{
		Rectangle b = grid.Bounds;
		for (int y = b.Top; y < b.Bottom; y++)
		{
			for (int x = b.Left; x < b.Right; x++)
			{
				double expected = RasterReference.PixelArea(contour, x, y, center) * 255;
				int actual = grid[x, y];
				if (Math.Abs(actual - expected) > tolerance + 0.5 + 1e-6)
				{
					Assert.Fail($"pixel ({x},{y}): expected {expected:F3}, got {actual} (centre {center})");
				}
			}
		}
	}

	internal static void AssertMatchesSampling(CoverageGrid grid, Polygon polygon, double center)
	{
		Rectangle b = grid.Bounds;
		for (int y = b.Top; y < b.Bottom; y++)
		{
			for (int x = b.Left; x < b.Right; x++)
			{
				bool expected = RasterReference.Inside(polygon, x, y, center);
				if ((grid[x, y] == 255) != expected || (grid[x, y] != 0 && grid[x, y] != 255))
				{
					Assert.Fail($"pixel ({x},{y}): expected {(expected ? "inside" : "outside")}, got {grid[x, y]} (centre {center})");
				}
			}
		}
	}
}
