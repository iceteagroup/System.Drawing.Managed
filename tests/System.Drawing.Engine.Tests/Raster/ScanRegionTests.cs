// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Raster;
using Xunit;

namespace System.Drawing.Engine.Tests.Raster;

public class ScanRegionTests
{
	// Brute-force grid: [-8, 40) in both directions.
	private const int GridMin = -8;
	private const int GridSize = 48;

	[Fact]
	public void EmptyAndInfinite()
	{
		Assert.True(ScanRegion.Empty.IsEmpty);
		Assert.False(ScanRegion.Empty.IsInfinite);
		Assert.Equal(Rectangle.Empty, ScanRegion.Empty.GetBounds());
		Assert.Empty(ScanRegion.Empty.GetRegionScans());
		Assert.True(ScanRegion.Infinite.IsInfinite);
		Assert.Equal(new Rectangle(-4194304, -4194304, 8388608, 8388608), ScanRegion.Infinite.GetBounds());
		Assert.True(ScanRegion.FromRectangle(new Rectangle(int.MinValue / 2, int.MinValue / 2, int.MaxValue, int.MaxValue)).IsInfinite);
		Assert.True(ScanRegion.FromRectangle(new RectangleF(-1e30f, -1e30f, 2e30f, 2e30f), 0).IsInfinite);
		Assert.True(ScanRegion.FromRectangle(new Rectangle(5, 5, 0, 3)).IsEmpty);
		Assert.True(ScanRegion.FromRectangle(new Rectangle(5, 5, -2, 3)).IsEmpty);
		Assert.True(ScanRegion.FromRectangle(new RectangleF(float.NaN, 0, 3, 3), 0).IsEmpty);

		var r = ScanRegion.FromRectangle(new Rectangle(1, 2, 3, 4));
		Assert.True(ScanRegion.Infinite.Exclude(r).Union(r).IsInfinite);
		Assert.Equal(r, ScanRegion.Infinite.Intersect(r));
		Assert.True(ScanRegion.Infinite.Translate(10, 10).IsInfinite);
		Assert.Equal(r, r.Complement(ScanRegion.Infinite).Complement(ScanRegion.Infinite));
		Assert.True(r.Xor(r).IsEmpty);
		Assert.True(r.IsVisible(1, 2));
		Assert.False(r.IsVisible(4, 2));
		Assert.False(r.IsVisible(1, 6));
	}

	[Fact]
	public void CombineModeSemanticsFollowGdiPlus()
	{
		var a = ScanRegion.FromRectangle(new Rectangle(0, 0, 10, 10));
		var b = ScanRegion.FromRectangle(new Rectangle(5, 5, 10, 10));
		Assert.Equal(b, a.Combine(b, CombineMode.Replace));
		Assert.True(a.Exclude(b).IsVisible(1, 1));
		Assert.False(a.Exclude(b).IsVisible(12, 12));
		Assert.False(a.Complement(b).IsVisible(1, 1)); // complement: b minus a
		Assert.True(a.Complement(b).IsVisible(12, 12));
		Assert.False(a.Complement(b).IsVisible(7, 7));
		Assert.Throws<ArgumentOutOfRangeException>(() => a.Combine(b, (CombineMode)17));
	}

	[Fact]
	public void RegionScansAreInGdiPlusOrderAndCoalesced()
	{
		// Two overlapping rectangles: three bands; the middle band merges into one interval.
		var region = ScanRegion.FromRectangle(new Rectangle(0, 0, 10, 10)).Union(ScanRegion.FromRectangle(new Rectangle(5, 5, 10, 10)));
		Assert.Equal(
			new[] { new Rectangle(0, 0, 10, 5), new Rectangle(0, 5, 15, 5), new Rectangle(5, 10, 10, 5) },
			region.GetRegionScans());

		// Side-by-side rectangles merge into one rectangle; stacked identical ones coalesce.
		var row = ScanRegion.FromRectangles(new[] { new Rectangle(0, 0, 5, 5), new Rectangle(5, 0, 5, 5), new Rectangle(0, 5, 10, 3) });
		Assert.Equal(new[] { new Rectangle(0, 0, 10, 8) }, row.GetRegionScans());
		Assert.True(row.IsRectangle);

		// A hole: four scans around it.
		var frame = ScanRegion.FromRectangle(new Rectangle(0, 0, 9, 9)).Exclude(ScanRegion.FromRectangle(new Rectangle(3, 3, 3, 3)));
		Assert.Equal(
			new[] { new Rectangle(0, 0, 9, 3), new Rectangle(0, 3, 3, 3), new Rectangle(6, 3, 3, 3), new Rectangle(0, 6, 9, 3) },
			frame.GetRegionScans());
	}

	[Fact]
	public void RandomRectangleSetsMatchBruteForce()
	{
		var random = new Random(2024);
		for (int iteration = 0; iteration < 300; iteration++)
		{
			Rectangle[] ra = RandomRects(random), rb = RandomRects(random);
			ScanRegion a = ScanRegion.FromRectangles(ra), b = ScanRegion.FromRectangles(rb);
			bool[,] ga = Grid(ra), gb = Grid(rb);
			AssertMatches(ga, a);
			AssertMatches(gb, b);

			AssertMatches(Op(ga, gb, (x, y) => x && y), a.Intersect(b));
			AssertMatches(Op(ga, gb, (x, y) => x || y), a.Union(b));
			AssertMatches(Op(ga, gb, (x, y) => x != y), a.Xor(b));
			AssertMatches(Op(ga, gb, (x, y) => x && !y), a.Exclude(b));
			AssertMatches(Op(ga, gb, (x, y) => y && !x), a.Complement(b));

			// Canonical form: equal sets are equal regions however they were built.
			Assert.Equal(ScanRegion.FromRectangles(ra.Concat(rb)), a.Union(b));
			Assert.Equal(a.Union(b).Exclude(a.Intersect(b)), a.Xor(b));
			Assert.Equal(a.Union(b).GetHashCode(), b.Union(a).GetHashCode());
			Assert.Equal(a.Intersect(b), b.Intersect(a));
			Assert.Equal(a, a.Union(a.Intersect(b)));

			int dx = random.Next(-5, 6), dy = random.Next(-5, 6);
			ScanRegion moved = a.Translate(dx, dy);
			AssertMatches(Shift(ga, dx, dy), moved);
			Assert.Equal(a, moved.Translate(-dx, -dy));

			// Visibility of random rectangles.
			for (int k = 0; k < 10; k++)
			{
				var probe = new Rectangle(random.Next(-8, 32), random.Next(-8, 32), random.Next(0, 8), random.Next(0, 8));
				bool expected = false;
				for (int y = probe.Top; y < probe.Bottom && !expected; y++)
				{
					for (int x = probe.Left; x < probe.Right && !expected; x++)
					{
						expected = ga[x - GridMin, y - GridMin];
					}
				}

				Assert.Equal(expected, a.IsVisible(probe));
			}
		}
	}

	[Fact]
	public void RandomPolygonsMatchAliasedSampling()
	{
		var random = new Random(77);
		for (int iteration = 0; iteration < 200; iteration++)
		{
			var polygon = new Polygon((iteration & 1) == 0 ? FillRule.NonZero : FillRule.EvenOdd);
			int contours = random.Next(1, 4);
			for (int c = 0; c < contours; c++)
			{
				int n = random.Next(3, 10);
				var pts = new PointF[n];
				for (int i = 0; i < n; i++)
				{
					pts[i] = (iteration & 4) == 0
						? new PointF(random.Next(-10, 80) * 0.5f, random.Next(-10, 80) * 0.5f)
						: new PointF((float)((random.NextDouble() * 44) - 6), (float)((random.NextDouble() * 44) - 6));
				}

				polygon.Contours.Add(pts);
			}

			float center = (iteration & 2) == 0 ? 0f : 0.5f;
			ScanRegion region = ScanRegion.FromPolygon(polygon, center);
			var grid = new bool[GridSize, GridSize];
			for (int y = 0; y < GridSize; y++)
			{
				for (int x = 0; x < GridSize; x++)
				{
					grid[x, y] = RasterReference.Inside(polygon, x + GridMin, y + GridMin, center);
				}
			}

			AssertMatches(grid, region);

			// Boolean ops between polygon regions and rectangle regions stay exact.
			Rectangle[] rects = RandomRects(random);
			ScanRegion r = ScanRegion.FromRectangles(rects);
			AssertMatches(Op(grid, Grid(rects), (x, y) => x != y), region.Xor(r));
			AssertMatches(Op(grid, Grid(rects), (x, y) => x && !y), region.Exclude(r));
		}
	}

	[Fact]
	public void RectangleFFollowsPixelCentreRule()
	{
		Assert.Equal(new Rectangle(1, 1, 10, 10), ScanRegion.FromRectangle(new RectangleF(0.5f, 0.5f, 10, 10), 0).GetBounds());
		Assert.Equal(new Rectangle(0, 0, 10, 10), ScanRegion.FromRectangle(new RectangleF(0.5f, 0.5f, 10, 10), 0.5f).GetBounds());
		Assert.Equal(new Rectangle(0, 0, 10, 10), ScanRegion.FromRectangle(new RectangleF(0, 0, 10, 10), 0).GetBounds());
		Assert.True(ScanRegion.FromRectangle(new RectangleF(0.1f, 0.1f, 0.4f, 0.4f), 0).IsEmpty);

		// The rectangle shortcut and the general polygon path agree.
		var random = new Random(8);
		for (int i = 0; i < 200; i++)
		{
			var rect = new RectangleF(random.Next(-20, 20) * 0.25f, random.Next(-20, 20) * 0.25f, random.Next(1, 40) * 0.25f, random.Next(1, 40) * 0.25f);
			float center = (i & 1) * 0.5f;
			ScanRegion fast = ScanRegion.FromRectangle(rect, center);
			PointF[] pts = Shapes.Rect(rect.X, rect.Y, rect.Width, rect.Height);
			var general = ScanRegion.FromPolygon(Shapes.Of(FillRule.NonZero, pts, Shapes.Pts(-100, -100, -99, -100, -98, -100)), center);
			Assert.Equal(fast, general);
		}
	}

	[Fact]
	public void FindBandWithHint()
	{
		ScanRegion region = ScanRegion.FromRectangles(new[] { new Rectangle(0, 0, 2, 2), new Rectangle(0, 5, 2, 2), new Rectangle(4, 6, 2, 4) });
		int hint = 0;
		for (int y = -2; y < 12; y++)
		{
			Assert.Equal(region.FindBand(y), region.FindBand(y, ref hint));
		}

		hint = 0;
		Assert.Equal(region.FindBand(8), region.FindBand(8, ref hint));
		Assert.Equal(region.FindBand(1), region.FindBand(1, ref hint)); // going backwards resets
	}

	[Fact]
	public void OperandsInSeparateRowsMatchBruteForce()
	{
		// Bands of one operand above, below and between the bands of the other one are copied without being
		// combined: the result must be the same set, in canonical form.
		var random = new Random(77);
		for (int iteration = 0; iteration < 400; iteration++)
		{
			Rectangle[] ra = StripRects(random, iteration % 2), rb = StripRects(random, (iteration / 2) % 2);
			ScanRegion a = ScanRegion.FromRectangles(ra), b = ScanRegion.FromRectangles(rb);
			bool[,] ga = Grid(ra), gb = Grid(rb);
			AssertMatches(ga, a);
			AssertMatches(gb, b);
			AssertCanonical(a);
			AssertCanonical(b);
			(ScanRegion Result, Func<bool, bool, bool> Op)[] cases =
			[
				(a.Intersect(b), (x, y) => x && y),
				(a.Union(b), (x, y) => x || y),
				(a.Xor(b), (x, y) => x != y),
				(a.Exclude(b), (x, y) => x && !y),
				(a.Complement(b), (x, y) => y && !x),
			];
			foreach ((ScanRegion result, Func<bool, bool, bool> op) in cases)
			{
				AssertMatches(Op(ga, gb, op), result);
				AssertCanonical(result);
			}

			Assert.Equal(a.Union(b), b.Union(a));
			Assert.Equal(a.Xor(b), b.Xor(a));
			Assert.Equal(a.Exclude(b), b.Complement(a));
		}
	}

	private static Rectangle[] StripRects(Random random, int phase)
	{
		// Rectangles confined to horizontal strips four rows high, every other strip (the phase picks which), with
		// repeated columns so that bands meeting at a strip boundary are sometimes identical.
		int n = random.Next(0, 9);
		var rects = new Rectangle[n];
		for (int i = 0; i < n; i++)
		{
			int strip = (random.Next(0, 4) * 2) + (random.Next(0, 5) == 0 ? 1 - phase : phase);
			int top = (strip * 4) - 3 + random.Next(0, 3);
			int height = random.Next(1, (strip * 4) + 1 - top + 1);
			rects[i] = new Rectangle(random.Next(0, 3) * 6, top, random.Next(1, 4) * 5, height);
		}

		return rects;
	}

	private static void AssertCanonical(ScanRegion region)
	{
		for (int band = 0; band < region.BandCount; band++)
		{
			Assert.True(region.BandTop(band) < region.BandBottom(band));
			ReadOnlySpan<int> intervals = region.Intervals(band);
			Assert.True(intervals.Length >= 2 && intervals.Length % 2 == 0);
			for (int i = 1; i < intervals.Length; i++)
			{
				Assert.True(intervals[i - 1] < intervals[i], "intervals are sorted, disjoint and do not touch");
			}

			if (band > 0)
			{
				Assert.True(region.BandBottom(band - 1) <= region.BandTop(band));
				Assert.False(
					region.BandBottom(band - 1) == region.BandTop(band) && region.Intervals(band - 1).SequenceEqual(intervals),
					"identical adjacent bands are merged");
			}
		}
	}

	private static Rectangle[] RandomRects(Random random)
	{
		int n = random.Next(0, 7);
		var rects = new Rectangle[n];
		for (int i = 0; i < n; i++)
		{
			rects[i] = new Rectangle(random.Next(-3, 24), random.Next(-3, 24), random.Next(-1, 12), random.Next(-1, 12));
		}

		return rects;
	}

	private static bool[,] Grid(Rectangle[] rects)
	{
		var g = new bool[GridSize, GridSize];
		foreach (Rectangle r in rects)
		{
			for (int y = Math.Max(r.Top, GridMin); y < Math.Min(r.Bottom, GridMin + GridSize); y++)
			{
				for (int x = Math.Max(r.Left, GridMin); x < Math.Min(r.Right, GridMin + GridSize); x++)
				{
					g[x - GridMin, y - GridMin] = true;
				}
			}
		}

		return g;
	}

	private static bool[,] Op(bool[,] a, bool[,] b, Func<bool, bool, bool> op)
	{
		var g = new bool[GridSize, GridSize];
		for (int y = 0; y < GridSize; y++)
		{
			for (int x = 0; x < GridSize; x++)
			{
				g[x, y] = op(a[x, y], b[x, y]);
			}
		}

		return g;
	}

	private static bool[,] Shift(bool[,] a, int dx, int dy)
	{
		var g = new bool[GridSize, GridSize];
		for (int y = 0; y < GridSize; y++)
		{
			for (int x = 0; x < GridSize; x++)
			{
				int sx = x - dx, sy = y - dy;
				g[x, y] = sx >= 0 && sy >= 0 && sx < GridSize && sy < GridSize && a[sx, sy];
			}
		}

		return g;
	}

	private static void AssertMatches(bool[,] grid, ScanRegion region)
	{
		// Everything in the region must lie inside the grid area for the comparison to be complete.
		Rectangle bounds = region.GetBounds();
		if (!region.IsEmpty)
		{
			Assert.True(new Rectangle(GridMin, GridMin, GridSize, GridSize).Contains(bounds), $"bounds {bounds}");
		}

		int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue, maxY = int.MinValue;
		for (int y = 0; y < GridSize; y++)
		{
			for (int x = 0; x < GridSize; x++)
			{
				bool visible = region.IsVisible(x + GridMin, y + GridMin);
				if (grid[x, y] != visible)
				{
					Assert.Fail($"pixel ({x + GridMin},{y + GridMin}): expected {grid[x, y]}");
				}

				if (visible)
				{
					minX = Math.Min(minX, x + GridMin);
					minY = Math.Min(minY, y + GridMin);
					maxX = Math.Max(maxX, x + GridMin + 1);
					maxY = Math.Max(maxY, y + GridMin + 1);
				}
			}
		}

		Assert.Equal(region.IsEmpty, minX == int.MaxValue);
		if (!region.IsEmpty)
		{
			Assert.Equal(Rectangle.FromLTRB(minX, minY, maxX, maxY), bounds);
		}

		// Scans: ordered, disjoint, covering exactly the region.
		Rectangle[] scans = region.GetRegionScans();
		var covered = new bool[GridSize, GridSize];
		for (int i = 0; i < scans.Length; i++)
		{
			Rectangle s = scans[i];
			Assert.True(s.Width > 0 && s.Height > 0);
			if (i > 0)
			{
				Rectangle p = scans[i - 1];
				Assert.True(p.Top < s.Top ? p.Bottom <= s.Top : p.Top == s.Top && p.Bottom == s.Bottom && p.Right < s.Left, "scan order");
			}

			for (int y = s.Top; y < s.Bottom; y++)
			{
				for (int x = s.Left; x < s.Right; x++)
				{
					Assert.False(covered[x - GridMin, y - GridMin], "overlapping scans");
					covered[x - GridMin, y - GridMin] = true;
				}
			}
		}

		for (int y = 0; y < GridSize; y++)
		{
			for (int x = 0; x < GridSize; x++)
			{
				Assert.Equal(grid[x, y], covered[x, y]);
			}
		}
	}
}
