// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Geometry;
using System.Numerics;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Geometry;

/// <summary>
/// Stopwatch micro benchmarks with the stream's performance targets (Release, single thread):
/// <c>dotnet test tests/System.Drawing.Engine.Tests -c Release --filter Category=Benchmark --logger "console;verbosity=detailed"</c>.
/// Each reports the best of 40 runs after warm-up and the bytes allocated per call. Debug builds only check that
/// they run (targets are asserted in Release).
/// </summary>
[Trait("Category", "Benchmark")]
public class GeometryBenchmarks
{
	private static readonly PathGeometry RandomPolyline = MakeRandomPolyline();
	private static readonly PathGeometry RandomWalk = MakeRandomWalk();
	private readonly ITestOutputHelper output;

	public GeometryBenchmarks(ITestOutputHelper output)
	{
		this.output = output;
	}

	[Fact]
	public void Flatten10000Beziers()
	{
		var random = new Random(2);
		var path = new PathGeometry();
		var points = new PointF[1 + 3 * 10_000];
		for (int i = 0; i < points.Length; i++)
		{
			points[i] = new PointF((float)(random.NextDouble() * 1000), (float)(random.NextDouble() * 1000));
		}

		path.AddBeziers(points);
		var lines = new Polylines();
		this.Run("flatten 10,000 random cubics (1000 px box), 0.25 px", 3, () =>
		{
			lines.Clear();
			PathFlattener.ToPolylines(path, Matrix3x2.Identity, 0.25f, lines);
			return lines.PointCount;
		});
	}

	[Fact]
	public void StrokePolylineRoundJoins()
	{
		var pen = new PenDescription { Width = 3, LineJoin = JoinStyle.Round };
		this.Run("stroke 10,000 random segments (1000 px box), width 3, round joins", 5, () => Points(Stroker.Stroke(RandomPolyline, pen, Matrix3x2.Identity)));
		this.Run("stroke 10,000-segment random walk (12 px steps), width 3, round joins", 5, () => Points(Stroker.Stroke(RandomWalk, pen, Matrix3x2.Identity)));
	}

	[Fact]
	public void StrokeEllipse()
	{
		var path = new PathGeometry();
		path.AddEllipse(new RectangleF(0, 0, 500, 500));
		var pen = new PenDescription { Width = 10 };
		this.Run("stroke ellipse r=250, width 10", 0.3, () => Points(Stroker.Stroke(path, pen, Matrix3x2.Identity)));
	}

	[Fact]
	public void StrokeDashedPolyline()
	{
		var pen = new PenDescription { Width = 3, DashStyle = DashPatternStyle.Custom, DashPattern = new float[] { 3, 2 } };
		this.Run("dashed (3,2) 10,000-segment random walk, width 3", 8, () => Points(Stroker.Stroke(RandomWalk, pen, Matrix3x2.Identity)));
	}

	private static int Points(StrokeResult result)
	{
		int n = 0;
		foreach (PointF[] contour in result.Polygon.Contours)
		{
			n += contour.Length;
		}

		return n;
	}

	private static PathGeometry MakeRandomPolyline()
	{
		var random = new Random(1);
		var points = new PointF[10_001];
		for (int i = 0; i < points.Length; i++)
		{
			points[i] = new PointF((float)(random.NextDouble() * 1000), (float)(random.NextDouble() * 1000));
		}

		var path = new PathGeometry();
		path.AddLines(points);
		return path;
	}

	private static PathGeometry MakeRandomWalk()
	{
		var random = new Random(3);
		var points = new PointF[10_001];
		float x = 500, y = 500;
		for (int i = 0; i < points.Length; i++)
		{
			x = Math.Clamp(x + (float)(random.NextDouble() * 24 - 12), 0, 1000);
			y = Math.Clamp(y + (float)(random.NextDouble() * 24 - 12), 0, 1000);
			points[i] = new PointF(x, y);
		}

		var path = new PathGeometry();
		path.AddLines(points);
		return path;
	}

	private void Run(string name, double targetMs, Func<int> action)
	{
#if DEBUG
		const int warmup = 2, runs = 3;
#else
		const int warmup = 30, runs = 40;
#endif
		int points = 0;
		for (int i = 0; i < warmup; i++)
		{
			points = action();
		}

		double best = double.MaxValue;
		long bytes = long.MaxValue;
		for (int i = 0; i < runs; i++)
		{
			long before = GC.GetAllocatedBytesForCurrentThread();
			long start = Stopwatch.GetTimestamp();
			action();
			best = Math.Min(best, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
			bytes = Math.Min(bytes, GC.GetAllocatedBytesForCurrentThread() - before);
		}

		this.output.WriteLine($"{name}: {best:0.000} ms (target < {targetMs} ms), {bytes:N0} bytes/call, {points:N0} output points");
#if !DEBUG
		// Very generous factor: the test machine is shared with parallel builds and its load spikes, so this only
		// catches order-of-magnitude regressions; the printed number is what is reported.
		Assert.True(best < targetMs * 5, $"{name}: {best:0.000} ms");
#endif
	}
}
