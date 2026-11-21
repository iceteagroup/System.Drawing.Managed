// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Ico;
using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs;

public class IcoTests
{
	/// <summary>Builds an icon by hand: one 4bpp 2x2 image with an AND mask and one 32bpp 3x1 image.</summary>
	internal static byte[] HandBuiltIcon(bool cursor = false)
	{
		using MemoryStream s = new();
		BinaryWriter w = new(s);
		w.Write((ushort)0);
		w.Write((ushort)(cursor ? 2 : 1));
		w.Write((ushort)2);

		// image 1: 2x2, 4 bpp, palette of 16, XOR stride 4, AND stride 4.
		byte[] img1;
		using (MemoryStream m = new())
		{
			BinaryWriter d = new(m);
			d.Write(40);
			d.Write(2);
			d.Write(4);
			d.Write((ushort)1);
			d.Write((ushort)4);
			d.Write(0);
			d.Write(0);
			d.Write(0);
			d.Write(0);
			d.Write(0);
			d.Write(0);
			for (int i = 0; i < 16; i++)
			{
				d.Write((uint)(i * 0x111111));
			}

			d.Write(new byte[] { 0x12, 0, 0, 0 }); // bottom row: 1, 2
			d.Write(new byte[] { 0x34, 0, 0, 0 }); // top row: 3, 4
			d.Write(new byte[] { 0x40, 0, 0, 0 }); // bottom AND: second pixel transparent
			d.Write(new byte[] { 0x80, 0, 0, 0 }); // top AND: first pixel transparent
			img1 = m.ToArray();
		}

		// image 2: 3x1, 32 bpp with alpha.
		byte[] img2;
		using (MemoryStream m = new())
		{
			BinaryWriter d = new(m);
			d.Write(40);
			d.Write(3);
			d.Write(2);
			d.Write((ushort)1);
			d.Write((ushort)32);
			d.Write(new byte[24]);
			d.Write(0x80112233u);
			d.Write(0x00000000u);
			d.Write(0xFF445566u);
			d.Write(new byte[4]);
			img2 = m.ToArray();
		}

		int offset = 6 + 32;
		foreach ((byte[] img, int wd, int ht, int bits, int hx, int hy) in new[] { (img1, 2, 2, 4, 1, 0), (img2, 3, 1, 32, 2, 1) })
		{
			w.Write((byte)wd);
			w.Write((byte)ht);
			w.Write((byte)(bits == 4 ? 16 : 0));
			w.Write((byte)0);
			w.Write((ushort)(cursor ? hx : 1));
			w.Write((ushort)(cursor ? hy : bits));
			w.Write(img.Length);
			w.Write(offset);
			offset += img.Length;
		}

		w.Write(img1);
		w.Write(img2);
		return s.ToArray();
	}

	[Fact]
	public void DecodesBmpEntriesWithAndMaskAndAlpha()
	{
		IcoDecodeResult result = IcoDecoder.Decode(HandBuiltIcon());
		Assert.False(result.IsCursor);
		Assert.Equal(RawFormats.Icon, result.Image.RawFormat);
		Assert.Equal(2, result.Image.Frames.Count);
		PixelBuffer a = result.Image.Frames[0].Pixels;
		Assert.Equal(PixelLayout.Format32bppArgb, a.Layout);
		Assert.Equal((2, 2), (a.Width, a.Height));
		Assert.Equal(0u, PixelTestHelper.Argb(a, 0, 0)); // masked: transparent black (GDI+ golden icons/tobitmap-*)
		Assert.Equal(0xFF444444u, PixelTestHelper.Argb(a, 1, 0));
		Assert.Equal(0xFF111111u, PixelTestHelper.Argb(a, 0, 1));
		Assert.Equal(0u, PixelTestHelper.Argb(a, 1, 1));

		PixelBuffer b = result.Image.Frames[1].Pixels;
		Assert.Equal((3, 1), (b.Width, b.Height));
		Assert.Equal(0x80112233u, PixelTestHelper.Argb(b, 0, 0));
		Assert.Equal(0u, PixelTestHelper.Argb(b, 1, 0));
		Assert.Equal(4, result.Entries[0].BitCount);
		Assert.Equal(32, result.Entries[1].BitCount);
	}

	[Fact]
	public void CursorHotspots()
	{
		IcoDecodeResult result = IcoDecoder.Decode(HandBuiltIcon(cursor: true));
		Assert.True(result.IsCursor);
		Assert.Equal((1, 0), (result.Entries[0].HotspotX, result.Entries[0].HotspotY));
		Assert.Equal((2, 1), (result.Entries[1].HotspotX, result.Entries[1].HotspotY));
		Assert.Equal(32, result.Entries[1].BitCount);
	}

	[Fact]
	public void RoundTripThroughTheWriter()
	{
		PixelBuffer argb = PixelTestHelper.Random(16, 16, PixelLayout.Format32bppArgb, 3);
		for (int i = 3; i < argb.Span.Length; i += 16)
		{
			argb.Data[i] = 0;
		}

		PixelBuffer indexed = PixelTestHelper.Random(32, 32, PixelLayout.Format8bppIndexed, 4);
		PixelBuffer big = PixelTestHelper.Random(256, 256, PixelLayout.Format32bppArgb, 5);
		PixelBuffer rgb = PixelTestHelper.Random(24, 24, PixelLayout.Format24bppRgb, 6);
		byte[] file = IcoEncoder.Encode(new IcoImage[] { new(argb), new(indexed), new(big), new(rgb) });
		IcoDecodeResult result = IcoDecoder.Decode(file);
		Assert.Equal(4, result.Image.Frames.Count);
		Assert.True(PixelTestHelper.SamePixels(argb, result.Image.Frames[0].Pixels));
		Assert.True(result.Entries[2].IsPng);
		Assert.Equal((256, 256), (result.Entries[2].Width, result.Entries[2].Height));
		Assert.True(PixelTestHelper.SamePixels(big, result.Image.Frames[2].Pixels));
		PngEncoderTests.AssertSameArgb(rgb, result.Image.Frames[3].Pixels);

		// indexed: colours from the palette, alpha from the AND mask (palette alpha < 128 is transparent black).
		PixelBuffer decoded = result.Image.Frames[1].Pixels;
		for (int y = 0; y < 32; y++)
		{
			for (int x = 0; x < 32; x++)
			{
				uint c = indexed.Palette![PixelTestHelper.Index(indexed, x, y)];
				uint expected = (c >> 24) < 128 ? 0 : c | 0xFF000000u;
				Assert.Equal(expected, PixelTestHelper.Argb(decoded, x, y));
			}
		}

		byte[] cur = IcoEncoder.Encode(new IcoImage[] { new(argb, 3, 4) }, cursor: true);
		IcoDecodeResult c2 = IcoDecoder.Decode(cur);
		Assert.True(c2.IsCursor);
		Assert.Equal((3, 4), (c2.Entries[0].HotspotX, c2.Entries[0].HotspotY));
	}

	[Fact]
	public void SelectBestPrefersExactSizeThenDepth()
	{
		IcoEntry[] entries =
		{
			new(0, 16, 16, 16, 4, 0, 0, 0, 1, false),
			new(1, 32, 32, 0, 8, 0, 0, 0, 1, false),
			new(2, 32, 32, 0, 32, 0, 0, 0, 1, false),
			new(3, 48, 48, 0, 32, 0, 0, 0, 1, false),
			new(4, 256, 256, 0, 32, 0, 0, 0, 1, true),
		};
		Assert.Equal(2, IcoDecoder.SelectBest(entries, 32, 32));
		Assert.Equal(1, IcoDecoder.SelectBest(entries, 32, 32, 8));
		Assert.Equal(0, IcoDecoder.SelectBest(entries, 16, 16));
		Assert.Equal(2, IcoDecoder.SelectBest(entries, 40, 40)); // 32 and 48 at the same distance and depth: the first
		Assert.Equal(4, IcoDecoder.SelectBest(entries, 300, 300));
		Assert.Equal(-1, IcoDecoder.SelectBest(Array.Empty<IcoEntry>(), 1, 1));
	}

	[Fact]
	public void MalformedIconsThrow()
	{
		byte[] good = HandBuiltIcon();
		Assert.Throws<InvalidDataException>(() => IcoDecoder.Decode(good.AsSpan(0, 10).ToArray()));
		byte[] bad = (byte[])good.Clone();
		BinaryPrimitives.WriteInt32LittleEndian(bad.AsSpan(6 + 12), 100000);
		Assert.Throws<InvalidDataException>(() => IcoDecoder.Decode(bad));
		bad = (byte[])good.Clone();
		BinaryPrimitives.WriteUInt16LittleEndian(bad.AsSpan(4), 60000);
		Assert.Throws<InvalidDataException>(() => IcoDecoder.Decode(bad));
		Assert.Throws<InvalidDataException>(() => IcoDecoder.Decode(good, new CodecLimits { MaxFrames = 1 }));
		Assert.False(IcoDecoder.IsIco(PngEncoder.Encode(new PixelBuffer(1, 1, PixelLayout.Format24bppRgb))));
	}
}
