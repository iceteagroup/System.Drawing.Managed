// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Diagnostics;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Bmp;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Ico;
using System.Drawing.Engine.Codecs.Jpeg2000;
using System.Drawing.Engine.Codecs.Jxl;
using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Codecs.Psd;
using System.Drawing.Engine.Codecs.Raw;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Tests.Codecs.Psd;
using System.Drawing.Engine.Tests.Codecs.Raw;
using System.Drawing.Engine.Tests.Codecs.Tiff;
using System.Text;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Codecs;

/// <summary>
/// Randomized mutation tests (fixed seeds): thousands of corrupted PNG, BMP and ICO files must only ever throw
/// <see cref="InvalidDataException"/> or <see cref="NotSupportedException"/>, finish quickly and allocate within the
/// limits.
/// </summary>
public class CodecMutationTests
{
	// SDM_MUTATIONS overrides the count (e.g. a long nightly run); SDM_MUTATION_SEED the seed.
	private static readonly int Mutations = int.TryParse(Environment.GetEnvironmentVariable("SDM_MUTATIONS"), out int n) ? n : 5000;
	private static readonly int Seed = int.TryParse(Environment.GetEnvironmentVariable("SDM_MUTATION_SEED"), out int s) ? s : 1234;

	// small limits so a mutated header cannot make a decode allocate much.
	private static readonly CodecLimits Limits = new() { MaxPixels = 1 << 20, MaxDimension = 4096, MaxTotalBytes = 16 << 20, MaxFrames = 64 };

	private readonly ITestOutputHelper output;

	public CodecMutationTests(ITestOutputHelper output)
	{
		this.output = output;
	}

	[Fact]
	public void MutatedPngs()
	{
		List<byte[]> seeds = new()
		{
			new PngTestWriter(17, 9, 8, 6, true).Build((x, y, c) => x * y + c),
			new PngTestWriter(9, 5, 2, 3).Chunk("PLTE", new byte[12]).Chunk("tRNS", new byte[] { 1, 2 }).Build((x, y, c) => x & 3),
			new PngTestWriter(8, 8, 16, 2).Chunk("tRNS", new byte[6]).Chunk("gAMA", PngTestWriter.Be32(100000)).Build((x, y, c) => x * 999),
			new PngTestWriter(5, 7, 1, 0, true).Text("Title", "t").Chunk("zTXt", Encoding.Latin1.GetBytes("Author\0\0").Concat(Zlib.Compress("abc"u8)).ToArray())
				.Chunk("iCCP", Encoding.Latin1.GetBytes("p\0\0").Concat(Zlib.Compress(new byte[40])).ToArray()).Build((x, y, c) => (x + y) & 1),
			new PngTestWriter(6, 6, 16, 4).Build((x, y, c) => x * 7777 + c),
			PngEncoder.Encode(PixelTestHelper.Random(12, 12, PixelLayout.Format24bppRgb, 1)),
		};
		this.Run("PNG", seeds, d => PngDecoder.Decode(d, null, Limits), FixPngCrcs);
	}

	[Fact]
	public void MutatedBmps()
	{
		uint[] palette = Enumerable.Range(0, 256).Select(i => (uint)i * 0x010101u).ToArray();
		List<byte[]> seeds = new()
		{
			BmpEncoder.Encode(PixelTestHelper.Random(7, 5, PixelLayout.Format24bppRgb, 1)),
			BmpEncoder.Encode(PixelTestHelper.Random(9, 4, PixelLayout.Format4bppIndexed, 2)),
			BmpEncoder.Encode(PixelTestHelper.Random(9, 4, PixelLayout.Format16bppRgb565, 3)),
			BmpTests.Bmp(6, 3, 8, 1, new byte[] { 3, 5, 0, 3, 7, 8, 9, 0, 0, 0, 0, 2, 1, 1, 2, 6, 0, 1 }, palette),
			BmpTests.Bmp(8, 2, 4, 2, new byte[] { 5, 0x12, 0, 3, 0x34, 0x50, 0, 0, 0, 5, 0xAB, 0xCD, 0xE0, 0, 0, 1 }, palette.AsSpan(0, 16).ToArray()),
			BmpTests.Bmp(2, 2, 32, 3, new byte[16], masks: new uint[] { 0xFF0000, 0xFF00, 0xFF, 0xFF000000 }, headerSize: 124),
			BmpTests.Bmp(3, 2, 1, 0, new byte[8], palette.AsSpan(0, 2).ToArray(), headerSize: 12),
		};
		this.Run("BMP", seeds, d => BmpDecoder.Decode(d, Limits), null);
	}

	[Fact]
	public void MutatedIcons()
	{
		List<byte[]> seeds = new()
		{
			IcoTests.HandBuiltIcon(),
			IcoTests.HandBuiltIcon(cursor: true),
			IcoEncoder.Encode(new IcoImage[] { new(PixelTestHelper.Random(8, 8, PixelLayout.Format32bppArgb, 1)), new(PixelTestHelper.Random(4, 4, PixelLayout.Format1bppIndexed, 2)) }),
			IcoEncoder.Encode(new IcoImage[] { new(PixelTestHelper.Random(6, 6, PixelLayout.Format32bppArgb, 3)) }, pngThreshold: 1),
		};
		this.Run("ICO", seeds, d => IcoDecoder.Decode(d, Limits), null);
	}

	[Fact]
	public void MutatedPeIconResources()
	{
		byte[] multi = IcoEncoder.Encode(new IcoImage[] { new(PixelTestHelper.Random(8, 8, PixelLayout.Format32bppArgb, 4)), new(PixelTestHelper.Random(4, 4, PixelLayout.Format4bppIndexed, 5)), new(PixelTestHelper.Random(6, 6, PixelLayout.Format32bppArgb, 6)) }, pngThreshold: 6);
		byte[] single = IcoEncoder.Encode(new IcoImage[] { new(PixelTestHelper.Random(5, 5, PixelLayout.Format8bppIndexed, 7)) });
		List<byte[]> seeds = new()
		{
			PeTestWriter.Build(new (int, string?, byte[])[] { (1, null, multi), (7, null, single) }),
			PeTestWriter.Build(new (int, string?, byte[])[] { (0, "MAIN", single), (2, null, multi) }, pe32Plus: true),
		};
		this.Run("PE", seeds, d =>
		{
			foreach (int id in new[] { 0, 1, -1, -7 })
			{
				if (PeIconReader.ExtractIconGroup(d, id) is byte[] ico)
				{
					IcoDecoder.Decode(ico, Limits);
				}
			}
		}, null);
	}

	[Fact]
	public void MutatedAnimatedPngs()
	{
		using MemoryStream encoded = new();
		PngEncoder.EncodeAnimation(new[] { PixelTestHelper.Random(9, 7, PixelLayout.Format32bppArgb, 1), PixelTestHelper.Random(9, 7, PixelLayout.Format32bppArgb, 2) }, new[] { 5 }, 1, encoded);
		List<byte[]> seeds = new() { encoded.ToArray(), Corpus("Apng", "rgba.png"), Corpus("Apng", "palette.png") };
		this.Run("APNG", seeds, d =>
		{
			if (PngDecoder.OpenAnimation(d, PngDecoderOptions.GdiPlus, Limits, out _) is { } source)
			{
				source.DecodeFrame(source.FrameCount - 1);
			}
		}, FixPngCrcs);
	}

	[Fact]
	public void MutatedJpeg2000Files()
	{
		List<byte[]> seeds = new() { Corpus("Jpeg2000", "alpha.jp2"), Corpus("Jpeg2000", "precincts.j2k"), Corpus("Jpeg2000", "tiles.jp2"), Corpus("Jpeg2000", "gray16.jp2") };
		this.Run("JPEG 2000", seeds, d => Jpeg2000Decoder.Decode(d, Limits), null);
	}

	[Fact]
	public void MutatedJpegXlFiles()
	{
		string[] names = { "lossy", "lossy-alpha", "lossy-filtered", "lossy-noise", "lossy-modular", "jpeg-420", "jpeg-rotated", "lossless", "lossless-palette", "lossless-progressive", "animation" };
		this.Run("JPEG XL", names.Select(name => Corpus("Jxl", name + ".jxl")).ToList(), d => JxlDecoder.Decode(d, Limits), null);
	}

	[Fact]
	public void MutatedPhotoshopFiles()
	{
		List<byte[]> seeds = new()
		{
			PsdTests.Build(3, 4, 8, 1, false, PsdTests.Sample, PsdTests.Resource(0x03ED, new byte[16]), layerCount: -1),
			PsdTests.Build(3, 3, 16, 3, true, PsdTests.Sample),
			PsdTests.Build(2, 1, 8, 0, false, PsdTests.Sample, colorData: new byte[768]),
			PsdTests.Build(9, 3, 32, 2, false, PsdTests.Sample),
			PsdTests.Build(4, 5, 8, 1, true, PsdTests.Sample),
		};
		this.Run("PSD", seeds, d => PsdDecoder.Decode(d, Limits), null);
	}

	[Fact]
	public void MutatedCameraRawFiles()
	{
		TiffTestBuilder builder = new();
		TiffTestBuilder.Page page = builder.AddPage().Basic(16, 8, 8, 3, 6, 7).Raw(0xC612, 1, new byte[] { 1, 4, 0, 0 }, 4).Chunk(CameraRawTests.Jpeg(16, 8));
		page.SubIfds.Add((330, new() { (262, 3, TiffTestBuilder.Shorts(32803), 1) }));
		this.Run("raw", new List<byte[]> { builder.Build() }, d => CameraRaw.FindPreview(d, Limits, out _), null);
	}

	private static byte[] Corpus(string folder, string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Codecs", folder, name));

	private static void FixPngCrcs(byte[] data)
	{
		int p = 8;
		while (p + 12 <= data.Length)
		{
			uint length = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(p));
			if (length > (uint)(data.Length - p - 12))
			{
				return;
			}

			BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(p + 8 + (int)length), Crc32.Compute(data.AsSpan(p + 4, 4 + (int)length)));
			p += 12 + (int)length;
		}
	}

	private void Run(string name, List<byte[]> seeds, Action<byte[]> decode, Action<byte[]>? fixup)
	{
		foreach (byte[] seed in seeds)
		{
			decode(seed);
		}

		Random random = new(Seed);
		int accepted = 0, rejected = 0;
		long maxAllocated = 0;
		Dictionary<string, int> reasons = new();
		Stopwatch total = Stopwatch.StartNew();
		for (int i = 0; i < Mutations; i++)
		{
			byte[] data = Mutate(seeds[random.Next(seeds.Count)], random);
			if (fixup != null && random.Next(4) != 0)
			{
				fixup(data);
			}

			long before = GC.GetAllocatedBytesForCurrentThread();
			Stopwatch one = Stopwatch.StartNew();
			try
			{
				decode(data);
				accepted++;
			}
			catch (InvalidDataException e)
			{
				rejected++;
				reasons[e.Message] = reasons.GetValueOrDefault(e.Message) + 1;
			}
			catch (NotSupportedException)
			{
				rejected++;
			}
			catch (Exception e)
			{
				Assert.Fail($"{name} mutation {i}: {e.GetType().Name}: {e.Message}\n{Convert.ToBase64String(data)}\n{e.StackTrace}");
			}

			Assert.True(one.ElapsedMilliseconds < 5000, $"{name} mutation {i} took {one.ElapsedMilliseconds} ms");
			maxAllocated = Math.Max(maxAllocated, GC.GetAllocatedBytesForCurrentThread() - before);
		}

		foreach (KeyValuePair<string, int> reason in reasons.OrderByDescending(r => r.Value).Take(8))
		{
			this.output.WriteLine($"  {reason.Value} x {reason.Key}");
		}

		this.output.WriteLine($"{name}: {accepted} decoded, {rejected} rejected, max {maxAllocated / 1024} KiB allocated, {total.ElapsedMilliseconds} ms");
		Assert.True(maxAllocated < 64L << 20, $"{name}: {maxAllocated} bytes allocated by one decode");
	}

	private static byte[] Mutate(byte[] seed, Random random)
	{
		List<byte> data = new(seed);
		int count = 1 + random.Next(4);
		for (int k = 0; k < count && data.Count > 0; k++)
		{
			// half of the mutations hit the headers, where most of the parsing happens.
			// the magic bytes are kept most of the time so the mutations reach the parsers.
			int magic = random.Next(10) == 0 ? 0 : Math.Min(data.Count - 1, seed[0] == 0x89 ? 8 : seed[0] == (byte)'B' ? 2 : 4);
			int at = magic + (random.Next(2) == 0 ? random.Next(Math.Min(data.Count - magic, 80)) : random.Next(data.Count - magic));
			switch (random.Next(8))
			{
				case 0:
				case 1:
				case 2:
					data[at] ^= (byte)(1 << random.Next(8));
					break;
				case 3:
					data[at] = (byte)random.Next(256);
					break;
				case 4:
					data[at] = random.Next(2) == 0 ? (byte)0 : (byte)0xFF;
					break;
				case 5:
					data.RemoveRange(at, Math.Min(data.Count - at, 1 + random.Next(16)));
					break;
				case 6:
					data.InsertRange(at, Enumerable.Range(0, 1 + random.Next(8)).Select(_ => (byte)random.Next(256)));
					break;
				default:
					data.RemoveRange(at, data.Count - at);
					break;
			}
		}

		return data.ToArray();
	}
}
