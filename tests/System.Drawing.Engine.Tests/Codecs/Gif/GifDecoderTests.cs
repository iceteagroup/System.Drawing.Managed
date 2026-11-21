// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Gif;
using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.Gif;

public class GifDecoderTests
{
	private const uint Red = 0xFFFF0000;
	private const uint Green = 0xFF00FF00;
	private const uint Blue = 0xFF0000FF;
	private const uint White = 0xFFFFFFFF;
	private static readonly uint[] Rgbw = { Red, Green, Blue, White };

	[Fact]
	public void StaticGifIs8bppIndexedWithItsPalette()
	{
		byte[] indices = { 0, 1, 2, 3, 3, 2, 1, 0 };
		byte[] file = GifTestBuilder.Create(4, 2, Rgbw).LiteralImage(0, 0, 4, 2, 2, indices).Trailer().ToArray();

		DecodedImage image = GifDecoder.Decode(file, null, out GifMetadata metadata);
		Assert.Equal(GifConstants.RawFormatGuid, image.RawFormat);
		Assert.Single(image.Frames);
		Assert.Null(image.LoopCount);
		PixelBuffer pixels = image.Frames[0].Pixels;
		Assert.Equal(PixelLayout.Format8bppIndexed, pixels.Layout);
		Assert.Equal(4, pixels.Width);
		Assert.Equal(2, pixels.Height);
		Assert.Equal(Rgbw, pixels.Palette);
		Assert.Equal(new byte[] { 0, 1, 2, 3 }, pixels.Row(0).ToArray());
		Assert.Equal(new byte[] { 3, 2, 1, 0 }, pixels.Row(1).ToArray());
		Assert.False(metadata.Truncated);
		Assert.Equal(8, metadata.Frames[0].DecodedPixels);
	}

	[Fact]
	public void TransparentIndexGetsAlphaZeroAndFillsUncoveredPixels()
	{
		byte[] file = GifTestBuilder.Create(3, 3, Rgbw, background: 1)
			.Gce(0, 0, transparent: 2)
			.LiteralImage(1, 1, 1, 1, 2, new byte[] { 0 })
			.Trailer().ToArray();

		PixelBuffer pixels = GifDecoder.Decode(file).Frames[0].Pixels;
		Assert.Equal(0x00000000u | (Blue & 0xFFFFFF), pixels.Palette![2]);
		Assert.Equal(new byte[] { 2, 2, 2 }, pixels.Row(0).ToArray());
		Assert.Equal(new byte[] { 2, 0, 2 }, pixels.Row(1).ToArray());

		// Without transparency the background index fills.
		file = GifTestBuilder.Create(2, 1, Rgbw, background: 1).LiteralImage(0, 0, 1, 1, 2, new byte[] { 3 }).Trailer().ToArray();
		pixels = GifDecoder.Decode(file).Frames[0].Pixels;
		Assert.Equal(new byte[] { 3, 1 }, pixels.Row(0).ToArray());
	}

	[Fact]
	public void LocalTableWinsAndMissingTablesUseHalftone()
	{
		uint[] local = { 0xFF123456, 0xFF654321 };
		byte[] file = GifTestBuilder.Create(2, 1, Rgbw).LiteralImage(0, 0, 2, 1, 2, new byte[] { 1, 0 }, local).Trailer().ToArray();
		Assert.Equal(local, GifDecoder.Decode(file).Frames[0].Pixels.Palette);

		file = GifTestBuilder.Create(2, 1).LiteralImage(0, 0, 2, 1, 2, new byte[] { 1, 0 }).Trailer().ToArray();
		Assert.Equal(256, GifDecoder.Decode(file).Frames[0].Pixels.Palette!.Length);
	}

	[Fact]
	public void IndicesBeyondTheTableGetPaletteEntries()
	{
		byte[] file = GifTestBuilder.Create(2, 1, new uint[] { Red, Green }).LiteralImage(0, 0, 2, 1, 3, new byte[] { 7, 1 }).Trailer().ToArray();
		PixelBuffer pixels = GifDecoder.Decode(file).Frames[0].Pixels;
		Assert.Equal(8, pixels.Palette!.Length);
		Assert.Equal(7, pixels.Row(0)[0]);
	}

	[Theory]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(5)]
	[InlineData(8)]
	[InlineData(13)]
	[InlineData(20)]
	[InlineData(33)]
	public void InterlacedRowsFollowTheFourPasses(int height)
	{
		// Spec appendix E: pass 1 every 8th row from 0, pass 2 every 8th from 4, pass 3 every 4th from 2, pass 4 every
		// 2nd from 1.
		var expectedOrder = new List<int>();
		foreach ((int start, int step) in new[] { (0, 8), (4, 8), (2, 4), (1, 2) })
		{
			for (int y = start; y < height; y += step)
			{
				expectedOrder.Add(y);
			}
		}

		byte[] stored = new byte[height];
		for (int n = 0; n < height; n++)
		{
			stored[n] = (byte)n;
			Assert.Equal(expectedOrder[n], GifDecoder.InterlacedRow(n, height));
		}

		uint[] gray = new uint[64];
		for (int i = 0; i < gray.Length; i++)
		{
			gray[i] = 0xFF000000u | (uint)(i * 0x030303);
		}

		byte[] file = GifTestBuilder.Create(1, height, gray).LiteralImage(0, 0, 1, height, 6, stored, interlaced: true).Trailer().ToArray();
		PixelBuffer pixels = GifDecoder.Decode(file).Frames[0].Pixels;
		for (int n = 0; n < height; n++)
		{
			Assert.Equal(n, pixels.Row(expectedOrder[n])[0]);
		}
	}

	[Fact]
	public void Height8InterlaceOrder()
	{
		int[] order = Enumerable.Range(0, 8).Select(n => GifDecoder.InterlacedRow(n, 8)).ToArray();
		Assert.Equal(new[] { 0, 4, 2, 6, 1, 3, 5, 7 }, order);
	}

	[Fact]
	public void DisposalSequenceWithTransparency()
	{
		// 4 x 4 canvas, colours 0 red, 1 green, 2 blue, 3 white.
		byte[] file = GifTestBuilder.Create(4, 4, Rgbw)
			.Netscape(0)
			.Gce(disposal: 1, delay: 10)
			.LiteralImage(0, 0, 4, 4, 2, Enumerable.Repeat((byte)0, 16).ToArray())
			.Gce(disposal: 2, delay: 20, transparent: 3)
			.LiteralImage(0, 0, 2, 2, 2, new byte[] { 1, 1, 1, 3 })
			.Gce(disposal: 3, delay: 30)
			.LiteralImage(2, 2, 2, 2, 2, new byte[] { 2, 2, 2, 2 })
			.Gce(disposal: 0, delay: 40)
			.LiteralImage(3, 3, 1, 1, 2, new byte[] { 3 })
			.Trailer().ToArray();

		DecodedImage image = GifDecoder.Decode(file);
		Assert.Equal(4, image.Frames.Count);
		Assert.Equal(0, image.LoopCount);
		Assert.All(image.Frames, f => Assert.Equal(PixelLayout.Format32bppArgb, f.Pixels.Layout));
		Assert.Equal(new[] { 100, 200, 300, 400 }, image.Frames.Select(f => f.DelayMilliseconds));

		// The first image has no transparent index, so the background is the opaque background colour (index 0, red):
		// GDI+ goldens codecs/gif-anim-offsets and gif-anim-disposal-background.
		const uint T = Red;
		AssertCanvas(image.Frames[0].Pixels, new uint[]
		{
			Red, Red, Red, Red,
			Red, Red, Red, Red,
			Red, Red, Red, Red,
			Red, Red, Red, Red,
		});
		AssertCanvas(image.Frames[1].Pixels, new uint[]
		{
			Green, Green, Red, Red,
			Green, Red, Red, Red, // the transparent pixel shows frame 0
			Red, Red, Red, Red,
			Red, Red, Red, Red,
		});
		AssertCanvas(image.Frames[2].Pixels, new uint[]
		{
			T, T, Red, Red, // frame 1 restored to the background colour (GDI+)
			T, T, Red, Red,
			Red, Red, Blue, Blue,
			Red, Red, Blue, Blue,
		});
		AssertCanvas(image.Frames[3].Pixels, new uint[]
		{
			T, T, Red, Red, // frame 2 restored to previous
			T, T, Red, Red,
			Red, Red, Red, Red,
			Red, Red, Red, White,
		});
	}

	[Fact]
	public void RestoreToPreviousOnFirstFrameRestoresTheBackground()
	{
		byte[] file = GifTestBuilder.Create(2, 1, Rgbw)
			.Gce(disposal: 3)
			.LiteralImage(0, 0, 2, 1, 2, new byte[] { 0, 1 })
			.Gce(disposal: 1, transparent: 3)
			.LiteralImage(0, 0, 2, 1, 2, new byte[] { 3, 2 })
			.Trailer().ToArray();

		DecodedImage image = GifDecoder.Decode(file);
		AssertCanvas(image.Frames[0].Pixels, new[] { Red, Green });
		AssertCanvas(image.Frames[1].Pixels, new[] { Red, Blue }); // the opaque background colour 0 (first image not transparent)
		Assert.Equal(1, image.LoopCount); // animated without NETSCAPE: play once
	}

	[Fact]
	public void FramesAreClippedToTheCanvasAndTheFirstFrameEnlargesIt()
	{
		byte[] file = GifTestBuilder.Create(0, 0, Rgbw)
			.LiteralImage(0, 0, 2, 2, 2, new byte[] { 0, 0, 0, 0 })
			.Gce(disposal: 0)
			.LiteralImage(1, 1, 3, 3, 2, Enumerable.Repeat((byte)2, 9).ToArray())
			.Trailer().ToArray();

		DecodedImage image = GifDecoder.Decode(file, null, out GifMetadata metadata);
		Assert.Equal(2, metadata.CanvasWidth);
		Assert.Equal(2, metadata.CanvasHeight);
		AssertCanvas(image.Frames[1].Pixels, new[] { Red, Red, Red, Blue });
	}

	[Fact]
	public void ExtensionsAreReadOrSkipped()
	{
		byte[] file = GifTestBuilder.Create(1, 1, Rgbw)
			.Comment("hello")
			.Application("ANIMEXTS1.0", 1, 5, 0)
			.Application("XMP DataXMP", new byte[300])
			.Raw(0x21, 0x01, 12, 0, 0, 0, 0, 1, 0, 1, 0, 8, 8, 0, 0, 3, (byte)'a', (byte)'b', (byte)'c', 0) // Plain Text
			.Raw(0x21, 0x77, 2, 9, 9, 0) // unknown extension
			.Comment(new string('x', 600))
			.LiteralImage(0, 0, 1, 1, 2, new byte[] { 2 })
			.Trailer()
			.Raw(1, 2, 3, 4, 5) // trailing garbage
			.ToArray();

		DecodedImage image = GifDecoder.Decode(file, null, out GifMetadata metadata);
		Assert.Equal(new[] { "hello", new string('x', 600) }, metadata.Comments);
		Assert.Equal(5, metadata.LoopCount);
		Assert.False(metadata.Truncated);
		Assert.Equal(2, image.Frames[0].Pixels.Row(0)[0]);
	}

	[Fact]
	public void PropertyItemsAsGdiPlus()
	{
		byte[] file = GifTestBuilder.Create(1, 1, Rgbw, background: 3)
			.Netscape(7)
			.Gce(2, 25, transparent: 1)
			.LiteralImage(0, 0, 1, 1, 2, new byte[] { 0 })
			.Gce(1, 50)
			.LiteralImage(0, 0, 1, 1, 2, new byte[] { 1 })
			.Trailer().ToArray();

		DecodedImage image = GifDecoder.Decode(file);
		Dictionary<int, PropertyEntry> props = image.Properties.ToDictionary(p => p.Id);

		PropertyEntry delay = props[GifConstants.PropertyFrameDelay];
		Assert.Equal(GifConstants.TypeLong, delay.Type);
		Assert.Equal(new byte[] { 25, 0, 0, 0, 50, 0, 0, 0 }, delay.Value);

		PropertyEntry loop = props[GifConstants.PropertyLoopCount];
		Assert.Equal(GifConstants.TypeShort, loop.Type);
		Assert.Equal(new byte[] { 7, 0 }, loop.Value);

		PropertyEntry palette = props[GifConstants.PropertyGlobalPalette];
		Assert.Equal(GifConstants.TypeByte, palette.Type);
		Assert.Equal(new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255 }, palette.Value);

		Assert.Equal(new byte[] { 3 }, props[GifConstants.PropertyIndexBackground].Value);
		Assert.Equal(new byte[] { 1 }, props[GifConstants.PropertyIndexTransparent].Value);
		Assert.Equal(7, image.LoopCount);
	}

	[Fact]
	public void TruncatedFilesDecodeWhatIsThere()
	{
		byte[] indices = new byte[64 * 64];
		for (int i = 0; i < indices.Length; i++)
		{
			indices[i] = (byte)((i * 7) % 4);
		}

		byte[] file = GifTestBuilder.Create(64, 64, Rgbw, background: 1).LiteralImage(0, 0, 64, 64, 2, indices).Trailer().ToArray();

		// Missing trailer.
		DecodedImage image = GifDecoder.Decode(file.AsSpan(0, file.Length - 1), null, out GifMetadata metadata);
		Assert.True(metadata.Truncated);
		Assert.Equal(indices.Length, metadata.Frames[0].DecodedPixels);

		// Cut in the middle of the image data: the start is decoded, the rest is the fill (background) index.
		int cut = 13 + 12 + 10 + 1 + 600;
		image = GifDecoder.Decode(file.AsSpan(0, cut), null, out metadata);
		long decoded = metadata.Frames[0].DecodedPixels;
		Assert.InRange(decoded, 1, indices.Length - 1);
		PixelBuffer pixels = image.Frames[0].Pixels;
		Assert.Equal(indices[0], pixels.Row(0)[0]);
		Assert.Equal(1, pixels.Row(63)[63]);

		// Cut right after the image descriptor: still one (empty) frame.
		image = GifDecoder.Decode(file.AsSpan(0, 13 + 12 + 10 + 1), null, out metadata);
		Assert.Single(image.Frames);
		Assert.Equal(0, metadata.Frames[0].DecodedPixels);

		// Header or screen descriptor incomplete, or no image at all.
		Assert.Throws<InvalidDataException>(() => GifDecoder.Decode(file.AsSpan(0, 10)));
		Assert.Throws<InvalidDataException>(() => GifDecoder.Decode(file.AsSpan(0, 20)));
		Assert.Throws<InvalidDataException>(() => GifDecoder.Decode(file.AsSpan(0, 13 + 12)));
		Assert.Throws<InvalidDataException>(() => GifDecoder.Decode(new byte[] { (byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'8', (byte)'a', 1, 0, 1, 0, 0, 0, 0 }));
	}

	[Fact]
	public void TruncatedAnimationKeepsCompleteFrames()
	{
		byte[] file = GifTestBuilder.Create(2, 1, Rgbw)
			.LiteralImage(0, 0, 2, 1, 2, new byte[] { 0, 1 })
			.Gce(disposal: 0)
			.LiteralImage(0, 0, 2, 1, 2, new byte[] { 2, 3 })
			.Raw(0x2C, 0, 0) // a third, cut descriptor
			.ToArray();

		DecodedImage image = GifDecoder.Decode(file, null, out GifMetadata metadata);
		Assert.True(metadata.Truncated);
		Assert.Equal(2, image.Frames.Count);
		AssertCanvas(image.Frames[1].Pixels, new[] { Blue, White });
	}

	[Fact]
	public void GarbageInsteadOfABlockEndsTheFile()
	{
		byte[] file = GifTestBuilder.Create(1, 1, Rgbw).LiteralImage(0, 0, 1, 1, 2, new byte[] { 1 }).Raw(0x99, 0x2C, 0, 0).ToArray();
		DecodedImage image = GifDecoder.Decode(file, null, out GifMetadata metadata);
		Assert.True(metadata.Truncated);
		Assert.Single(image.Frames);
	}

	[Fact]
	public void StreamOverloadReadsEverything()
	{
		byte[] file = GifTestBuilder.Create(1, 1, Rgbw).LiteralImage(0, 0, 1, 1, 2, new byte[] { 1 }).Trailer().ToArray();
		Assert.Single(GifDecoder.Decode(new MemoryStream(file)).Frames);
		Assert.True(GifDecoder.IsGif(file));
		Assert.False(GifDecoder.IsGif("GIF90a"u8));
	}

	[Fact]
	public void GdiPlusGoldenRules()
	{
		// codecs/gif-anim-properties: LoopCount (SHORT, 1) is listed for a still GIF and for an animation without a
		// NETSCAPE2.0 extension.
		byte[] still = GifTestBuilder.Create(4, 2, Rgbw).LiteralImage(0, 0, 4, 2, 2, new byte[] { 0, 1, 2, 3, 3, 2, 1, 0 }).Trailer().ToArray();
		DecodedImage image = GifDecoder.Decode(still);
		PropertyEntry loop = image.Properties.Single(p => p.Id == GifConstants.PropertyLoopCount);
		Assert.Equal((GifConstants.TypeShort, "0100"), (loop.Type, Convert.ToHexString(loop.Value)));
		Assert.Equal(new[] { 0x5100, 0x5101, 0x5102, 0x5103 }, image.Properties.Select(p => p.Id));

		// codecs/gif-still-frames and gif-still-transparent: palette flags 0, or HasAlpha with a transparent index.
		Assert.Equal(PaletteFlagsKind.None, image.Frames[0].Pixels.PaletteFlags);
		byte[] transparent = GifTestBuilder.Create(4, 2, Rgbw).Gce(0, transparent: 3).LiteralImage(0, 0, 4, 2, 2, new byte[8]).Trailer().ToArray();
		Assert.Equal(PaletteFlagsKind.HasAlpha, GifDecoder.Decode(transparent).Frames[0].Pixels.PaletteFlags);

		// codecs/gif-anim-offsets: the canvas outside the first image shows the background colour (index 2, blue).
		byte[] offsets = GifTestBuilder.Create(3, 1, Rgbw, background: 2)
			.Gce(1, 10).LiteralImage(1, 0, 1, 1, 2, new byte[] { 0 })
			.Gce(0, 10).LiteralImage(0, 0, 1, 1, 2, new byte[] { 3 })
			.Trailer().ToArray();
		image = GifDecoder.Decode(offsets);
		AssertCanvas(image.Frames[0].Pixels, new[] { Blue, Red, Blue });
		AssertCanvas(image.Frames[1].Pixels, new[] { White, Red, Blue });

		// ... and a transparent first image keeps a transparent canvas.
		byte[] transparentFirst = GifTestBuilder.Create(2, 1, Rgbw, background: 2)
			.Gce(1, 10, transparent: 3).LiteralImage(1, 0, 1, 1, 2, new byte[] { 0 })
			.Gce(0, 10).LiteralImage(0, 0, 1, 1, 2, new byte[] { 1 })
			.Trailer().ToArray();
		AssertCanvas(GifDecoder.Decode(transparentFirst).Frames[0].Pixels, new[] { 0u, Red });
	}

	[Fact]
	public void ImagesWithoutGraphicControlShareAFrame()
	{
		// codecs/gif-saveadd-*: three images, the later two without a Graphic Control Extension, load as one frame that
		// shows the last image, with three FrameDelay values.
		byte[] file = GifTestBuilder.Create(2, 1, Rgbw)
			.Gce(0, 5).LiteralImage(0, 0, 2, 1, 2, new byte[] { 0, 0 })
			.LiteralImage(0, 0, 2, 1, 2, new byte[] { 1, 1 })
			.LiteralImage(1, 0, 1, 1, 2, new byte[] { 2 })
			.Gce(0, 7).LiteralImage(0, 0, 1, 1, 2, new byte[] { 3 })
			.Trailer().ToArray();
		DecodedImage image = GifDecoder.Decode(file, null, out GifMetadata metadata);
		Assert.Equal(4, metadata.Frames.Count);
		Assert.Equal(new[] { 0, 3 }, metadata.FrameStarts);
		Assert.Equal(2, image.Frames.Count);
		Assert.Equal(new[] { 50, 70 }, image.Frames.Select(f => f.DelayMilliseconds));
		AssertCanvas(image.Frames[0].Pixels, new[] { Green, Blue });
		AssertCanvas(image.Frames[1].Pixels, new[] { White, Blue });
		Assert.Equal(16, image.Properties.Single(p => p.Id == GifConstants.PropertyFrameDelay).Value.Length);

		GifFrameSource source = GifDecoder.Open(file);
		Assert.Equal(2, source.FrameCount);
		Assert.Equal(image.Frames[1].Pixels.Data, source.DecodeFrame(1).Data);
		Assert.Equal(image.Frames[0].Pixels.Data, source.DecodeFrame(0).Data);
	}

	internal static void AssertCanvas(PixelBuffer pixels, uint[] expected)
	{
		Assert.Equal(PixelLayout.Format32bppArgb, pixels.Layout);
		uint[] actual = new uint[pixels.Width * pixels.Height];
		for (int y = 0; y < pixels.Height; y++)
		{
			Span<byte> row = pixels.Row(y);
			for (int x = 0; x < pixels.Width; x++)
			{
				actual[(y * pixels.Width) + x] = BinaryPrimitives.ReadUInt32LittleEndian(row.Slice(x * 4));
			}
		}

		Assert.Equal(expected, actual);
	}
}
