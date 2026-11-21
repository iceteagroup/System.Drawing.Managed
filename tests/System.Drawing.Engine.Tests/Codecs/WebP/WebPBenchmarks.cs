// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Codecs.WebP;
using System.Drawing.Engine.Pixels;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Codecs.WebP;

/// <summary>
/// 1080p WebP benchmarks (Release, single thread): best of a few runs after a warm-up. Targets: lossy decode &lt; 25 ms,
/// lossless decode &lt; 30 ms, lossless encode &lt; 150 ms (default effort), lossy encode &lt; 120 ms.
/// </summary>
public class WebPBenchmarks
{
	private static readonly Lazy<PixelBuffer> Photo = new(() => WebPTestImages.Photo(1920, 1080, noise: 10));
	private readonly ITestOutputHelper output;

	public WebPBenchmarks(ITestOutputHelper output)
	{
		this.output = output;
	}

	[Fact]
	[Trait("Category", "Benchmark")]
	public void Lossy1080p()
	{
		byte[] file = WebPEncoder.Encode(Photo.Value);
		double encode = Best(() => WebPEncoder.Encode(Photo.Value), 2);
		double decode = Best(() => WebPDecoder.Decode(file), 3);
		this.output.WriteLine($"WebP lossy 1920x1080 ({file.Length / 1024} KB): encode {encode:F1} ms, decode {decode:F1} ms");
	}

	[Fact]
	[Trait("Category", "Benchmark")]
	public void Lossless1080p()
	{
		var options = new WebPEncoderOptions { Lossless = true };
		byte[] file = WebPEncoder.Encode(Photo.Value, options);
		double encode = Best(() => WebPEncoder.Encode(Photo.Value, options), 2);
		double decode = Best(() => WebPDecoder.Decode(file), 3);
		this.output.WriteLine($"WebP lossless 1920x1080 ({file.Length / 1024} KB): encode {encode:F1} ms, decode {decode:F1} ms");
	}

	private static double Best(Action action, int runs)
	{
		double best = double.MaxValue;
		for (int i = 0; i < runs; i++)
		{
			var watch = Stopwatch.StartNew();
			action();
			best = Math.Min(best, watch.Elapsed.TotalMilliseconds);
		}

		return best;
	}
}
