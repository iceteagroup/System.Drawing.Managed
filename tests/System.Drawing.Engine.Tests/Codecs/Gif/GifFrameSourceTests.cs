// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Gif;
using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.Gif;

/// <summary>The lazy frame source behind <c>Image.SelectActiveFrame</c>: same frames as the eager decode, bounded work.</summary>
public class GifFrameSourceTests
{
	private static readonly uint[] Rgbw = { 0xFFFF0000, 0xFF00FF00, 0xFF0000FF, 0xFFFFFFFF };

	[Fact]
	public void LazyFramesEqualEagerFramesInAnyOrder()
	{
		byte[] file = GifTestBuilder.SampleAnimation();
		DecodedImage eager = GifDecoder.Decode(file);
		GifFrameSource source = GifDecoder.Open(file);
		Assert.Equal(eager.Frames.Count, source.FrameCount);
		Assert.Equal(5, source.FrameCount); // six images, the last without a Graphic Control Extension: drawn into frame 4
		Assert.Equal(6, source.Metadata.Frames.Count);
		Assert.Equal(0, source.LoopCount);
		foreach (int index in new[] { 0, 1, 2, 3, 4, 3, 0, 4, 2, 2, 1 })
		{
			PixelBuffer lazy = source.DecodeFrame(index);
			Assert.Equal(eager.Frames[index].Pixels.Data, lazy.Data);
		}

		Assert.Equal(eager.Properties.Select(p => (p.Id, p.Type, Convert.ToHexString(p.Value))), source.Properties.Select(p => (p.Id, p.Type, Convert.ToHexString(p.Value))));
	}

	[Fact]
	public void LongAnimationsOpenLazilyThatTheEagerDecodeRejects()
	{
		// 2000 x 2000 x 4 bytes x 200 frames = 3.2 GB > MaxTotalBytes: the eager decode refuses, the lazy source keeps
		// one 16 MB canvas.
		GifTestBuilder builder = GifTestBuilder.Create(2000, 2000, Rgbw).Netscape(0);
		for (int i = 0; i < 200; i++)
		{
			builder.Gce(disposal: 1, delay: 2).LiteralImage(i, i, 1, 1, 2, new byte[] { (byte)(i % 4) });
		}

		byte[] file = builder.Trailer().ToArray();
		Assert.Throws<InvalidDataException>(() => GifDecoder.Decode(file));
		GifFrameSource source = GifDecoder.Open(file);
		Assert.Equal(200, source.FrameCount);
		PixelBuffer last = source.DecodeFrame(199);
		Assert.Equal(Rgbw[199 % 4], BitConverter.ToUInt32(last.Data, (199 * last.Stride) + (199 * 4)));
		Assert.Equal(Rgbw[0], BitConverter.ToUInt32(last.Data, 0));
	}

	[Fact]
	public void CompositingWorkIsBounded()
	{
		// 16384 x 16384 canvas (2^28 pixels, the MaxPixels default) x 17 frames > 2^32: refused before any allocation.
		GifTestBuilder builder = GifTestBuilder.Create(16384, 16384, Rgbw);
		for (int i = 0; i < 17; i++)
		{
			builder.Gce(disposal: 3).Image(0, 0, 16384, 16384, 2, new byte[] { 0x0C });
		}

		byte[] file = builder.Trailer().ToArray();
		long before = GC.GetAllocatedBytesForCurrentThread();
		Assert.Throws<InvalidDataException>(() => GifDecoder.Open(file));
		Assert.True(GC.GetAllocatedBytesForCurrentThread() - before < 1 << 20);
		Assert.Equal(1L << 32, GifDecoder.MaxCompositedPixels);
	}

	[Fact]
	public void OnlyRowsOnTheCanvasAreDecompressed()
	{
		byte[] file = GifTestBuilder.Create(4, 4, Rgbw)
			.LiteralImage(0, 0, 4, 4, 2, new byte[16])
			.LiteralImage(10, 0, 4, 4, 2, Enumerable.Repeat((byte)1, 16).ToArray()) // right of the canvas
			.LiteralImage(0, 2, 4, 10, 2, Enumerable.Repeat((byte)2, 40).ToArray()) // 8 of its rows are below the canvas
			.LiteralImage(0, 2, 4, 10, 2, Enumerable.Repeat((byte)3, 40).ToArray(), interlaced: true)
			.Trailer().ToArray();
		GifFrameSource source = GifDecoder.Open(file);
		Assert.Equal(1, source.FrameCount); // no Graphic Control Extension: the four images make one frame
		PixelBuffer frame = source.DecodeFrame(0);
		Assert.Equal(0, source.Metadata.Frames[1].DecodedPixels);
		Assert.Equal(8, source.Metadata.Frames[2].DecodedPixels);
		Assert.Equal(40, source.Metadata.Frames[3].DecodedPixels); // interlaced rows come in pass order: all are read

		// Interlaced rows 0 and 1 of the last image land on canvas rows 2 and 3 (passes 1 and 4).
		Assert.Equal(Rgbw[3], BitConverter.ToUInt32(frame.Data, (2 * frame.Stride) + 4));
		Assert.Equal(Rgbw[3], BitConverter.ToUInt32(frame.Data, (3 * frame.Stride) + 4));
		Assert.Equal(Rgbw[0], BitConverter.ToUInt32(frame.Data, frame.Stride));
	}

	[Fact]
	public void LocalPalettesOffsetsAndBackgroundOfTheCanvas()
	{
		uint[] local = { 0xFF101010, 0xFF202020, 0xFF303030, 0xFF404040 };
		byte[] file = GifTestBuilder.Create(3, 2, Rgbw, background: 2)
			.Gce(disposal: 1, transparent: 0)
			.LiteralImage(1, 0, 2, 1, 2, new byte[] { 0, 1 })
			.Gce(disposal: 0)
			.LiteralImage(0, 1, 1, 1, 2, new byte[] { 3 }, localTable: local)
			.Trailer().ToArray();
		GifFrameSource source = GifDecoder.Open(file);

		// The canvas starts transparent (not the background colour) and keeps it where no image drew.
		GifDecoderTests.AssertCanvas(source.DecodeFrame(0), new uint[] { 0, 0, Rgbw[1], 0, 0, 0 });
		GifDecoderTests.AssertCanvas(source.DecodeFrame(1), new uint[] { 0, 0, Rgbw[1], local[3], 0, 0 });
	}
}
