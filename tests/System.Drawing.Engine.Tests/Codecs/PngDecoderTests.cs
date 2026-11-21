// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Pixels;
using System.Text;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs;

public class PngDecoderTests
{
	public static IEnumerable<object[]> Formats()
	{
		int[][] combos =
		{
			new[] { 0, 1 }, new[] { 0, 2 }, new[] { 0, 4 }, new[] { 0, 8 }, new[] { 0, 16 },
			new[] { 2, 8 }, new[] { 2, 16 },
			new[] { 3, 1 }, new[] { 3, 2 }, new[] { 3, 4 }, new[] { 3, 8 },
			new[] { 4, 8 }, new[] { 4, 16 },
			new[] { 6, 8 }, new[] { 6, 16 },
		};
		foreach (int[] c in combos)
		{
			foreach (bool interlaced in new[] { false, true })
			{
				foreach (int filter in new[] { -1, 0, 1, 2, 3, 4 })
				{
					yield return new object[] { c[0], c[1], interlaced, filter };
				}
			}
		}
	}

	internal static int Sample(int x, int y, int c, int depth)
	{
		uint h = (uint)((x * 73856093) ^ (y * 19349663) ^ (c * 83492791) ^ (depth * 2654435761));
		h ^= h >> 13;
		h *= 0x5bd1e995;
		h ^= h >> 15;
		return (int)(h & ((1u << depth) - 1));
	}

	[Theory]
	[MemberData(nameof(Formats))]
	public void DecodesEveryColourTypeBitDepthFilterAndInterlace(int colorType, int depth, bool interlaced, int filter)
	{
		const int W = 19, H = 13;
		PngTestWriter writer = new(W, H, depth, colorType, interlaced) { Filter = filter };
		uint[] palette = Array.Empty<uint>();
		if (colorType == 3)
		{
			int n = 1 << depth;
			byte[] plte = new byte[n * 3];
			palette = new uint[n];
			for (int i = 0; i < n; i++)
			{
				plte[i * 3] = (byte)(i * 37);
				plte[(i * 3) + 1] = (byte)(255 - i);
				plte[(i * 3) + 2] = (byte)(i * 11);
				palette[i] = 0xFF000000u | ((uint)plte[i * 3] << 16) | ((uint)plte[(i * 3) + 1] << 8) | plte[(i * 3) + 2];
			}

			writer.Chunk("PLTE", plte);
		}

		byte[] file = writer.Build((x, y, c) => Sample(x, y, c, depth));
		PixelBuffer p = Decode(file);
		Assert.Equal(W, p.Width);
		Assert.Equal(H, p.Height);
		PixelLayout expectedLayout = (colorType, depth) switch
		{
			(0 or 3, 1) => PixelLayout.Format1bppIndexed,
			(0 or 3, 4) => PixelLayout.Format4bppIndexed,
			(0 or 3, _) when depth <= 8 => PixelLayout.Format8bppIndexed,
			(0 or 2, 16) => PixelLayout.Format48bppRgb,
			(2, 8) => PixelLayout.Format24bppRgb,
			(4 or 6, 8) => PixelLayout.Format32bppArgb,
			_ => PixelLayout.Format64bppArgb,
		};
		Assert.Equal(expectedLayout, p.Layout);

		for (int y = 0; y < H; y++)
		{
			for (int x = 0; x < W; x++)
			{
				int s0 = Sample(x, y, 0, depth), s1 = Sample(x, y, 1, depth), s2 = Sample(x, y, 2, depth), s3 = Sample(x, y, 3, depth);
				if (depth == 16)
				{
					ushort[] w = WideSamples.ColorToWide;
					(int b, int g, int r, int a) = PixelTestHelper.Wide(p, x, y);
					(int er, int eg, int eb, int ea) = colorType switch
					{
						0 => (w[s0], w[s0], w[s0], 8192),
						2 => (w[s0], w[s1], w[s2], 8192),
						4 => (w[s0], w[s0], w[s0], WideSamples.AlphaToWide((ushort)s1)),
						_ => (w[s0], w[s1], w[s2], WideSamples.AlphaToWide((ushort)s3)),
					};
					Assert.Equal((eb, eg, er, ea), (b, g, r, a));
					continue;
				}

				uint expected;
				switch (colorType)
				{
					case 0:
					{
						uint v = (uint)(s0 * 255 / ((1 << depth) - 1));
						expected = 0xFF000000u | (v * 0x010101u);
						Assert.Equal(s0, PixelTestHelper.Index(p, x, y));
						break;
					}

					case 3:
						expected = palette[s0];
						Assert.Equal(s0, PixelTestHelper.Index(p, x, y));
						break;
					case 2:
						expected = 0xFF000000u | ((uint)s0 << 16) | ((uint)s1 << 8) | (uint)s2;
						break;
					case 4:
						expected = ((uint)s1 << 24) | ((uint)s0 * 0x010101u);
						break;
					default:
						expected = ((uint)s3 << 24) | ((uint)s0 << 16) | ((uint)s1 << 8) | (uint)s2;
						break;
				}

				Assert.Equal(expected, PixelTestHelper.Argb(p, x, y));
			}
		}
	}

	[Fact]
	public void PaletteTransparencyGoesToThePaletteAlpha()
	{
		byte[] file = new PngTestWriter(4, 1, 8, 3)
			.Chunk("PLTE", new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255 })
			.Chunk("tRNS", new byte[] { 0, 128 })
			.Build((x, y, c) => x % 3);
		PixelBuffer p = Decode(file);
		Assert.Equal(PixelLayout.Format8bppIndexed, p.Layout);
		Assert.Equal(new uint[] { 0x00FF0000, 0x8000FF00, 0xFF0000FF }, p.Palette);
	}

	[Theory]
	[InlineData(0, 8)]
	[InlineData(0, 4)]
	[InlineData(0, 1)]
	[InlineData(2, 8)]
	public void ColourKeyBecomesAlpha(int colorType, int depth)
	{
		int max = (1 << depth) - 1;
		byte[] key = colorType == 0 ? new byte[] { 0, (byte)max } : new byte[] { 0, 10, 0, 20, 0, 30 };
		byte[] file = new PngTestWriter(2, 1, depth, colorType)
			.Chunk("tRNS", key)
			.Build((x, y, c) => x == 0 ? (colorType == 0 ? max : (c + 1) * 10) : 0);
		PixelBuffer p = Decode(file);
		Assert.Equal(PixelLayout.Format32bppArgb, p.Layout);
		Assert.Equal(0u, PixelTestHelper.Argb(p, 0, 0) >> 24);
		Assert.Equal(0xFF000000u, PixelTestHelper.Argb(p, 1, 0));
	}

	[Fact]
	public void SixteenBitColourKeyGives64bppArgb()
	{
		byte[] file = new PngTestWriter(2, 1, 16, 2)
			.Chunk("tRNS", new byte[] { 1, 0, 2, 0, 3, 0 })
			.Build((x, y, c) => x == 0 ? (c + 1) * 256 : (c + 1) * 256 + 1);
		PixelBuffer p = Decode(file);
		Assert.Equal(PixelLayout.Format64bppArgb, p.Layout);
		Assert.Equal(0, PixelTestHelper.Wide(p, 0, 0).A);
		Assert.Equal(8192, PixelTestHelper.Wide(p, 1, 0).A);
	}

	[Fact]
	public void GammaIsNotAppliedByDefault()
	{
		// GDI+ loads the samples unchanged (GDI+ goldens codecs/decode-png-gamma-*) and reports the gamma as a property.
		byte[] gama = PngTestWriter.Be32(100000);
		DecodedImage image = PngDecoder.Decode(new PngTestWriter(1, 1, 8, 2).Chunk("gAMA", gama).Build((x, y, c) => 64));
		Assert.Equal(0xFF404040u, PixelTestHelper.Argb(image.Frames[0].Pixels, 0, 0));
		PixelBuffer p = PngDecoder.Decode(new PngTestWriter(1, 1, 8, 2).Chunk("gAMA", gama).Build((x, y, c) => 64), PngDecoderOptions.GdiPlus).Frames[0].Pixels;
		Assert.Equal(0xFF404040u, PixelTestHelper.Argb(p, 0, 0));
	}

	[Fact]
	public void GammaOptionIsAppliedOnlyWithoutSrgbOrIcc()
	{
		var options = new PngDecoderOptions { ApplyGamma = true };
		PixelBuffer Gamma(byte[] file) => PngDecoder.Decode(file, options).Frames[0].Pixels;

		// gAMA 1.0 (linear samples): exponent 1 / 2.2.
		byte[] gama = PngTestWriter.Be32(100000);
		PixelBuffer p = Gamma(new PngTestWriter(1, 1, 8, 2).Chunk("gAMA", gama).Build((x, y, c) => 64));
		byte expected = (byte)Math.Round(Math.Pow(64 / 255.0, 1 / 2.2) * 255);
		Assert.Equal(0xFF000000u | (expected * 0x010101u), PixelTestHelper.Argb(p, 0, 0));

		p = Gamma(new PngTestWriter(1, 1, 8, 2).Chunk("gAMA", gama).Chunk("sRGB", new byte[] { 0 }).Build((x, y, c) => 64));
		Assert.Equal(0xFF404040u, PixelTestHelper.Argb(p, 0, 0));

		// gAMA 1/2.2 is the display gamma: unchanged.
		p = Gamma(new PngTestWriter(1, 1, 8, 2).Chunk("gAMA", PngTestWriter.Be32(45455)).Build((x, y, c) => 64));
		Assert.Equal(0xFF404040u, PixelTestHelper.Argb(p, 0, 0));

		// palettes are corrected, alpha is not.
		p = Gamma(new PngTestWriter(1, 1, 8, 6).Chunk("gAMA", gama).Build((x, y, c) => 64));
		Assert.Equal(((uint)64 << 24) | (expected * 0x010101u), PixelTestHelper.Argb(p, 0, 0));
		p = Gamma(new PngTestWriter(1, 1, 8, 3).Chunk("gAMA", gama).Chunk("PLTE", new byte[] { 64, 64, 64 }).Build((x, y, c) => 0));
		Assert.Equal(0xFF000000u | (expected * 0x010101u), p.Palette![0]);
	}

	[Fact]
	public void PhysSetsTheResolutionAndProperties()
	{
		byte[] phys = new byte[9];
		BinaryPrimitives.WriteUInt32BigEndian(phys, 3780);
		BinaryPrimitives.WriteUInt32BigEndian(phys.AsSpan(4), 7559);
		phys[8] = 1;
		DecodedImage image = PngDecoder.Decode(new PngTestWriter(1, 1, 8, 2).Chunk("pHYs", phys).Build((x, y, c) => 0));
		Assert.Equal(96.012f, image.Frames[0].Pixels.DpiX, 3);
		Assert.Equal(192.0f, image.Frames[0].Pixels.DpiY, 1);
		Assert.Contains(image.Properties, p => p.Id == PropertyTags.PixelPerUnitX && BinaryPrimitives.ReadUInt32LittleEndian(p.Value) == 3780);

		phys[8] = 0;
		image = PngDecoder.Decode(new PngTestWriter(1, 1, 8, 2).Chunk("pHYs", phys).Build((x, y, c) => 0));
		Assert.Equal(96f, image.Frames[0].Pixels.DpiX);
	}

	[Fact]
	public void TextChunksBecomePropertyItems()
	{
		byte[] ztxt = Encoding.Latin1.GetBytes("Author\0\0").Concat(Zlib.Compress(Encoding.Latin1.GetBytes("Me"))).ToArray();
		DecodedImage image = PngDecoder.Decode(new PngTestWriter(1, 1, 8, 2)
			.Text("Title", "Hello")
			.Text("Unknown keyword", "dropped")
			.Chunk("zTXt", ztxt)
			.Chunk("iTXt", Encoding.UTF8.GetBytes("Description\0\0\0\0\0ignored"))
			.Chunk("tIME", new byte[] { 0x07, 0xE6, 12, 31, 23, 59, 58 })
			.Chunk("gAMA", PngTestWriter.Be32(45455))
			.Build((x, y, c) => 0));
		Assert.Equal("Hello\0", Encoding.Latin1.GetString(image.Properties.Single(p => p.Id == PropertyTags.ImageTitle).Value));
		Assert.Equal("Me\0", Encoding.Latin1.GetString(image.Properties.Single(p => p.Id == PropertyTags.Artist).Value));
		Assert.Equal("2022:12:31 23:59:58\0", Encoding.Latin1.GetString(image.Properties.Single(p => p.Id == PropertyTags.DateTime).Value));
		Assert.DoesNotContain(image.Properties, p => p.Id == PropertyTags.ImageDescription);
		PropertyEntry gamma = image.Properties.Single(p => p.Id == PropertyTags.Gamma);
		Assert.Equal(PropertyTags.TypeRational, gamma.Type);
		Assert.Equal(100000u, BinaryPrimitives.ReadUInt32LittleEndian(gamma.Value));
		Assert.Equal(45455u, BinaryPrimitives.ReadUInt32LittleEndian(gamma.Value.AsSpan(4)));
		Assert.Equal(RawFormats.Png, image.RawFormat);
	}

	[Fact]
	public void AncillaryChunkWithBadCrcIsIgnoredCriticalThrows()
	{
		byte[] file = new PngTestWriter(1, 1, 8, 2).Text("Title", "x").Build((x, y, c) => 0);
		int text = IndexOf(file, "tEXt");
		file[text + 4] ^= 1;
		DecodedImage image = PngDecoder.Decode(file);
		Assert.Empty(image.Properties);

		file = new PngTestWriter(1, 1, 8, 2).Build((x, y, c) => 0);
		file[IndexOf(file, "IDAT") + 4] ^= 1;
		Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(file));
	}

	[Fact]
	public void ApngChunksAreIgnoredAndTheDefaultImageIsDecoded()
	{
		byte[] file = new PngTestWriter(2, 2, 8, 6)
			.Chunk("acTL", new byte[8])
			.Chunk("fcTL", new byte[26])
			.Build((x, y, c) => 200, s => s.Write(PngTestWriter.ChunkBytes("fdAT", new byte[10])));
		DecodedImage image = PngDecoder.Decode(file);
		Assert.Single(image.Frames);
		Assert.Equal(0xC8C8C8C8u, PixelTestHelper.Argb(image.Frames[0].Pixels, 1, 1));
	}

	[Fact]
	public void MalformedFilesThrowInvalidDataException()
	{
		byte[] good = new PngTestWriter(8, 8, 8, 2).Build((x, y, c) => x);

		// no IDAT.
		Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(good.AsSpan(0, 33).ToArray().Concat(PngTestWriter.ChunkBytes("IEND", default)).ToArray()));

		// truncated inside IDAT.
		Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(good.AsSpan(0, good.Length - 30).ToArray()));

		// image data that ends early.
		byte[] shortData = Zlib.Compress(new byte[10]);
		byte[] file = good.AsSpan(0, 33).ToArray().Concat(PngTestWriter.ChunkBytes("IDAT", shortData)).ToArray();
		Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(file));

		// invalid filter type.
		byte[] raw = new byte[8 * 25];
		raw[0] = 5;
		file = good.AsSpan(0, 33).ToArray().Concat(PngTestWriter.ChunkBytes("IDAT", Zlib.Compress(raw))).ToArray();
		Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(file));

		// unknown critical chunk.
		file = new PngTestWriter(1, 1, 8, 2).Chunk("ABCD", new byte[1]).Build((x, y, c) => 0);
		Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(file));

		// indexed without palette, bad colour type / depth, zero width.
		Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(new PngTestWriter(1, 1, 8, 3).Build((x, y, c) => 0)));
		Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(new PngTestWriter(1, 1, 8, 1).Build((x, y, c) => 0)));
		Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(new PngTestWriter(1, 1, 3, 2).Build((x, y, c) => 0)));
		Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(new PngTestWriter(0, 1, 8, 2).Build((x, y, c) => 0)));

		// limits.
		Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(good, limits: new CodecLimits { MaxPixels = 63 }));
		Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(good, limits: new CodecLimits { MaxDimension = 7 }));
	}

	[Fact]
	public void MissingIendIsAccepted()
	{
		byte[] good = new PngTestWriter(3, 3, 8, 2).Build((x, y, c) => 9);
		PixelBuffer p = Decode(good.AsSpan(0, good.Length - 12).ToArray());
		Assert.Equal(0xFF090909u, PixelTestHelper.Argb(p, 2, 2));
	}

	[Fact]
	public void HugeDimensionsAreRejectedBeforeAllocating()
	{
		byte[] file = new PngTestWriter(1, 1, 8, 6).Build((x, y, c) => 0);
		BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(16), 60000);
		BinaryPrimitives.WriteInt32BigEndian(file.AsSpan(20), 60000);
		BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(29), PngTestWriter.Crc(file.AsSpan(12, 17)));
		Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(file));
		Assert.Equal(60000, PngDecoder.ReadHeader(file).Width);
	}

	[Fact]
	public void VectorizedFiltersMatchTheSpecificationFormulas()
	{
		Random random = new(42);
		foreach (int bpp in new[] { 1, 2, 3, 4, 6, 8 })
		{
			foreach (int length in new[] { 1, 3, 4, 7, 8, 9, 15, 16, 17, 31, 32, 33, 47, 63, 64, 100, 7681 })
			{
				if (length < bpp)
				{
					continue;
				}

				byte[] row = new byte[length], previous = new byte[length];
				random.NextBytes(row);
				random.NextBytes(previous);
				for (int filter = 0; filter <= 4; filter++)
				{
					// reference reconstruction, byte by byte (section 9.2).
					byte[] expected = (byte[])row.Clone();
					for (int i = 0; i < length; i++)
					{
						int a = i >= bpp ? expected[i - bpp] : 0, b = previous[i], c = i >= bpp ? previous[i - bpp] : 0;
						int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
						int predictor = filter switch { 0 => 0, 1 => a, 2 => b, 3 => (a + b) / 2, _ => pa <= pb && pa <= pc ? a : pb <= pc ? b : c };
						expected[i] = (byte)(expected[i] + predictor);
					}

					byte[] actual = (byte[])row.Clone();
					PngFilters.Unfilter(filter, actual, previous, bpp);
					Assert.True(expected.AsSpan().SequenceEqual(actual), $"bpp {bpp} length {length} filter {filter}");

					// and the vectorized encoder filters invert it.
					byte[] padded = new byte[PngFilters.Padding + length], paddedPrevious = new byte[PngFilters.Padding + length];
					expected.CopyTo(padded, PngFilters.Padding);
					previous.CopyTo(paddedPrevious, PngFilters.Padding);
					byte[] outputs = new byte[4 * length];
					long[] sums = new long[5];
					PngFilters.FilterAll(padded, paddedPrevious, bpp, outputs, sums);
					if (filter > 0)
					{
						Assert.True(row.AsSpan().SequenceEqual(outputs.AsSpan((filter - 1) * length, length)), $"filter all bpp {bpp} length {length} filter {filter}");
						Assert.Equal(PngFilters.SumOfAbsoluteValues(row), sums[filter]);
					}
				}
			}
		}
	}

	internal static PixelBuffer Decode(byte[] file) => PngDecoder.Decode(file).Frames[0].Pixels;

	internal static int IndexOf(byte[] file, string type)
	{
		byte[] t = Encoding.ASCII.GetBytes(type);
		return file.AsSpan().IndexOf(t) + 4;
	}
}
