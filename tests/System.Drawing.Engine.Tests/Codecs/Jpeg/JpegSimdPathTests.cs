// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Tests.Pixels;
using System.Runtime.Intrinsics;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.Jpeg;

/// <summary>The JPEG kernels give the same bytes on every path: native (AVX2), 128-bit (ARM64), basic (Mono) and scalar.</summary>
[Collection(SimdPathCollection.Name)]
public class JpegSimdPathTests
{
	public static IEnumerable<object[]> EncodeCases()
	{
		foreach (JpegChromaSubsampling subsampling in new[] { JpegChromaSubsampling.Ratio444, JpegChromaSubsampling.Ratio422, JpegChromaSubsampling.Ratio420 })
		{
			foreach (int quality in new[] { 30, 75, 100 })
			{
				yield return new object[] { (int)subsampling, quality };
			}
		}
	}

	[Theory]
	[MemberData(nameof(EncodeCases))]
	public void EncodeIsTheSameOnEveryPath(int subsamplingValue, int quality)
	{
		var subsampling = (JpegChromaSubsampling)subsamplingValue;
		PixelBuffer[] images =
		{
			JpegTestImages.Colour(147, 83, 3),
			JpegTestImages.Colour(64, 64, 4),
			Noise(97, 41, PixelLayout.Format24bppRgb, 5),
			Noise(53, 37, PixelLayout.Format32bppArgb, 6),
			Noise(40, 33, PixelLayout.Format32bppRgb, 7),
			JpegTestImages.Colour(15, 9, 8),
		};
		foreach (PixelBuffer image in images)
		{
			var options = new JpegEncoderOptions { Quality = quality, Subsampling = subsampling, Grayscale = false };
			SimdPaths.AssertSame(() => JpegEncoder.Encode(image, options), $"{image.Width}x{image.Height} {image.Layout}");
		}

		PixelBuffer grey = JpegTestImages.Grey(77, 45);
		SimdPaths.AssertSame(() => JpegEncoder.Encode(grey, new JpegEncoderOptions { Quality = quality }), "grey");
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void DecodeIsTheSameOnEveryPath(bool progressive)
	{
		var files = new List<byte[]>();
		foreach (JpegChromaSubsampling subsampling in new[] { JpegChromaSubsampling.Ratio444, JpegChromaSubsampling.Ratio422, JpegChromaSubsampling.Ratio420 })
		{
			files.Add(JpegEncoder.Encode(Noise(131, 67, PixelLayout.Format24bppRgb, 9), new JpegEncoderOptions { Quality = 100, Subsampling = subsampling }));
			files.Add(JpegEncoder.Encode(JpegTestImages.Colour(203, 101, 10), new JpegEncoderOptions { Quality = 60, Subsampling = subsampling }));
		}

		files.Add(JpegEncoder.Encode(JpegTestImages.Grey(66, 70), new JpegEncoderOptions { Quality = 90 }));
		foreach (string factors in new[] { "2x2,1x1,1x1", "2x1,1x1,1x1", "1x2,1x1,1x1", "1x1,1x1,1x1", "1x1" })
		{
			// Extreme coefficients (quantizer 1, saturating samples) and the 1:2 vertical ratio.
			var b = new JpegStreamBuilder(83, 61) { Progressive = progressive };
			Array.Fill(b.Quantization[0], (ushort)1);
			Array.Fill(b.Quantization[1], (ushort)2);
			string[] parts = factors.Split(',');
			for (int i = 0; i < parts.Length; i++)
			{
				int seed = i;
				b.Add(i + 1, parts[i][0] - '0', parts[i][2] - '0', i == 0 ? 0 : 1, (x, y) => (int)((((x * 7) + (y * 13) + seed) * 2654435761u) >> 24) % 2 == 0 ? 0 : 255);
			}

			files.Add(progressive ? b.AddProgressiveScript().Build() : b.AddSequentialScan().Build());
		}

		foreach (byte[] file in files)
		{
			JpegHeader header = JpegDecoder.ReadHeader(file, file.Length, null);
			foreach (int scale in new[] { 1, 2, 4, 8 })
			{
				SimdPaths.AssertSame(() => SimdPaths.Bytes(JpegDecoder.DecodePixels(file, file.Length, null, header, scale)), $"decode 1/{scale}");
			}
		}
	}

	[Fact]
	public unsafe void IdctIsTheSameOnEveryPath()
	{
		var random = new Random(11);
		short* c = stackalloc short[64];
		using var pins = new ArrayPins();
		float[] dq = JpegIdct.PrepareDequantization(Quantizers(random), pins);
		byte* reference = stackalloc byte[64];
		byte* result = stackalloc byte[64];
		fixed (float* q = dq)
		{
			for (int n = 0; n < 4000; n++)
			{
				FillCoefficients(random, c, n);
				JpegIdct.TransformScalar(c, q, reference, 8);
				foreach (SimdLevel level in SimdPaths.Levels)
				{
					SimdMath.Limit = level;
					try
					{
						JpegIdct.Transform(c, q, result, 8);
					}
					finally
					{
						SimdMath.Limit = SimdMath.DefaultLimit;
					}

					for (int i = 0; i < 64; i++)
					{
						Assert.True(reference[i] == result[i], $"block {n} {level}: sample {i} {result[i]} vs {reference[i]}");
					}
				}
			}
		}
	}

	[Fact]
	public unsafe void ScaledIdctIsTheSameOnEveryPath()
	{
		var random = new Random(12);
		short* c = stackalloc short[64];
		using var pins = new ArrayPins();
		float[] qs = JpegScaledIdct.PrepareQuantizers(Quantizers(random), pins);
		byte* reference = stackalloc byte[64];
		byte* result = stackalloc byte[64];
		int[] scales = { 1, 2, 4, 8 };
		fixed (float* q = qs)
		{
			for (int n = 0; n < 2000; n++)
			{
				FillCoefficients(random, c, n);
				foreach (int sx in scales)
				{
					foreach (int sy in scales)
					{
						JpegScaledIdct.TransformScalar(c, q, reference, 8, sx, sy);
						foreach (SimdLevel level in SimdPaths.Levels)
						{
							SimdMath.Limit = level;
							try
							{
								JpegScaledIdct.Transform(c, q, result, 8, sx, sy);
							}
							finally
							{
								SimdMath.Limit = SimdMath.DefaultLimit;
							}

							for (int j = 0; j < 8 / sy; j++)
							{
								for (int i = 0; i < 8 / sx; i++)
								{
									int k = (j * 8) + i;
									Assert.True(reference[k] == result[k], $"block {n} 1/{sx}x1/{sy} {level}: ({i},{j}) {result[k]} vs {reference[k]}");
								}
							}
						}
					}
				}
			}
		}
	}

	[Fact]
	public void Vector256SumAddsInPairs()
	{
		// The AVX2 scaled IDCT relies on this order, which the 128-bit and scalar kernels reproduce.
		var random = new Random(13);
		float[] v = new float[8];
		for (int n = 0; n < 100000; n++)
		{
			for (int i = 0; i < 8; i++)
			{
				v[i] = (float)((random.NextDouble() - 0.5) * Math.Pow(10, random.Next(-3, 4)));
			}

			if (System.Runtime.Intrinsics.X86.Avx2.IsSupported)
			{
				// Only the hardware sum matters (the software one, without intrinsics, adds in another order).
				float expected = ((v[0] + v[1]) + (v[2] + v[3])) + ((v[4] + v[5]) + (v[6] + v[7]));
				Assert.Equal(expected, Vector256.Sum(Vector256.Create(v)));
			}

			Assert.Equal((v[0] + v[1]) + (v[2] + v[3]), SimdMath.Sum(Vector128.Create(v[0], v[1], v[2], v[3])));
		}
	}

	[Fact]
	public void ColourConversionIsTheSameOnEveryPath()
	{
		var random = new Random(14);
		foreach (int n in new[] { 1, 15, 16, 17, 31, 32, 33, 100, 257 })
		{
			byte[] y = new byte[n], cb = new byte[n], cr = new byte[n];
			for (int round = 0; round < 20; round++)
			{
				random.NextBytes(y);
				random.NextBytes(cb);
				random.NextBytes(cr);
				if (round == 0)
				{
					// The saturating corners.
					for (int i = 0; i < n; i++)
					{
						y[i] = (byte)((i & 1) * 255);
						cb[i] = (byte)((i & 2) * 255 / 2);
						cr[i] = (byte)((i & 4) * 255 / 4);
					}
				}

				SimdPaths.AssertSame(
					() =>
					{
						byte[] bgr = new byte[n * 3];
						JpegColorConverter.YCbCrToBgr(y, cb, cr, bgr);
						return bgr;
					},
					$"YCbCr row of {n}");
			}
		}
	}

	internal static PixelBuffer Noise(int width, int height, PixelLayout layout, int seed)
	{
		var random = new Random(seed);
		var buffer = new PixelBuffer(width, height, layout);
		for (int y = 0; y < height; y++)
		{
			random.NextBytes(buffer.Row(y));
		}

		return buffer;
	}

	private static ushort[] Quantizers(Random random)
	{
		ushort[] q = new ushort[64];
		for (int i = 0; i < 64; i++)
		{
			q[i] = (ushort)random.Next(1, 40);
		}

		return q;
	}

	private static unsafe void FillCoefficients(Random random, short* c, int n)
	{
		// Sparse, dense, DC-only and extreme blocks.
		int kind = n % 4;
		for (int i = 0; i < 64; i++)
		{
			c[i] = kind switch
			{
				0 => random.Next(4) == 0 ? (short)random.Next(-200, 200) : (short)0,
				1 => (short)random.Next(-60, 60),
				2 => i == 0 ? (short)random.Next(-1024, 1024) : (short)0,
				_ => (short)(random.Next(2) == 0 ? random.Next(-2047, 2048) : 0),
			};
		}

		if (kind == 0 && random.Next(3) == 0)
		{
			// Whole zero rows (the scaled kernels skip them).
			for (int i = 8 * random.Next(8); i < 64; i += 16)
			{
				new Span<short>(c + i, Math.Min(8, 64 - i)).Clear();
			}
		}
	}
}
