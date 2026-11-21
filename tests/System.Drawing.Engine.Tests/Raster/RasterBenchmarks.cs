// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Raster;

/// <summary>
/// Stopwatch micro benchmarks (each well under a second). Numbers are printed to the test output; meaningful only
/// in Release: <c>dotnet test tests/System.Drawing.Engine.Tests -c Release --filter Category=Benchmark
/// --logger "console;verbosity=detailed"</c>.
/// </summary>
[Trait("Category", "Benchmark")]
public class RasterBenchmarks
{
	private readonly ITestOutputHelper output;

	public RasterBenchmarks(ITestOutputHelper output)
	{
		this.output = output;
	}

	[Theory]
	[InlineData((int)PixelLayout.Format32bppPArgb)]
	[InlineData((int)PixelLayout.Format32bppArgb)]
	[InlineData((int)PixelLayout.Format24bppRgb)]
	public void SolidRectangle800x600(int layout)
	{
		var buffer = new PixelBuffer(800, 600, (PixelLayout)layout);
		var compositor = new Compositor(buffer);
		Polygon rect = Shapes.Of(FillRule.NonZero, Shapes.Rect(0, 0, 800, 600));
		double aliased = this.Measure($"solid rect 800x600 aliased ({(PixelLayout)layout})", () => compositor.FillPolygon(rect, 0xFF336699, false, 0f), target: 0.5);
		this.Measure($"solid rect 800x600 antialiased, half offset ({(PixelLayout)layout})", () => compositor.FillPolygon(rect, 0xFF336699, true, 0.5f));
		Assert.Equal(0xFF336699u, CompositorTests.ReadArgb(buffer, 799, 599));

		// Generous bound so Debug builds and a loaded machine pass; the Release target is < 1 ms.
		Assert.True(aliased < 50, $"{aliased} ms");
	}

	[Fact]
	public void TranslucentRectangle800x600()
	{
		var buffer = new PixelBuffer(800, 600, PixelLayout.Format32bppPArgb);
		var compositor = new Compositor(buffer);
		Polygon rect = Shapes.Of(FillRule.NonZero, Shapes.Rect(0, 0, 800, 600));
		this.Measure("translucent solid rect 800x600 (PArgb)", () => compositor.FillPolygon(rect, 0x80336699, false, 0f));
		this.Measure("translucent paint rect 800x600 (PArgb)", () => compositor.FillPolygon(rect, new CompositorTests.ConstantPaint(0x80406080), false, 0f));
		compositor.CompositingQuality = CompositingQuality.GammaCorrected;
		this.Measure("translucent solid rect 800x600 gamma corrected (PArgb)", () => compositor.FillPolygon(rect, 0x80336699, false, 0f), 3);
	}

	[Fact]
	public void AntialiasedCircleRadius250()
	{
		var buffer = new PixelBuffer(600, 600, PixelLayout.Format32bppPArgb);
		var compositor = new Compositor(buffer);
		Polygon circle = Shapes.Of(FillRule.NonZero, Shapes.Circle(300, 300, 250, 360));
		double opaque = this.Measure("AA circle r=250 opaque (PArgb)", () => compositor.FillPolygon(circle, 0xFF336699, true, 0.5f), target: 1.5);
		this.Measure("AA circle r=250 translucent (PArgb)", () => compositor.FillPolygon(circle, 0x80336699, true, 0.5f));
		var argb = new Compositor(new PixelBuffer(600, 600, PixelLayout.Format32bppArgb));
		this.Measure("AA circle r=250 opaque (Argb)", () => argb.FillPolygon(circle, 0xFF336699, true, 0.5f));
		var sink = new NullSink();
		var rasterizer = new Rasterizer();
		this.Measure("AA circle r=250 coverage only", () => rasterizer.Rasterize(circle, new Rectangle(0, 0, 600, 600), true, 0.5f, ref sink));
		Assert.True(opaque < 100, $"{opaque} ms");
	}

	[Fact]
	public void ManySmallShapes()
	{
		// Text-like workload: 2000 small antialiased contours.
		var polygon = new Polygon(FillRule.NonZero);
		var random = new Random(1);
		for (int i = 0; i < 2000; i++)
		{
			polygon.Contours.Add(Shapes.Circle(random.Next(10, 790), random.Next(10, 590), 5.5f, 12));
		}

		var compositor = new Compositor(new PixelBuffer(800, 600, PixelLayout.Format32bppPArgb));
		this.Measure("2000 AA dots r=5.5", () => compositor.FillPolygon(polygon, 0xFF000000, true, 0.5f));
	}

	[Fact]
	public void SmallTranslucentPolygons1500()
	{
		// 1,500 separate fills of small antialiased polygons (3-7 vertices, radius 3-14 px), translucent.
		var random = new Random(15);
		var polygons = new Polygon[1500];
		var colors = new uint[1500];
		for (int i = 0; i < polygons.Length; i++)
		{
			int n = random.Next(3, 8);
			float r = (float)(3 + (random.NextDouble() * 11)), cx = random.Next(15, 785), cy = random.Next(15, 585);
			double phase = random.NextDouble() * Math.PI;
			var pts = new PointF[n];
			for (int k = 0; k < n; k++)
			{
				double a = phase + (2 * Math.PI * k / n);
				pts[k] = new PointF((float)(cx + (r * Math.Cos(a))), (float)(cy + (r * Math.Sin(a))));
			}

			polygons[i] = Shapes.Of(FillRule.NonZero, pts);
			colors[i] = 0x80000000u | (uint)random.Next(0, 1 << 24);
		}

		var compositor = new Compositor(new PixelBuffer(800, 600, PixelLayout.Format32bppPArgb));
		this.Measure("1500 small translucent AA polygons (separate fills)", () =>
		{
			for (int i = 0; i < polygons.Length; i++)
			{
				compositor.FillPolygon(polygons[i], colors[i], true, 0.5f);
			}
		}, target: 3);
	}

	[Fact]
	public void StrokedPolyline10000()
	{
		// The outline a stroker produces for a 10,000-segment polyline of width 2 (left side forward, right side back;
		// one non-zero contour of 20,000 points zig-zagging over the canvas).
		var random = new Random(16);
		var line = new PointF[10001];
		for (int i = 0; i < line.Length; i++)
		{
			line[i] = new PointF(random.Next(0, 800), random.Next(0, 600));
		}

		var outline = new PointF[line.Length * 2];
		for (int i = 0; i < line.Length; i++)
		{
			PointF a = line[Math.Max(0, i - 1)], b = line[Math.Min(line.Length - 1, i + 1)];
			float dx = b.X - a.X, dy = b.Y - a.Y, len = MathF.Max(1e-3f, MathF.Sqrt((dx * dx) + (dy * dy)));
			float nx = -dy / len, ny = dx / len;
			outline[i] = new PointF(line[i].X + nx, line[i].Y + ny);
			outline[outline.Length - 1 - i] = new PointF(line[i].X - nx, line[i].Y - ny);
		}

		Polygon polygon = Shapes.Of(FillRule.NonZero, outline);
		var compositor = new Compositor(new PixelBuffer(800, 600, PixelLayout.Format32bppPArgb));
		this.Measure("stroked 10,000-segment polyline (random, long segments), AA", () => compositor.FillPolygon(polygon, 0xFF000000, true, 0.5f), 5, target: 5);

		// A more typical path: short segments (a 10,000-point curve).
		for (int i = 0; i < line.Length; i++)
		{
			double t = i / 10000.0;
			line[i] = new PointF((float)(400 + (350 * Math.Sin(t * 40))), (float)(300 + (250 * Math.Cos(t * 31))));
		}

		for (int i = 0; i < line.Length; i++)
		{
			PointF a = line[Math.Max(0, i - 1)], b = line[Math.Min(line.Length - 1, i + 1)];
			float dx = b.X - a.X, dy = b.Y - a.Y, len = MathF.Max(1e-3f, MathF.Sqrt((dx * dx) + (dy * dy)));
			float nx = -dy / len, ny = dx / len;
			outline[i] = new PointF(line[i].X + nx, line[i].Y + ny);
			outline[outline.Length - 1 - i] = new PointF(line[i].X - nx, line[i].Y - ny);
		}

		Polygon curve = Shapes.Of(FillRule.NonZero, outline);
		this.Measure("stroked 10,000-segment curve (short segments), AA", () => compositor.FillPolygon(curve, 0xFF000000, true, 0.5f), 10, target: 5);
	}

	[Fact]
	public void RectangleClipOverhead()
	{
		// Ten AA circles per measurement, clip and no clip interleaved, so machine load affects both alike.
		var compositor = new Compositor(new PixelBuffer(800, 600, PixelLayout.Format32bppPArgb));
		Polygon circle = Shapes.Of(FillRule.NonZero, Shapes.Circle(400, 300, 250, 360));
		var clip = new RasterClip(ScanRegion.FromRectangle(new Rectangle(10, 10, 780, 580)));
		void Fill()
		{
			for (int i = 0; i < 10; i++)
			{
				compositor.FillPolygon(circle, 0x80336699, true, 0.5f);
			}
		}

		double plain = double.MaxValue, clipped = double.MaxValue;
		for (int round = 0; round < 6; round++)
		{
			compositor.Clip = null;
			plain = Math.Min(plain, this.Measure("10 AA circles r=250 translucent, no clip", Fill, 5));
			compositor.Clip = clip;
			clipped = Math.Min(clipped, this.Measure("10 AA circles r=250 translucent, rectangle region clip", Fill, 5));
		}

		this.output.WriteLine($"clip overhead: {((clipped / plain) - 1) * 100:F1}% (target < 10%)");
	}

	[Fact]
	public void RegionOperations()
	{
		var random = new Random(2);
		Rectangle[] rects = Enumerable.Range(0, 1000).Select(_ => new Rectangle(random.Next(0, 1000), random.Next(0, 1000), random.Next(1, 100), random.Next(1, 100))).ToArray();
		ScanRegion region = ScanRegion.Empty;
		this.Measure("region union of 1000 rects", () => region = ScanRegion.FromRectangles(rects), 3);
		ScanRegion other = region.Translate(7, 13);
		this.Measure("region xor (1000-rect regions)", () => region.Xor(other), 5);
		Polygon star = Shapes.Of(FillRule.EvenOdd, Shapes.Pentagram(500, 500, 480));
		this.Measure("region from pentagram r=480", () => ScanRegion.FromPolygon(star, 0.5f), 5);
	}

	private double Measure(string name, Action action, int iterations = 20, double target = 0)
	{
		action();
		action();
		long allocated = GC.GetAllocatedBytesForCurrentThread();
		action();
		allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
		var times = new double[iterations];
		for (int i = 0; i < iterations; i++)
		{
			long start = Stopwatch.GetTimestamp();
			action();
			times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
		}

		Array.Sort(times);
		double median = times[iterations / 2];
		string goal = target > 0 ? $", target < {target} ms: {(times[0] < target ? "met" : "MISSED")}" : string.Empty;
		this.output.WriteLine($"{name}: min {times[0]:F3} ms, median {median:F3} ms, {allocated} bytes allocated{goal}");
		return times[0];
	}

	private struct NullSink : ICoverageSink
	{
		public void Span(int y, int x, ReadOnlySpan<byte> coverage)
		{
		}

		public void Run(int y, int x, int length, byte coverage)
		{
		}
	}
}
