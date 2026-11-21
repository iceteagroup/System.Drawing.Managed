// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Codecs.Tiff;
using System.Drawing.Engine.Pixels;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Codecs.Tiff;

/// <summary>Randomly mutated TIFF files may only fail with <see cref="InvalidDataException"/> or <see cref="NotSupportedException"/>.</summary>
public class TiffMutationTests
{
	private readonly ITestOutputHelper output;

	public TiffMutationTests(ITestOutputHelper output) => this.output = output;

	private static IEnumerable<(string Name, byte[] File)> Seeds()
	{
		PixelBuffer rgb = TiffEncoderTests.Source(PixelLayout.Format24bppRgb, 23, 17, 1);
		PixelBuffer argb = TiffEncoderTests.Source(PixelLayout.Format32bppArgb, 19, 9, 2);
		PixelBuffer bw = TiffEncoderTests.Source(PixelLayout.Format1bppIndexed, 61, 13, 3);
		bw.Palette = new uint[] { 0xFF000000, 0xFFFFFFFF };
		PixelBuffer indexed = TiffEncoderTests.Source(PixelLayout.Format4bppIndexed, 21, 6, 4);
		PixelBuffer wide = TiffEncoderTests.Source(PixelLayout.Format64bppArgb, 9, 7, 5);
		var props = new List<PropertyEntry> { new(0x010F, 2, "M\0"u8.ToArray()), new(0x829A, 5, new byte[8]), new(0x0001, 2, "N\0"u8.ToArray()) };
		yield return ("lzw", TiffEncoder.Encode(rgb, new TiffEncoderOptions { RowsPerStrip = 4, Properties = props }));
		yield return ("lzw-pred-be", TiffEncoder.Encode(argb, new TiffEncoderOptions { HorizontalPredictor = true, BigEndian = true }));
		yield return ("deflate-tiles-planar", TiffEncoder.Encode(rgb, new TiffEncoderOptions { Compression = TiffCompression.AdobeDeflate, TileWidth = 16, TileHeight = 16, Planar = true }));
		yield return ("packbits-4bpp", TiffEncoder.Encode(indexed, new TiffEncoderOptions { Compression = TiffCompression.PackBits }));
		yield return ("none-64", TiffEncoder.Encode(wide, new TiffEncoderOptions { Compression = TiffCompression.None }));
		yield return ("g3", TiffEncoder.Encode(bw, new TiffEncoderOptions { Compression = TiffCompression.CcittT4 }));
		yield return ("g4-multi", TiffEncoder.Encode(new[] { bw, bw }, new TiffEncoderOptions { Compression = TiffCompression.CcittT6 }));
		yield return ("rle", TiffEncoder.Encode(bw, new TiffEncoderOptions { Compression = TiffCompression.CcittRle }));

		var ycc = new TiffTestBuilder();
		ycc.AddPage().Basic(4, 2, 8, 3, 6).Short(530, 2, 2).Chunk(new byte[] { 10, 20, 30, 40, 128, 128, 100, 100, 100, 100, 128, 228 });
		yield return ("ycbcr", ycc.Build());

		byte[] jpeg = JpegEncoder.Encode(Jpeg.JpegTestImages.Colour(16, 16), new JpegEncoderOptions { Quality = 50 });
		var jpegTiff = new TiffTestBuilder();
		jpegTiff.AddPage().Basic(16, 16, 8, 3, 6, 7).Chunk(jpeg);
		yield return ("jpeg", jpegTiff.Build());
	}

	[Fact]
	public void MutatedFilesOnlyThrowExpectedExceptions()
	{
		var limits = new CodecLimits { MaxPixels = 1 << 18, MaxTotalBytes = 64L << 20, MaxDimension = 4096, MaxFrames = 64 };
		var random = new Random(20261114);
		int decoded = 0;
		int rejected = 0;
		double slowest = 0;
		var total = Stopwatch.StartNew();
		foreach ((string name, byte[] seed) in Seeds())
		{
			TiffDecoder.Decode(seed, limits);
			for (int round = 0; round < 400; round++)
			{
				byte[] file = (byte[])seed.Clone();
				int edits = 1 + random.Next(6);
				for (int e = 0; e < edits; e++)
				{
					int at = random.Next(file.Length);
					switch (random.Next(4))
					{
						case 0:
							file[at] = (byte)random.Next(256);
							break;
						case 1:
							file[at] ^= (byte)(1 << random.Next(8));
							break;
						case 2:
							file[at] = random.Next(2) == 0 ? (byte)0 : (byte)0xFF;
							break;
						default:
							Array.Resize(ref file, Math.Max(8, at));
							break;
					}
				}

				var watch = Stopwatch.StartNew();
				try
				{
					DecodedImage image = TiffDecoder.Decode(file, limits);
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
				catch (Exception ex)
				{
					throw new Xunit.Sdk.XunitException($"{name} round {round}: {ex}");
				}

				slowest = Math.Max(slowest, watch.Elapsed.TotalMilliseconds);
			}
		}

		this.output.WriteLine($"{decoded} decoded, {rejected} rejected, slowest {slowest:F1} ms, total {total.ElapsedMilliseconds} ms");
		Assert.True(slowest < 2000);
	}
}
