// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.W2;

/// <summary>Micro benchmarks of the fill path used by Graphics (print numbers; under a second each).</summary>
public class RasterBenchmarks
{
	private readonly ITestOutputHelper output;

	public RasterBenchmarks(ITestOutputHelper output) => this.output = output;

	[Fact]
	[Trait("Category", "Benchmark")]
	public void SmallPolygons()
	{
		var rnd = new Random(1);
		var figures = new Polylines();
		var all = new List<PointF[]>();
		for (int i = 0; i < 1500; i++)
		{
			float x = rnd.Next(780), y = rnd.Next(580);
			all.Add(new[] { new PointF(x, y), new PointF(x + 15, y + 3), new PointF(x + 10, y + 18), new PointF(x + 2, y + 12) });
		}

		var rasterizer = new Rasterizer();
		var buffer = new PixelBuffer(800, 600, PixelLayout.Format32bppArgb);
		var compositor = new Compositor(buffer);
		compositor.SetSource(0xC8FF0000u);
		foreach ((bool aa, bool box) in new[] { (true, false), (true, true), (false, false) })
		{
			compositor.BoxFilter = box;
			for (int pass = 0; pass < 4; pass++)
			{
				var sink = new NullSink();
				var watch = Stopwatch.StartNew();
				foreach (PointF[] p in all)
				{
					figures.Clear();
					figures.BeginFigure();
					foreach (PointF q in p)
					{
						figures.Add(q);
					}

					figures.EndFigure(true);
					rasterizer.Rasterize(figures, FillRule.NonZero, new Rectangle(0, 0, 800, 600), aa, 0.5f, ref sink);
				}

				double raster = watch.Elapsed.TotalMilliseconds;
				watch.Restart();
				foreach (PointF[] p in all)
				{
					figures.Clear();
					figures.BeginFigure();
					foreach (PointF q in p)
					{
						figures.Add(q);
					}

					figures.EndFigure(true);
					compositor.FillFigures(figures, FillRule.NonZero, aa, 0.5f);
				}

				this.output.WriteLine($"aa={aa} box={box} rasterize {raster:0.00} ms (spans {sink.Spans}, runs {sink.Runs}), fill {watch.Elapsed.TotalMilliseconds:0.00} ms");
			}
		}
	}

	private struct NullSink : ICoverageSink
	{
		public int Spans;
		public int Runs;

		public void Span(int y, int x, ReadOnlySpan<byte> coverage) => this.Spans++;

		public void Run(int y, int x, int length, byte coverage) => this.Runs++;
	}
}
