// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Gif;
using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Tests.Codecs;
using System.Drawing.Engine.Pixels;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Engine.Tests.W1;

/// <summary>Tests of the engine additions made while wiring Image/Bitmap (stream W1).</summary>
public class WiringTests
{
	[Fact]
	public unsafe void ExternalBufferReadsAndWritesCallerMemory()
	{
		byte[] memory = new byte[(12 * 3) + 8];
		fixed (byte* p = memory)
		{
			PixelBuffer buffer = new PixelBuffer(2, 3, PixelLayout.Format32bppArgb, (IntPtr)p, 12);
			Assert.True(buffer.IsExternal);
			Assert.Equal(12, buffer.Stride);
			Assert.Equal((12 * 2) + 8, buffer.Span.Length);
			Assert.Throws<InvalidOperationException>(() => buffer.Data);

			PixelOperations.SetPixel(buffer, 1, 2, 0x80112233);
			Assert.Equal(0x80112233u, MemoryMarshal.Read<uint>(memory.AsSpan((2 * 12) + 4)));

			memory[0] = 0x44;
			memory[3] = 0xFF;
			Assert.Equal(0xFF000044u, PixelOperations.GetPixel(buffer, 0, 0));

			using (PixelLock l = PixelLock.Lock(buffer, new Rectangle(0, 1, 2, 2), LockModeKind.ReadWrite, PixelLayout.Format32bppArgb))
			{
				Assert.True(l.IsDirect);
				Assert.Equal((IntPtr)(p + 12), l.Scan0);
			}

			PixelBuffer copy = buffer.Clone();
			Assert.False(copy.IsExternal);
			Assert.Equal(8, copy.Stride);
			Assert.Equal(0x80112233u, PixelOperations.GetPixel(copy, 1, 2));
		}
	}

	[Fact]
	public void ReleasedMemoryIsReusedCleared()
	{
		PixelBuffer first = new PixelBuffer(1024, 300, PixelLayout.Format32bppArgb);
		byte[] memory = first.Data;
		memory[5] = 42;
		first.Release();
		Assert.Throws<InvalidOperationException>(() => first.Data);
		PixelBuffer second = new PixelBuffer(1024, 300, PixelLayout.Format32bppArgb);
		Assert.Same(memory, second.Data);
		Assert.Equal(0, second.Data[5]);

		// locked and small buffers are not released.
		PixelBuffer small = new PixelBuffer(10, 10, PixelLayout.Format32bppArgb);
		small.Release();
		Assert.NotNull(small.Data);
	}

	[Fact]
	public void ExternalBufferRejectsBadArguments()
	{
		Assert.Throws<ArgumentException>(() => new PixelBuffer(2, 2, PixelLayout.Format32bppArgb, IntPtr.Zero, 8));
		Assert.Throws<ArgumentException>(() => new PixelBuffer(2, 2, PixelLayout.Format32bppArgb, (IntPtr)16, 4));
		Assert.Throws<ArgumentException>(() => new PixelBuffer(2, 2, PixelLayout.Format32bppArgb, (IntPtr)16, -8));
	}

	[Fact]
	public void GifFrameSourceMatchesEagerDecoding()
	{
		foreach (byte[] gif in System.Drawing.Engine.Tests.Codecs.Gif.GifRobustnessTests.Corpus())
		{
			DecodedImage eager;
			try
			{
				eager = GifDecoder.Decode(gif);
			}
			catch (InvalidDataException)
			{
				continue;
			}

			GifFrameSource source = GifDecoder.Open(gif);
			Assert.Equal(eager.Frames.Count, source.FrameCount);
			Assert.Equal(eager.Properties.Count, source.Properties.Count);

			// in order, backwards (restart) and random access give the same pixels.
			int n = source.FrameCount;
			int[] order = Enumerable.Range(0, n).Concat(Enumerable.Range(0, n).Reverse()).ToArray();
			foreach (int i in order)
			{
				PixelBuffer expected = eager.Frames[i].Pixels;
				PixelBuffer actual = source.DecodeFrame(i);
				Assert.Equal(expected.Layout, actual.Layout);
				Assert.True(expected.Span.SequenceEqual(actual.Span));
				Assert.Equal(expected.Palette, actual.Palette);
			}
		}
	}

	[Theory]
	[InlineData(0, 1, (int)PixelLayout.Format1bppIndexed)]
	[InlineData(0, 2, (int)PixelLayout.Format32bppArgb)]
	[InlineData(0, 8, (int)PixelLayout.Format32bppArgb)]
	[InlineData(0, 16, (int)PixelLayout.Format32bppArgb)]
	[InlineData(2, 8, (int)PixelLayout.Format24bppRgb)]
	[InlineData(2, 16, (int)PixelLayout.Format32bppArgb)]
	[InlineData(3, 4, (int)PixelLayout.Format4bppIndexed)]
	[InlineData(4, 16, (int)PixelLayout.Format32bppArgb)]
	[InlineData(6, 16, (int)PixelLayout.Format32bppArgb)]
	public void PngGdiPlusLayoutsFollowTheGoldens(int colorType, int depth, int layout)
	{
		PngTestWriter writer = new PngTestWriter(4, 2, depth, colorType);
		if (colorType == 3)
		{
			writer.Chunk("PLTE", Enumerable.Range(0, 48).Select(i => (byte)(i * 5)).ToArray());
		}

		byte[] png = writer.Build((x, y, c) => ((x * 40) + (y * 7) + (c * 3)) & ((1 << depth) - 1));
		DecodedImage image = PngDecoder.Decode(png, PngDecoderOptions.GdiPlus);
		Assert.Equal((PixelLayout)layout, image.Frames[0].Pixels.Layout);
	}

	[Fact]
	public void PngGdiPlusReducesSixteenBitSamplesToTheHighByte()
	{
		byte[] png = new PngTestWriter(1, 1, 16, 6).Build((x, y, c) => c switch { 0 => 0xFF00, 1 => 0x1234, 2 => 0x0000, _ => 0x8000 });
		PixelBuffer pixels = PngDecoder.Decode(png, PngDecoderOptions.GdiPlus).Frames[0].Pixels;
		Assert.Equal(0x80FF1200u, PixelOperations.GetPixel(pixels, 0, 0));
	}

	[Fact]
	public void PngGdiPlusIsLenientWithCrcErrorsAndTruncation()
	{
		byte[] png = new PngTestWriter(16, 16, 8, 2).Build((x, y, c) => x * 16);
		byte[] badCrc = (byte[])png.Clone();
		badCrc[29] ^= 0xFF;
		Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(badCrc));
		Assert.Equal(16, PngDecoder.Decode(badCrc, PngDecoderOptions.GdiPlus).Frames[0].Pixels.Width);

		byte[] truncated = png.AsSpan(0, png.Length / 2).ToArray();
		Assert.Throws<InvalidDataException>(() => PngDecoder.Decode(truncated));
		Assert.Equal(16, PngDecoder.Decode(truncated, PngDecoderOptions.GdiPlus).Frames[0].Pixels.Height);
	}
}
