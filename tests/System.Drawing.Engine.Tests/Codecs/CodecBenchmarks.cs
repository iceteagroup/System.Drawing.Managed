// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Codecs.Bmp;
using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Pixels;
using System.Runtime.InteropServices;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Codecs;

/// <summary>
/// Stopwatch micro benchmarks: decode and encode a 1920×1080 RGBA PNG and 24bpp BMP, single thread. Run them with
/// <c>SDM_BENCHMARKS=1 dotnet test -c Release --filter "Category=Benchmark"</c> and read the output: the best wall
/// time and the thread CPU time per call (CPU time is more stable on a loaded machine), and the bytes allocated
/// beyond the output (decoded pixels or encoded file). Without SDM_BENCHMARKS they return at once.
/// Targets: PNG decode &lt; 20 ms, PNG encode (default level) &lt; 60 ms, BMP decode and encode &lt; 5 ms.
/// </summary>
[Trait("Category", "Benchmark")]
public class CodecBenchmarks
{
	private const int Width = 1920, Height = 1080;
	private readonly ITestOutputHelper output;

	public CodecBenchmarks(ITestOutputHelper output)
	{
		this.output = output;
	}

	[SkippableFact]
	public void PngRgba1920x1080()
	{
		if (!this.Enabled())
		{
			throw new SkipException("Set SDM_BENCHMARKS=1 to run the benchmark.");
		}

		PixelBuffer image = Photo(PixelLayout.Format32bppArgb);
		byte[] png = PngEncoder.Encode(image);
		this.output.WriteLine($"PNG size (default level) {png.Length / 1024} KiB");
		this.Measure("PNG decode RGBA", 20, image.Span.Length, () => PngDecoder.Decode(png));
		this.Measure("PNG encode RGBA (default level 2)", 60, png.Length, () => PngEncoder.Encode(image));
		foreach (int level in new[] { 1, 6 })
		{
			byte[] other = PngEncoder.Encode(image, new PngEncoderOptions { Level = level });
			this.Measure($"PNG encode RGBA (level {level}, {other.Length / 1024} KiB)", 0, other.Length, () => PngEncoder.Encode(image, new PngEncoderOptions { Level = level }));
		}

		byte[] stored = PngEncoder.Encode(image, new PngEncoderOptions { Level = 0, Filter = PngFilterStrategy.Paeth });
		this.Measure("PNG encode RGBA (stored, adaptive filter)", 0, stored.Length, () => PngEncoder.Encode(image, new PngEncoderOptions { Level = 0 }));
		this.Measure("PNG decode RGBA (stored, Paeth)", 0, image.Span.Length, () => PngDecoder.Decode(stored));
		Assert.True(PixelTestHelper.SamePixels(image, PngDecoder.Decode(png).Frames[0].Pixels));
	}

	[SkippableFact]
	public void Bmp24bpp1920x1080()
	{
		if (!this.Enabled())
		{
			throw new SkipException("Set SDM_BENCHMARKS=1 to run the benchmark.");
		}

		PixelBuffer image = Photo(PixelLayout.Format24bppRgb);
		byte[] bmp = BmpEncoder.Encode(image);
		this.Measure("BMP decode 24bpp", 5, image.Span.Length, () => BmpDecoder.Decode(bmp));
		this.Measure("BMP encode 24bpp", 5, bmp.Length, () => BmpEncoder.Encode(image));
	}

	// a smooth gradient with noise: compresses like a photo rather than like flat colour.
	private static PixelBuffer Photo(PixelLayout layout)
	{
		PixelBuffer p = new(Width, Height, layout);
		int size = PixelLayoutInfo.BitsPerPixel(layout) / 8;
		Random random = new(1);
		for (int y = 0; y < Height; y++)
		{
			Span<byte> row = p.Row(y);
			for (int x = 0; x < Width; x++)
			{
				int noise = random.Next(8);
				row[x * size] = (byte)((x / 8) + noise);
				row[(x * size) + 1] = (byte)((y / 5) + noise);
				row[(x * size) + 2] = (byte)(((x + y) / 12) + noise);
				if (size == 4)
				{
					row[(x * size) + 3] = (byte)(255 - (x / 16));
				}
			}
		}

		return p;
	}

	[DllImport("libc", EntryPoint = "clock_gettime")]
	private static extern int ClockGetTime(int clock, out TimeSpec time);

	private static double ThreadCpuMilliseconds()
	{
		// CLOCK_THREAD_CPUTIME_ID (Linux); NaN elsewhere.
		try
		{
			return ClockGetTime(3, out TimeSpec t) == 0 ? (t.Seconds * 1000.0) + (t.Nanoseconds / 1e6) : double.NaN;
		}
		catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
		{
			return double.NaN;
		}
	}

	private bool Enabled()
	{
		if (Environment.GetEnvironmentVariable("SDM_BENCHMARKS") == "1")
		{
			return true;
		}

		this.output.WriteLine("Set SDM_BENCHMARKS=1 to run the benchmark.");
		return false;
	}

	private void Measure(string name, double targetMs, long outputBytes, Action action)
	{
		action();
		long before = GC.GetAllocatedBytesForCurrentThread();
		action();
		long allocated = GC.GetAllocatedBytesForCurrentThread() - before - outputBytes;

		double best = double.MaxValue, cpu = 0;
		int runs = 0;
		Stopwatch total = Stopwatch.StartNew();
		while (total.ElapsedMilliseconds < 1500 || runs < 3)
		{
			double c0 = ThreadCpuMilliseconds();
			Stopwatch sw = Stopwatch.StartNew();
			action();
			best = Math.Min(best, sw.Elapsed.TotalMilliseconds);
			cpu += ThreadCpuMilliseconds() - c0;
			runs++;
		}

		cpu /= runs;
		string target = targetMs > 0 ? $", target {targetMs} ms: {(Math.Min(best, cpu) < targetMs ? "met" : "MISSED")}" : string.Empty;
		this.output.WriteLine($"{name}: best {best:F1} ms, cpu {cpu:F1} ms, {allocated / 1024} KiB allocated beyond the output{target}");
	}

	[StructLayout(LayoutKind.Sequential)]
	private struct TimeSpec
	{
		public long Seconds;
		public long Nanoseconds;
	}
}
