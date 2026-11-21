// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Pixels;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Codecs.Jpeg;

public class JpegMutationTests
{
	private readonly ITestOutputHelper output;

	public JpegMutationTests(ITestOutputHelper output) => this.output = output;

	private static IEnumerable<(string Name, byte[] File)> Seeds()
	{
		byte[] icc = new byte[300];
		new Random(5).NextBytes(icc);
		var exif = new List<PropertyEntry>
		{
			new(0x010F, 2, "Maker\0"u8.ToArray()),
			new(0x0112, 3, new byte[] { 6, 0 }),
			new(0x829A, 5, new byte[] { 1, 0, 0, 0, 100, 0, 0, 0 }),
			new(0x0002, 5, new byte[24]),
			new(0x5041, 2, "R98\0"u8.ToArray()),
			new(0x501B, 1, new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 }),
			new(0x8773, 1, icc),
		};
		yield return ("baseline", JpegEncoder.Encode(JpegTestImages.Colour(40, 24), new JpegEncoderOptions { Quality = 70, RestartInterval = 2, Properties = exif }));
		yield return ("optimized444", JpegEncoder.Encode(JpegTestImages.Colour(24, 16), new JpegEncoderOptions { Subsampling = JpegChromaSubsampling.Ratio444, OptimizeHuffman = true }));
		yield return ("grey", JpegEncoder.Encode(JpegTestImages.Grey(30, 20), new JpegEncoderOptions { Quality = 60 }));

		var progressive = new JpegStreamBuilder(33, 21) { Progressive = true, RestartInterval = 3 };
		Array.Fill(progressive.Quantization[0], (ushort)6);
		progressive.Add(1, 2, 2, 0, (x, y) => (x * 7) + y).Add(2, 1, 1, 0, (x, y) => 100 + x).Add(3, 1, 1, 0, (x, y) => 150 - y);
		progressive.AddProgressiveScript();
		yield return ("progressive", progressive.Build());

		var cmyk = new JpegStreamBuilder(16, 16) { Jfif = false, AdobeTransform = 2, UseDnl = true };
		for (int i = 0; i < 4; i++)
		{
			int k = i;
			cmyk.Add(i + 1, i == 0 ? 2 : 1, 1, 0, (x, y) => (x * 10) + (k * 40));
		}

		cmyk.AddSequentialScan();
		yield return ("ycck-dnl", cmyk.Build());
	}

	[Fact]
	public void MutatedFilesOnlyThrowExpectedExceptions()
	{
		var limits = new CodecLimits { MaxPixels = 1 << 18, MaxTotalBytes = 64L << 20, MaxDimension = 4096 };
		var random = new Random(20240611);
		int decoded = 0;
		int rejected = 0;
		double slowest = 0;
		var total = Stopwatch.StartNew();
		foreach ((string name, byte[] seed) in Seeds())
		{
			JpegDecoder.Decode(seed, limits);
			for (int iteration = 0; iteration < 1200; iteration++)
			{
				byte[] file = Mutate(seed, random);
				var watch = Stopwatch.StartNew();
				try
				{
					DecodedImage image = JpegDecoder.Decode(file, limits);
					Assert.NotEmpty(image.Frames);
					decoded++;
				}
				catch (InvalidDataException)
				{
					rejected++;
				}
				catch (NotSupportedException)
				{
					rejected++;
				}
				catch (Exception e)
				{
					Assert.Fail($"{name} mutation {iteration}: {e}");
				}

				slowest = Math.Max(slowest, watch.Elapsed.TotalMilliseconds);
			}
		}

		this.output.WriteLine($"decoded {decoded}, rejected {rejected}, slowest {slowest:F1} ms, total {total.ElapsedMilliseconds} ms");
		Assert.True(slowest < 2000);
	}

	[Fact]
	public void HeaderPassThrowsWhatTheDecodeThrows()
	{
		// The header pass of a deferred decode must accept exactly the files the decode accepts, with the same
		// exception, and a deferred decode must then give the same pixels and never throw (also when reduced).
		var limits = new CodecLimits { MaxPixels = 1 << 18, MaxTotalBytes = 64L << 20, MaxDimension = 4096 };
		var random = new Random(77);
		int deferred = 0;
		int immediate = 0;
		foreach ((string name, byte[] seed) in Seeds())
		{
			for (int iteration = 0; iteration < 600; iteration++)
			{
				byte[] file = Mutate(seed, random);
				string? eager = null;
				DecodedImage? image = null;
				try
				{
					image = JpegDecoder.Decode(file, file.Length, limits, out _);
				}
				catch (Exception e) when (e is InvalidDataException or NotSupportedException)
				{
					eager = e.GetType().Name + e.Message;
				}

				JpegHeader header;
				try
				{
					header = JpegDecoder.ReadHeader(file, file.Length, limits);
				}
				catch (Exception e) when (e is InvalidDataException or NotSupportedException)
				{
					Assert.True(eager == e.GetType().Name + e.Message, $"{name} mutation {iteration}: header pass threw {e.Message}, decode {eager ?? "succeeded"}");
					continue;
				}

				if (!header.CanDecodeLater)
				{
					immediate++;
					continue;
				}

				Assert.True(eager == null, $"{name} mutation {iteration}: header pass accepted a file the decode rejects ({eager})");
				PixelBuffer expected = image!.Frames[0].Pixels;
				PixelBuffer actual = JpegDecoder.DecodePixels(file, file.Length, limits, header, 1);
				Assert.Equal(0, JpegTestImages.MaxDifference(expected, actual));
				Assert.Equal(expected.Width, header.Width);
				Assert.Equal(expected.Height, header.Height);
				Assert.Equal(image.Properties.Count, header.Properties.Count);
				foreach (int scale in new[] { 2, 4, 8 })
				{
					PixelBuffer reduced = JpegDecoder.DecodePixels(file, file.Length, limits, header, scale);
					Assert.Equal((expected.Width + scale - 1) / scale, reduced.Width);
				}

				deferred++;
			}
		}

		this.output.WriteLine($"deferred {deferred}, decoded at once {immediate}");
		Assert.True(deferred > 100);
	}

	private static byte[] Mutate(byte[] seed, Random random)
	{
		var file = new List<byte>(seed);
		int operations = random.Next(1, 6);
		for (int i = 0; i < operations && file.Count > 2; i++)
		{
			int at = random.Next(file.Count);
			switch (random.Next(8))
			{
				case 0:
				case 1:
					file[at] = (byte)random.Next(256);
					break;
				case 2:
					file[at] ^= (byte)(1 << random.Next(8));
					break;
				case 3:
					file.RemoveRange(at, Math.Min(random.Next(1, 16), file.Count - at));
					break;
				case 4:
					file.InsertRange(at, new[] { (byte)0xFF, (byte)random.Next(256) });
					break;
				case 5:
					file.RemoveRange(at, file.Count - at);
					break;
				case 6:
					// Segment lengths, dimensions, counts: set two bytes to extreme values.
					file[at] = random.Next(2) == 0 ? (byte)0xFF : (byte)0;
					if (at + 1 < file.Count)
					{
						file[at + 1] = (byte)random.Next(256);
					}

					break;
				default:
					int length = random.Next(1, 32);
					int from = random.Next(file.Count);
					file.InsertRange(at, file.Skip(from).Take(length).ToArray());
					break;
			}
		}

		return file.ToArray();
	}
}
