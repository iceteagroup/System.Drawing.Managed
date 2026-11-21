// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.WebP;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Codecs.WebP;

/// <summary>
/// Randomized mutation test (fixed seed): thousands of corrupted WebP files (lossless, lossy, lossy with alpha,
/// animated, with metadata) must only ever throw <see cref="InvalidDataException"/> or
/// <see cref="NotSupportedException"/>, and finish quickly.
/// </summary>
public class WebPMutationTests
{
	private static readonly int Mutations = int.TryParse(Environment.GetEnvironmentVariable("SDM_MUTATIONS"), out int n) ? n : 4000;
	private static readonly int Seed = int.TryParse(Environment.GetEnvironmentVariable("SDM_MUTATION_SEED"), out int s) ? s : 4321;
	private static readonly CodecLimits Limits = new() { MaxPixels = 1 << 20, MaxDimension = 4096, MaxTotalBytes = 16 << 20, MaxFrames = 64 };

	private readonly ITestOutputHelper output;

	public WebPMutationTests(ITestOutputHelper output)
	{
		this.output = output;
	}

	[Fact]
	public void MutatedWebPs()
	{
		var animation = new[]
		{
			new WebPEncoderFrame(WebPTestImages.Photo(24, 16, alpha: true, seed: 1), 50),
			new WebPEncoderFrame(WebPTestImages.Photo(24, 16, alpha: true, seed: 2), 50),
		};
		List<byte[]> seeds = new()
		{
			WebPEncoder.Encode(WebPTestImages.Photo(19, 13), new WebPEncoderOptions { Lossless = true }),
			WebPEncoder.Encode(WebPTestImages.Palette(23, 9, 5), new WebPEncoderOptions { Lossless = true }),
			WebPEncoder.Encode(WebPTestImages.Palette(23, 9, 100), new WebPEncoderOptions { Lossless = true }),
			WebPEncoder.Encode(WebPTestImages.Photo(33, 18)),
			WebPEncoder.Encode(WebPTestImages.Photo(33, 18, alpha: true), new WebPEncoderOptions { Quality = 30 }),
			WebPEncoder.EncodeAnimation(animation, new WebPEncoderOptions { Lossless = true }),
			WebPEncoder.EncodeAnimation(animation),
			WebPEncoder.Encode(WebPTestImages.Photo(8, 8), new WebPEncoderOptions
			{
				Properties = new[] { new PropertyEntry(0x8773, 1, new byte[20]), System.Drawing.Engine.Codecs.Common.PropertyTags.Ascii(0x013B, "a") },
				Xmp = new byte[7],
			}),
		};

		var random = new Random(Seed);
		var watch = Stopwatch.StartNew();
		int failures = 0;
		int decoded = 0;
		for (int i = 0; i < Mutations; i++)
		{
			byte[] data = (byte[])seeds[i % seeds.Count].Clone();
			int edits = 1 + random.Next(4);
			for (int k = 0; k < edits && data.Length > 0; k++)
			{
				switch (random.Next(4))
				{
					case 0:
						data[random.Next(data.Length)] = (byte)random.Next(256);
						break;
					case 1:
						data[random.Next(data.Length)] ^= (byte)(1 << random.Next(8));
						break;
					case 2:
						// Hit the headers more often: the first 64 bytes hold the RIFF, VP8X and bit stream headers.
						data[random.Next(Math.Min(64, data.Length))] = (byte)random.Next(256);
						break;
					default:
						Array.Resize(ref data, random.Next(data.Length));
						break;
				}
			}

			var one = Stopwatch.StartNew();
			try
			{
				WebPDecoder.Decode(data, Limits);
				decoded++;
			}
			catch (Exception e) when (e is InvalidDataException or NotSupportedException)
			{
			}
			catch (Exception e)
			{
				failures++;
				this.output.WriteLine($"mutation {i}: {e.GetType().Name}: {e.Message}\n{e.StackTrace}");
			}

			Assert.True(one.ElapsedMilliseconds < 2000, $"mutation {i} took {one.ElapsedMilliseconds} ms");
		}

		this.output.WriteLine($"{Mutations} WebP mutations in {watch.ElapsedMilliseconds} ms, {decoded} decoded without error");
		Assert.Equal(0, failures);
	}
}
