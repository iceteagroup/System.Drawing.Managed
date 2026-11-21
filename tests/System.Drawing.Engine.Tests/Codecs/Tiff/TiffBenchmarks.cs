// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Codecs.Tiff;
using System.Drawing.Engine.Pixels;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Codecs.Tiff;

/// <summary>Stopwatch micro benchmarks (each well under a second); they print their numbers.</summary>
[Trait("Category", "Benchmark")]
public class TiffBenchmarks
{
	private static readonly Lazy<PixelBuffer> FullHd = new(() => Jpeg.JpegTestImages.Colour(1920, 1080, 42));

	private static readonly Lazy<PixelBuffer> FaxPage = new(CreateFaxPage);

	private readonly ITestOutputHelper output;

	public TiffBenchmarks(ITestOutputHelper output) => this.output = output;

	[Theory]
	[InlineData((int)TiffCompression.Lzw, 25)]
	[InlineData((int)TiffCompression.None, 5)]
	[InlineData((int)TiffCompression.AdobeDeflate, 25)]
	public void Decode1080p(int compression, int target)
	{
		byte[] file = TiffEncoder.Encode(FullHd.Value, new TiffEncoderOptions { Compression = (TiffCompression)compression });
		(double best, double mean) = Measure(8, () => TiffDecoder.Decode(file, file.Length, null, out _));
		this.output.WriteLine($"decode 1920x1080 RGB {(TiffCompression)compression} ({file.Length / 1024} KB): best {best:F1} ms, mean {mean:F1} ms (target {target} ms)");
	}

	[Fact]
	public void DecodeG4FaxPage()
	{
		byte[] file = TiffEncoder.Encode(FaxPage.Value, new TiffEncoderOptions { Compression = TiffCompression.CcittT6 });
		(double best, double mean) = Measure(10, () => TiffDecoder.Decode(file, file.Length, null, out _));
		this.output.WriteLine($"decode 1700x2200 G4 page ({file.Length / 1024} KB): best {best:F2} ms, mean {mean:F2} ms (target 10 ms)");
	}

	[Theory]
	[InlineData((int)TiffCompression.Lzw, 40)]
	[InlineData((int)TiffCompression.CcittT6, 0)]
	public void Encode(int compression, int target)
	{
		PixelBuffer source = compression == (int)TiffCompression.Lzw ? FullHd.Value : FaxPage.Value;
		var options = new TiffEncoderOptions { Compression = (TiffCompression)compression };
		(double best, double mean) = Measure(6, () => TiffEncoder.Encode(source, options));
		this.output.WriteLine($"encode {source.Width}x{source.Height} {(TiffCompression)compression}: best {best:F1} ms, mean {mean:F1} ms{(target > 0 ? $" (target {target} ms)" : string.Empty)}");
	}

	/// <summary>A synthetic 200 dpi A4 text page: rows of glyph-like black boxes with gaps.</summary>
	private static PixelBuffer CreateFaxPage()
	{
		var page = new PixelBuffer(1700, 2200, PixelLayout.Format1bppIndexed);
		page.Span.Fill(0xFF);
		var random = new Random(7);
		for (int line = 100; line + 30 < 2100; line += 40)
		{
			int x = 120;
			while (x < 1580)
			{
				int glyph = random.Next(8, 22);
				if (random.Next(7) != 0)
				{
					for (int y = line + random.Next(6); y < line + 24 - random.Next(6); y++)
					{
						Span<byte> row = page.Row(y);
						for (int i = x; i < x + glyph - 3; i++)
						{
							if (((i + y) % 5) != 0 || glyph > 12)
							{
								row[i >> 3] &= (byte)~(0x80 >> (i & 7));
							}
						}
					}
				}

				x += glyph + random.Next(2, 6);
			}
		}

		return page;
	}

	private static (double Best, double Mean) Measure(int runs, Action action)
	{
		action();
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
