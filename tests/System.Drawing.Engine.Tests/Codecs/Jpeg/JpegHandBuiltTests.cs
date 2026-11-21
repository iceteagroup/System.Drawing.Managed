// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.Jpeg;

public class JpegHandBuiltTests
{
	private static int Luma(int x, int y) => (int)Math.Clamp(128 + (90 * Math.Sin(x / 5.0) * Math.Cos(y / 7.0)) + ((x * y) % 13), 0, 255);

	private static int Cb(int x, int y) => (int)Math.Clamp(128 + (60 * Math.Sin((x + y) / 11.0)), 0, 255);

	private static int Cr(int x, int y) => (int)Math.Clamp(128 + (50 * Math.Cos((x - y) / 9.0)), 0, 255);

	private static JpegStreamBuilder Colour(int width, int height, int quant, int hy = 2, int vy = 2)
	{
		var b = new JpegStreamBuilder(width, height);
		Array.Fill(b.Quantization[0], (ushort)quant);
		Array.Fill(b.Quantization[1], (ushort)(quant + 2));
		b.Add(1, hy, vy, 0, Luma).Add(2, 1, 1, 1, Cb).Add(3, 1, 1, 1, Cr);
		return b;
	}

	private static PixelBuffer Decode(byte[] file, out JpegInfo info) => JpegDecoder.Decode(file, null, out info).Frames[0].Pixels;

	public static IEnumerable<object[]> Scripts()
	{
		yield return new object[] { "typical", 1, 0 };
		yield return new object[] { "typical", 6, 0 };
		yield return new object[] { "typical", 6, 2 };
		yield return new object[] { "deep", 1, 0 };
		yield return new object[] { "deep", 4, 3 };
		yield return new object[] { "spectral", 3, 0 };
		yield return new object[] { "spectral", 3, 5 };
		yield return new object[] { "dcfirst", 12, 1 };
	}

	private static void AddScript(JpegStreamBuilder b, string script)
	{
		int n = b.Components.Count;
		int[] all = Enumerable.Range(0, n).ToArray();
		switch (script)
		{
			case "typical":
				b.AddProgressiveScript();
				break;
			case "deep":
				// DC and AC refined one bit at a time from Al = 5.
				b.AddScan(0, 0, 0, 5, all);
				for (int c = 0; c < n; c++)
				{
					b.AddScan(1, 63, 0, 5, c);
				}

				for (int al = 4; al >= 0; al--)
				{
					b.AddScan(0, 0, al + 1, al, all);
					for (int c = 0; c < n; c++)
					{
						b.AddScan(1, 63, al + 1, al, c);
					}
				}

				break;
			case "spectral":
				// Spectral selection only, many narrow bands, DC per component (non-interleaved).
				for (int c = 0; c < n; c++)
				{
					b.AddScan(0, 0, 0, 0, c);
				}

				for (int c = 0; c < n; c++)
				{
					b.AddScan(1, 1, 0, 0, c);
					b.AddScan(2, 9, 0, 0, c);
					b.AddScan(10, 40, 0, 0, c);
					b.AddScan(41, 63, 0, 0, c);
				}

				break;
			default:
				// Refinement of a band split differently from its first pass.
				b.AddScan(0, 0, 0, 0, all);
				for (int c = 0; c < n; c++)
				{
					b.AddScan(1, 20, 0, 2, c);
					b.AddScan(21, 63, 0, 1, c);
					b.AddScan(1, 10, 2, 1, c);
					b.AddScan(11, 20, 2, 1, c);
					b.AddScan(1, 63, 1, 0, c);
				}

				break;
		}
	}

	[Theory]
	[MemberData(nameof(Scripts))]
	public void ProgressiveScriptsDecodeLikeSequential(string script, int quant, int restartInterval)
	{
		JpegStreamBuilder sequential = Colour(45, 29, quant);
		sequential.AddSequentialScan();
		PixelBuffer expected = Decode(sequential.Build(), out _);

		JpegStreamBuilder progressive = Colour(45, 29, quant);
		progressive.Progressive = true;
		progressive.RestartInterval = restartInterval;
		AddScript(progressive, script);
		PixelBuffer actual = Decode(progressive.Build(), out JpegInfo info);
		Assert.True(info.Progressive);
		Assert.False(info.HadErrors);
		Assert.Equal(0, JpegTestImages.MaxDifference(expected, actual));
	}

	[Fact]
	public void ProgressiveGreyAndTinyImages()
	{
		foreach ((int w, int h) in new[] { (1, 1), (8, 8), (9, 1), (3, 17) })
		{
			var seq = new JpegStreamBuilder(w, h).Add(1, 1, 1, 0, Luma).AddSequentialScan();
			var prog = new JpegStreamBuilder(w, h) { Progressive = true }.Add(1, 1, 1, 0, Luma).AddProgressiveScript();
			Assert.Equal(0, JpegTestImages.MaxDifference(Decode(seq.Build(), out _), Decode(prog.Build(), out _)));
		}
	}

	[Fact]
	public void NonInterleavedSequentialScansMatchInterleaved()
	{
		JpegStreamBuilder interleaved = Colour(50, 33, 2);
		interleaved.AddSequentialScan();
		JpegStreamBuilder separate = Colour(50, 33, 2);
		separate.AddScan(0, 63, 0, 0, 2).AddScan(0, 63, 0, 0, 0).AddScan(0, 63, 0, 0, 1);
		separate.RestartInterval = 5;
		Assert.Equal(0, JpegTestImages.MaxDifference(Decode(interleaved.Build(), out _), Decode(separate.Build(), out _)));
	}

	[Fact]
	public void DnlSuppliesTheHeight()
	{
		JpegStreamBuilder normal = Colour(40, 27, 3);
		normal.AddSequentialScan();
		JpegStreamBuilder dnl = Colour(40, 27, 3);
		dnl.UseDnl = true;
		dnl.RestartInterval = 2;
		dnl.AddSequentialScan();
		PixelBuffer a = Decode(normal.Build(), out _);
		PixelBuffer b = Decode(dnl.Build(), out _);
		Assert.Equal(27, b.Height);
		Assert.Equal(0, JpegTestImages.MaxDifference(a, b));
	}

	[Fact]
	public void MissingDnlIsInvalid()
	{
		JpegStreamBuilder dnl = Colour(16, 16, 3);
		dnl.UseDnl = true;
		dnl.AddSequentialScan();
		byte[] file = dnl.Build();
		int at = IndexOf(file, 0xDC);
		file[at] = 0xFE; // turn the DNL into a comment
		Assert.Throws<InvalidDataException>(() => JpegDecoder.Decode(file));
	}

	public static IEnumerable<object[]> Samplings() => new[]
	{
		new object[] { "1x1,1x1,1x1" },
		new object[] { "2x2,1x1,1x1" },
		new object[] { "2x1,1x1,1x1" },
		new object[] { "1x2,1x1,1x1" },
		new object[] { "3x1,1x1,1x1" },
		new object[] { "4x1,1x1,1x1" },
		new object[] { "4x2,1x1,1x1" },
		new object[] { "1x4,1x2,1x1" },
		new object[] { "2x2,2x1,1x2" },
		new object[] { "1x1,2x2,2x2" },
		new object[] { "3x2,1x1,1x1" },
		new object[] { "2x3,1x1,1x1" },
	};

	[Theory]
	[MemberData(nameof(Samplings))]
	public void AnySamplingFactorsDecode(string factors)
	{
		int[][] f = factors.Split(',').Select(s => s.Split('x').Select(int.Parse).ToArray()).ToArray();
		int width = 47;
		int height = 35;
		int maxH = f.Max(x => x[0]);
		int maxV = f.Max(x => x[1]);

		// Smooth planes, sampled at component resolution, so interpolation errors stay small.
		Func<double, double, int>[] functions =
		{
			(x, y) => (int)Math.Round(60 + (x * 3) + (y * 2)),
			(x, y) => (int)Math.Round(100 + (20 * Math.Sin(x / 8.0))),
			(x, y) => (int)Math.Round(150 - (15 * Math.Cos(y / 8.0))),
		};

		foreach (bool progressive in new[] { false, true })
		{
			var b = new JpegStreamBuilder(width, height) { Progressive = progressive, RestartInterval = progressive ? 0 : 3 };
			for (int i = 0; i < 3; i++)
			{
				int h = f[i][0];
				int v = f[i][1];
				Func<double, double, int> fn = functions[i];

				// A subsampled sample stands for the centre of the full-resolution pixels it covers.
				b.Add(i + 1, h, v, 0, (x, y) => fn(((x + 0.5) * maxH / h) - 0.5, ((y + 0.5) * maxV / v) - 0.5));
			}

			if (progressive)
			{
				b.AddProgressiveScript();
			}
			else
			{
				b.AddSequentialScan();
			}

			PixelBuffer decoded = Decode(b.Build(), out JpegInfo info);
			Assert.Equal(factors, info.SamplingFactors);
			int worst = 0;
			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					JpegColorConverter.YCbCrToRgb(functions[0](x, y), functions[1](x, y), functions[2](x, y), out byte r, out byte g, out byte bl);
					ReadOnlySpan<byte> px = decoded.Row(y).Slice(x * 3, 3);
					worst = Math.Max(worst, Math.Max(Math.Abs(px[0] - bl), Math.Max(Math.Abs(px[1] - g), Math.Abs(px[2] - r))));
				}
			}

			// Edge pixels outside the first and last sample centres are replicated, not extrapolated (up to 1.5 pixels at 4:1).
			Assert.True(worst <= 16, $"{factors} progressive={progressive}: worst {worst}");
		}
	}

	[Fact]
	public void SingleComponentWithSamplingFactorsIsNotInterleaved()
	{
		// T.81 A.2.2: a single-component scan has one block per MCU whatever H and V say.
		var plain = new JpegStreamBuilder(30, 21).Add(1, 1, 1, 0, Luma).AddSequentialScan();
		var factors = new JpegStreamBuilder(30, 21).Add(1, 2, 2, 0, Luma).AddSequentialScan();
		Assert.Equal(0, JpegTestImages.MaxDifference(Decode(plain.Build(), out _), Decode(factors.Build(), out _)));
	}

	[Theory]
	[InlineData(0, true, false, "Rgb")]
	[InlineData(1, true, false, "YCbCr")]
	[InlineData(-1, false, true, "Rgb")]
	[InlineData(-1, true, true, "YCbCr")]
	[InlineData(-1, false, false, "YCbCr")]
	public void ThreeComponentColourModel(int adobe, bool jfif, bool rgbIds, string expected)
	{
		var b = new JpegStreamBuilder(16, 8) { Jfif = jfif, AdobeTransform = adobe >= 0 ? adobe : null };
		b.Add(rgbIds ? 'R' : 1, 1, 1, 0, (x, y) => 200).Add(rgbIds ? 'G' : 2, 1, 1, 0, (x, y) => 100).Add(rgbIds ? 'B' : 3, 1, 1, 0, (x, y) => 50);
		b.AddSequentialScan();
		PixelBuffer p = Decode(b.Build(), out JpegInfo info);
		Assert.Equal(expected, info.ColorSpace.ToString());
		ReadOnlySpan<byte> px = p.Row(3).Slice(9, 3);
		if (expected == "Rgb")
		{
			Assert.Equal(new byte[] { 50, 100, 200 }, px.ToArray());
		}
		else
		{
			JpegColorConverter.YCbCrToRgb(200, 100, 50, out byte r, out byte g, out byte bl);
			Assert.Equal(new[] { bl, g, r }, px.ToArray());
		}
	}

	[Theory]
	[InlineData(0, "Cmyk")]
	[InlineData(2, "Ycck")]
	[InlineData(-1, "Cmyk")]
	public void FourComponentsConvertToRgb(int adobe, string expected)
	{
		// Ink amounts C = 0.2, M = 0.6, Y = 0, K = 0.1 of full.
		int c = 51;
		int m = 153;
		int ye = 0;
		int k = 26;
		bool inverted = adobe >= 0;
		int[] stored = inverted ? new[] { 255 - c, 255 - m, 255 - ye, 255 - k } : new[] { c, m, ye, k };
		if (adobe == 2)
		{
			// YCCK: the YCbCr transform of (255 - stored C, 255 - stored M, 255 - stored Y).
			double r = 255 - stored[0];
			double g = 255 - stored[1];
			double bl = 255 - stored[2];
			stored[0] = (int)Math.Round((0.299 * r) + (0.587 * g) + (0.114 * bl));
			stored[1] = (int)Math.Round((-0.168736 * r) - (0.331264 * g) + (0.5 * bl) + 128);
			stored[2] = (int)Math.Round((0.5 * r) - (0.418688 * g) - (0.081312 * bl) + 128);
		}

		var b = new JpegStreamBuilder(8, 8) { Jfif = false, AdobeTransform = adobe >= 0 ? adobe : null };
		for (int i = 0; i < 4; i++)
		{
			int value = stored[i];
			b.Add(i + 1, 1, 1, 0, (x, y) => value);
		}

		b.AddSequentialScan();
		PixelBuffer p = Decode(b.Build(), out JpegInfo info);
		Assert.Equal(expected, info.ColorSpace.ToString());
		Assert.Equal(PixelLayout.Format24bppRgb, p.Layout);
		ReadOnlySpan<byte> px = p.Row(4).Slice(12, 3);
		int expectedR = (255 - c) * (255 - k) / 255;
		int expectedG = (255 - m) * (255 - k) / 255;
		int expectedB = (255 - ye) * (255 - k) / 255;
		Assert.InRange(px[2], expectedR - 2, expectedR + 2);
		Assert.InRange(px[1], expectedG - 2, expectedG + 2);
		Assert.InRange(px[0], expectedB - 2, expectedB + 2);
	}

	[Fact]
	public void TruncatedBaselineKeepsTheDecodedPartAndFillsGrey()
	{
		PixelBuffer source = JpegTestImages.Colour(64, 64, 9);
		byte[] file = JpegEncoder.Encode(source, new JpegEncoderOptions { Quality = 90 });
		PixelBuffer full = JpegTestImages.DecodePixels(file);
		int sos = IndexOf(file, 0xDA);
		byte[] truncated = file.AsSpan(0, sos + ((file.Length - sos) / 2)).ToArray();
		PixelBuffer part = Decode(truncated, out JpegInfo info);
		Assert.True(info.HadErrors);

		// The first MCU row (16 lines) is complete and identical; the last row is grey.
		for (int y = 0; y < 8; y++)
		{
			Assert.True(full.Row(y).SequenceEqual(part.Row(y)));
		}

		Assert.All(part.Row(63).ToArray(), v => Assert.Equal(128, v));
	}

	[Fact]
	public void TruncatedProgressiveKeepsEarlierScans()
	{
		JpegStreamBuilder b = Colour(40, 40, 2);
		b.Progressive = true;
		b.AddProgressiveScript();
		byte[] file = b.Build();
		PixelBuffer full = Decode(file, out _);

		// Cut in the middle of the last scan: the image is close to the full one.
		int lastSos = file.Length - 1;
		while (!(file[lastSos] == 0xFF && file[lastSos + 1] == 0xDA))
		{
			lastSos--;
		}

		byte[] truncated = file.AsSpan(0, lastSos + ((file.Length - lastSos) / 2)).ToArray();
		PixelBuffer part = Decode(truncated, out JpegInfo info);
		Assert.True(JpegTestImages.Psnr(full, part) > 30);
	}

	[Fact]
	public void TruncatedBeforeImageDataIsInvalid()
	{
		byte[] file = JpegEncoder.Encode(JpegTestImages.Colour(16, 16));
		int sos = IndexOf(file, 0xDA);
		Assert.Throws<InvalidDataException>(() => JpegDecoder.Decode(file.AsSpan(0, sos - 1)));
		Assert.Throws<InvalidDataException>(() => JpegDecoder.Decode(file.AsSpan(0, 2)));
	}

	[Fact]
	public void CorruptIntervalIsSkippedAtTheNextRestartMarker()
	{
		PixelBuffer source = JpegTestImages.Colour(128, 64, 11);
		byte[] file = JpegEncoder.Encode(source, new JpegEncoderOptions { Quality = 85, RestartInterval = 2 });
		PixelBuffer clean = JpegTestImages.DecodePixels(file);

		// Damage the entropy data after RST1 (MCUs 4 and 5 of the first MCU row of 8).
		int rst1 = IndexOf(file, 0xD1);
		for (int i = rst1 + 3; i < rst1 + 20; i++)
		{
			file[i] = 0xA5;
		}

		// The garbage may or may not form valid codes, so HadErrors is not asserted.
		PixelBuffer damaged = Decode(file, out _);

		// Everything from the second MCU row on decodes as in the clean file (row 16 still blends chroma of row 15).
		for (int y = 18; y < 64; y++)
		{
			Assert.True(clean.Row(y).SequenceEqual(damaged.Row(y)), $"row {y}");
		}

		// The first MCUs before the damage too.
		Assert.True(clean.Row(0)[..(32 * 3)].SequenceEqual(damaged.Row(0)[..(32 * 3)]));
	}

	[Fact]
	public void MissingRestartMarkersResynchronizeByNumber()
	{
		PixelBuffer source = JpegTestImages.Colour(128, 16, 12);
		byte[] file = JpegEncoder.Encode(source, new JpegEncoderOptions { Quality = 85, RestartInterval = 1 });
		PixelBuffer clean = JpegTestImages.DecodePixels(file);

		// Remove the interval between RST2 and RST3 entirely (MCU 3 is lost, MCUs 4.. keep their positions; pixel 64
		// still blends the chroma of MCU 3).
		int rst2 = IndexOf(file, 0xD2);
		int rst3 = IndexOf(file, 0xD3);
		byte[] cut = file.Take(rst2 - 1).Concat(file.Skip(rst3 - 1)).ToArray();
		PixelBuffer damaged = Decode(cut, out JpegInfo info);
		Assert.True(info.HadErrors);
		for (int y = 0; y < 16; y++)
		{
			Assert.True(clean.Row(y)[(66 * 3)..].SequenceEqual(damaged.Row(y)[(66 * 3)..]), $"row {y}");
		}
	}

	[Theory]
	[InlineData(0xC3)]
	[InlineData(0xC5)]
	[InlineData(0xC9)]
	[InlineData(0xCA)]
	[InlineData(0xCB)]
	public void UnsupportedProcessesThrowNotSupported(int marker)
	{
		byte[] file = JpegEncoder.Encode(JpegTestImages.Colour(16, 16));
		file[IndexOf(file, 0xC0)] = (byte)marker;
		Assert.Throws<NotSupportedException>(() => JpegDecoder.Decode(file));
	}

	[Fact]
	public void TwelveBitSamplesThrowNotSupported()
	{
		byte[] file = JpegEncoder.Encode(JpegTestImages.Colour(16, 16));
		int sof = IndexOf(file, 0xC0);
		file[sof + 3] = 12;
		Assert.Throws<NotSupportedException>(() => JpegDecoder.Decode(file));
	}

	[Fact]
	public void ExtendedSequentialWithSixteenBitTablesDecodes()
	{
		JpegStreamBuilder b = Colour(20, 20, 300);
		b.AddSequentialScan();
		PixelBuffer p = Decode(b.Build(), out JpegInfo info);
		Assert.False(info.Progressive);
		Assert.Equal(20, p.Width);
	}

	[Fact]
	public void LimitsAreCheckedBeforeAllocating()
	{
		byte[] file = JpegEncoder.Encode(JpegTestImages.Colour(64, 64));
		var limits = new CodecLimits { MaxPixels = 1000 };
		Assert.Throws<InvalidDataException>(() => JpegDecoder.Decode(file, limits));
		Assert.Throws<InvalidDataException>(() => JpegDecoder.Decode(file, new CodecLimits { MaxDimension = 32 }));
		Assert.Throws<InvalidDataException>(() => JpegDecoder.Decode(file, new CodecLimits { MaxTotalBytes = 10_000 }));
	}

	[Fact]
	public void StreamOverloadDecodes()
	{
		byte[] file = JpegEncoder.Encode(JpegTestImages.Colour(20, 10));
		DecodedImage image = JpegDecoder.Decode(new MemoryStream(file));
		Assert.Equal(JpegDecoder.FormatGuid, image.RawFormat);
		Assert.Single(image.Frames);
		Assert.True(JpegDecoder.IsJpeg(file));
	}

	internal static int IndexOf(byte[] file, byte marker)
	{
		for (int i = 0; i + 1 < file.Length; i++)
		{
			if (file[i] == 0xFF && file[i + 1] == marker)
			{
				return i + 1;
			}
		}

		throw new InvalidOperationException("marker not found");
	}
}
