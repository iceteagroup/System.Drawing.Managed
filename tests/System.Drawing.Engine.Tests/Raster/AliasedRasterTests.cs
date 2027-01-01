// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Raster;
using Xunit;

namespace System.Drawing.Engine.Tests.Raster;

public class AliasedRasterTests
{
	private static readonly Rectangle Box = new(-2, -2, 20, 20);

	[Theory]
	[InlineData(0f, 0f, 10f, 10f, 0f, 0, 0, 10, 10)]
	[InlineData(0f, 0f, 10f, 10f, 0.5f, 0, 0, 10, 10)]
	[InlineData(0.5f, 0.5f, 10f, 10f, 0f, 1, 1, 11, 11)]
	[InlineData(0.5f, 0.5f, 10f, 10f, 0.5f, 0, 0, 10, 10)]
	[InlineData(0.5f, 0.5f, 1f, 1f, 0f, 1, 1, 2, 2)]
	[InlineData(0.5f, 0.5f, 1f, 1f, 0.5f, 0, 0, 1, 1)]
	[InlineData(1.5f, 2.5f, 3f, 2f, 0f, 2, 3, 5, 5)]
	[InlineData(1.5f, 2.5f, 3f, 2f, 0.5f, 1, 2, 4, 4)]
	[InlineData(0.1f, 0.1f, 0.4f, 0.4f, 0f, 0, 0, 0, 0)]
	[InlineData(0.1f, 0.1f, 0.4f, 0.4f, 0.5f, 0, 0, 0, 0)]
	[InlineData(0.6f, 0.6f, 0.8f, 0.8f, 0f, 1, 1, 2, 2)]
	[InlineData(0.6f, 0.6f, 0.8f, 0.8f, 0.5f, 1, 1, 1, 1)]
	[InlineData(-0.5f, -0.5f, 1f, 1f, 0f, -0, -0, 1, 1)]
	[InlineData(-0.5f, -0.5f, 1f, 1f, 0.5f, -1, -1, 0, 0)]
	[InlineData(3f, 3f, 0f, 5f, 0f, 0, 0, 0, 0)]
	public void RectangleInclusionFollowsTopLeftRule(float x, float y, float w, float h, float center, int l, int t, int r, int b)
	{
		var grid = CoverageGrid.Rasterize(Shapes.Of(FillRule.NonZero, Shapes.Rect(x, y, w, h)), Box, false, center);
		for (int py = Box.Top; py < Box.Bottom; py++)
		{
			for (int px = Box.Left; px < Box.Right; px++)
			{
				bool expected = px >= l && px < r && py >= t && py < b;
				Assert.True(expected == (grid[px, py] == 255), $"pixel ({px},{py}) expected {expected}");
			}
		}
	}

	[Theory]
	[InlineData(0f)]
	[InlineData(0.5f)]
	public void DiagonalThroughPixelCentresExcludesRightEdges(float center)
	{
		// Right triangle (c,c), (c+8,c), (c,c+8): the hypotenuse passes exactly through pixel centres.
		PointF[] tri = Shapes.Pts(center, center, center + 8, center, center, center + 8);
		var grid = CoverageGrid.Rasterize(Shapes.Of(FillRule.NonZero, tri), Box, false, center);
		for (int y = 0; y < 8; y++)
		{
			for (int x = 0; x < 9; x++)
			{
				bool expected = x + y < 8;
				Assert.True(expected == (grid[x, y] == 255), $"pixel ({x},{y})");
			}
		}

		Assert.Equal(0, grid[0, 8]); // bottom vertex is excluded

		// The mirrored triangle: the hypotenuse is now a left edge, so centres on it are included.
		PointF[] mirrored = Shapes.Pts(center + 8, center, center + 8, center + 8, center, center + 8);
		var g2 = CoverageGrid.Rasterize(Shapes.Of(FillRule.NonZero, mirrored), Box, false, center);
		for (int y = 0; y < 9; y++)
		{
			for (int x = 0; x < 9; x++)
			{
				bool expected = y < 8 && x < 8 && x + y >= 8;
				Assert.True(expected == (g2[x, y] == 255), $"mirrored pixel ({x},{y})");
			}
		}
	}

	[Theory]
	[InlineData(0f)]
	[InlineData(0.5f)]
	public void AdjacentShapesShareEdgesWithoutGapsOrOverlap(float center)
	{
		// A square split along a diagonal and along a vertical line at a half coordinate: every pixel is covered
		// by exactly one part.
		PointF[] a = Shapes.Pts(1, 1, 13.5f, 1, 1, 13.5f);
		PointF[] b = Shapes.Pts(13.5f, 1, 13.5f, 13.5f, 1, 13.5f);
		var ga = CoverageGrid.Rasterize(Shapes.Of(FillRule.NonZero, a), Box, false, center);
		var gb = CoverageGrid.Rasterize(Shapes.Of(FillRule.NonZero, b), Box, false, center);
		var whole = CoverageGrid.Rasterize(Shapes.Of(FillRule.NonZero, Shapes.Rect(1, 1, 12.5f, 12.5f)), Box, false, center);
		for (int i = 0; i < whole.Values.Length; i++)
		{
			Assert.Equal(whole.Values[i] == 255 ? 1 : 0, (ga.Values[i] == 255 ? 1 : 0) + (gb.Values[i] == 255 ? 1 : 0));
		}
	}

	[Fact]
	public void RandomPolygonsWithHalfCoordinatesMatchPerPixelSampling()
	{
		var random = new Random(42);
		var bounds = new Rectangle(0, 0, 20, 20);
		for (int iteration = 0; iteration < 400; iteration++)
		{
			var polygon = new Polygon((iteration & 2) == 0 ? FillRule.NonZero : FillRule.EvenOdd);
			int contours = random.Next(1, 4);
			for (int c = 0; c < contours; c++)
			{
				int n = random.Next(3, 9);
				var pts = new PointF[n];
				for (int i = 0; i < n; i++)
				{
					// Half-unit grid (lots of exact ties) or arbitrary coordinates, sometimes outside the bounds.
					pts[i] = (iteration & 4) == 0
						? new PointF((random.Next(-6, 48) * 0.5f) - 1, (random.Next(-6, 48) * 0.5f) - 1)
						: new PointF((float)((random.NextDouble() * 28) - 4), (float)((random.NextDouble() * 28) - 4));
				}

				polygon.Contours.Add(pts);
			}

			float center = (iteration & 1) == 0 ? 0f : 0.5f;
			var grid = CoverageGrid.Rasterize(polygon, bounds, false, center);
			RasterizerTests.AssertMatchesSampling(grid, polygon, center);
		}
	}

	[Fact]
	public void AliasedOutputIsRunsOnly()
	{
		var sink = new RunCounter();
		new Rasterizer().Rasterize(Shapes.Of(FillRule.EvenOdd, Shapes.Pentagram(50, 50, 45)), new Rectangle(0, 0, 100, 100), false, 0.5f, ref sink);
		Assert.Equal(0, sink.Spans);
		Assert.True(sink.Runs > 0);
	}

	private struct RunCounter : ICoverageSink
	{
		public int Spans;
		public int Runs;

		public void Span(int y, int x, ReadOnlySpan<byte> coverage) => this.Spans++;

		public void Run(int y, int x, int length, byte coverage)
		{
			Assert.Equal(255, coverage);
			this.Runs++;
		}
	}

	/// <summary>A horizontal or vertical line is one rectangle with the pixels of the line.</summary>
	[Fact]
	public void AStraightHairlineIsARectangle()
	{
		var random = new Random(9);
		var bounds = new Rectangle(3, 2, 40, 30);
		float Next() => random.Next(3) switch { 0 => random.Next(-5, 50), 1 => random.Next(-10, 100) * 0.5f, _ => (float)(random.NextDouble() * 55) - 5 };
		for (int round = 0; round < 2000; round++)
		{
			float x = Next(), y = Next(), to = random.Next(10) == 0 ? (round % 2 == 0 ? x : y) : Next(), center = round % 3 == 0 ? 0.5f : 0;
			var lines = new Polylines();
			lines.BeginFigure();
			lines.Add(new PointF(x, y));
			lines.Add(round % 2 == 0 ? new PointF(to, y) : new PointF(x, to));
			lines.EndFigure(round % 5 == 0);
			var grid = new CoverageGrid(bounds);
			new HairlineRasterizer().Rasterize(lines, bounds, false, center, ref grid);
			Assert.True(HairlineRasterizer.TryGetRun(lines, bounds, center, out Rectangle run));
			for (int row = bounds.Top; row < bounds.Bottom; row++)
			{
				for (int column = bounds.Left; column < bounds.Right; column++)
				{
					Assert.Equal(run.Contains(column, row) ? 255 : 0, grid[column, row]);
				}
			}
		}
	}

	[Fact]
	public void OtherHairlinesAreNoRectangle()
	{
		foreach (PointF[] points in new PointF[][] { [new(1, 1), new(9, 2)], [new(1, 1), new(9, 1), new(9, 9)], [new(1, 1)], [new(1, 1), new(1, float.NaN)] })
		{
			var lines = new Polylines();
			lines.BeginFigure();
			foreach (PointF p in points)
			{
				lines.Add(p);
			}

			lines.EndFigure(false);
			Assert.False(HairlineRasterizer.TryGetRun(lines, new Rectangle(0, 0, 20, 20), 0, out _));
		}
	}
}
