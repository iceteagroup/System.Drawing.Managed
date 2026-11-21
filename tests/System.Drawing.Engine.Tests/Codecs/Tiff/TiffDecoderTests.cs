// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Codecs.Tiff;
using System.Drawing.Engine.Pixels;
using System.IO.Compression;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.Tiff;

/// <summary>Decoding of hand-built TIFF files, one feature at a time (TIFF 6.0 sections 2-24, Technical Note 2).</summary>
public class TiffDecoderTests
{
	private static readonly byte[] Rgb2x2 = { 255, 0, 0, 0, 255, 0, 0, 0, 255, 10, 20, 30 };

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void DecodesUncompressedRgbInBothByteOrders(bool bigEndian)
	{
		var b = new TiffTestBuilder(bigEndian);
		b.AddPage().Basic(2, 2, 8, 3, 2).Chunk(Rgb2x2);
		DecodedImage image = TiffDecoder.Decode(b.Build());
		PixelBuffer p = Assert.Single(image.Frames).Pixels;
		Assert.Equal(RawFormats.Tiff, image.RawFormat);
		Assert.Equal(PixelLayout.Format24bppRgb, p.Layout);
		Assert.Equal(0xFFFF0000u, PixelTestHelper.Argb(p, 0, 0));
		Assert.Equal(0xFF00FF00u, PixelTestHelper.Argb(p, 1, 0));
		Assert.Equal(0xFF0000FFu, PixelTestHelper.Argb(p, 0, 1));
		Assert.Equal(0xFF0A141Eu, PixelTestHelper.Argb(p, 1, 1));
	}

	[Fact]
	public void DecodesGreyAndWhiteIsZero()
	{
		var b = new TiffTestBuilder();
		b.AddPage().Basic(3, 1, 8, 1, 1).Chunk(new byte[] { 0, 128, 255 });
		b.AddPage().Basic(3, 1, 8, 1, 0).Chunk(new byte[] { 0, 128, 255 });
		DecodedImage image = TiffDecoder.Decode(b.Build());
		Assert.Equal(2, image.Frames.Count);
		PixelBuffer grey = image.Frames[0].Pixels;
		Assert.Equal(PixelLayout.Format8bppIndexed, grey.Layout);
		Assert.Equal(PaletteFlagsKind.GrayScale, grey.PaletteFlags);
		Assert.Equal(new[] { 0, 128, 255 }, new[] { PixelTestHelper.Index(grey, 0, 0), PixelTestHelper.Index(grey, 1, 0), PixelTestHelper.Index(grey, 2, 0) });
		Assert.Equal(0xFF808080u, PixelTestHelper.Argb(grey, 1, 0));
		PixelBuffer inverted = image.Frames[1].Pixels;
		Assert.Equal(0xFFFFFFFFu, PixelTestHelper.Argb(inverted, 0, 0));
		Assert.Equal(0xFF000000u, PixelTestHelper.Argb(inverted, 2, 0));
	}

	[Fact]
	public void DecodesBilevelWhiteIsZeroAsBlackFirstPalette()
	{
		// 10 pixels: black, white, black x 8 (WhiteIsZero: 1 = black).
		var b = new TiffTestBuilder();
		b.AddPage().Basic(10, 1, 1, 1, 0).Chunk(new byte[] { 0b1011_1111, 0b1100_0000 });
		PixelBuffer p = TiffDecoder.Decode(b.Build()).Frames[0].Pixels;
		Assert.Equal(PixelLayout.Format1bppIndexed, p.Layout);
		Assert.Equal(new uint[] { 0xFF000000, 0xFFFFFFFF }, p.Palette);
		Assert.Equal(0, PixelTestHelper.Index(p, 0, 0));
		Assert.Equal(1, PixelTestHelper.Index(p, 1, 0));
		Assert.Equal(0, PixelTestHelper.Index(p, 9, 0));
		Assert.Equal(0, p.Data[1] & 0x3F);
	}

	[Theory]
	[InlineData(2, (int)PixelLayout.Format4bppIndexed)]
	[InlineData(4, (int)PixelLayout.Format4bppIndexed)]
	[InlineData(8, (int)PixelLayout.Format8bppIndexed)]
	public void DecodesPaletteImages(int bits, int layout)
	{
		int entries = 1 << bits;
		int[] map = new int[3 * entries];
		for (int i = 0; i < entries; i++)
		{
			map[i] = i * 257 * (255 / (entries - 1));
			map[entries + i] = 0xFFFF - map[i];
			map[(2 * entries) + i] = 0x8080;
		}

		// Pixels 0, 1, max, 1 packed at the bit depth.
		int[] values = { 0, 1, entries - 1, 1 };
		byte[] row = new byte[(4 * bits + 7) / 8];
		for (int i = 0; i < 4; i++)
		{
			int bit = i * bits;
			row[bit >> 3] |= (byte)(values[i] << (8 - bits - (bit & 7)));
		}

		var b = new TiffTestBuilder();
		b.AddPage().Basic(4, 1, bits, 1, 3).Short(320, map).Chunk(row);
		PixelBuffer p = TiffDecoder.Decode(b.Build()).Frames[0].Pixels;
		Assert.Equal((PixelLayout)layout, p.Layout);
		Assert.Equal(entries, p.Palette!.Length);
		for (int i = 0; i < 4; i++)
		{
			Assert.Equal(values[i], PixelTestHelper.Index(p, i, 0));
		}

		Assert.Equal(0xFF00FF80u, p.Palette[0]);
		Assert.Equal(0xFFFF0080u, p.Palette[entries - 1]);
	}

	[Fact]
	public void ColorMapWithEightBitValuesIsAccepted()
	{
		int[] map = new int[3 * 2];
		map[1] = 255;
		map[3] = 200;
		var b = new TiffTestBuilder();
		b.AddPage().Basic(2, 1, 1, 1, 3).Short(320, map).Chunk(new byte[] { 0b0100_0000 });
		PixelBuffer p = TiffDecoder.Decode(b.Build()).Frames[0].Pixels;
		Assert.Equal(0xFFFFC800u, p.Palette![1]);
	}

	[Theory]
	[InlineData(2, 0x80, 0x40)]
	[InlineData(1, 0x80, 0x80)]
	public void DecodesRgbaWithUnassociatedAndAssociatedAlpha(int extra, byte alpha, byte storedRed)
	{
		var b = new TiffTestBuilder();
		b.AddPage().Basic(1, 1, 8, 4, 2).Short(338, extra).Chunk(new[] { storedRed, (byte)0, (byte)0, alpha });
		PixelBuffer p = TiffDecoder.Decode(b.Build()).Frames[0].Pixels;
		Assert.Equal(PixelLayout.Format32bppArgb, p.Layout);
		uint argb = PixelTestHelper.Argb(p, 0, 0);
		Assert.Equal(alpha, (int)(argb >> 24));
		int expectedRed = extra == 2 ? storedRed : 255;
		Assert.InRange((int)((argb >> 16) & 0xFF), expectedRed - 1, expectedRed);
	}

	[Fact]
	public void DecodesSixteenBitBigEndianToWide()
	{
		var b = new TiffTestBuilder(bigEndian: true);
		byte[] data = new byte[6];
		BinaryPrimitives.WriteUInt16BigEndian(data, 65535);
		BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(2), 32768);
		BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(4), 0);
		b.AddPage().Basic(1, 1, 16, 3, 2).Chunk(data);
		PixelBuffer p = TiffDecoder.Decode(b.Build()).Frames[0].Pixels;
		Assert.Equal(PixelLayout.Format48bppRgb, p.Layout);
		(int blue, int green, int red, _) = PixelTestHelper.Wide(p, 0, 0);
		Assert.Equal(8192, red);
		Assert.Equal(WideSamples.ColorToWide[32768], green);
		Assert.Equal(0, blue);
	}

	[Fact]
	public void DecodesSixteenBitGreyWithAlphaToWideArgb()
	{
		var b = new TiffTestBuilder();
		b.AddPage().Basic(1, 1, 16, 2, 1).Short(338, 2).Chunk(new byte[] { 0xFF, 0xFF, 0x00, 0x80 });
		PixelBuffer p = TiffDecoder.Decode(b.Build()).Frames[0].Pixels;
		Assert.Equal(PixelLayout.Format64bppArgb, p.Layout);
		(int blue, _, int red, int a) = PixelTestHelper.Wide(p, 0, 0);
		Assert.Equal(8192, red);
		Assert.Equal(8192, blue);
		Assert.Equal(WideSamples.AlphaToWide(0x8000), a);
	}

	[Fact]
	public void DecodesCmyk()
	{
		var b = new TiffTestBuilder();
		b.AddPage().Basic(3, 1, 8, 4, 5).Chunk(new byte[] { 255, 0, 0, 0, 0, 0, 0, 255, 0, 0, 0, 0 });
		PixelBuffer p = TiffDecoder.Decode(b.Build()).Frames[0].Pixels;
		Assert.Equal(PixelLayout.Format24bppRgb, p.Layout);
		Assert.Equal(0xFF00FFFFu, PixelTestHelper.Argb(p, 0, 0));
		Assert.Equal(0xFF000000u, PixelTestHelper.Argb(p, 1, 0));
		Assert.Equal(0xFFFFFFFFu, PixelTestHelper.Argb(p, 2, 0));
	}

	[Fact]
	public void DecodesSubsampledYCbCrDataUnits()
	{
		// 4 x 2 image, 2 x 2 subsampling: two data units of Y00 Y01 Y10 Y11 Cb Cr (TIFF 6.0 section 21).
		byte[] units =
		{
			10, 20, 30, 40, 128, 128,
			100, 100, 100, 100, 128, 228,
		};
		var b = new TiffTestBuilder();
		b.AddPage().Basic(4, 2, 8, 3, 6).Short(530, 2, 2).Chunk(units);
		PixelBuffer p = TiffDecoder.Decode(b.Build()).Frames[0].Pixels;
		Assert.Equal(PixelLayout.Format24bppRgb, p.Layout);
		Assert.Equal(0xFF0A0A0Au, PixelTestHelper.Argb(p, 0, 0));
		Assert.Equal(0xFF141414u, PixelTestHelper.Argb(p, 1, 0));
		Assert.Equal(0xFF1E1E1Eu, PixelTestHelper.Argb(p, 0, 1));
		Assert.Equal(0xFF282828u, PixelTestHelper.Argb(p, 1, 1));

		// Cr = +100: R = Y + 1.402 * 100, G = Y - 0.714136 * 100, B = Y.
		uint c = PixelTestHelper.Argb(p, 3, 1);
		Assert.Equal(240, (int)((c >> 16) & 0xFF));
		Assert.InRange((int)((c >> 8) & 0xFF), 28, 29);
		Assert.Equal(100, (int)(c & 0xFF));
	}

	[Fact]
	public void DecodesYCbCrWithOddSizeAndHorizontalOnlySubsampling()
	{
		// 3 x 1 image, 2 x 1 subsampling: two units (the second covers one visible pixel).
		byte[] units = { 50, 60, 128, 128, 70, 0, 128, 128 };
		var b = new TiffTestBuilder();
		b.AddPage().Basic(3, 1, 8, 3, 6).Short(530, 2, 1).Chunk(units);
		PixelBuffer p = TiffDecoder.Decode(b.Build()).Frames[0].Pixels;
		Assert.Equal(0xFF323232u, PixelTestHelper.Argb(p, 0, 0));
		Assert.Equal(0xFF3C3C3Cu, PixelTestHelper.Argb(p, 1, 0));
		Assert.Equal(0xFF464646u, PixelTestHelper.Argb(p, 2, 0));
	}

	[Fact]
	public void DecodesPlanarStrips()
	{
		var b = new TiffTestBuilder();
		b.AddPage().Basic(2, 2, 8, 3, 2, rowsPerStrip: 1).Short(284, 2)
			.Chunk(new byte[] { 255, 0 }).Chunk(new byte[] { 0, 10 })
			.Chunk(new byte[] { 0, 255 }).Chunk(new byte[] { 0, 20 })
			.Chunk(new byte[] { 0, 0 }).Chunk(new byte[] { 255, 30 });
		PixelBuffer p = TiffDecoder.Decode(b.Build()).Frames[0].Pixels;
		Assert.Equal(0xFFFF0000u, PixelTestHelper.Argb(p, 0, 0));
		Assert.Equal(0xFF00FF00u, PixelTestHelper.Argb(p, 1, 0));
		Assert.Equal(0xFF0000FFu, PixelTestHelper.Argb(p, 0, 1));
		Assert.Equal(0xFF0A141Eu, PixelTestHelper.Argb(p, 1, 1));
	}

	[Fact]
	public void DecodesTilesClippedAtTheEdges()
	{
		// 20 x 18 grey image in 16 x 16 tiles: 2 x 2 tiles, each filled with its own value.
		var b = new TiffTestBuilder();
		TiffTestBuilder.Page page = b.AddPage();
		page.Tiled = true;
		page.Long(256, 20).Long(257, 18).Short(258, 8).Short(259, 1).Short(262, 1).Short(277, 1).Long(322, 16).Long(323, 16);
		for (int t = 0; t < 4; t++)
		{
			byte[] tile = new byte[256];
			Array.Fill(tile, (byte)(t * 60));
			page.Chunk(tile);
		}

		PixelBuffer p = TiffDecoder.Decode(b.Build()).Frames[0].Pixels;
		Assert.Equal(0, PixelTestHelper.Index(p, 15, 15));
		Assert.Equal(60, PixelTestHelper.Index(p, 16, 0));
		Assert.Equal(60, PixelTestHelper.Index(p, 19, 15));
		Assert.Equal(120, PixelTestHelper.Index(p, 0, 17));
		Assert.Equal(180, PixelTestHelper.Index(p, 19, 17));
	}

	[Fact]
	public void DecodesPackBitsLzwAndDeflateStrips()
	{
		byte[] raw = new byte[3 * 40 * 5];
		new Random(4).NextBytes(raw.AsSpan(0, 100));
		var packed = new TiffByteSink();
		for (int r = 0; r < 5; r++)
		{
			TiffPackBits.EncodeRow(raw.AsSpan(r * 120, 120), packed);
		}

		var lzw = new TiffByteSink();
		TiffLzw.Encode(raw, lzw);
		using var deflated = new MemoryStream();
		using (var z = new ZLibStream(deflated, CompressionLevel.Optimal, leaveOpen: true))
		{
			z.Write(raw);
		}

		var b = new TiffTestBuilder();
		b.AddPage().Basic(40, 5, 8, 3, 2, 32773).Chunk(packed.ToArray());
		b.AddPage().Basic(40, 5, 8, 3, 2, 5).Chunk(lzw.ToArray());
		b.AddPage().Basic(40, 5, 8, 3, 2, 8).Chunk(deflated.ToArray());
		b.AddPage().Basic(40, 5, 8, 3, 2, 32946).Chunk(deflated.ToArray());
		DecodedImage image = TiffDecoder.Decode(b.Build());
		Assert.Equal(4, image.Frames.Count);
		foreach (DecodedFrame f in image.Frames)
		{
			for (int y = 0; y < 5; y++)
			{
				byte[] expected = raw.AsSpan(y * 120, 120).ToArray();
				byte[] actual = f.Pixels.Row(y).ToArray();
				for (int i = 0; i < 120; i += 3)
				{
					(actual[i], actual[i + 2]) = (actual[i + 2], actual[i]);
				}

				Assert.Equal(expected, actual);
			}
		}
	}

	[Theory]
	[InlineData(8)]
	[InlineData(16)]
	public void UndoesHorizontalPredictor(int bits)
	{
		int width = 7;
		int bytesPerSample = bits / 8;
		byte[] raw = new byte[width * 3 * bytesPerSample * 2];
		new Random(bits).NextBytes(raw);
		byte[] differenced = (byte[])raw.Clone();
		int rowBytes = width * 3 * bytesPerSample;
		for (int r = 0; r < 2; r++)
		{
			for (int i = width - 1; i >= 1; i--)
			{
				for (int c = 0; c < 3; c++)
				{
					int at = (r * rowBytes) + (((i * 3) + c) * bytesPerSample);
					int before = at - (3 * bytesPerSample);
					if (bits == 8)
					{
						differenced[at] = (byte)(raw[at] - raw[before]);
					}
					else
					{
						ushort v = (ushort)(BinaryPrimitives.ReadUInt16BigEndian(raw.AsSpan(at)) - BinaryPrimitives.ReadUInt16BigEndian(raw.AsSpan(before)));
						BinaryPrimitives.WriteUInt16BigEndian(differenced.AsSpan(at), v);
					}
				}
			}
		}

		var lzw = new TiffByteSink();
		TiffLzw.Encode(differenced, lzw);
		var plain = new TiffTestBuilder(bigEndian: true);
		plain.AddPage().Basic(width, 2, bits, 3, 2).Chunk(raw);
		var predicted = new TiffTestBuilder(bigEndian: true);
		predicted.AddPage().Basic(width, 2, bits, 3, 2, 5).Short(317, 2).Chunk(lzw.ToArray());
		Assert.True(PixelTestHelper.SamePixels(TiffDecoder.Decode(plain.Build()).Frames[0].Pixels, TiffDecoder.Decode(predicted.Build()).Frames[0].Pixels));
	}

	[Fact]
	public void DecodesGroup3TwoDimensionalWithFillOrder2()
	{
		// Row 0 one-dimensional (tag bit 1), rows 1 and 2 two-dimensional (tag bit 0), each after an EOL.
		const string Eol = "000000000001";
		string bits = Eol + "1" + "00110101" + "000101" + Eol + "0" + "11" + Eol + "0" + "001" + "10011" + "0000110111";
		byte[] data = TiffPrimitiveTests.Bits(bits);
		byte[] reversed = new byte[data.Length];
		for (int i = 0; i < data.Length; i++)
		{
			int r = 0;
			for (int k = 0; k < 8; k++)
			{
				r |= ((data[i] >> k) & 1) << (7 - k);
			}

			reversed[i] = (byte)r;
		}

		var b = new TiffTestBuilder();
		b.AddPage().Basic(8, 3, 1, 1, 0, 3).Long(292, 1).Short(266, 2).Chunk(reversed);
		PixelBuffer p = TiffDecoder.Decode(b.Build()).Frames[0].Pixels;
		Assert.Equal(PixelLayout.Format1bppIndexed, p.Layout);

		// Black, black, white (index 0 is black).
		Assert.Equal(0x00, p.Data[0]);
		Assert.Equal(0x00, p.Data[p.Stride]);
		Assert.Equal(0xFF, p.Data[2 * p.Stride]);
	}

	[Fact]
	public void DecodesJpegCompressedStripsWithAndWithoutSharedTables()
	{
		PixelBuffer source = Jpeg.JpegTestImages.Colour(40, 24);
		byte[] jpeg = JpegEncoder.Encode(source, new JpegEncoderOptions { Quality = 90 });
		PixelBuffer reference = JpegDecoder.Decode(jpeg).Frames[0].Pixels;
		(byte[] tables, byte[] abbreviated) = SplitTables(jpeg);

		var b = new TiffTestBuilder();
		b.AddPage().Basic(40, 24, 8, 3, 6, 7).Chunk(jpeg);
		b.AddPage().Basic(40, 24, 8, 3, 6, 7).Raw(347, 7, tables, tables.Length).Chunk(abbreviated);
		DecodedImage image = TiffDecoder.Decode(b.Build());
		Assert.Equal(2, image.Frames.Count);
		foreach (DecodedFrame f in image.Frames)
		{
			Assert.Equal(PixelLayout.Format24bppRgb, f.Pixels.Layout);
			Assert.True(PixelTestHelper.SamePixels(reference, f.Pixels));
		}
	}

	[Fact]
	public void DecodesGreyJpegTiles()
	{
		var grey = new PixelBuffer(16, 16, PixelLayout.Format8bppIndexed) { Palette = TiffPageDecoder.GreyPalette(8) };
		for (int i = 0; i < grey.Span.Length; i++)
		{
			grey.Data[i] = (byte)(i % 16 * 16);
		}

		byte[] jpeg = JpegEncoder.Encode(grey, new JpegEncoderOptions { Quality = 95 });
		var b = new TiffTestBuilder();
		TiffTestBuilder.Page page = b.AddPage();
		page.Tiled = true;
		page.Long(256, 20).Long(257, 16).Short(258, 8).Short(259, 7).Short(262, 1).Short(277, 1).Long(322, 16).Long(323, 16).Chunk(jpeg).Chunk(jpeg);
		PixelBuffer p = TiffDecoder.Decode(b.Build()).Frames[0].Pixels;
		Assert.Equal(PixelLayout.Format8bppIndexed, p.Layout);
		Assert.InRange(PixelTestHelper.Index(p, 17, 3), 10, 22);
		Assert.InRange(PixelTestHelper.Index(p, 15, 0), 230, 255);
	}

	[Fact]
	public void ReadsResolutionInInchesAndCentimetres()
	{
		var b = new TiffTestBuilder();
		b.AddPage().Basic(1, 1, 8, 1, 1).Rational(282, 300, 1).Rational(283, 150, 1).Chunk(new byte[1]);
		b.AddPage().Basic(1, 1, 8, 1, 1).Rational(282, 11811, 100).Rational(283, 11811, 100).Short(296, 3).Chunk(new byte[1]);
		DecodedImage image = TiffDecoder.Decode(b.Build());
		Assert.Equal(300f, image.Frames[0].Pixels.DpiX);
		Assert.Equal(150f, image.Frames[0].Pixels.DpiY);
		Assert.InRange(image.Frames[1].Pixels.DpiX, 299.9f, 300.1f);
	}

	[Fact]
	public void ReadsPropertiesIncludingExifAndGpsAsLittleEndian()
	{
		var b = new TiffTestBuilder(bigEndian: true);
		TiffTestBuilder.Page page = b.AddPage().Basic(1, 1, 8, 1, 1).Ascii(0x010F, "Maker").Chunk(new byte[1]);
		page.SubIfds.Add((0x8769, new() { (0x829A, 5, TiffTestBuilder.Longs(1, 250), 1) }));
		page.SubIfds.Add((0x8825, new() { (0x0000, 1, new byte[] { 2, 3, 0, 0 }, 4) }));
		var image = TiffDecoder.Decode(b.Build(), b.Build().Length, null, out var pages);
		Assert.Single(pages);
		List<PropertyEntry> props = image.Properties;
		Assert.Equal("Maker\0"u8.ToArray(), props.Single(p => p.Id == 0x010F).Value);
		Assert.Equal(new byte[] { 1, 0, 0, 0, 250, 0, 0, 0 }, props.Single(p => p.Id == 0x829A).Value);
		Assert.Equal(new byte[] { 2, 3, 0, 0 }, props.Single(p => p.Id == 0x0000).Value);
		PropertyEntry width = props.Single(p => p.Id == 256);
		Assert.Equal(new byte[] { 1, 0, 0, 0 }, width.Value);
		Assert.Contains(props, p => p.Id == 0x8769);
	}

	[Fact]
	public void MultiPageChainWithLoopAndTransparencyMask()
	{
		var b = new TiffTestBuilder();
		b.AddPage().Basic(1, 1, 8, 1, 1).Chunk(new byte[] { 1 });
		b.AddPage().Basic(1, 1, 1, 1, 4).Chunk(new byte[] { 0 });
		b.AddPage().Basic(2, 1, 8, 1, 1).Chunk(new byte[] { 2, 3 });
		byte[] first = b.Build();
		b.LastNextOffset = BinaryPrimitives.ReadUInt32LittleEndian(first.AsSpan(4));
		byte[] file = b.Build();
		DecodedImage image = TiffDecoder.Decode(file);
		Assert.Equal(2, image.Frames.Count);
		Assert.Equal(2, image.Frames[1].Pixels.Width);
		TiffFile lazy = TiffFile.Open(file, file.Length);
		Assert.Equal(2, lazy.PageCount);
		Assert.Equal(3, PixelTestHelper.Index(lazy.DecodePage(1), 1, 0));
	}

	[Fact]
	public void LaterUnsupportedPageEndsThePageList()
	{
		var b = new TiffTestBuilder();
		b.AddPage().Basic(1, 1, 8, 1, 1).Chunk(new byte[] { 1 });
		b.AddPage().Basic(1, 1, 8, 1, 1, 6).Chunk(new byte[] { 1 });
		Assert.Single(TiffDecoder.Decode(b.Build()).Frames);
	}

	[Fact]
	public void TruncatedAndMissingStripsDecodeAsZero()
	{
		var b = new TiffTestBuilder();
		TiffTestBuilder.Page page = b.AddPage().Basic(4, 2, 8, 1, 1, rowsPerStrip: 1).Chunk(new byte[] { 9, 9 });
		page.Long(273, 0xFFFFFF00, 0xFFFFFF00);
		page.WriteByteCounts = false;
		page.Chunks.Clear();
		Assert.Equal(0, PixelTestHelper.Index(TiffDecoder.Decode(b.Build()).Frames[0].Pixels, 0, 0));

		var c = new TiffTestBuilder();
		c.AddPage().Basic(4, 2, 8, 1, 1).Chunk(new byte[] { 9, 9, 9 });
		PixelBuffer p = TiffDecoder.Decode(c.Build()).Frames[0].Pixels;
		Assert.Equal(9, PixelTestHelper.Index(p, 2, 0));
		Assert.Equal(0, PixelTestHelper.Index(p, 3, 0));
	}

	[Fact]
	public void RejectsInvalidAndUnsupportedFiles()
	{
		Assert.Throws<InvalidDataException>(() => TiffDecoder.Decode(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }));
		Assert.Throws<NotSupportedException>(() => TiffDecoder.Decode(new byte[] { (byte)'I', (byte)'I', 43, 0, 8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }));
		Assert.Throws<InvalidDataException>(() => TiffDecoder.Decode(new byte[] { (byte)'I', (byte)'I', 42, 0, 200, 0, 0, 0 }));

		var oldJpeg = new TiffTestBuilder();
		oldJpeg.AddPage().Basic(1, 1, 8, 3, 6, 6).Chunk(new byte[3]);
		Assert.Throws<NotSupportedException>(() => TiffDecoder.Decode(oldJpeg.Build()));

		var floats = new TiffTestBuilder();
		floats.AddPage().Basic(1, 1, 16, 1, 1).Short(339, 3).Chunk(new byte[2]);
		Assert.Throws<NotSupportedException>(() => TiffDecoder.Decode(floats.Build()));

		var noStrips = new TiffTestBuilder();
		noStrips.AddPage().Basic(1, 1, 8, 1, 1);
		Assert.Throws<InvalidDataException>(() => TiffDecoder.Decode(noStrips.Build()));

		var huge = new TiffTestBuilder();
		huge.AddPage().Basic(60000, 60000, 8, 1, 1).Chunk(new byte[4]);
		Assert.Throws<InvalidDataException>(() => TiffDecoder.Decode(huge.Build()));

		var lab = new TiffTestBuilder();
		lab.AddPage().Basic(1, 1, 8, 3, 8).Chunk(new byte[3]);
		Assert.Throws<NotSupportedException>(() => TiffDecoder.Decode(lab.Build()));
	}

	[Fact]
	public void HugeTileOnTinyImageIsRejectedBeforeAllocating()
	{
		var b = new TiffTestBuilder();
		TiffTestBuilder.Page page = b.AddPage();
		page.Tiled = true;
		page.Long(256, 1).Long(257, 1).Short(258, 8).Short(259, 5).Short(262, 1).Short(277, 1).Long(322, 32768).Long(323, 32768).Chunk(new byte[4]);
		Assert.Throws<InvalidDataException>(() => TiffDecoder.Decode(b.Build()));
	}

	/// <summary>Splits a JPEG into a tables-only stream (SOI, DQT, DHT, EOI) and the rest (SOI, other segments, scan, EOI).</summary>
	private static (byte[] Tables, byte[] Image) SplitTables(byte[] jpeg)
	{
		var tables = new List<byte> { 0xFF, 0xD8 };
		var image = new List<byte> { 0xFF, 0xD8 };
		int p = 2;
		while (p < jpeg.Length)
		{
			byte marker = jpeg[p + 1];
			if (marker == 0xDA)
			{
				image.AddRange(jpeg.AsSpan(p).ToArray());
				break;
			}

			int length = (jpeg[p + 2] << 8) | jpeg[p + 3];
			byte[] segment = jpeg.AsSpan(p, length + 2).ToArray();
			(marker is 0xDB or 0xC4 ? tables : image).AddRange(segment);
			p += length + 2;
		}

		tables.AddRange(new byte[] { 0xFF, 0xD9 });
		return (tables.ToArray(), image.ToArray());
	}
}
