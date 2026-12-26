// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Psd;
using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.Psd;

/// <summary>The flattened picture of Photoshop files built here byte by byte (Adobe Photoshop File Formats Specification).</summary>
public class PsdTests
{
	private const int Width = 5;
	private const int Height = 3;

	public static TheoryData<int, int, bool> Encodings()
	{
		TheoryData<int, int, bool> data = new();
		foreach (int depth in new[] { 8, 16, 32 })
		{
			for (int compression = 0; compression < 4; compression++)
			{
				data.Add(depth, compression, false);
				data.Add(depth, compression, true);
			}
		}

		return data;
	}

	/// <summary>The samples of every test: a value that differs in every channel and pixel.</summary>
	internal static int Sample(int channel, int x, int y) => ((channel * 60) + (y * 37) + (x * 11)) & 255;

	[Theory]
	[MemberData(nameof(Encodings))]
	public void RgbOfEveryDepthAndCompression(int depth, int compression, bool large)
	{
		DecodedImage image = PsdDecoder.Decode(Build(3, 3, depth, compression, large, Sample));
		PixelBuffer pixels = Assert.Single(image.Frames).Pixels;
		Assert.Equal(RawFormats.Psd, image.RawFormat);
		Assert.Equal((Width, Height, PixelLayout.Format24bppRgb), (pixels.Width, pixels.Height, pixels.Layout));
		Each((x, y) => Assert.Equal(Rgb(Sample(0, x, y), Sample(1, x, y), Sample(2, x, y)), PixelTestHelper.Argb(pixels, x, y)));
	}

	[Theory]
	[InlineData(1)] // grayscale
	[InlineData(8)] // duotone
	public void Gray(int mode)
	{
		PixelBuffer pixels = Decode(Build(mode, 1, 8, 1, false, Sample));
		Each((x, y) => Assert.Equal(Rgb(Sample(0, x, y), Sample(0, x, y), Sample(0, x, y)), PixelTestHelper.Argb(pixels, x, y)));
	}

	[Fact]
	public void Bitmap()
	{
		// 1 is black.
		PixelBuffer pixels = Decode(Build(0, 1, 1, 0, false, (c, x, y) => (x + y) & 1));
		Each((x, y) => Assert.Equal(((x + y) & 1) != 0 ? 0xFF000000u : 0xFFFFFFFFu, PixelTestHelper.Argb(pixels, x, y)));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Indexed(bool transparent)
	{
		byte[] palette = Enumerable.Range(0, 768).Select(i => (byte)(i < 256 ? i : i < 512 ? 255 - i : i * 3)).ToArray();
		byte[] resources = transparent ? Resource(0x0417, new byte[] { 0, 11 }) : Array.Empty<byte>();
		PixelBuffer pixels = Decode(Build(2, 1, 8, 0, false, Sample, resources, colorData: palette));
		Each((x, y) =>
		{
			int i = Sample(0, x, y);
			Assert.Equal(transparent && i == 11 ? 0 : Rgb(palette[i], palette[256 + i], palette[512 + i]), PixelTestHelper.Argb(pixels, x, y));
		});
	}

	[Fact]
	public void CmykIsStoredInverted()
	{
		PixelBuffer pixels = Decode(Build(4, 4, 8, 0, false, (c, x, y) => c == 0 ? 0 : c == 3 ? 102 : 255));
		Assert.Equal(Rgb(0, 102, 102), PixelTestHelper.Argb(pixels, 1, 1));
	}

	[Theory]
	[InlineData(100, 0, 0, 0xFFFFFFFF)]
	[InlineData(0, 0, 0, 0xFF000000)]
	[InlineData(54.29, 80.81, 69.89, 0xFFFF0000)] // sRGB red in D50 Lab
	[InlineData(29.57, 68.30, -112.03, 0xFF0000FF)]
	public void Lab(double l, double a, double b, uint expected)
	{
		byte[] values = { (byte)Math.Round(l * 2.55), (byte)Math.Round(a + 128), (byte)Math.Round(b + 128) };
		uint actual = PixelTestHelper.Argb(Decode(Build(9, 3, 8, 0, false, (c, x, y) => values[c])), 0, 0);
		for (int shift = 0; shift < 32; shift += 8)
		{
			// The 8-bit Lab values are rounded, which a dark saturated channel shows most.
			Assert.True(Math.Abs((int)((expected >> shift) & 255) - (int)((actual >> shift) & 255)) <= 12, $"{actual:X8}");
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void TheMergedTransparencyIsTheAlphaChannel(bool large)
	{
		// A color of 200 at an alpha of 51 (20%) is stored blended with white: 200 * 0.2 + 255 * 0.8 = 244.
		static int Value(int c, int x, int y) => c < 3 ? 244 : x == 0 ? 0 : x == 1 ? 51 : 255;
		PixelBuffer pixels = Decode(Build(3, 4, 8, 1, large, Value, layerCount: -1));
		Assert.Equal(PixelLayout.Format32bppArgb, pixels.Layout);
		Assert.Equal(0u, PixelTestHelper.Argb(pixels, 0, 0) >> 24);
		Assert.Equal(0x33C8C8C8u, PixelTestHelper.Argb(pixels, 1, 0));
		Assert.Equal(0xFFF4F4F4u, PixelTestHelper.Argb(pixels, 2, 0));

		// Without the negative layer count, the fourth channel is a saved selection.
		pixels = Decode(Build(3, 4, 8, 1, large, Value, layerCount: 1));
		Assert.Equal((PixelLayout.Format24bppRgb, 0xFFF4F4F4u), (pixels.Layout, PixelTestHelper.Argb(pixels, 0, 0)));
	}

	[Theory]
	[InlineData("Lr16", false)]
	[InlineData("Lr16", true)]
	[InlineData("Mt16", false)]
	public void DeepFilesKeepTheLayerCountInATaggedBlock(string key, bool large)
	{
		// No layer info, no global mask, an unrelated block, then the block.
		byte[] block = Block("Patt", new byte[8], false).Concat(Block(key, key == "Lr16" ? new byte[] { 0xFF, 0xFF, 0, 0 } : Array.Empty<byte>(), large && key == "Lr16")).ToArray();
		byte[] section = new byte[(large ? 8 : 4) + 4].Concat(block).ToArray();
		Assert.Equal(PixelLayout.Format32bppArgb, Decode(Build(3, 4, 16, 0, large, Sample, layers: section)).Layout);
	}

	[Fact]
	public void ResourcesGiveTheResolutionAndTheProfile()
	{
		byte[] resolution = new byte[16];
		BinaryPrimitives.WriteInt32BigEndian(resolution, 300 << 16);
		BinaryPrimitives.WriteInt32BigEndian(resolution.AsSpan(8), 150 << 16);
		byte[] resources = Resource(0x03ED, resolution).Concat(Resource(0x040F, new byte[] { 1, 2, 3 })).Concat(Resource(0x0421, new byte[] { 0, 0, 0, 1, 1 })).ToArray();
		DecodedImage image = PsdDecoder.Decode(Build(3, 3, 8, 0, false, Sample, resources));
		Assert.Equal((300f, 150f), (image.Frames[0].Pixels.DpiX, image.Frames[0].Pixels.DpiY));
		Assert.Equal(new byte[] { 1, 2, 3 }, image.Properties.Single(p => p.Id == PropertyTags.IccProfile).Value);
	}

	[Fact]
	public void AFileWithoutItsFlattenedPictureIsNotSupported()
		=> Assert.Throws<NotSupportedException>(() => PsdDecoder.Decode(Build(3, 3, 8, 0, false, (c, x, y) => 255, Resource(0x0421, new byte[] { 0, 0, 0, 1, 0 }))));

	[Fact]
	public void InvalidFilesThrow()
	{
		byte[] file = Build(3, 3, 8, 0, false, Sample);
		for (int length = 0; length < file.Length; length++)
		{
			Assert.Throws<InvalidDataException>(() => PsdDecoder.Decode(file.AsSpan(0, length).ToArray()));
		}

		Assert.Throws<InvalidDataException>(() => PsdDecoder.Decode(file, new CodecLimits { MaxPixels = 14 }));
		Assert.Throws<InvalidDataException>(() => PsdDecoder.Decode(Build(3, 2, 8, 0, false, Sample)));
		Assert.Throws<NotSupportedException>(() => PsdDecoder.Decode(Build(5, 3, 8, 0, false, Sample)));
	}

	/// <summary>Builds a file; the samples are 8-bit values scaled to the depth (linear light at 32 bits).</summary>
	internal static byte[] Build(
		int mode, int channels, int depth, int compression, bool large, Func<int, int, int, int> sample, byte[]? resources = null, byte[]? colorData = null, int? layerCount = null, byte[]? layers = null)
	{
		using MemoryStream file = new();
		file.Write("8BPS"u8);
		file.Write(new byte[] { 0, (byte)(large ? 2 : 1), 0, 0, 0, 0, 0, 0, 0, (byte)channels });
		file.Write(PngTestWriter.Be32(Height));
		file.Write(PngTestWriter.Be32(Width));
		file.Write(new byte[] { 0, (byte)depth, 0, (byte)mode });
		Section(colorData ?? Array.Empty<byte>(), false);
		Section(resources ?? Array.Empty<byte>(), false);
		if (layerCount is int count)
		{
			byte[] info = { (byte)(count >> 8), (byte)count, 0, 0 };
			layers = Length(info.Length, large).Concat(info).ToArray();
		}

		Section(layers ?? Array.Empty<byte>(), large);
		file.Write(new byte[] { 0, (byte)compression });

		List<byte[]> rows = new();
		for (int c = 0; c < channels; c++)
		{
			for (int y = 0; y < Height; y++)
			{
				rows.Add(Row(c, y));
			}
		}

		if (compression == 1)
		{
			byte[][] packed = rows.Select(r => new[] { (byte)(r.Length - 1) }.Concat(r).ToArray()).ToArray();
			foreach (byte[] row in packed)
			{
				file.Write(large ? PngTestWriter.Be32((uint)row.Length) : new byte[] { 0, (byte)row.Length });
			}

			rows = packed.ToList();
		}
		else if (compression == 3)
		{
			rows.ForEach(r => Predict(r, depth));
		}

		byte[] data = rows.SelectMany(r => r).ToArray();
		file.Write(compression >= 2 ? Zlib.Compress(data) : data);
		return file.ToArray();

		void Section(byte[] content, bool wide)
		{
			file.Write(Length(content.Length, wide));
			file.Write(content);
		}

		byte[] Row(int c, int y)
		{
			if (depth == 1)
			{
				byte[] bits = new byte[(Width + 7) / 8];
				for (int x = 0; x < Width; x++)
				{
					bits[x / 8] |= (byte)(sample(c, x, y) << (7 - (x & 7)));
				}

				return bits;
			}

			return Enumerable.Range(0, Width).SelectMany(x =>
			{
				int v = sample(c, x, y);
				double s = v / 255.0;
				float linear = (float)(s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4));
				return depth switch
				{
					8 => new[] { (byte)v },
					16 => new[] { (byte)v, (byte)v },
					_ => PngTestWriter.Be32((uint)BitConverter.SingleToInt32Bits(linear)),
				};
			}).ToArray();
		}
	}

	internal static byte[] Resource(int id, byte[] value)
		=> "8BIM"u8.ToArray().Concat(new byte[] { (byte)(id >> 8), (byte)id, 0, 0 }).Concat(PngTestWriter.Be32((uint)value.Length)).Concat(value).Concat(new byte[value.Length & 1]).ToArray();

	private static byte[] Block(string key, byte[] value, bool wide)
		=> ("8BIM" + key).Select(c => (byte)c).Concat(Length(value.Length, wide)).Concat(value).ToArray();

	private static byte[] Length(int length, bool wide) => new byte[wide ? 4 : 0].Concat(PngTestWriter.Be32((uint)length)).ToArray();

	private static void Predict(byte[] row, int depth)
	{
		if (depth == 16)
		{
			for (int i = row.Length - 2; i >= 2; i -= 2)
			{
				int difference = BinaryPrimitives.ReadUInt16BigEndian(row.AsSpan(i)) - BinaryPrimitives.ReadUInt16BigEndian(row.AsSpan(i - 2));
				BinaryPrimitives.WriteUInt16BigEndian(row.AsSpan(i), (ushort)difference);
			}

			return;
		}

		if (depth == 32)
		{
			byte[] source = (byte[])row.Clone();
			for (int i = 0; i < row.Length; i++)
			{
				row[((i & 3) * Width) + (i >> 2)] = source[i];
			}
		}

		for (int i = row.Length - 1; i >= 1; i--)
		{
			row[i] -= row[i - 1];
		}
	}

	private static PixelBuffer Decode(byte[] file) => PsdDecoder.Decode(file).Frames[0].Pixels;

	private static uint Rgb(int r, int g, int b) => 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b;

	private static void Each(Action<int, int> check)
	{
		for (int y = 0; y < Height; y++)
		{
			for (int x = 0; x < Width; x++)
			{
				check(x, y);
			}
		}
	}
}
