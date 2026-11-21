// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using Xunit;

namespace System.Drawing.Engine.Tests.Raster;

/// <summary>Randomized robustness tests: extreme and malformed geometry never throws, hangs or writes out of bounds.</summary>
public class RasterRobustnessTests
{
	private static readonly float[] Extremes =
	{
		0f, -0f, 0.5f, -0.5f, 1e-30f, -1e-30f, 1e-7f, 3.4e38f, -3.4e38f, float.MaxValue, float.MinValue, float.Epsilon,
		float.NaN, float.PositiveInfinity, float.NegativeInfinity, 8388608f, -8388608f, 8388607.5f, 4194304f, -4194304f,
		16777216f, 65536f, -65536f, 1e9f, -1e9f, 31.999998f, 32.000004f,
	};

	[Fact]
	public void RandomExtremePolygonsNeverThrow()
	{
		var random = new Random(31337);
		var rasterizer = new Rasterizer();
		var stopwatch = Stopwatch.StartNew();
		for (int iteration = 0; iteration < 3000; iteration++)
		{
			Polygon polygon = RandomPolygon(random);
			var bounds = new Rectangle(random.Next(-50, 50), random.Next(-50, 50), random.Next(0, 80), random.Next(0, 80));
			var grid = new CoverageGrid(bounds);
			rasterizer.Rasterize(polygon, bounds, (iteration & 1) == 0, (iteration & 2) == 0 ? 0f : 0.5f, ref grid);
		}

		Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(30), $"took {stopwatch.Elapsed}");
	}

	[Fact]
	public void RandomExtremePolygonsCompositeRegionsAndMasksNeverThrow()
	{
		var random = new Random(4242);
		PixelLayout[] layouts = { PixelLayout.Format32bppPArgb, PixelLayout.Format32bppArgb, PixelLayout.Format32bppRgb, PixelLayout.Format24bppRgb };
		var deviceBounds = new Rectangle(0, 0, 40, 30);
		for (int iteration = 0; iteration < 600; iteration++)
		{
			var buffer = new PixelBuffer(40, 30, layouts[iteration % 4]);
			var compositor = new Compositor(buffer)
			{
				CompositingMode = (CompositingMode)(iteration & 1),
				CompositingQuality = (CompositingQuality)random.Next(-1, 5),
			};
			Polygon clipShape = RandomPolygon(random);
			Polygon shape = RandomPolygon(random);
			float center = random.Next(2) * 0.5f;

			// Regions are built inside the device bounds (see ScanRegion.FromPolygon) to keep the cost bounded.
			ScanRegion region = ScanRegion.FromPolygon(clipShape, center, bounds: deviceBounds);
			Assert.True(region.IsEmpty || deviceBounds.Contains(region.GetBounds()));
			compositor.Clip = (iteration % 3) switch
			{
				0 => null,
				1 => new RasterClip(region),
				_ => RasterClip.FromPolygon(clipShape, center, antialias: true, deviceBounds: deviceBounds),
			};
			compositor.FillPolygon(shape, (uint)random.NextInt64(0, 1L << 32), (iteration & 2) == 0, center);
			compositor.FillPolygon(shape, new CompositorTests.ConstantPaint(PixelMath.Premultiply((uint)random.NextInt64(0, 1L << 32))), (iteration & 4) == 0, center);
			compositor.FillRectangle(new Rectangle(random.Next(int.MinValue / 2, 10), random.Next(-10, 10), random.Next(0, int.MaxValue), random.Next(0, 50)), 0x80FF00FF);
			_ = region.Xor(ScanRegion.FromRectangle(new Rectangle(random.Next(-5, 40), random.Next(-5, 30), random.Next(0, 20), random.Next(0, 20)))).GetRegionScans();
		}
	}

	[Fact]
	public void UnboundedRegionFromHugePolygonFinishes()
	{
		// A polygon spanning the whole (infinite) region range: about 8.4 million rows of two crossings.
		var polygon = Shapes.Of(FillRule.NonZero, Shapes.Pts(-1e30f, -1e30f, 1e30f, -1e30f, 1e30f, 1e30f));
		var stopwatch = Stopwatch.StartNew();
		ScanRegion region = ScanRegion.FromPolygon(polygon, 0f);
		Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(20), $"took {stopwatch.Elapsed}");
		Assert.True(region.IsVisible(100, -100));
		Assert.False(region.IsVisible(-100, 100));
	}

	[Fact]
	public void InvalidArgumentsThrowArgumentExceptions()
	{
		var rasterizer = new Rasterizer();
		var grid = new CoverageGrid(new Rectangle(0, 0, 1, 1));
		Polygon p = Shapes.Of(FillRule.NonZero, Shapes.Rect(0, 0, 1, 1));
		Assert.Throws<ArgumentOutOfRangeException>(() => rasterizer.Rasterize(p, new Rectangle(0, 0, 1, 1), true, float.NaN, ref grid));
		Assert.Throws<ArgumentNullException>(() => rasterizer.Rasterize((Polygon)null!, new Rectangle(0, 0, 1, 1), true, 0, ref grid));

		// Null and short contours are skipped.
		var withNull = new Polygon();
		withNull.Contours.Add(null!);
		withNull.Contours.Add(Array.Empty<PointF>());
		withNull.Contours.Add(new[] { new PointF(0, 0) });
		rasterizer.Rasterize(withNull, new Rectangle(0, 0, 1, 1), true, 0, ref grid);
		Assert.Equal(0, grid.Calls);
	}

	private static Polygon RandomPolygon(Random random)
	{
		var polygon = new Polygon(random.Next(2) == 0 ? FillRule.NonZero : FillRule.EvenOdd);
		int contours = random.Next(0, 5);
		for (int c = 0; c < contours; c++)
		{
			int n = random.Next(0, 12);
			var pts = new PointF[n];
			for (int i = 0; i < n; i++)
			{
				pts[i] = new PointF(RandomCoordinate(random), RandomCoordinate(random));
			}

			polygon.Contours.Add(pts);
		}

		return polygon;
	}

	private static float RandomCoordinate(Random random)
	{
		return random.Next(4) switch
		{
			0 => Extremes[random.Next(Extremes.Length)],
			1 => (float)((random.NextDouble() * 120) - 40),
			2 => random.Next(-40, 80) * 0.5f,
			_ => (float)((random.NextDouble() - 0.5) * Math.Pow(10, random.Next(0, 39))),
		};
	}
}
