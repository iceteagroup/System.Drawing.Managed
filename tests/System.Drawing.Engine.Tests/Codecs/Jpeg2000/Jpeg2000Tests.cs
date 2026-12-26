// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Jpeg2000;
using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.Jpeg2000;

/// <summary>JPEG 2000 files against the pixels OpenJPEG decodes from them (tools/Jp2Corpus).</summary>
public class Jpeg2000Tests
{
	private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Codecs", "Jpeg2000");

	[Theory]
	[InlineData("reversible.jp2", 0)]
	[InlineData("codestream.j2k", 0)]
	[InlineData("irreversible.jp2", 1)]
	[InlineData("tiles.jp2", 0)]
	[InlineData("precincts.j2k", 0)]
	[InlineData("alpha.jp2", 0)]
	[InlineData("gray.jp2", 0)]
	[InlineData("gray-alpha.jp2", 0)]
	[InlineData("gray16.jp2", 0)]
	[InlineData("ycc.jp2", 1)]
	public void PixelsMatchOpenJpeg(string name, int tolerance)
	{
		DecodedImage image = Jpeg2000Decoder.Decode(Read(name));
		Assert.Equal(RawFormats.Jpeg2000, image.RawFormat);
		PixelBuffer actual = Assert.Single(image.Frames).Pixels;
		Assert.Equal(name.Contains("alpha") ? PixelLayout.Format32bppArgb : PixelLayout.Format24bppRgb, actual.Layout);
		PixelBuffer expected = PngDecoder.Decode(Read(name + ".png")).Frames[0].Pixels;
		Assert.Equal((expected.Width, expected.Height), (actual.Width, actual.Height));
		for (int y = 0; y < expected.Height; y++)
		{
			for (int x = 0; x < expected.Width; x++)
			{
				uint e = PixelTestHelper.Argb(expected, x, y), a = PixelTestHelper.Argb(actual, x, y);
				for (int shift = 0; shift < 32; shift += 8)
				{
					Assert.True(Math.Abs((int)((e >> shift) & 255) - (int)((a >> shift) & 255)) <= tolerance, $"{x}, {y}: {e:X8} {a:X8}");
				}
			}
		}
	}

	[Fact]
	public void TheResolutionBoxSetsTheResolution()
	{
		// 11811 x 5906 pixels per meter (300 x 150 dpi): vertical and horizontal fractions, then exponents.
		byte[] capture = Box("resc", new byte[] { 0x17, 0x12, 0, 1, 0x2E, 0x23, 0, 1, 0, 0 });
		PixelBuffer pixels = Jpeg2000Decoder.Decode(AddToHeader(Read("gray.jp2"), Box("res ", capture))).Frames[0].Pixels;
		Assert.Equal(300, pixels.DpiX, 0.1);
		Assert.Equal(150, pixels.DpiY, 0.1);
	}

	[Fact]
	public void ATruncatedFileShowsWhatItHolds()
	{
		byte[] file = Read("tiles.jp2");
		PixelBuffer whole = Jpeg2000Decoder.Decode(file).Frames[0].Pixels;
		PixelBuffer part = Jpeg2000Decoder.Decode(file.AsSpan(0, file.Length / 2).ToArray()).Frames[0].Pixels;
		Assert.Equal(PixelTestHelper.Argb(whole, 3, 3), PixelTestHelper.Argb(part, 3, 3));
	}

	[Fact]
	public void InvalidFilesThrow()
	{
		byte[] file = Read("reversible.jp2");
		int start = file.AsSpan().IndexOf(new byte[] { 0xFF, 0x4F, 0xFF, 0x51 });
		Assert.Throws<InvalidDataException>(() => Jpeg2000Decoder.Decode(file.AsSpan(0, 12).ToArray()));
		Assert.Throws<InvalidDataException>(() => Jpeg2000Decoder.Decode(file.AsSpan(0, start + 60).ToArray()));
		Assert.Throws<InvalidDataException>(() => Jpeg2000Decoder.Decode(file, new CodecLimits { MaxPixels = 100 }));
		Assert.Throws<InvalidDataException>(() => Jpeg2000Decoder.Decode(new byte[40]));
	}

	private static byte[] Read(string name) => File.ReadAllBytes(Path.Combine(Folder, name));

	private static byte[] Box(string type, byte[] content)
		=> PngTestWriter.Be32((uint)content.Length + 8).Concat(type.Select(c => (byte)c)).Concat(content).ToArray();

	private static byte[] AddToHeader(byte[] file, byte[] box)
	{
		int header = file.AsSpan().IndexOf("jp2h"u8) - 4;
		int length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(header));
		byte[] result = file.Take(header + length).Concat(box).Concat(file.Skip(header + length)).ToArray();
		BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(header), length + box.Length);
		return result;
	}
}
