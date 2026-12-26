// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.Apng;

/// <summary>Animated PNG: the frames against Chromium's (tools/ApngCorpus), invalid animations and the encoder.</summary>
public class ApngTests
{
	private static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Codecs", "Apng");

	[Theory]
	[InlineData("rgba.png", 12, 0)]
	[InlineData("hidden-still.png", 12, 3)]
	[InlineData("palette.png", 6, 0)]
	[InlineData("gray16.png", 6, 0)]
	public void FramesMatchChromium(string name, int count, int plays)
	{
		PngFrameSource source = Open(File.ReadAllBytes(Path.Combine(Folder, name)));
		Assert.Equal(count, source.FrameCount);
		Assert.Equal(plays, BinaryPrimitives.ReadUInt16LittleEndian(source.Properties.Single(p => p.Id == PropertyTags.LoopCount).Value));
		PixelBuffer frames = PngDecoder.Decode(File.ReadAllBytes(Path.Combine(Folder, Path.ChangeExtension(name, ".frames.png")))).Frames[0].Pixels;
		int height = frames.Height / count;
		for (int i = 0; i < count; i++)
		{
			AssertClose(PixelOperations.Clone(frames, new Rectangle(0, i * height, frames.Width, height), PixelLayout.Format32bppArgb), source.DecodeFrame(i), $"{name} frame {i}");
		}

		// Going back starts over.
		AssertClose(PixelOperations.Clone(frames, new Rectangle(0, height, frames.Width, height), PixelLayout.Format32bppArgb), source.DecodeFrame(1), name);
	}

	[Fact]
	public void DelaysAreHundredthsOfASecond()
	{
		// 1/60 s is 2/100 s; a denominator of 0 is 100; a short delay does not become 0.
		byte[] file = Build((Control(0, 4, 4, 0, 0, 1, 60), 0), (Control(1, 4, 4, 0, 0, 7, 0), 2), (Control(3, 4, 4, 0, 0, 1, 1000), 4), (Control(5, 4, 4, 0, 0, 3, 2), 6));
		byte[] delays = Open(file).Properties.Single(p => p.Id == PropertyTags.FrameDelay).Value;
		Assert.Equal(new[] { 2, 7, 1, 150 }, Enumerable.Range(0, 4).Select(i => BinaryPrimitives.ReadInt32LittleEndian(delays.AsSpan(i * 4))));
	}

	[Fact]
	public void AnInvalidAnimationIsAStillImage()
	{
		byte[] good = Control(1, 2, 2, 1, 1, 1, 10);
		Assert.NotNull(PngDecoder.OpenAnimation(Build((Control(0, 4, 4, 0, 0, 1, 10), 0), (good, 2)), null, null, out _));
		foreach ((byte[] First, byte[] Second, uint Data) in new[]
		{
			(Control(0, 4, 4, 0, 0, 1, 10), Control(2, 2, 2, 1, 1, 1, 10), 3u), // a gap in the sequence
			(Control(0, 4, 4, 0, 0, 1, 10), good, 7u), // a gap before the data
			(Control(0, 4, 4, 0, 0, 1, 10), Control(1, 4, 2, 1, 1, 1, 10), 2u), // outside of the canvas
			(Control(0, 4, 4, 0, 0, 1, 10), Control(1, 0, 2, 1, 1, 1, 10), 2u), // empty
			(Control(0, 4, 4, 0, 0, 1, 10), Control(1, uint.MaxValue, 2, 2, 1, 1, 10), 2u),
			(Control(0, 4, 4, 0, 0, 1, 10), Control(1, 2, 2, 1, 1, 1, 10, dispose: 3), 2u),
			(Control(0, 2, 2, 0, 0, 1, 10), good, 2u), // the default image is a frame that does not cover the canvas
		})
		{
			Assert.Null(PngDecoder.OpenAnimation(Build((First, 0), (Second, Data)), null, null, out DecodedImage? still));
			Assert.Equal((4, 4), (still!.Frames[0].Pixels.Width, still.Frames[0].Pixels.Height));
		}
	}

	[Fact]
	public void DecodeGivesTheDefaultImage()
	{
		DecodedImage image = PngDecoder.Decode(File.ReadAllBytes(Path.Combine(Folder, "hidden-still.png")));
		Assert.Equal(0xFFFF0000u, PixelTestHelper.Argb(Assert.Single(image.Frames).Pixels, 5, 5));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void EncodedFramesRoundTrip(bool alpha)
	{
		PixelLayout layout = alpha ? PixelLayout.Format32bppArgb : PixelLayout.Format24bppRgb;
		PixelBuffer first = PixelTestHelper.Random(23, 17, layout, 1);
		PixelBuffer second = first.Clone();
		PixelOperations.SetPixel(second, 5, 3, 0xFF123456);
		PixelOperations.SetPixel(second, 9, 12, 0xFF654321);
		PixelBuffer[] images = { first, second, second.Clone(), PixelTestHelper.Random(23, 17, layout, 2) };
		using MemoryStream stream = new();
		PngEncoder.EncodeAnimation(images, new[] { 5, 70000 }, 4, stream, new PngEncoderOptions { MaxIdatSize = 200 });
		byte[] file = stream.ToArray();
		Assert.Equal(alpha ? PngFormat.ColorRgba : PngFormat.ColorRgb, PngDecoder.ReadHeader(file).ColorType);
		PngFrameSource source = Open(file);
		Assert.Equal(images.Length, source.FrameCount);
		for (int i = 0; i < images.Length; i++)
		{
			Assert.True(PixelTestHelper.SamePixels(PixelOperations.ConvertTo(images[i], PixelLayout.Format32bppArgb), source.DecodeFrame(i)), $"frame {i}");
		}

		byte[] delays = source.Properties.Single(p => p.Id == PropertyTags.FrameDelay).Value;
		Assert.Equal(new[] { 5, 70000, 70000, 70000 }, Enumerable.Range(0, 4).Select(i => BinaryPrimitives.ReadInt32LittleEndian(delays.AsSpan(i * 4))));
		Assert.Equal(4, source.Properties.Single(p => p.Id == PropertyTags.LoopCount).Value[0]);

		// Only what changes is stored: the second frame is the rectangle around its two pixels, the third is one pixel.
		Assert.Equal(new[] { (0u, 0u, 23u, 17u), (5u, 3u, 5u, 10u), (0u, 0u, 1u, 1u) }, Areas(file).Take(3));
	}

	[Fact]
	public void SmallerImagesAreAtTheTopLeft()
	{
		PixelBuffer small = PixelTestHelper.Random(3, 2, PixelLayout.Format24bppRgb, 1), large = PixelTestHelper.Random(4, 5, PixelLayout.Format24bppRgb, 2);
		using MemoryStream stream = new();
		PngEncoder.EncodeAnimation(new[] { small, large }, Array.Empty<int>(), 0, stream);
		PixelBuffer frame = Open(stream.ToArray()).DecodeFrame(0);
		Assert.Equal((4, 5), (frame.Width, frame.Height));
		Assert.Equal(PixelTestHelper.Argb(small, 2, 1), PixelTestHelper.Argb(frame, 2, 1));
		Assert.Equal(0u, PixelTestHelper.Argb(frame, 3, 1));
	}

	private static PngFrameSource Open(byte[] file)
	{
		PngFrameSource? source = PngDecoder.OpenAnimation(file, PngDecoderOptions.GdiPlus, null, out DecodedImage? still);
		Assert.Null(still);
		return source!;
	}

	/// <summary>Builds a 4 x 4 gray animation: the first frame is the default image.</summary>
	private static byte[] Build(params (byte[] Control, uint DataSequence)[] frames)
	{
		byte[] data = Zlib.Compress(new byte[4 * 5]);
		using MemoryStream stream = new();
		stream.Write(PngFormat.Signature);
		stream.Write(PngTestWriter.ChunkBytes("IHDR", new byte[] { 0, 0, 0, 4, 0, 0, 0, 4, 8, 0, 0, 0, 0 }));
		stream.Write(PngTestWriter.ChunkBytes("acTL", PngTestWriter.Be32((uint)frames.Length).Concat(new byte[4]).ToArray()));
		for (int i = 0; i < frames.Length; i++)
		{
			stream.Write(PngTestWriter.ChunkBytes("fcTL", frames[i].Control));
			stream.Write(i == 0 ? PngTestWriter.ChunkBytes("IDAT", data) : PngTestWriter.ChunkBytes("fdAT", PngTestWriter.Be32(frames[i].DataSequence).Concat(data).ToArray()));
		}

		stream.Write(PngTestWriter.ChunkBytes("IEND", Array.Empty<byte>()));
		return stream.ToArray();
	}

	private static byte[] Control(uint sequence, uint width, uint height, uint x, uint y, int numerator, int denominator, byte dispose = 0)
		=> new[] { sequence, width, height, x, y }.SelectMany(PngTestWriter.Be32)
			.Concat(new[] { (byte)(numerator >> 8), (byte)numerator, (byte)(denominator >> 8), (byte)denominator, dispose, (byte)0 }).ToArray();

	private static IEnumerable<(uint X, uint Y, uint Width, uint Height)> Areas(byte[] file)
	{
		for (int p = 8; p + 12 <= file.Length;)
		{
			int length = BinaryPrimitives.ReadInt32BigEndian(file.AsSpan(p));
			if (BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(p + 4)) == PngFormat.Fctl)
			{
				uint At(int offset) => BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(p + 8 + offset));
				yield return (At(12), At(16), At(4), At(8));
			}

			p += 12 + length;
		}
	}

	/// <summary>Compares premultiplied colors: Chromium blends and stores premultiplied ones, which rounds differently.</summary>
	private static void AssertClose(PixelBuffer expected, PixelBuffer actual, string name)
	{
		Assert.Equal((expected.Width, expected.Height), (actual.Width, actual.Height));
		for (int y = 0; y < expected.Height; y++)
		{
			ReadOnlySpan<byte> e = expected.Row(y), a = actual.Row(y);
			for (int o = 0; o < expected.Width * 4; o += 4)
			{
				Assert.True(Math.Abs(e[o + 3] - a[o + 3]) <= 1, $"{name}: alpha at {o / 4}, {y}");
				for (int c = 0; c < 3; c++)
				{
					Assert.True(Math.Abs((e[o + c] * e[o + 3]) - (a[o + c] * a[o + 3])) <= 2 * 255, $"{name}: color at {o / 4}, {y}");
				}
			}
		}
	}
}
