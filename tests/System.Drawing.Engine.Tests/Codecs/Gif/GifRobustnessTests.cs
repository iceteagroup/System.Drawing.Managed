// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Gif;
using System.Drawing.Engine.Pixels;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Codecs.Gif;

public class GifRobustnessTests
{
	private static readonly uint[] Rgbw = { 0xFFFF0000, 0xFF00FF00, 0xFF0000FF, 0xFFFFFFFF };
	private readonly ITestOutputHelper output;

	public GifRobustnessTests(ITestOutputHelper output)
	{
		this.output = output;
	}

	[Fact]
	public void HugeScreenWithManyFramesIsRejectedBeforeAllocating()
	{
		// 65535 x 65535 logical screen, 10,000 frames of 65535 x 65535 with one byte of data each.
		GifTestBuilder builder = GifTestBuilder.Create(65535, 65535, Rgbw);
		for (int i = 0; i < 10_000; i++)
		{
			builder.Image(0, 0, 65535, 65535, 2, new byte[] { 0x0C });
		}

		byte[] file = builder.Trailer().ToArray();
		long before = GC.GetAllocatedBytesForCurrentThread();
		Assert.Throws<InvalidDataException>(() => GifDecoder.Decode(file));
		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
		Assert.True(allocated < 16 << 20, $"allocated {allocated} bytes");
	}

	[Fact]
	public void FrameCountAndTotalSizeLimitsApply()
	{
		GifTestBuilder builder = GifTestBuilder.Create(1, 1, Rgbw);
		for (int i = 0; i < 11; i++)
		{
			builder.Gce(disposal: 0).LiteralImage(0, 0, 1, 1, 2, new byte[] { 1 }); // a Graphic Control Extension makes each image a frame
		}

		byte[] file = builder.Trailer().ToArray();
		Assert.Equal(11, GifDecoder.Decode(file).Frames.Count);
		Assert.Throws<InvalidDataException>(() => GifDecoder.Decode(file, new CodecLimits { MaxFrames = 10 }));

		// 2000 x 2000 x 4 bytes x 200 frames = 3.2 GB > 2 GB.
		builder = GifTestBuilder.Create(2000, 2000, Rgbw);
		for (int i = 0; i < 200; i++)
		{
			builder.Gce(disposal: 0).LiteralImage(0, 0, 1, 1, 2, new byte[] { 1 }); // a Graphic Control Extension makes each image a frame
		}

		Assert.Throws<InvalidDataException>(() => GifDecoder.Decode(builder.Trailer().ToArray()));
		Assert.Throws<InvalidDataException>(() => GifDecoder.Decode(file, new CodecLimits { MaxPixels = 0 }));
		Assert.Throws<InvalidDataException>(() => GifDecoder.Decode(file, new CodecLimits { MaxDimension = 0 }));
	}

	[Fact]
	public void TinyStreamClaimingAHugeImageAllocatesLittle()
	{
		// A 1 x 1 animation whose second image claims 16000 x 16000 with three bytes of LZW data: the index buffer is
		// bounded by what the data can produce. (A huge first image enlarges the canvas and is bounded by CodecLimits.)
		byte[] file = GifTestBuilder.Create(1, 1, Rgbw)
			.LiteralImage(0, 0, 1, 1, 2, new byte[] { 1 })
			.Gce(disposal: 0)
			.Image(0, 0, 16000, 16000, 2, new byte[] { 0x0C, 0x00, 0x00 })
			.Trailer().ToArray();
		GC.Collect();
		long before = GC.GetAllocatedBytesForCurrentThread();
		var watch = Stopwatch.StartNew();
		DecodedImage image = GifDecoder.Decode(file);
		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
		Assert.Equal(2, image.Frames.Count);
		Assert.True(allocated < 4 << 20, $"allocated {allocated} bytes");
		Assert.True(watch.ElapsedMilliseconds < 1000);
	}

	[Fact]
	public void MutatedFilesThrowOnlyInvalidData()
	{
		List<byte[]> corpus = Corpus();
		var random = new Random(20261114);
		var limits = new CodecLimits { MaxPixels = 1 << 20, MaxTotalBytes = 64 << 20 };
		int invalid = 0;
		int decoded = 0;
		var watch = Stopwatch.StartNew();
		const int Mutations = 6000;
		for (int i = 0; i < Mutations; i++)
		{
			byte[] mutated = Mutate(corpus[i % corpus.Count], random);
			try
			{
				DecodedImage image = GifDecoder.Decode(mutated, limits);
				Assert.NotEmpty(image.Frames);
				decoded++;
			}
			catch (InvalidDataException)
			{
				invalid++;
			}
			catch (NotSupportedException)
			{
				invalid++;
			}
			catch (Exception e)
			{
				Assert.Fail($"Mutation {i} threw {e.GetType().Name}: {e.Message}\n{Convert.ToBase64String(mutated)}\n{e.StackTrace}");
			}
		}

		this.output.WriteLine($"{Mutations} mutations: {decoded} decoded, {invalid} rejected, {watch.ElapsedMilliseconds} ms");
		Assert.True(watch.ElapsedMilliseconds < 60_000);
	}

	internal static List<byte[]> Corpus()
	{
		var corpus = new List<byte[]>();
		var random = new Random(1);

		// Static 8bpp, interlaced, with extensions, transparency and a local table.
		byte[] indices = new byte[23 * 17];
		for (int i = 0; i < indices.Length; i++)
		{
			indices[i] = (byte)random.Next(4);
		}

		corpus.Add(GifTestBuilder.Create(23, 17, Rgbw, 1).Comment("c").Netscape(2).Gce(2, 5, 3)
			.LiteralImage(0, 0, 23, 17, 2, indices, interlaced: true).Trailer().ToArray());
		corpus.Add(GifTestBuilder.Create(30, 30).Gce(3, 1, 0).LiteralImage(3, 4, 23, 17, 2, indices, Rgbw)
			.Gce(1, 1).LiteralImage(0, 0, 10, 10, 2, indices.AsSpan(0, 100).ToArray()).Trailer().ToArray());

		// Encoder output: indexed, halftone true colour and an animation.
		var source = new PixelBuffer(40, 30, PixelLayout.Format8bppIndexed);
		random.NextBytes(source.Span);
		corpus.Add(GifEncoderTests.Encode(source));
		corpus.Add(GifEncoderTests.Encode(GifEncoderTests.TrueColor(32, 32, (x, y) => 0xFF000000u | (uint)(x * 8 << 16) | (uint)(y * 8))));
		corpus.Add(GifEncoder.EncodeToArray(
			new[]
			{
				new GifEncoderFrame(GifEncoderTests.TrueColor(16, 16, (x, y) => 0xFFFF0000), 3),
				new GifEncoderFrame(GifEncoderTests.TrueColor(16, 8, (x, y) => (x + y) % 3 == 0 ? 0u : 0xFF00FF00), 4),
			},
			new GifEncoderOptions { Quantizer = GifQuantizerKind.Octree, PreserveTransparency = true, LoopCount = 0 }));
		return corpus;
	}

	private static byte[] Mutate(byte[] source, Random random)
	{
		byte[] data = (byte[])source.Clone();
		switch (random.Next(5))
		{
			case 0:
				// Random byte changes.
				for (int n = random.Next(1, 6); n > 0; n--)
				{
					data[random.Next(data.Length)] = (byte)random.Next(256);
				}

				return data;
			case 1:
				// Bit flips anywhere, often in the header region.
				for (int n = random.Next(1, 4); n > 0; n--)
				{
					int pos = random.Next(2) == 0 ? random.Next(Math.Min(64, data.Length)) : random.Next(data.Length);
					data[pos] ^= (byte)(1 << random.Next(8));
				}

				return data;
			case 2:
				// Truncation.
				return data.AsSpan(0, random.Next(data.Length)).ToArray();
			case 3:
			{
				// Insert or delete a run.
				int pos = random.Next(data.Length);
				int count = random.Next(1, 16);
				var list = new List<byte>(data);
				if (random.Next(2) == 0)
				{
					list.RemoveRange(pos, Math.Min(count, list.Count - pos));
				}
				else
				{
					byte[] extra = new byte[count];
					random.NextBytes(extra);
					list.InsertRange(pos, extra);
				}

				return list.ToArray();
			}

			default:
				// Extreme values in size fields and code sizes.
				for (int n = random.Next(1, 4); n > 0; n--)
				{
					data[random.Next(data.Length)] = random.Next(3) switch { 0 => 0, 1 => 0xFF, _ => (byte)random.Next(13) };
				}

				return data;
		}
	}
}
