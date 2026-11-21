// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Gif;
using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.Gif;

public class GifEncoderTests
{
	[Theory]
	[InlineData(1, 1, 2)]
	[InlineData(7, 3, 3)]
	[InlineData(16, 16, 4)]
	[InlineData(33, 9, 16)]
	[InlineData(20, 20, 17)]
	[InlineData(300, 300, 256)]
	[InlineData(1000, 3, 200)]
	public void IndexedImagesRoundTripExactly(int width, int height, int colors)
	{
		var random = new Random((width * 31) + colors);
		var source = new PixelBuffer(width, height, PixelLayout.Format8bppIndexed);
		uint[] palette = new uint[colors];
		for (int i = 0; i < colors; i++)
		{
			palette[i] = 0xFF000000u | (uint)random.Next(0x1000000);
		}

		source.Palette = palette;
		for (int y = 0; y < height; y++)
		{
			Span<byte> row = source.Row(y);
			for (int x = 0; x < width; x++)
			{
				row[x] = (byte)(y % 3 == 0 ? random.Next(colors) : (x / 5) % colors);
			}
		}

		byte[] file = Encode(source);
		Assert.Equal("GIF89a"u8.ToArray(), file.AsSpan(0, 6).ToArray());
		DecodedImage image = GifDecoder.Decode(file);
		PixelBuffer decoded = image.Frames[0].Pixels;
		Assert.Equal(PixelLayout.Format8bppIndexed, decoded.Layout);
		for (int y = 0; y < height; y++)
		{
			Assert.Equal(source.Row(y).ToArray(), decoded.Row(y).ToArray());
		}

		// The palette comes back padded to a power of two (the colour table size).
		Assert.Equal(palette, decoded.Palette!.AsSpan(0, colors).ToArray());
		Assert.True(decoded.Palette!.Length >= colors);
		Assert.DoesNotContain(image.Properties, p => p.Id == GifConstants.PropertyIndexTransparent);
	}

	[Theory]
	[InlineData((int)PixelLayout.Format1bppIndexed)]
	[InlineData((int)PixelLayout.Format4bppIndexed)]
	public void LowBitDepthIndexedImagesRoundTrip(int layout)
	{
		int colors = 1 << PixelLayoutInfo.BitsPerPixel((PixelLayout)layout);
		var source = new PixelBuffer(13, 5, (PixelLayout)layout);
		for (int i = 0; i < colors; i++)
		{
			source.Palette![i] = 0xFF000000u | (uint)(i * 0x111111);
		}

		var expected = new byte[13 * 5];
		for (int y = 0; y < 5; y++)
		{
			Span<byte> row = source.Row(y);
			for (int x = 0; x < 13; x++)
			{
				int value = ((x * 3) + y) % colors;
				expected[(y * 13) + x] = (byte)value;
				if (colors == 2)
				{
					row[x >> 3] |= (byte)(value << (7 - (x & 7)));
				}
				else
				{
					row[x >> 1] |= (byte)((x & 1) == 0 ? value << 4 : value);
				}
			}
		}

		PixelBuffer decoded = GifDecoder.Decode(Encode(source)).Frames[0].Pixels;
		for (int y = 0; y < 5; y++)
		{
			Assert.Equal(expected.AsSpan(y * 13, 13).ToArray(), decoded.Row(y).ToArray());
		}
	}

	[Fact]
	public void TransparentPaletteEntryBecomesTheTransparentIndex()
	{
		var source = new PixelBuffer(2, 1, PixelLayout.Format8bppIndexed);
		source.Palette = new uint[] { 0xFFFF0000, 0x0000FF00, 0xFF0000FF, 0x00FFFFFF };
		source.Row(0)[0] = 1;
		source.Row(0)[1] = 2;
		DecodedImage image = GifDecoder.Decode(Encode(source), null, out GifMetadata metadata);
		Assert.Equal(1, metadata.Frames[0].TransparentIndex);
		Assert.Equal(0x0000FF00u, image.Frames[0].Pixels.Palette![1]);
		Assert.Equal(new byte[] { 1 }, image.Properties.Single(p => p.Id == GifConstants.PropertyIndexTransparent).Value);
	}

	[Fact]
	public void TrueColorUsesTheColorCubePaletteWithoutDithering()
	{
		var random = new Random(5);
		uint[] cube = GifColorCubePalette.CreatePalette();
		var source = new PixelBuffer(64, 64, PixelLayout.Format32bppArgb);
		uint[] colors = new uint[64 * 64];
		for (int i = 0; i < colors.Length; i++)
		{
			colors[i] = i % 2 == 0 ? cube[random.Next(GifColorCubePalette.TransparentIndex)] : 0xFF000000u | (uint)random.Next(0x1000000);
			if (i % 7 == 0)
			{
				colors[i] &= 0x00FFFFFF; // alpha is ignored
			}

			BinaryPrimitives.WriteUInt32LittleEndian(source.Data.AsSpan(((i / 64) * source.Stride) + ((i % 64) * 4)), colors[i]);
		}

		DecodedImage image = GifDecoder.Decode(Encode(source), null, out GifMetadata metadata);

		// GDI+ goldens: true-colour sources load with ImageFlags.HasAlpha: entry 252 is the transparent index.
		Assert.Equal(GifColorCubePalette.TransparentIndex, metadata.Frames[0].TransparentIndex);
		PixelBuffer decoded = image.Frames[0].Pixels;
		Assert.Equal(cube, decoded.Palette);
		for (int i = 0; i < colors.Length; i++)
		{
			int index = decoded.Row(i / 64)[i % 64];
			Assert.Equal(BruteForceNearest(cube.AsSpan(0, GifColorCubePalette.TransparentIndex), colors[i]), index);
		}
	}

	[Fact]
	public void ColorCubePaletteMatchesTheGdiPlusGolden()
	{
		// codecs/gif-encode-argb-transparent: the first eight entries and the transparent entry 252.
		uint[] cube = GifColorCubePalette.CreatePalette();
		Assert.Equal(256, cube.Length);
		Assert.Equal(new uint[] { 0xFF000000, 0xFF000033, 0xFF000066, 0xFF000099, 0xFF0000CC, 0xFF0000FF, 0xFF002B00, 0xFF002B33 }, cube[..8]);
		Assert.Equal(252, GifColorCubePalette.TransparentIndex);
		Assert.Equal(0u, cube[252] >> 24);
		Assert.Equal(0xFFFFFFFFu, cube[251]);
		Assert.Equal(new uint[] { 0xFF000000, 0xFF002B00, 0xFF005500, 0xFF008000, 0xFF00AA00, 0xFF00D500, 0xFF00FF00 }, Enumerable.Range(0, 7).Select(g => cube[g * 6]).ToArray());
		Assert.Equal(new uint[] { 0xFF000000, 0xFF330000, 0xFF660000, 0xFF990000, 0xFFCC0000, 0xFFFF0000 }, Enumerable.Range(0, 6).Select(r => cube[r * 42]).ToArray());

		var random = new Random(3);
		for (int i = 0; i < 20000; i++)
		{
			uint c = (uint)random.Next(0x1000000);
			Assert.Equal(BruteForceNearest(cube.AsSpan(0, 252), c), GifColorCubePalette.Nearest((int)(c >> 16) & 0xFF, (int)(c >> 8) & 0xFF, (int)c & 0xFF));
		}
	}

	[Fact]
	public void HalftoneNearestMatchesBruteForce()
	{
		var random = new Random(11);
		ReadOnlySpan<uint> halftone = GifHalftonePalette.Colors;
		for (int i = 0; i < 20000; i++)
		{
			uint c = (uint)random.Next(0x1000000);
			int expected = BruteForceNearest(halftone, c);
			Assert.Equal(expected, GifHalftonePalette.Nearest((int)(c >> 16) & 0xFF, (int)(c >> 8) & 0xFF, (int)c & 0xFF));
		}

		Assert.Equal(0, GifHalftonePalette.Nearest(0, 0, 0));
		Assert.Equal(15, GifHalftonePalette.Nearest(255, 255, 255));
		Assert.Equal(8, GifHalftonePalette.Nearest(0xC0, 0xC0, 0xC0));
		Assert.Equal(GifHalftonePalette.CubeStart + 36 + 12 + 3, GifHalftonePalette.Nearest(0x33, 0x66, 0x99));
	}

	[Theory]
	[InlineData((int)PixelLayout.Format24bppRgb)]
	[InlineData((int)PixelLayout.Format32bppRgb)]
	[InlineData((int)PixelLayout.Format32bppPArgb)]
	public void OtherTrueColorLayoutsAreRead(int layout)
	{
		var source = new PixelBuffer(3, 1, (PixelLayout)layout);
		int bpp = PixelLayoutInfo.BitsPerPixel((PixelLayout)layout) / 8;
		byte[][] bgr = { new byte[] { 0, 0, 255 }, new byte[] { 0, 255, 0 }, new byte[] { 255, 0, 0 } };
		for (int x = 0; x < 3; x++)
		{
			bgr[x].CopyTo(source.Data, x * bpp);
			if (bpp == 4)
			{
				source.Data[(x * 4) + 3] = 255;
			}
		}

		PixelBuffer decoded = GifDecoder.Decode(Encode(source)).Frames[0].Pixels;
		Assert.Equal(new byte[] { 210, 36, 5 }, decoded.Row(0).ToArray()); // red, lime, blue in the colour cube
	}

	[Fact]
	public void UnsupportedLayoutsThrowNotSupported()
	{
		Assert.Throws<NotSupportedException>(() => Encode(new PixelBuffer(2, 2, PixelLayout.Format16bppRgb565)));
		Assert.Throws<NotSupportedException>(() => Encode(new PixelBuffer(2, 2, PixelLayout.Format64bppArgb)));
	}

	[Fact]
	public void OctreeKeepsImagesWithFewColoursExact()
	{
		var random = new Random(3);
		uint[] distinct = new uint[200];
		for (int i = 0; i < distinct.Length; i++)
		{
			distinct[i] = 0xFF000000u | (uint)random.Next(0x1000000);
		}

		PixelBuffer source = TrueColor(50, 40, (x, y) => distinct[((x * 7) + (y * 13)) % distinct.Length]);
		var options = new GifEncoderOptions { Quantizer = GifQuantizerKind.Octree };
		PixelBuffer decoded = GifDecoder.Decode(Encode(source, options)).Frames[0].Pixels;
		for (int y = 0; y < 40; y++)
		{
			for (int x = 0; x < 50; x++)
			{
				Assert.Equal(distinct[((x * 7) + (y * 13)) % distinct.Length], decoded.Palette![decoded.Row(y)[x]]);
			}
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void OctreeReducesToMaxColors(bool dither)
	{
		PixelBuffer source = TrueColor(128, 96, (x, y) => 0xFF000000u | (uint)((x * 2) << 16) | (uint)((y * 2) << 8) | (uint)((x + y) & 0xFF));
		var options = new GifEncoderOptions { Quantizer = GifQuantizerKind.Octree, MaxColors = 16, Dither = dither };
		DecodedImage image = GifDecoder.Decode(Encode(source, options), null, out GifMetadata metadata);
		Assert.True(metadata.GlobalColorTable!.Length <= 16);
		PixelBuffer decoded = image.Frames[0].Pixels;

		// The average error must be modest: every pixel maps to a palette colour.
		long error = 0;
		for (int y = 0; y < 96; y++)
		{
			for (int x = 0; x < 128; x++)
			{
				uint expected = 0xFF000000u | (uint)((x * 2) << 16) | (uint)((y * 2) << 8) | (uint)((x + y) & 0xFF);
				uint actual = decoded.Palette![decoded.Row(y)[x]];
				error += Math.Abs((int)((expected >> 16) & 0xFF) - (int)((actual >> 16) & 0xFF))
					+ Math.Abs((int)((expected >> 8) & 0xFF) - (int)((actual >> 8) & 0xFF));
			}
		}

		Assert.True(error / (128 * 96) < 64, $"mean error {error / (128 * 96)}");
	}

	[Fact]
	public void OctreeCanPreserveTransparency()
	{
		PixelBuffer source = TrueColor(4, 1, (x, y) => x == 2 ? 0x00123456u : 0xFF000000u | (uint)(x * 0x404040));
		var options = new GifEncoderOptions { Quantizer = GifQuantizerKind.Octree, PreserveTransparency = true };
		PixelBuffer decoded = GifDecoder.Decode(Encode(source, options), null, out GifMetadata metadata).Frames[0].Pixels;
		int transparent = metadata.Frames[0].TransparentIndex;
		Assert.True(transparent >= 0);
		Assert.Equal(transparent, decoded.Row(0)[2]);
		Assert.Equal(0u, decoded.Palette![transparent] >> 24);
		Assert.Equal(0xFF404040u, decoded.Palette![decoded.Row(0)[1]]);

		// The GDI+ (colour cube) path drops alpha: no pixel uses its transparent index.
		decoded = GifDecoder.Decode(Encode(source), null, out metadata).Frames[0].Pixels;
		Assert.Equal(GifColorCubePalette.TransparentIndex, metadata.Frames[0].TransparentIndex);
		Assert.DoesNotContain((byte)GifColorCubePalette.TransparentIndex, decoded.Row(0)[..4].ToArray());
	}

	[Fact]
	public void AnimationRoundTripsWithDelaysAndLoopCount()
	{
		uint[] cube = GifColorCubePalette.CreatePalette();
		uint c0 = cube[40], c1 = cube[100], c2 = cube[200];
		var frames = new List<GifEncoderFrame>
		{
			new(TrueColor(5, 4, (x, y) => c0), 10),
			new(TrueColor(5, 4, (x, y) => x < 2 ? c1 : c2), 20),
			new(TrueColor(3, 2, (x, y) => c2), 70000),
		};

		byte[] file = GifEncoder.EncodeToArray(frames, new GifEncoderOptions { LoopCount = 3 });
		DecodedImage image = GifDecoder.Decode(file, null, out GifMetadata metadata);
		Assert.Equal(3, image.Frames.Count);
		Assert.Equal(3, image.LoopCount);
		Assert.Equal(new[] { 100, 200, 655350 }, image.Frames.Select(f => f.DelayMilliseconds));
		Assert.All(metadata.Frames, f => Assert.Equal(GifDisposal.DoNotDispose, f.Disposal));
		Assert.Equal(5, metadata.CanvasWidth);
		GifDecoderTests.AssertCanvas(image.Frames[1].Pixels, Enumerable.Range(0, 20).Select(i => i % 5 < 2 ? c1 : c2).ToArray());

		// Frame 2 covers only the top-left 3 x 2; the rest still shows frame 1.
		uint[] expected = Enumerable.Range(0, 20).Select(i => (i % 5 < 3 && i / 5 < 2) ? c2 : i % 5 < 2 ? c1 : c2).ToArray();
		GifDecoderTests.AssertCanvas(image.Frames[2].Pixels, expected);
	}

	[Fact]
	public void SaveAddLayoutLoadsAsOneFrameShowingTheLastImage()
	{
		// codecs/gif-saveadd-file and -stream: GDI+ Save(MultiFrame) + SaveAdd + Flush of red, lime and blue bitmaps.
		var frames = new List<GifEncoderFrame>
		{
			new(TrueColor(2, 2, (x, y) => 0xFFFF0000)),
			new(TrueColor(2, 2, (x, y) => 0xFF00FF00)),
			new(TrueColor(2, 2, (x, y) => 0xFF0000FF)),
		};
		byte[] file = GifEncoder.EncodeToArray(frames, new GifEncoderOptions { SaveAddLayout = true, LoopCount = 0 });
		DecodedImage image = GifDecoder.Decode(file, null, out GifMetadata metadata);
		Assert.Equal(3, metadata.Frames.Count);
		Assert.Null(metadata.LoopCount); // no NETSCAPE2.0 extension
		Assert.Single(image.Frames);
		GifDecoderTests.AssertCanvas(image.Frames[0].Pixels, Enumerable.Repeat(0xFF0000FFu, 4).ToArray());
		Assert.Equal("000000000000000000000000", Convert.ToHexString(image.Properties.Single(p => p.Id == GifConstants.PropertyFrameDelay).Value));
		Assert.Equal("0100", Convert.ToHexString(image.Properties.Single(p => p.Id == GifConstants.PropertyLoopCount).Value));
	}

	[Fact]
	public void IndexedPaletteKeepsItsSize()
	{
		// codecs/gif-encode-indexed4: a 4-entry palette is written and loads with 4 entries; indices past the palette
		// enlarge the table.
		var source = new PixelBuffer(2, 1, PixelLayout.Format8bppIndexed) { Palette = new uint[] { 0xFFFF0000, 0xFF00FF00, 0xFF0000FF, 0xFFFFFFFF } };
		source.Row(0)[1] = 3;
		Assert.Equal(4, GifDecoder.Decode(Encode(source)).Frames[0].Pixels.Palette!.Length);
		source.Row(0)[1] = 6;
		Assert.Equal(8, GifDecoder.Decode(Encode(source)).Frames[0].Pixels.Palette!.Length);
	}

	[Fact]
	public void AnimationWithTransparencyUsesRestoreToBackground()
	{
		var a = new PixelBuffer(2, 1, PixelLayout.Format8bppIndexed) { Palette = new uint[] { 0xFFFF0000, 0x00000000 } };
		var b = new PixelBuffer(2, 1, PixelLayout.Format8bppIndexed) { Palette = new uint[] { 0xFF00FF00, 0x00000000, 0xFF0000FF } };
		b.Row(0)[0] = 1;
		b.Row(0)[1] = 2;
		byte[] file = GifEncoder.EncodeToArray(new[] { new GifEncoderFrame(a), new GifEncoderFrame(b) });
		DecodedImage image = GifDecoder.Decode(file, null, out GifMetadata metadata);
		Assert.Null(metadata.LoopCount);
		Assert.All(metadata.Frames, f => Assert.Equal(GifDisposal.RestoreToBackground, f.Disposal));
		Assert.NotNull(metadata.Frames[1].LocalColorTable);
		GifDecoderTests.AssertCanvas(image.Frames[0].Pixels, new[] { 0xFFFF0000, 0xFFFF0000 });
		// The first image has no transparent index: the background (restored by disposal 2) is the opaque global
		// colour 0 (GDI+ goldens codecs/gif-anim-offsets and gif-anim-disposal-background).
		GifDecoderTests.AssertCanvas(image.Frames[1].Pixels, new[] { 0xFFFF0000, 0xFF0000FF });
	}

	[Fact]
	public void DelaysAndLoopCountComeFromPropertyItems()
	{
		byte[] delays = new byte[8];
		BinaryPrimitives.WriteInt32LittleEndian(delays, 15);
		BinaryPrimitives.WriteInt32LittleEndian(delays.AsSpan(4), 35);
		var properties = new List<PropertyEntry>
		{
			new(GifConstants.PropertyFrameDelay, GifConstants.TypeLong, delays),
			new(GifConstants.PropertyLoopCount, GifConstants.TypeShort, new byte[] { 0, 0 }),
		};

		PixelBuffer image = TrueColor(2, 2, (x, y) => 0xFFFFFFFF);
		(List<GifEncoderFrame> frames, GifEncoderOptions options) = GifEncoder.FromProperties(new[] { image, image, image }, properties);
		Assert.Equal(new[] { 15, 35, 35 }, frames.Select(f => f.DelayCentiseconds));
		Assert.Equal(0, options.LoopCount);

		DecodedImage decoded = GifDecoder.Decode(GifEncoder.EncodeToArray(frames, options));
		Assert.Equal(0, decoded.LoopCount);
		Assert.Equal(GifEncoder.ReadFrameDelays(properties)!.Concat(new[] { 35 }), GifEncoder.ReadFrameDelays(decoded.Properties));
	}

	[Fact]
	public void SingleFrameWithDelayWritesAGraphicControlExtension()
	{
		// A true-colour image always gets one, for the halftone path's transparent index.
		GifDecoder.Decode(Encode(TrueColor(1, 1, (x, y) => 0xFF000000)), null, out GifMetadata plain);
		Assert.True(plain.Frames[0].HasGraphicControl);
		Assert.Equal(0, plain.Frames[0].DelayCentiseconds);

		// An indexed image without transparent pixels gets none.
		var indexed = new PixelBuffer(1, 1, PixelLayout.Format8bppIndexed) { Palette = new uint[] { 0xFF000000, 0x00000000 } };
		GifDecoder.Decode(Encode(indexed), null, out plain);
		Assert.False(plain.Frames[0].HasGraphicControl);

		byte[] file = GifEncoder.EncodeToArray(new[] { new GifEncoderFrame(TrueColor(1, 1, (x, y) => 0xFF000000), 9) });
		GifDecoder.Decode(file, null, out GifMetadata metadata);
		Assert.True(metadata.Frames[0].HasGraphicControl);
		Assert.Equal(9, metadata.Frames[0].DelayCentiseconds);
	}

	internal static byte[] Encode(PixelBuffer source, GifEncoderOptions? options = null)
	{
		var stream = new MemoryStream();
		GifEncoder.Encode(stream, source, options);
		return stream.ToArray();
	}

	internal static PixelBuffer TrueColor(int width, int height, Func<int, int, uint> color)
	{
		var buffer = new PixelBuffer(width, height, PixelLayout.Format32bppArgb);
		for (int y = 0; y < height; y++)
		{
			for (int x = 0; x < width; x++)
			{
				BinaryPrimitives.WriteUInt32LittleEndian(buffer.Data.AsSpan((y * buffer.Stride) + (x * 4)), color(x, y));
			}
		}

		return buffer;
	}

	private static int BruteForceNearest(ReadOnlySpan<uint> palette, uint color)
	{
		int r = (int)(color >> 16) & 0xFF, g = (int)(color >> 8) & 0xFF, b = (int)color & 0xFF;
		int best = 0, bestDistance = int.MaxValue;
		for (int i = 0; i < palette.Length; i++)
		{
			int dr = r - (int)((palette[i] >> 16) & 0xFF);
			int dg = g - (int)((palette[i] >> 8) & 0xFF);
			int db = b - (int)(palette[i] & 0xFF);
			int d = (dr * dr) + (dg * dg) + (db * db);
			if (d < bestDistance)
			{
				bestDistance = d;
				best = i;
			}
		}

		return best;
	}
}
