// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Av1;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Heif;
using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Pixels;
using System.Security.Cryptography;
using System.Text.Json;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.Avif;

/// <summary>
/// The AVIF decoder: the HEIF container, the AV1 decoder bit for bit against dav1d, and the RGB images against
/// libavif's.
/// </summary>
/// <remarks>
/// The corpus (tools/AvifCorpus/make_corpus.py) holds AVIF files made by libaom, rav1e and SVT-AV1 with avifenc:
/// 4:0:0, 4:2:0, 4:2:2 and 4:4:4, 8, 10 and 12 bits, lossless, alpha, a grid, tiles, quantizer matrices, delta q,
/// palette and screen content, film grain, odd sizes, 1x1, a crop, a rotation and a mirroring. golden.json holds the MD5
/// of each plane decoded by dav1d (film grain applied) and the name of the RGB image avifdec writes (as a PNG).
/// </remarks>
public class AvifTests
{
	private static readonly string Corpus = Path.Combine(AppContext.BaseDirectory, "Codecs", "Avif", "Corpus");

	private static readonly Lazy<JsonElement> Golden = new(() => JsonDocument.Parse(File.ReadAllText(Path.Combine(Corpus, "golden.json"))).RootElement);

	public static TheoryData<string> Files()
	{
		var data = new TheoryData<string>();
		foreach (string path in Directory.GetFiles(Corpus, "*.avif").OrderBy(p => p, StringComparer.Ordinal))
		{
			data.Add(Path.GetFileName(path));
		}

		return data;
	}

	[Theory]
	[MemberData(nameof(Files))]
	public void TheAv1PlanesAreThoseOfDav1d(string name)
	{
		HeifFile file = HeifFile.Read(File.ReadAllBytes(Path.Combine(Corpus, name)));
		HeifItem item = file.Items[file.PrimaryItemId];
		if (item.Type == "grid")
		{
			// The reference is the whole grid; the cells are checked through the RGB image.
			return;
		}

		Av1SequenceHeader? sequence = item.CodecConfiguration is { } config ? Av1Decoder.ReadConfiguration(config.Span) : null;
		Av1Image image = Av1Decoder.Decode(file.GetData(item), sequence, CodecLimits.Default);
		string?[] expected = Golden.Value.GetProperty(name).GetProperty("planes").EnumerateArray()
			.Select(e => e.ValueKind == JsonValueKind.Null ? null : e.GetString()).ToArray();
		for (int p = 0; p < image.Planes.Length; p++)
		{
			Assert.Equal(expected[p], Md5(image.Planes[p], image.Sequence.BitDepth > 8));
		}
	}

	[Theory]
	[MemberData(nameof(Files))]
	public void TheRgbImageIsThatOfLibavif(string name)
	{
		DecodedImage image = AvifDecoder.Decode(File.ReadAllBytes(Path.Combine(Corpus, name)));
		PixelBuffer pixels = Assert.Single(image.Frames).Pixels;
		PixelBuffer reference = PixelOperations.ConvertTo(
			PngDecoder.Decode(File.ReadAllBytes(Path.Combine(Corpus, Path.ChangeExtension(name, ".png")))).Frames[0].Pixels,
			PixelLayout.Format32bppArgb);
		HeifFile file = HeifFile.Read(File.ReadAllBytes(Path.Combine(Corpus, name)));
		HeifItem primary = file.Items[file.PrimaryItemId];
		bool hasAlpha = file.AlphaOf(primary) is not null;
		Assert.Equal(hasAlpha ? PixelLayout.Format32bppArgb : PixelLayout.Format24bppRgb, pixels.Layout);
		Assert.Equal(RawFormats.Heif, image.RawFormat);

		// avifdec writes the stored image; the decoder applies the crop, the rotation and the mirroring (as MIAF requires).
		Func<int, int, uint> expected = (x, y) => Argb(reference, x, y);
		int width = reference.Width, height = reference.Height;
		if (primary.CleanAperture?.Crop(new Size(width, height)) is { } crop)
		{
			Func<int, int, uint> inner = expected;
			expected = (x, y) => inner(x + crop.X, y + crop.Y);
			(width, height) = (crop.Width, crop.Height);
		}

		for (int i = 0; i < primary.Rotation; i++)
		{
			// Anticlockwise: the result's (x, y) is the source's (w - 1 - y, x).
			Func<int, int, uint> inner = expected;
			int w = width;
			expected = (x, y) => inner(w - 1 - y, x);
			(width, height) = (height, width);
		}

		if (primary.Mirror >= 0)
		{
			Func<int, int, uint> inner = expected;
			int w = width, h = height, mode = primary.Mirror;
			expected = mode == 0 ? (x, y) => inner(x, h - 1 - y) : (x, y) => inner(w - 1 - x, y);
		}

		Assert.Equal((width, height), (pixels.Width, pixels.Height));
		int max = 0;
		for (int y = 0; y < height; y++)
		{
			for (int x = 0; x < width; x++)
			{
				uint a = Argb(pixels, x, y), b = expected(x, y);
				for (int shift = 0; shift < 32; shift += 8)
				{
					max = Math.Max(max, Math.Abs((int)((a >> shift) & 0xFF) - (int)((b >> shift) & 0xFF)));
				}
			}
		}

		// The YUV to RGB conversion and chroma upsampling round differently from libyuv: at most 3 levels.
		Assert.InRange(max, 0, 3);
	}

	[Fact]
	public void TheContainerIsRead()
	{
		HeifFile alpha = HeifFile.Read(File.ReadAllBytes(Path.Combine(Corpus, "aom-alpha.avif")));
		Assert.Equal("avif", alpha.MajorBrand);
		HeifItem primary = alpha.Items[alpha.PrimaryItemId];
		Assert.Equal(("av01", new Size(80, 60)), (primary.Type, primary.Size));
		Assert.Equal(new HeifColor(1, 13, 6, true), primary.Color);
		Assert.Equal("av01", alpha.AlphaOf(primary)!.Type);

		HeifFile grid = HeifFile.Read(File.ReadAllBytes(Path.Combine(Corpus, "aom-grid.avif")));
		HeifItem gridItem = grid.Items[grid.PrimaryItemId];
		Assert.Equal("grid", gridItem.Type);
		Assert.Equal(4, gridItem.References["dimg"].Count);

		HeifFile rot = HeifFile.Read(File.ReadAllBytes(Path.Combine(Corpus, "aom-rot.avif")));
		Assert.Equal((1, 0), (rot.Items[rot.PrimaryItemId].Rotation, rot.Items[rot.PrimaryItemId].Mirror));

		HeifFile clap = HeifFile.Read(File.ReadAllBytes(Path.Combine(Corpus, "aom-clap.avif")));
		HeifItem clapItem = clap.Items[clap.PrimaryItemId];
		Assert.Equal(new Rectangle(8, 4, 64, 48), clapItem.CleanAperture!.Value.Crop(clapItem.Size));
	}

	[Fact]
	public void HeifFilesAreRecognizedByTheirBrand()
	{
		Assert.True(HeifFile.IsHeif(File.ReadAllBytes(Path.Combine(Corpus, "aom-420.avif"))));
		Assert.False(HeifFile.IsHeif("\0\0\0\x18ftypisom\0\0\0\0isommp41"u8));
		Assert.False(HeifFile.IsHeif(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0, 0, 0, 0, 0 }));
	}

	[Fact]
	public void MalformedFilesThrowTheCodecExceptions()
	{
		byte[][] files = Directory.GetFiles(Corpus, "*.avif").Select(File.ReadAllBytes).ToArray();
		var random = new Random(7);
		var limits = new CodecLimits { MaxPixels = 1 << 22 };
		for (int i = 0; i < 600; i++)
		{
			byte[] data = (byte[])files[random.Next(files.Length)].Clone();
			for (int k = 1 + random.Next(6); k > 0; k--)
			{
				data[random.Next(data.Length)] ^= (byte)(1 << random.Next(8));
			}

			if (random.Next(8) == 0)
			{
				Array.Resize(ref data, random.Next(data.Length));
			}

			try
			{
				AvifDecoder.Decode(data, limits);
			}
			catch (Exception e) when (e is InvalidDataException or NotSupportedException or EndOfStreamException or OverflowException or ArgumentException)
			{
			}
		}
	}

	private static string Md5(Av1Plane plane, bool wide)
	{
		byte[] bytes = new byte[plane.Width * plane.Height * (wide ? 2 : 1)];
		for (int y = 0; y < plane.Height; y++)
		{
			for (int x = 0; x < plane.Width; x++)
			{
				ushort v = plane[x, y];
				int i = (y * plane.Width) + x;
				if (wide)
				{
					bytes[i * 2] = (byte)v;
					bytes[(i * 2) + 1] = (byte)(v >> 8);
				}
				else
				{
					bytes[i] = (byte)v;
				}
			}
		}

		return Convert.ToHexString(MD5.HashData(bytes)).ToLowerInvariant();
	}

	private static uint Argb(PixelBuffer buffer, int x, int y)
	{
		ReadOnlySpan<byte> row = buffer.Row(y);
		return buffer.Layout switch
		{
			PixelLayout.Format32bppArgb => (uint)(row[(x * 4) + 3] << 24 | row[(x * 4) + 2] << 16 | row[(x * 4) + 1] << 8 | row[x * 4]),
			PixelLayout.Format24bppRgb => 0xFF000000u | (uint)(row[(x * 3) + 2] << 16 | row[(x * 3) + 1] << 8 | row[x * 3]),
			_ => throw new NotSupportedException(buffer.Layout.ToString()),
		};
	}
}
