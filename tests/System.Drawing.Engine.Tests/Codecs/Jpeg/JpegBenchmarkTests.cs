// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Pixels;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Codecs.Jpeg;

/// <summary>Stopwatch micro benchmarks (well under a second each); they print their numbers.</summary>
[Trait("Category", "Benchmark")]
public class JpegBenchmarkTests
{
	private static readonly Lazy<PixelBuffer> FullHd = new(() => JpegTestImages.Colour(1920, 1080, 42));

	private readonly ITestOutputHelper output;

	public JpegBenchmarkTests(ITestOutputHelper output) => this.output = output;

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Decode1080p(bool progressive)
	{
		byte[] file;
		if (progressive)
		{
			var b = new JpegStreamBuilder(1920, 1080) { Progressive = true };
			Array.Fill(b.Quantization[0], (ushort)4);
			Array.Fill(b.Quantization[1], (ushort)8);
			b.Add(1, 2, 2, 0, (x, y) => (int)(128 + (100 * Math.Sin(x / 9.0) * Math.Cos(y / 13.0))))
				.Add(2, 1, 1, 1, (x, y) => x * 255 / 960)
				.Add(3, 1, 1, 1, (x, y) => y * 255 / 540)
				.AddProgressiveScript();
			file = b.Build();
		}
		else
		{
			file = JpegEncoder.Encode(FullHd.Value, new JpegEncoderOptions { Quality = 90 });
		}

		JpegDecoder.Decode(file, file.Length, null, out _);
		long before = GC.GetAllocatedBytesForCurrentThread();
		JpegDecoder.Decode(file, file.Length, null, out _);
		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
		(double best, double mean) = Measure(8, () => JpegDecoder.Decode(file, file.Length, null, out _));
		this.output.WriteLine($"decode 1920x1080 4:2:0 {(progressive ? "progressive" : "baseline q90")} ({file.Length / 1024} KB): best {best:F1} ms, mean {mean:F1} ms (target {(progressive ? 30 : 15)} ms), {allocated / 1024} KB allocated (output buffer {1920 * 3 * 1080 / 1024} KB)");
	}

	[Fact]
	public void Encode1080p()
	{
		JpegEncoder.Encode(FullHd.Value);
		long before = GC.GetAllocatedBytesForCurrentThread();
		JpegEncoder.Encode(FullHd.Value);
		this.output.WriteLine($"encode allocations: {(GC.GetAllocatedBytesForCurrentThread() - before) / 1024} KB");
		(double best, double mean) = Measure(8, () => JpegEncoder.Encode(FullHd.Value));
		this.output.WriteLine($"encode 1920x1080 4:2:0 q75: best {best:F1} ms, mean {mean:F1} ms (target 30 ms)");
	}

	/// <summary>Returns the best and the mean wall time; the best is the meaningful number on a shared machine.</summary>
	private static (double Best, double Mean) Measure(int runs, Action action)
	{
		double best = double.MaxValue;
		double sum = 0;
		for (int i = 0; i < runs; i++)
		{
			var watch = Stopwatch.StartNew();
			action();
			double ms = watch.Elapsed.TotalMilliseconds;
			best = Math.Min(best, ms);
			sum += ms;
		}

		return (best, sum / runs);
	}
}
