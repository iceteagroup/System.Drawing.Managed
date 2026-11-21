// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.Jpeg;

/// <summary>The header pass, the deferred decode and the reduced (1/2, 1/4, 1/8) decode.</summary>
public class JpegScaledDecodeTests
{
	private static int Luma(int x, int y) => (int)Math.Clamp(128 + (70 * Math.Sin(x / 5.0) * Math.Cos(y / 7.0)) + ((x * y) % 13), 20, 235);

	private static int Cb(int x, int y) => (int)Math.Clamp(128 + (40 * Math.Sin((x + y) / 11.0)), 0, 255);

	private static int Cr(int x, int y) => (int)Math.Clamp(128 + (30 * Math.Cos((x - y) / 9.0)), 0, 255);

	public static TheoryData<string, int, int, bool> Layouts() => new()
	{
		{ "2x2,1x1,1x1", 64, 48, false },
		{ "2x2,1x1,1x1", 61, 45, false },
		{ "2x2,1x1,1x1", 64, 48, true },
		{ "2x2,1x1,1x1", 59, 37, true },
		{ "1x1,1x1,1x1", 48, 40, false },
		{ "1x1,1x1,1x1", 48, 40, true },
		{ "2x1,1x1,1x1", 50, 33, false },
		{ "1x2,1x1,1x1", 50, 33, true },
		{ "4x1,1x1,1x1", 70, 20, false },
		{ "4x1,1x1,1x1", 70, 20, true },
		{ "1x1", 40, 40, false },
		{ "2x2", 33, 29, true },
		{ "1x1", 1, 1, true },
		{ "2x2,1x1,1x1", 9, 3, false },
	};

	private static JpegStreamBuilder Build(string factors, int width, int height, bool progressive, int quant = 3)
	{
		var b = new JpegStreamBuilder(width, height) { Progressive = progressive };
		Array.Fill(b.Quantization[0], (ushort)quant);
		Array.Fill(b.Quantization[1], (ushort)(quant + 2));
		string[] parts = factors.Split(',');
		Func<int, int, int>[] samples = { Luma, Cb, Cr };
		for (int i = 0; i < parts.Length; i++)
		{
			int h = parts[i][0] - '0';
			int v = parts[i][2] - '0';
			b.Add(i + 1, h, v, i == 0 ? 0 : 1, samples[i]);
		}

		return progressive ? b.AddProgressiveScript() : b.AddSequentialScan();
	}

	[Theory]
	[MemberData(nameof(Layouts))]
	public void DeferredDecodeIsTheEagerDecode(string factors, int width, int height, bool progressive)
	{
		byte[] file = Build(factors, width, height, progressive).Build();
		PixelBuffer eager = JpegDecoder.Decode(file).Frames[0].Pixels;
		JpegHeader header = JpegDecoder.ReadHeader(file, file.Length, null);
		Assert.True(header.CanDecodeLater);
		Assert.Equal(eager.Width, header.Width);
		Assert.Equal(eager.Height, header.Height);
		Assert.Equal(eager.Layout, header.Layout);
		Assert.Equal(eager.DpiX, header.DpiX);
		PixelBuffer deferred = JpegDecoder.DecodePixels(file, file.Length, null, header, 1);
		Assert.Equal(0, JpegTestImages.MaxDifference(eager, deferred));
	}

	[Theory]
	[MemberData(nameof(Layouts))]
	public void ReducedDecodeIsTheMeanOfTheFullDecode(string factors, int width, int height, bool progressive)
	{
		byte[] file = Build(factors, width, height, progressive).Build();
		JpegHeader header = JpegDecoder.ReadHeader(file, file.Length, null);
		PixelBuffer full = JpegDecoder.DecodePixels(file, file.Length, null, header, 1);
		bool grey = factors.Split(',').Length == 1;
		bool subsampled = factors.Split(',').Distinct().Count() > 1;
		foreach (int scale in new[] { 2, 4, 8 })
		{
			PixelBuffer reduced = JpegDecoder.DecodePixels(file, file.Length, null, header, scale);
			Assert.Equal((width + scale - 1) / scale, reduced.Width);
			Assert.Equal((height + scale - 1) / scale, reduced.Height);
			Assert.Equal(full.Layout, reduced.Layout);

			// Means of rounded samples against rounded means of exact ones: within 1 level for whole groups of a grey
			// image; colour conversion and chroma upsampling (triangle filter at full size, none or coarser when
			// reduced) add a few levels. Partial groups at the right and bottom edges are not compared: their reduced
			// sample also covers the padding of the last blocks.
			(double interior, double mean) = CompareWithMean(full, reduced, scale);
			Assert.True(interior <= (grey ? 1 : subsampled ? 8 : 2), $"1/{scale}: interior max {interior}");
			Assert.True(mean <= (subsampled ? 1.5 : 0.75), $"1/{scale}: mean difference {mean}");
		}
	}

	[Theory]
	[InlineData("2x2,1x1,1x1")]
	[InlineData("1x1,1x1,1x1")]
	[InlineData("1x1")]
	public void ProgressiveReducedDecodeIsTheSequentialOne(string factors)
	{
		// The same coefficients coded both ways: the reduced decodes of the coefficient store (zig-zag order, DC-only
		// components that skip their AC scans at 1/8) equal those of the line-by-line sequential decode.
		byte[] sequential = Build(factors, 77, 53, false).Build();
		byte[] progressive = Build(factors, 77, 53, true).Build();
		JpegHeader hs = JpegDecoder.ReadHeader(sequential, sequential.Length, null);
		JpegHeader hp = JpegDecoder.ReadHeader(progressive, progressive.Length, null);
		foreach (int scale in new[] { 1, 2, 4, 8 })
		{
			PixelBuffer a = JpegDecoder.DecodePixels(sequential, sequential.Length, null, hs, scale);
			PixelBuffer b = JpegDecoder.DecodePixels(progressive, progressive.Length, null, hp, scale);
			Assert.Equal(0, JpegTestImages.MaxDifference(a, b));
		}
	}

	[Fact]
	public void SeveralSequentialScansDecodeReducedLikeOne()
	{
		// Whole planes (non-interleaved scans) and rings (one interleaved scan) give the same reduced pixels.
		JpegStreamBuilder one = Build("2x2,1x1,1x1", 45, 29, false);
		JpegStreamBuilder three = Build("2x2,1x1,1x1", 45, 29, false);
		three.Scans.Clear();
		three.AddScan(0, 63, 0, 0, 0).AddScan(0, 63, 0, 0, 1).AddScan(0, 63, 0, 0, 2);
		byte[] a = one.Build();
		byte[] b = three.Build();
		JpegHeader ha = JpegDecoder.ReadHeader(a, a.Length, null);
		JpegHeader hb = JpegDecoder.ReadHeader(b, b.Length, null);
		Assert.True(ha.SingleScan);
		Assert.False(hb.SingleScan);
		foreach (int scale in new[] { 1, 2, 4, 8 })
		{
			Assert.Equal(0, JpegTestImages.MaxDifference(JpegDecoder.DecodePixels(a, a.Length, null, ha, scale), JpegDecoder.DecodePixels(b, b.Length, null, hb, scale)));
		}
	}

	[Fact]
	public void LargeProgressiveImageSpansSeveralCoefficientChunks()
	{
		// 1024 × 1300 with 2×2 luma: 128 blocks per line, 8192 coefficients per block row, 128 block rows per 2 MB
		// chunk; the 164 luma block rows span two chunks.
		JpegStreamBuilder sequential = Build("2x2,1x1,1x1", 1024, 1300, false, 8);
		JpegStreamBuilder progressive = Build("2x2,1x1,1x1", 1024, 1300, true, 8);
		byte[] a = sequential.Build();
		byte[] b = progressive.Build();
		Assert.Equal(0, JpegTestImages.MaxDifference(JpegDecoder.Decode(a).Frames[0].Pixels, JpegDecoder.Decode(b).Frames[0].Pixels));
	}

	[Fact]
	public void CoefficientStoreUsesWholeChunksAndStartsAtZero()
	{
		using var pins = new ArrayPins();
		using (var store = new JpegCoefficientStore(130, 300, dcOnly: false, pins))
		{
			unsafe
			{
				// Rows are contiguous inside a chunk and every coefficient starts at zero.
				Assert.Equal(64, store.BlockElements);
				for (int by = 0; by < 300; by++)
				{
					short* row = store.Block(by, 0);
					Assert.True(store.Block(by, 129) == row + (129 * 64));
					for (int i = 0; i < 130 * 64; i++)
					{
						Assert.Equal(0, row[i]);
						row[i] = (short)(by + 1);
					}
				}

				for (int by = 0; by < 300; by++)
				{
					Assert.Equal(by + 1, store.Block(by, 64)[17]);
				}
			}
		}

		// The chunks went back to the pool and come out cleared.
		using var again = new JpegCoefficientStore(130, 300, dcOnly: false, pins);
		unsafe
		{
			Assert.Equal(0, again.Block(299, 129)[63]);
		}

		using var dc = new JpegCoefficientStore(10, 10, dcOnly: true, pins);
		Assert.Equal(1, dc.BlockElements);
	}

	[Fact]
	public unsafe void VectorTransformMatchesScalar()
	{
		var random = new Random(7);
		short[] block = new short[64];
		using var pins = new ArrayPins();
		float[] q = JpegScaledIdct.PrepareQuantizers(Enumerable.Range(0, 64).Select(i => (ushort)(1 + (i % 9))).ToArray(), pins);
		byte[] a = new byte[64];
		byte[] b = new byte[64];
		int worst = 0;
		for (int trial = 0; trial < 3000; trial++)
		{
			Array.Clear(block);
			int count = random.Next(1, 64);
			for (int i = 0; i < count; i++)
			{
				block[random.Next(64)] = (short)random.Next(-120, 121);
			}

			foreach ((int sx, int sy) in new[] { (2, 2), (4, 4), (8, 8), (2, 4), (1, 2), (4, 1) })
			{
				fixed (short* c = block)
				fixed (float* pq = q)
				fixed (byte* pa = a, pb = b)
				{
					JpegScaledIdct.Transform(c, pq, pa, 8, sx, sy);
					JpegScaledIdct.TransformScalar(c, pq, pb, 8, sx, sy);
				}

				for (int y = 0; y < 8 / sy; y++)
				{
					for (int x = 0; x < 8 / sx; x++)
					{
						worst = Math.Max(worst, Math.Abs(a[(y * 8) + x] - b[(y * 8) + x]));
					}
				}
			}
		}

		Assert.True(worst <= 1, $"worst {worst}");
	}

	[Fact]
	public unsafe void ReducedTransformIsTheMeanOfTheFullTransform()
	{
		// Against the T.81 A.3.3 definition evaluated in double precision.
		var random = new Random(11);
		short[] block = new short[64];
		ushort[] quantizers = Enumerable.Range(0, 64).Select(i => (ushort)(2 + (i % 5))).ToArray();
		using var pins = new ArrayPins();
		float[] q = JpegScaledIdct.PrepareQuantizers(quantizers, pins);
		byte[] reduced = new byte[64];
		for (int trial = 0; trial < 300; trial++)
		{
			Array.Clear(block);
			for (int i = 0; i < 20; i++)
			{
				block[random.Next(64)] = (short)random.Next(-15, 16);
			}

			double[,] full = new double[8, 8];
			for (int y = 0; y < 8; y++)
			{
				for (int x = 0; x < 8; x++)
				{
					double sum = 0;
					for (int v = 0; v < 8; v++)
					{
						for (int u = 0; u < 8; u++)
						{
							double cu = u == 0 ? 1 / Math.Sqrt(2) : 1;
							double cv = v == 0 ? 1 / Math.Sqrt(2) : 1;
							sum += cu * cv * block[(v * 8) + u] * quantizers[(v * 8) + u] * Math.Cos(((2 * x) + 1) * u * Math.PI / 16) * Math.Cos(((2 * y) + 1) * v * Math.PI / 16);
						}
					}

					full[y, x] = (sum / 4) + 128;
				}
			}

			foreach (int s in new[] { 2, 4, 8 })
			{
				fixed (short* c = block)
				fixed (float* pq = q)
				fixed (byte* o = reduced)
				{
					JpegScaledIdct.TransformScalar(c, pq, o, 8, s, s);
				}

				for (int j = 0; j < 8 / s; j++)
				{
					for (int i = 0; i < 8 / s; i++)
					{
						double mean = 0;
						for (int y = 0; y < s; y++)
						{
							for (int x = 0; x < s; x++)
							{
								mean += full[(j * s) + y, (i * s) + x];
							}
						}

						mean = Math.Clamp(Math.Round(mean / (s * s)), 0, 255);
						Assert.True(Math.Abs(mean - reduced[(j * 8) + i]) <= 1, $"1/{s} ({i},{j}): {reduced[(j * 8) + i]} vs {mean}");
					}
				}
			}
		}
	}

	[Fact]
	public void HeaderPassReportsMetadataWithoutDecoding()
	{
		PixelBuffer source = JpegTestImages.Colour(40, 24);
		source.DpiX = 300;
		source.DpiY = 150;
		byte[] file = JpegEncoder.Encode(source, new JpegEncoderOptions { Quality = 80 });
		JpegHeader header = JpegDecoder.ReadHeader(file, file.Length, null);
		DecodedImage image = JpegDecoder.Decode(file);
		Assert.Equal(300f, header.DpiX);
		Assert.Equal(150f, header.DpiY);
		Assert.Equal(PixelLayout.Format24bppRgb, header.Layout);
		Assert.Equal(image.Properties.Select(p => p.Id), header.Properties.Select(p => p.Id));
	}

	private static (double Interior, double Mean) CompareWithMean(PixelBuffer full, PixelBuffer reduced, int scale)
	{
		int channels = full.Layout == PixelLayout.Format8bppIndexed ? 1 : 3;
		double interior = 0;
		double sum = 0;
		long count = 0;
		for (int y = 0; y < reduced.Height; y++)
		{
			for (int x = 0; x < reduced.Width; x++)
			{
				bool whole = ((x + 1) * scale) <= full.Width && ((y + 1) * scale) <= full.Height;
				for (int c = 0; c < channels; c++)
				{
					double mean = 0;
					int n = 0;
					for (int yy = y * scale; yy < Math.Min(full.Height, (y + 1) * scale); yy++)
					{
						for (int xx = x * scale; xx < Math.Min(full.Width, (x + 1) * scale); xx++)
						{
							mean += full.Row(yy)[(xx * channels) + c];
							n++;
						}
					}

					double d = Math.Abs(reduced.Row(y)[(x * channels) + c] - (mean / n));
					if (whole)
					{
						interior = Math.Max(interior, d);
						sum += d;
						count++;
					}
				}
			}
		}

		return (Math.Round(interior, 2), count == 0 ? 0 : sum / count);
	}
}
