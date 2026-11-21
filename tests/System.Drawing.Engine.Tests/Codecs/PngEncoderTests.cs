// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Pixels;
using System.IO.Compression;
using System.Text;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs;

public class PngEncoderTests
{
	[Theory]
	[InlineData((int)PixelLayout.Format1bppIndexed)]
	[InlineData((int)PixelLayout.Format4bppIndexed)]
	[InlineData((int)PixelLayout.Format8bppIndexed)]
	[InlineData((int)PixelLayout.Format24bppRgb)]
	[InlineData((int)PixelLayout.Format32bppArgb)]
	[InlineData((int)PixelLayout.Format48bppRgb)]
	[InlineData((int)PixelLayout.Format64bppArgb)]
	public void RoundTripIsBitExact(int layout)
	{
		foreach ((int w, int h) in new[] { (1, 1), (7, 3), (33, 17), (64, 5) })
		{
			PixelBuffer source = PixelTestHelper.Random(w, h, (PixelLayout)layout, w * 31 + h);
			if (source.Palette != null && layout != (int)PixelLayout.Format1bppIndexed)
			{
				// a shorter palette is written as is.
				source.Palette = source.Palette.AsSpan(0, source.Palette.Length - 1).ToArray();
				for (int y = 0; y < h; y++)
				{
					for (int x = 0; x < w; x++)
					{
						if (PixelTestHelper.Index(source, x, y) == source.Palette.Length)
						{
							SetIndex(source, x, y, 0);
						}
					}
				}
			}

			foreach (PngFilterStrategy filter in Enum.GetValues<PngFilterStrategy>())
			{
				byte[] png = PngEncoder.Encode(source, new PngEncoderOptions { Filter = filter, Level = 1 });
				PixelBuffer decoded = PngDecoder.Decode(png).Frames[0].Pixels;
				Assert.True(PixelTestHelper.SamePixels(source, decoded), $"{(PixelLayout)layout} {w}x{h} {filter}");
				Assert.Equal(source.Palette, decoded.Palette);
			}
		}
	}

	[Fact]
	public void Rgb32AndPremultipliedAndSixteenBitLayoutsConvert()
	{
		PixelBuffer rgb = PixelTestHelper.Random(5, 4, PixelLayout.Format32bppRgb, 1);
		PixelBuffer decoded = PngDecoder.Decode(PngEncoder.Encode(rgb)).Frames[0].Pixels;
		Assert.Equal(PixelLayout.Format24bppRgb, decoded.Layout);
		AssertSameArgb(rgb, decoded);

		PixelBuffer parg = PixelTestHelper.Random(5, 4, PixelLayout.Format32bppPArgb, 2);
		decoded = PngDecoder.Decode(PngEncoder.Encode(parg)).Frames[0].Pixels;
		Assert.Equal(PixelLayout.Format32bppArgb, decoded.Layout);
		for (int y = 0; y < 4; y++)
		{
			for (int x = 0; x < 5; x++)
			{
				// re-premultiplying the decoded colour gives the source back within rounding.
				uint d = PixelTestHelper.Argb(decoded, x, y);
				int a = (int)(d >> 24);
				Span<byte> s = parg.Data.AsSpan((y * parg.Stride) + (x * 4), 4);
				Assert.Equal(s[3], a);
				Assert.InRange(((int)(d & 0xFF) * a / 255.0) - s[0], -1, 1);
			}
		}

		foreach (PixelLayout layout in new[] { PixelLayout.Format16bppRgb555, PixelLayout.Format16bppRgb565, PixelLayout.Format16bppArgb1555 })
		{
			PixelBuffer p = PixelTestHelper.Random(6, 3, layout, 3);
			decoded = PngDecoder.Decode(PngEncoder.Encode(p)).Frames[0].Pixels;
			AssertSameArgb(p, decoded);
		}

		PixelBuffer pwide = PixelTestHelper.Random(4, 4, PixelLayout.Format64bppPArgb, 4);
		decoded = PngDecoder.Decode(PngEncoder.Encode(pwide)).Frames[0].Pixels;
		Assert.Equal(PixelLayout.Format64bppArgb, decoded.Layout);

		Assert.Throws<NotSupportedException>(() => PngEncoder.Encode(new PixelBuffer(1, 1, PixelLayout.Format16bppGrayScale)));
	}

	[Fact]
	public void WritesPhysAndOptionalGammaAndText()
	{
		PixelBuffer p = new(2, 2, PixelLayout.Format24bppRgb) { DpiX = 72, DpiY = 300 };
		byte[] png = PngEncoder.Encode(p, new PngEncoderOptions
		{
			Gamma = 1 / 2.2,
			Properties = new[] { PropertyTags.Ascii(PropertyTags.ImageTitle, "Title text"), PropertyTags.Ascii(PropertyTags.HostComputer, "x") },
		});
		DecodedImage image = PngDecoder.Decode(png);
		Assert.Equal(72f, image.Frames[0].Pixels.DpiX, 1);
		Assert.Equal(300f, image.Frames[0].Pixels.DpiY, 1);
		Assert.Equal(45455u, BinaryPrimitives.ReadUInt32LittleEndian(image.Properties.Single(e => e.Id == PropertyTags.Gamma).Value.AsSpan(4)));
		Assert.Equal("Title text\0", Encoding.Latin1.GetString(image.Properties.Single(e => e.Id == PropertyTags.ImageTitle).Value));

		png = PngEncoder.Encode(p);
		Assert.Equal(-1, png.AsSpan().IndexOf("gAMA"u8));
		Assert.Equal(-1, PngEncoder.Encode(p, new PngEncoderOptions { WriteResolution = false }).AsSpan().IndexOf("pHYs"u8));
	}

	[Fact]
	public void PaletteTransparencyIsWrittenAsTrns()
	{
		PixelBuffer p = new(2, 1, PixelLayout.Format8bppIndexed) { Palette = new uint[] { 0xFF102030, 0x00405060, 0xFF708090 } };
		p.Data[1] = 1;
		byte[] png = PngEncoder.Encode(p);
		int trns = png.AsSpan().IndexOf("tRNS"u8);
		Assert.True(trns > 0);
		Assert.Equal(2u, BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(trns - 4)));
		Assert.Equal(p.Palette, PngDecoder.Decode(png).Frames[0].Pixels.Palette);
	}

	[Fact]
	public void LargeImagesAreSplitInIdatChunksAndCompress()
	{
		PixelBuffer p = new(512, 512, PixelLayout.Format32bppArgb);
		for (int y = 0; y < 512; y++)
		{
			for (int x = 0; x < 512; x++)
			{
				BinaryPrimitives.WriteUInt32LittleEndian(p.Data.AsSpan((y * p.Stride) + (x * 4)), 0xFF000000u | (uint)(x << 8) | (uint)y);
			}
		}

		byte[] png = PngEncoder.Encode(p, new PngEncoderOptions { MaxIdatSize = 1000 });
		Assert.True(png.Length < p.Span.Length / 10, png.Length.ToString());
		Assert.True(PixelTestHelper.SamePixels(p, PngDecoder.Decode(png).Frames[0].Pixels));
		byte[] none = PngEncoder.Encode(p, new PngEncoderOptions { Level = 0 });
		Assert.True(none.Length > p.Span.Length);
	}

	internal static void AssertSameArgb(PixelBuffer expected, PixelBuffer actual)
	{
		for (int y = 0; y < expected.Height; y++)
		{
			for (int x = 0; x < expected.Width; x++)
			{
				Assert.Equal(PixelTestHelper.Argb(expected, x, y), PixelTestHelper.Argb(actual, x, y));
			}
		}
	}

	private static void SetIndex(PixelBuffer p, int x, int y, int value)
	{
		int bits = PixelLayoutInfo.BitsPerPixel(p.Layout);
		int bit = x * bits;
		ref byte b = ref p.Data[(y * p.Stride) + (bit >> 3)];
		int shift = 8 - bits - (bit & 7);
		int mask = ((1 << bits) - 1) << shift;
		b = (byte)((b & ~mask) | (value << shift));
	}
}

public class ChecksumTests
{
	[Fact]
	public void Crc32MatchesTheCheckValue()
	{
		Assert.Equal(0xCBF43926u, Crc32.Compute("123456789"u8));
		Assert.Equal(0u, Crc32.Compute(default));
		byte[] data = new byte[1000];
		new Random(5).NextBytes(data);
		uint whole = Crc32.Compute(data);
		for (int split = 0; split < 20; split++)
		{
			Assert.Equal(whole, Crc32.Finish(Crc32.Update(Crc32.Update(Crc32.Initial, data.AsSpan(0, split * 7)), data.AsSpan(split * 7))));
		}

		Assert.Equal(PngTestWriter.Crc(data), whole);
	}

	[Fact]
	public void Adler32MatchesZlib()
	{
		Assert.Equal(0x11E60398u, Adler32.Compute("Wikipedia"u8));
		byte[] data = new byte[100_000];
		new Random(6).NextBytes(data);
		Array.Fill(data, (byte)255, 0, 20_000);
		byte[] z = Zlib.Compress(data);
		Assert.Equal(BinaryPrimitives.ReadUInt32BigEndian(z.AsSpan(z.Length - 4)), Adler32.Compute(data));
		Assert.Equal(data, Zlib.TryDecompress(z, data.Length));
		Assert.Null(Zlib.TryDecompress(z, data.Length - 1));
		Assert.Null(Zlib.TryDecompress(new byte[] { 1, 2, 3 }, 10));
	}

	[Fact]
	public void WideSamplesRoundTrip()
	{
		for (int w = 0; w <= WideSamples.One; w++)
		{
			Assert.Equal(w, WideSamples.ColorToWide[WideSamples.WideToColor16((ushort)w)]);
			Assert.Equal(w, WideSamples.AlphaToWide(WideSamples.WideToAlpha((ushort)w)));
		}

		Assert.Equal(0, WideSamples.ColorToWide[0]);
		Assert.Equal(8192, WideSamples.ColorToWide[65535]);
	}

	[Fact]
	public void SpanReaderThrowsInvalidData()
	{
		Assert.Throws<InvalidDataException>(() =>
		{
			SpanReader r = new(new byte[3]);
			r.U16LE();
			r.U16LE();
		});
		Assert.Throws<InvalidDataException>(() =>
		{
			SpanReader r = new(new byte[3]);
			r.Position = 4;
		});
	}
}
