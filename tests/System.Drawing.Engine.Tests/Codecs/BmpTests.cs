// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Bmp;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs;

public class BmpTests
{
	/// <summary>Builds a BMP file by hand from the Microsoft structure definitions.</summary>
	internal static byte[] Bmp(int width, int height, int bitCount, int compression, byte[] bits, uint[]? palette = null,
		uint[]? masks = null, int headerSize = 40, int clrUsed = 0, int ppm = 0, int offBitsDelta = 0)
	{
		using MemoryStream s = new();
		BinaryWriter w = new(s);
		w.Write((byte)'B');
		w.Write((byte)'M');
		w.Write(0); // bfSize (ignored)
		w.Write(0);
		w.Write(0); // bfOffBits, patched below
		if (headerSize == 12)
		{
			w.Write(12);
			w.Write((ushort)width);
			w.Write((ushort)height);
			w.Write((ushort)1);
			w.Write((ushort)bitCount);
		}
		else
		{
			long start = s.Position;
			w.Write(headerSize);
			w.Write(width);
			w.Write(height);
			w.Write((ushort)1);
			w.Write((ushort)bitCount);
			if (headerSize >= 20)
			{
				w.Write(compression);
			}

			if (headerSize >= 24)
			{
				w.Write(bits.Length);
			}

			if (headerSize >= 32)
			{
				w.Write(ppm);
				w.Write(ppm);
			}

			if (headerSize >= 36)
			{
				w.Write(clrUsed);
			}

			if (headerSize >= 40)
			{
				w.Write(0);
			}

			if (headerSize >= 52 && masks != null)
			{
				foreach (uint m in masks)
				{
					w.Write(m);
				}
			}

			while (s.Position < start + headerSize)
			{
				w.Write((byte)0);
			}

			if (headerSize == 40 && masks != null)
			{
				foreach (uint m in masks)
				{
					w.Write(m);
				}
			}
		}

		foreach (uint c in palette ?? Array.Empty<uint>())
		{
			w.Write((byte)c);
			w.Write((byte)(c >> 8));
			w.Write((byte)(c >> 16));
			if (headerSize != 12)
			{
				w.Write((byte)0);
			}
		}

		int offBits = (int)s.Position + offBitsDelta;
		for (int i = 0; i < offBitsDelta; i++)
		{
			w.Write((byte)0xEE);
		}

		w.Write(bits);
		byte[] file = s.ToArray();
		BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(10), offBits);
		return file;
	}

	private static PixelBuffer Decode(byte[] file) => BmpDecoder.Decode(file).Image!.Frames[0].Pixels;

	[Fact]
	public void Decodes24BitBottomUpAndTopDown()
	{
		// 2x2: bottom row first, rows padded to 8 bytes.
		byte[] bits = { 1, 2, 3, 4, 5, 6, 0, 0, 7, 8, 9, 10, 11, 12, 0, 0 };
		PixelBuffer p = Decode(Bmp(2, 2, 24, 0, bits, ppm: 3780));
		Assert.Equal(PixelLayout.Format24bppRgb, p.Layout);
		Assert.Equal(0xFF090807u, PixelTestHelper.Argb(p, 0, 0));
		Assert.Equal(0xFF030201u, PixelTestHelper.Argb(p, 0, 1));
		Assert.Equal(96.012f, p.DpiX, 3);

		p = Decode(Bmp(2, -2, 24, 0, bits));
		Assert.Equal(0xFF030201u, PixelTestHelper.Argb(p, 0, 0));
		Assert.Equal(96f, p.DpiX);
	}

	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(4)]
	[InlineData(8)]
	public void DecodesIndexedWithPaletteSizeRules(int bitCount)
	{
		int max = 1 << bitCount;
		uint[] palette = Enumerable.Range(0, max).Select(i => 0xFF000000u | (uint)(i * 0x010203)).ToArray();
		int width = 9;
		int stride = (((width * bitCount) + 31) / 32) * 4;
		byte[] bits = new byte[stride];
		for (int x = 0; x < width; x++)
		{
			int bit = x * bitCount;
			bits[bit / 8] |= (byte)((x % max) << (8 - bitCount - (bit % 8)));
		}

		PixelBuffer p = Decode(Bmp(width, 1, bitCount, 0, bits, palette));
		Assert.Equal(bitCount switch { 1 => PixelLayout.Format1bppIndexed, 4 => PixelLayout.Format4bppIndexed, _ => PixelLayout.Format8bppIndexed }, p.Layout);
		Assert.Equal(max, p.Palette!.Length);
		for (int x = 0; x < width; x++)
		{
			Assert.Equal(palette[x % max], PixelTestHelper.Argb(p, x, 0));
		}

		// biClrUsed limits the table; the bits follow the shorter table.
		if (bitCount >= 2)
		{
			byte[] zero = new byte[stride];
			p = Decode(Bmp(width, 1, bitCount, 0, zero, palette.AsSpan(0, 2).ToArray(), clrUsed: 2));
			Assert.Equal(2, p.Palette!.Length);
		}

		// core header (RGBTRIPLE table).
		p = Decode(Bmp(width, 1, bitCount, 0, bits, palette, headerSize: 12));
		Assert.Equal(palette[1 % max], PixelTestHelper.Argb(p, 1, 0));
	}

	[Fact]
	public void BfOffBitsLocatesTheBits()
	{
		byte[] bits = { 1, 2, 3, 0 };
		PixelBuffer p = Decode(Bmp(1, 1, 24, 0, bits, offBitsDelta: 6));
		Assert.Equal(0xFF030201u, PixelTestHelper.Argb(p, 0, 0));
	}

	[Fact]
	public void SixteenBitLayoutsFollowTheMasks()
	{
		byte[] bits = { 0x1F, 0x7C, 0, 0 };
		Assert.Equal(PixelLayout.Format16bppRgb555, Decode(Bmp(1, 1, 16, 0, bits)).Layout);
		Assert.Equal(PixelLayout.Format16bppRgb565, Decode(Bmp(1, 1, 16, 3, bits, masks: new uint[] { 0xF800, 0x07E0, 0x1F })).Layout);
		PixelBuffer p = Decode(Bmp(1, 1, 16, 3, bits, masks: new uint[] { 0x7C00, 0x03E0, 0x1F, 0x8000 }, headerSize: 56));
		Assert.Equal(PixelLayout.Format16bppArgb1555, p.Layout);

		// 4-4-4-4 is converted.
		bits = new byte[] { 0x5A, 0xF3, 0, 0 };
		p = Decode(Bmp(1, 1, 16, 6, bits, masks: new uint[] { 0x0F00, 0x00F0, 0x000F, 0xF000 }));
		Assert.Equal(PixelLayout.Format32bppArgb, p.Layout);
		Assert.Equal(0xFF3355AAu, PixelTestHelper.Argb(p, 0, 0));
	}

	[Fact]
	public void ThirtyTwoBitAlphaRules()
	{
		byte[] bits = { 10, 20, 30, 40 };

		// BI_RGB: the fourth byte is not alpha.
		PixelBuffer p = Decode(Bmp(1, 1, 32, 0, bits));
		Assert.Equal(PixelLayout.Format32bppRgb, p.Layout);
		Assert.Equal(0xFF1E140Au, PixelTestHelper.Argb(p, 0, 0));
		p = Decode(Bmp(1, 1, 32, 0, bits, headerSize: 124, masks: new uint[] { 0xFF0000, 0xFF00, 0xFF, 0xFF000000 }));
		Assert.Equal(PixelLayout.Format32bppRgb, p.Layout);

		// V5 BITFIELDS with an alpha mask.
		p = Decode(Bmp(1, 1, 32, 3, bits, headerSize: 124, masks: new uint[] { 0xFF0000, 0xFF00, 0xFF, 0xFF000000 }));
		Assert.Equal(PixelLayout.Format32bppArgb, p.Layout);
		Assert.Equal(0x281E140Au, PixelTestHelper.Argb(p, 0, 0));

		// swapped masks are converted.
		p = Decode(Bmp(1, 1, 32, 3, bits, masks: new uint[] { 0xFF, 0xFF00, 0xFF0000 }));
		Assert.Equal(PixelLayout.Format32bppRgb, p.Layout);
		Assert.Equal(0xFF0A141Eu, PixelTestHelper.Argb(p, 0, 0));

		// 10-10-10 masks scale to 8 bits.
		p = Decode(Bmp(1, 1, 32, 3, new byte[] { 0xFF, 0xFF, 0xFF, 0x3F }, masks: new uint[] { 0x3FF00000, 0xFFC00, 0x3FF }));
		Assert.Equal(0xFFFFFFFFu, PixelTestHelper.Argb(p, 0, 0));

		// non-contiguous masks are invalid.
		Assert.Throws<InvalidDataException>(() => Decode(Bmp(1, 1, 32, 3, bits, masks: new uint[] { 0xF0F0, 0, 0 })));
	}

	[Fact]
	public void Rle8WithEscapes()
	{
		uint[] palette = Enumerable.Range(0, 256).Select(i => 0xFF000000u | (uint)i).ToArray();
		byte[] bits =
		{
			3, 5,           // run of 3 x index 5 (bottom row)
			0, 3, 7, 8, 9, 0, // absolute: 3 pixels, padded
			0, 0,           // end of line
			0, 2, 1, 1,     // delta: right 1, up 1 -> row 2, x 1
			2, 6,           // run of 2 x index 6
			8, 1,           // run past the row end: clipped
			0, 1,           // end of bitmap
		};
		PixelBuffer p = Decode(Bmp(6, 3, 8, 1, bits, palette));
		Assert.Equal(PixelLayout.Format8bppIndexed, p.Layout);
		int[] bottom = Enumerable.Range(0, 6).Select(x => PixelTestHelper.Index(p, x, 2)).ToArray();
		Assert.Equal(new[] { 5, 5, 5, 7, 8, 9 }, bottom);
		Assert.Equal(new[] { 0, 0, 0, 0, 0, 0 }, Enumerable.Range(0, 6).Select(x => PixelTestHelper.Index(p, x, 1)).ToArray());
		Assert.Equal(new[] { 0, 6, 6, 1, 1, 1 }, Enumerable.Range(0, 6).Select(x => PixelTestHelper.Index(p, x, 0)).ToArray());
	}

	[Fact]
	public void Rle4WithEscapes()
	{
		uint[] palette = Enumerable.Range(0, 16).Select(i => 0xFF000000u | (uint)i).ToArray();
		byte[] bits =
		{
			5, 0x12,            // 1 2 1 2 1
			0, 3, 0x34, 0x50,   // absolute 3, 4, 5 (2 bytes, already even)
			0, 0,
			0, 5, 0xAB, 0xCD, 0xE0, 0, // absolute 5 nibbles: 3 bytes padded to 4
			0, 1,
		};
		PixelBuffer p = Decode(Bmp(8, 2, 4, 2, bits, palette));
		Assert.Equal(PixelLayout.Format4bppIndexed, p.Layout);
		Assert.Equal(new[] { 1, 2, 1, 2, 1, 3, 4, 5 }, Enumerable.Range(0, 8).Select(x => PixelTestHelper.Index(p, x, 1)).ToArray());
		Assert.Equal(new[] { 10, 11, 12, 13, 14, 0, 0, 0 }, Enumerable.Range(0, 8).Select(x => PixelTestHelper.Index(p, x, 0)).ToArray());
	}

	[Fact]
	public void EmbeddedPngAndJpegAreReturnedAsPayload()
	{
		byte[] png = PngEncoder.Encode(new PixelBuffer(2, 2, PixelLayout.Format32bppArgb));
		DibDecodeResult result = BmpDecoder.Decode(Bmp(2, 2, 0, 5, png));
		Assert.Equal(DibEmbeddedFormat.Png, result.Embedded);
		Assert.Null(result.Image);
		Assert.Equal(png, result.EmbeddedPayload.ToArray());
		Assert.Equal(DibEmbeddedFormat.Jpeg, BmpDecoder.Decode(Bmp(2, 2, 0, 4, new byte[] { 0xFF, 0xD8 })).Embedded);
	}

	[Fact]
	public void Os2HeadersDecode()
	{
		uint[] palette = { 0xFF112233, 0xFF445566 };
		byte[] bits = { 0x80, 0, 0, 0 };
		PixelBuffer p = Decode(Bmp(2, 1, 1, 0, bits, palette, headerSize: 64));
		Assert.Equal(0xFF445566u, PixelTestHelper.Argb(p, 0, 0));
		p = Decode(Bmp(2, 1, 1, 0, bits, palette, headerSize: 16));
		Assert.Equal(0xFF112233u, PixelTestHelper.Argb(p, 1, 0));
		Assert.Throws<NotSupportedException>(() => Decode(Bmp(2, 1, 24, 4, new byte[8], headerSize: 64)));
	}

	[Fact]
	public void RawPackedDibAndSeparateHeader()
	{
		PixelBuffer source = PixelTestHelper.Random(5, 3, PixelLayout.Format8bppIndexed, 9);
		byte[] dib = BmpEncoder.EncodeDib(source);
		PixelBuffer p = DibDecoder.DecodePacked(dib).Image!.Frames[0].Pixels;
		PngEncoderTests.AssertSameArgb(Opaque(source), p);

		DibInfo info = DibInfo.Parse(dib);
		p = DibDecoder.Decode(dib.AsSpan(0, info.BitsOffset), dib.AsMemory(info.BitsOffset)).Image!.Frames[0].Pixels;
		PngEncoderTests.AssertSameArgb(Opaque(source), p);

		// DIB_PAL_COLORS: the table holds indices into a logical palette.
		byte[] pal = new byte[40 + 4 + 4];
		BinaryPrimitives.WriteInt32LittleEndian(pal, 40);
		BinaryPrimitives.WriteInt32LittleEndian(pal.AsSpan(4), 1);
		BinaryPrimitives.WriteInt32LittleEndian(pal.AsSpan(8), 1);
		BinaryPrimitives.WriteInt16LittleEndian(pal.AsSpan(14), 1);
		BinaryPrimitives.WriteInt32LittleEndian(pal.AsSpan(32), 2);
		BinaryPrimitives.WriteInt16LittleEndian(pal.AsSpan(40), 3);
		BinaryPrimitives.WriteInt16LittleEndian(pal.AsSpan(42), 1);
		p = DibDecoder.DecodePacked(pal, logicalPalette: new uint[] { 0xFF000001, 0xFF000002, 0xFF000003, 0xFF000004 }).Image!.Frames[0].Pixels;
		Assert.Equal(new uint[] { 0xFF000004, 0xFF000002 }, p.Palette);
	}

	[Theory]
	[InlineData((int)PixelLayout.Format1bppIndexed)]
	[InlineData((int)PixelLayout.Format4bppIndexed)]
	[InlineData((int)PixelLayout.Format8bppIndexed)]
	[InlineData((int)PixelLayout.Format16bppRgb555)]
	[InlineData((int)PixelLayout.Format16bppRgb565)]
	[InlineData((int)PixelLayout.Format24bppRgb)]
	[InlineData((int)PixelLayout.Format32bppRgb)]
	public void RoundTripIsBitExact(int layout)
	{
		foreach ((int w, int h) in new[] { (1, 1), (3, 2), (17, 9) })
		{
			PixelBuffer source = PixelTestHelper.Random(w, h, (PixelLayout)layout, w + h);
			source.DpiX = 300;
			source.DpiY = 150;
			if (source.Palette != null)
			{
				source.Palette = Opaque(source).Palette;
			}

			PixelBuffer decoded = Decode(BmpEncoder.Encode(source));
			Assert.Equal(source.Layout, decoded.Layout);
			Assert.True(PixelTestHelper.SamePixels(source, decoded));
			Assert.Equal(source.Palette, decoded.Palette);
			Assert.Equal(300f, decoded.DpiX, 1);
			Assert.Equal(150f, decoded.DpiY, 1);
		}
	}

	[Fact]
	public void AlphaLayoutsAreWrittenAs32BitRgb()
	{
		PixelBuffer source = PixelTestHelper.Random(4, 4, PixelLayout.Format32bppArgb, 1);
		byte[] file = BmpEncoder.Encode(source);
		Assert.Equal(32, BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(28)));
		Assert.Equal(0, BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(30)));
		PixelBuffer decoded = Decode(file);
		Assert.Equal(PixelLayout.Format32bppRgb, decoded.Layout);
		Assert.True(source.Span.SequenceEqual(decoded.Span));
		Assert.Equal(PixelLayout.Format24bppRgb, Decode(BmpEncoder.Encode(PixelTestHelper.Random(2, 2, PixelLayout.Format48bppRgb, 1))).Layout);
		Assert.Equal(PixelLayout.Format32bppRgb, Decode(BmpEncoder.Encode(PixelTestHelper.Random(2, 2, PixelLayout.Format64bppPArgb, 1))).Layout);
		Assert.Equal(PixelLayout.Format32bppRgb, Decode(BmpEncoder.Encode(PixelTestHelper.Random(2, 2, PixelLayout.Format32bppPArgb, 1))).Layout);
	}

	[Fact]
	public void MalformedFilesThrow()
	{
		byte[] good = Bmp(4, 4, 24, 0, new byte[48]);
		Assert.Throws<InvalidDataException>(() => BmpDecoder.Decode(good.AsSpan(0, 20).ToArray()));
		Assert.Throws<InvalidDataException>(() => BmpDecoder.Decode(good.AsSpan(0, good.Length - 20).ToArray()));
		Assert.Throws<InvalidDataException>(() => Decode(Bmp(0, 4, 24, 0, new byte[48])));
		Assert.Throws<InvalidDataException>(() => Decode(Bmp(4, 4, 7, 0, new byte[48])));
		Assert.Throws<InvalidDataException>(() => Decode(Bmp(4, -4, 8, 1, new byte[48], new uint[256])));
		Assert.Throws<NotSupportedException>(() => Decode(Bmp(4, 4, 24, 11, new byte[48])));
		Assert.Throws<InvalidDataException>(() => Decode(Bmp(70000, 4, 24, 0, new byte[48])));
		Assert.Throws<InvalidDataException>(() => BmpDecoder.Decode(good, new CodecLimits { MaxPixels = 15 }));
		byte[] ba = (byte[])good.Clone();
		ba[1] = (byte)'A';
		Assert.Throws<NotSupportedException>(() => BmpDecoder.Decode(ba));

		// one missing row padding is tolerated.
		Assert.Equal(4, Decode(good.AsSpan(0, good.Length - 4).ToArray()).Height);
	}

	private static PixelBuffer Opaque(PixelBuffer p)
	{
		if (p.Palette != null)
		{
			for (int i = 0; i < p.Palette.Length; i++)
			{
				p.Palette[i] |= 0xFF000000u;
			}
		}

		return p;
	}
}
