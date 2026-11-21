// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Gif;
using System.Drawing.Engine.Pixels;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Codecs.Gif;

public class GifBenchmarks
{
	private readonly ITestOutputHelper output;

	public GifBenchmarks(ITestOutputHelper output)
	{
		this.output = output;
	}

	[Fact]
	[Trait("Category", "Benchmark")]
	public void Decode500x500x100Animation()
	{
		// 100 frames of 500 x 500, each a moving gradient with a sub-rectangle update and transparency.
		var frames = new List<GifEncoderFrame>();
		for (int f = 0; f < 100; f++)
		{
			var buffer = new PixelBuffer(500, 500, PixelLayout.Format8bppIndexed);
			for (int i = 0; i < 256; i++)
			{
				buffer.Palette![i] = 0xFF000000u | (uint)(i * 0x010203 & 0xFFFFFF);
			}

			for (int y = 0; y < 500; y++)
			{
				Span<byte> row = buffer.Row(y);
				for (int x = 0; x < 500; x++)
				{
					row[x] = (byte)((x + y + (f * 3)) >> 2);
				}
			}

			frames.Add(new GifEncoderFrame(buffer, 4));
		}

		byte[] file = GifEncoder.EncodeToArray(frames, new GifEncoderOptions { LoopCount = 0 });
		GifDecoder.Decode(file); // warm up
		var watch = Stopwatch.StartNew();
		DecodedImage image = GifDecoder.Decode(file);
		watch.Stop();
		Assert.Equal(100, image.Frames.Count);
		this.output.WriteLine($"GIF decode 500x500x100 ({file.Length / 1024} KB): {watch.ElapsedMilliseconds} ms");
	}

	[Fact]
	[Trait("Category", "Benchmark")]
	public void Encode1920x1080Halftone()
	{
		var buffer = new PixelBuffer(1920, 1080, PixelLayout.Format32bppArgb);
		var random = new Random(7);
		for (int y = 0; y < 1080; y++)
		{
			Span<byte> row = buffer.Row(y);
			for (int x = 0; x < 1920; x++)
			{
				// A photo-like mix of gradients and noise.
				row[(x * 4) + 0] = (byte)((x / 8) + random.Next(8));
				row[(x * 4) + 1] = (byte)((y / 5) + random.Next(8));
				row[(x * 4) + 2] = (byte)(((x + y) / 12) + random.Next(8));
				row[(x * 4) + 3] = 255;
			}
		}

		GifEncoder.EncodeToArray(new[] { new GifEncoderFrame(buffer) }); // warm up
		var watch = Stopwatch.StartNew();
		byte[] file = GifEncoder.EncodeToArray(new[] { new GifEncoderFrame(buffer) });
		long halftone = watch.ElapsedMilliseconds;
		watch.Restart();
		byte[] octree = GifEncoder.EncodeToArray(new[] { new GifEncoderFrame(buffer) }, new GifEncoderOptions { Quantizer = GifQuantizerKind.Octree });
		long octreeMs = watch.ElapsedMilliseconds;
		watch.Restart();
		GifEncoder.EncodeToArray(new[] { new GifEncoderFrame(buffer) }, new GifEncoderOptions { Quantizer = GifQuantizerKind.Octree, Dither = true });
		long ditherMs = watch.ElapsedMilliseconds;
		watch.Restart();
		GifDecoder.Decode(file);
		long decodeMs = watch.ElapsedMilliseconds;

		this.output.WriteLine($"GIF encode 1920x1080 halftone: {halftone} ms ({file.Length / 1024} KB); octree {octreeMs} ms ({octree.Length / 1024} KB); octree+dither {ditherMs} ms; decode {decodeMs} ms");
	}
}
