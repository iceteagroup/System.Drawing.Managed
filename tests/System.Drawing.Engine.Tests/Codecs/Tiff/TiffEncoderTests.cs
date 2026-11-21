// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Tiff;
using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.Tiff;

/// <summary>Encoder round trips through the decoder, GDI+ encoder-parameter semantics and file structure.</summary>
public class TiffEncoderTests
{
	public static IEnumerable<object[]> LayoutsAndCompressions()
	{
		int[] layouts =
		{
			(int)PixelLayout.Format1bppIndexed, (int)PixelLayout.Format4bppIndexed, (int)PixelLayout.Format8bppIndexed,
			(int)PixelLayout.Format24bppRgb, (int)PixelLayout.Format32bppArgb, (int)PixelLayout.Format48bppRgb, (int)PixelLayout.Format64bppArgb,
		};
		int[] compressions = { (int)TiffCompression.None, (int)TiffCompression.Lzw, (int)TiffCompression.PackBits, (int)TiffCompression.AdobeDeflate };
		foreach (int layout in layouts)
		{
			foreach (int compression in compressions)
			{
				yield return new object[] { layout, compression };
			}
		}
	}

	[Theory]
	[MemberData(nameof(LayoutsAndCompressions))]
	public void RoundTripsLayoutsExactly(int layout, int compression)
	{
		PixelBuffer source = Source((PixelLayout)layout, 37, 11, layout);
		byte[] file = TiffEncoder.Encode(source, new TiffEncoderOptions { Compression = (TiffCompression)compression });
		PixelBuffer decoded = TiffDecoder.Decode(file).Frames[0].Pixels;
		AssertSame(source, decoded);
	}

	[Theory]
	[InlineData(false, false, false, true)]
	[InlineData(true, false, false, false)]
	[InlineData(false, true, false, false)]
	[InlineData(false, false, true, false)]
	[InlineData(true, true, true, true)]
	public void RoundTripsStructuralOptions(bool tiles, bool planar, bool bigEndian, bool predictor)
	{
		foreach (PixelLayout layout in new[] { PixelLayout.Format24bppRgb, PixelLayout.Format32bppArgb, PixelLayout.Format64bppArgb, PixelLayout.Format8bppIndexed })
		{
			PixelBuffer source = Source(layout, 45, 37, 3);
			var options = new TiffEncoderOptions
			{
				TileWidth = tiles ? 16 : 0,
				TileHeight = tiles ? 32 : 0,
				Planar = planar,
				BigEndian = bigEndian,
				HorizontalPredictor = predictor,
				RowsPerStrip = tiles ? 0 : 5,
			};
			byte[] file = TiffEncoder.Encode(source, options);
			Assert.Equal(bigEndian ? (byte)'M' : (byte)'I', file[0]);
			AssertSame(source, TiffDecoder.Decode(file).Frames[0].Pixels);
		}
	}

	[Theory]
	[InlineData((int)TiffCompression.CcittRle)]
	[InlineData((int)TiffCompression.CcittT4)]
	[InlineData((int)TiffCompression.CcittT6)]
	public void RoundTripsBilevelWithCcitt(int compression)
	{
		PixelBuffer source = Source(PixelLayout.Format1bppIndexed, 203, 41, 5);
		source.Palette = new uint[] { 0xFF000000, 0xFFFFFFFF };
		byte[] file = TiffEncoder.Encode(source, new TiffEncoderOptions { Compression = (TiffCompression)compression });
		TiffFile tiff = TiffFile.Open(file, file.Length);
		TiffPage page = tiff.GetPage(0);
		Assert.Equal((TiffCompression)compression, page.Compression);
		Assert.Equal(TiffPhotometric.WhiteIsZero, page.Photometric);
		AssertSame(source, tiff.DecodePage(0));
	}

	[Fact]
	public void CcittOfAColourPageReducesToBlackAndWhite()
	{
		var source = new PixelBuffer(4, 1, PixelLayout.Format24bppRgb);
		source.Row(0).Fill(255);
		source.Row(0).Slice(3, 3).Clear();
		byte[] file = TiffEncoder.Encode(source, new TiffEncoderOptions { Compression = TiffCompression.CcittT6 });
		PixelBuffer p = TiffDecoder.Decode(file).Frames[0].Pixels;
		Assert.Equal(PixelLayout.Format1bppIndexed, p.Layout);
		Assert.Equal(0xFFFFFFFFu, PixelTestHelper.Argb(p, 0, 0));
		Assert.Equal(0xFF000000u, PixelTestHelper.Argb(p, 1, 0));
	}

	[Theory]
	[InlineData(1, (int)PixelLayout.Format1bppIndexed)]
	[InlineData(4, (int)PixelLayout.Format4bppIndexed)]
	[InlineData(8, (int)PixelLayout.Format8bppIndexed)]
	[InlineData(24, (int)PixelLayout.Format24bppRgb)]
	[InlineData(32, (int)PixelLayout.Format32bppArgb)]
	[InlineData(48, (int)PixelLayout.Format48bppRgb)]
	[InlineData(64, (int)PixelLayout.Format64bppArgb)]
	public void ColorDepthSelectsTheWrittenLayout(int depth, int layout)
	{
		var source = new PixelBuffer(8, 2, PixelLayout.Format32bppArgb);
		source.Span.Fill(255);
		byte[] file = TiffEncoder.Encode(source, new TiffEncoderOptions { ColorDepth = depth });
		PixelBuffer p = TiffDecoder.Decode(file).Frames[0].Pixels;
		Assert.Equal((PixelLayout)layout, p.Layout);
		Assert.Equal(0xFFFFFFFFu, PixelConvert(p, 3, 1));
	}

	[Fact]
	public void DefaultDepthsFollowThePixelLayout()
	{
		Assert.Equal(PixelLayout.Format32bppArgb, RoundTripLayout(PixelLayout.Format32bppPArgb));
		Assert.Equal(PixelLayout.Format24bppRgb, RoundTripLayout(PixelLayout.Format32bppRgb));
		Assert.Equal(PixelLayout.Format24bppRgb, RoundTripLayout(PixelLayout.Format16bppRgb565));
		Assert.Equal(PixelLayout.Format32bppArgb, RoundTripLayout(PixelLayout.Format16bppArgb1555));
		Assert.Equal(PixelLayout.Format64bppArgb, RoundTripLayout(PixelLayout.Format64bppPArgb));
	}

	[Fact]
	public void GreyRampEightBitIsWrittenAsBlackIsZero()
	{
		var source = new PixelBuffer(3, 1, PixelLayout.Format8bppIndexed) { Palette = TiffPageDecoder.GreyPalette(8) };
		source.Data[1] = 77;
		byte[] file = TiffEncoder.Encode(source);
		Assert.Equal(TiffPhotometric.BlackIsZero, TiffFile.Open(file, file.Length).GetPage(0).Photometric);
		AssertSame(source, TiffDecoder.Decode(file).Frames[0].Pixels);
	}

	[Fact]
	public void WritesMultiplePagesWithTheirOwnOptions()
	{
		var frames = new[]
		{
			new TiffEncoderFrame(Source(PixelLayout.Format24bppRgb, 30, 20, 1)),
			new TiffEncoderFrame(Source(PixelLayout.Format1bppIndexed, 64, 8, 2), new TiffEncoderOptions { Compression = TiffCompression.CcittT6 }),
			new TiffEncoderFrame(Source(PixelLayout.Format8bppIndexed, 5, 5, 3), new TiffEncoderOptions { Compression = TiffCompression.None }),
		};
		frames[1].Pixels.Palette = new uint[] { 0xFF000000, 0xFFFFFFFF };
		byte[] file = TiffEncoder.Encode(frames);
		DecodedImage image = TiffDecoder.Decode(file, file.Length, null, out IReadOnlyList<IReadOnlyList<PropertyEntry>> pages);
		Assert.Equal(3, image.Frames.Count);
		Assert.Equal(3, pages.Count);
		for (int i = 0; i < 3; i++)
		{
			AssertSame(frames[i].Pixels, image.Frames[i].Pixels);
			PropertyEntry pageNumber = pages[i].Single(p => p.Id == TiffTags.PageNumber);
			Assert.Equal(new byte[] { (byte)i, 0, 3, 0 }, pageNumber.Value);
		}
	}

	[Fact]
	public void WritesResolutionAndProperties()
	{
		var source = new PixelBuffer(2, 2, PixelLayout.Format24bppRgb) { DpiX = 300, DpiY = 72.5f };
		var properties = new List<PropertyEntry>
		{
			new(0x010F, 2, "Maker\0"u8.ToArray()),
			new(0x829A, 5, new byte[] { 1, 0, 0, 0, 250, 0, 0, 0 }),
			new(0x0000, 1, new byte[] { 2, 3, 0, 0 }),
			new(0x5041, 2, "R98\0"u8.ToArray()),
			new(TiffTags.ImageWidth, 4, new byte[] { 99, 0, 0, 0 }),
			new(0x501B, 1, new byte[] { 1, 2, 3 }),
		};
		foreach (bool bigEndian in new[] { false, true })
		{
			byte[] file = TiffEncoder.Encode(source, new TiffEncoderOptions { Properties = properties, BigEndian = bigEndian });
			DecodedImage image = TiffDecoder.Decode(file);
			Assert.Equal(300f, image.Frames[0].Pixels.DpiX);
			Assert.Equal(72.5f, image.Frames[0].Pixels.DpiY);
			List<PropertyEntry> read = image.Properties;
			Assert.Equal("Maker\0"u8.ToArray(), read.Single(p => p.Id == 0x010F).Value);
			Assert.Equal(properties[1].Value, read.Single(p => p.Id == 0x829A).Value);
			Assert.Equal(properties[2].Value, read.Single(p => p.Id == 0x0000).Value);
			Assert.Equal("R98\0"u8.ToArray(), read.Single(p => p.Id == 0x5041).Value);
			Assert.Equal(new byte[] { 2, 0, 0, 0 }, read.Single(p => p.Id == TiffTags.ImageWidth).Value);
			Assert.DoesNotContain(read, p => p.Id == 0x501B);
		}
	}

	[Fact]
	public void RejectsInvalidOptions()
	{
		var source = new PixelBuffer(2, 2, PixelLayout.Format24bppRgb);
		Assert.Throws<ArgumentException>(() => TiffEncoder.Encode(source, new TiffEncoderOptions { ColorDepth = 16 }));
		Assert.Throws<ArgumentException>(() => TiffEncoder.Encode(source, new TiffEncoderOptions { Compression = TiffCompression.Jpeg }));
		Assert.Throws<ArgumentException>(() => TiffEncoder.Encode(source, new TiffEncoderOptions { TileWidth = 20, TileHeight = 16 }));
		Assert.Throws<ArgumentException>(() => TiffEncoder.Encode(Array.Empty<PixelBuffer>()));
	}

	internal static PixelBuffer Source(PixelLayout layout, int width, int height, int seed)
	{
		PixelBuffer p = PixelTestHelper.Random(width, height, layout, seed);
		if (p.Palette != null)
		{
			// Distinct, opaque palette entries so indices survive a colour-based round trip.
			for (int i = 0; i < p.Palette.Length; i++)
			{
				p.Palette[i] = 0xFF000000u | (uint)((i * 2654435761u) & 0xFFFFFF);
			}

			p.Palette[0] = 0xFF000000;
			if (p.Palette.Length == 2)
			{
				p.Palette[1] = 0xFFFFFFFF;
			}
		}

		for (int y = 0; y < height; y++)
		{
			// Keep the stride padding clear, as GDI+ does.
			Span<byte> full = p.Data.AsSpan(y * p.Stride, p.Stride);
			full.Slice(p.Row(y).Length).Clear();
			int spare = (p.Row(y).Length * 8) - (width * PixelLayoutInfo.BitsPerPixel(layout));
			if (spare > 0)
			{
				full[p.Row(y).Length - 1] &= (byte)(0xFF << spare);
			}
		}

		return p;
	}

	internal static void AssertSame(PixelBuffer expected, PixelBuffer actual)
	{
		Assert.Equal(expected.Layout, actual.Layout);
		Assert.Equal(expected.Width, actual.Width);
		Assert.Equal(expected.Height, actual.Height);
		if (expected.Palette != null)
		{
			Assert.Equal(expected.Palette, actual.Palette.AsSpan(0, expected.Palette.Length).ToArray());
		}

		for (int y = 0; y < expected.Height; y++)
		{
			Assert.True(expected.Row(y).SequenceEqual(actual.Row(y)), $"row {y} differs");
		}
	}

	private static PixelLayout RoundTripLayout(PixelLayout layout)
	{
		byte[] file = TiffEncoder.Encode(new PixelBuffer(3, 3, layout));
		return TiffDecoder.Decode(file).Frames[0].Pixels.Layout;
	}

	private static uint PixelConvert(PixelBuffer p, int x, int y)
	{
		Span<uint> one = stackalloc uint[1];
		PixelConverter.ToArgb(p.Layout, p.Row(y), x, p.PaletteSpan, one);
		return one[0];
	}
}
