// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Codecs.Raw;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Tests.Codecs.Tiff;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.Raw;

/// <summary>The JPEG previews of raw files with the structures of CR2, NEF, ARW and DNG, built here.</summary>
public class CameraRawTests
{
	private const int ColorFilterArray = 32803;

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ThePreviewIsTheLargestJpeg(bool bigEndian)
	{
		byte[] small = Jpeg(16, 8), large = Jpeg(48, 32);
		TiffTestBuilder builder = new(bigEndian);
		builder.AddPage().Basic(16, 8, 8, 3, 6, 6).Chunk(small);
		builder.AddPage().Basic(48, 32, 8, 3, 6, 7).Chunk(large);
		builder.AddPage().Basic(96, 64, 16, 1, ColorFilterArray, 7).Chunk(Lossless(96, 64));
		Assert.Equal(large, Find(builder.Build()));
	}

	[Fact]
	public void ThePreviewOfASubDirectoryIsFound()
	{
		// NEF: a small RGB image, and the preview (JPEGInterchangeFormat) and the sensor data in sub-directories.
		byte[] jpeg = Jpeg(48, 32);
		byte[] Build(uint offset)
		{
			TiffTestBuilder builder = new(bigEndian: true);
			TiffTestBuilder.Page page = builder.AddPage().Basic(2, 2, 8, 3, 2).Chunk(new byte[12]);
			page.SubIfds.Add((330, new() { (513, 4, TiffTestBuilder.Longs(offset), 1), (514, 4, TiffTestBuilder.Longs((uint)jpeg.Length), 1) }));
			builder.AddPage().Basic(96, 64, 16, 1, ColorFilterArray).Chunk(new byte[8]);
			return builder.Build();
		}

		byte[] file = Build((uint)Build(0).Length);
		Assert.Equal(jpeg, Find(file.Concat(jpeg).ToArray()));
	}

	[Fact]
	public void TheCanonSignatureMarksARawFile()
	{
		// CR2: "CR" and the version after the TIFF header; the sensor data is lossless JPEG without a photometric tag.
		byte[] jpeg = Jpeg(48, 32);
		TiffTestBuilder builder = new();
		builder.AddPage().Chunk("CR\u0002\0\0\0\0\0"u8.ToArray()).Tiled = true;
		builder.AddPage().Basic(48, 32, 8, 3, 6, 6).Chunk(jpeg);
		builder.AddPage().Short(259, 6).Chunk(Lossless(96, 64));
		Assert.Equal(jpeg, Find(builder.Build()));
	}

	[Fact]
	public void ThePropertiesDescribeThePicture()
	{
		TiffTestBuilder builder = new();
		TiffTestBuilder.Page page = builder.AddPage().Basic(48, 32, 8, 3, 6, 7).Ascii(271, "Maker").Ascii(272, "Model").Short(274, 6).Raw(0xC612, 1, new byte[] { 1, 4, 0, 0 }, 4).Chunk(Jpeg(48, 32));
		page.SubIfds.Add((0x8769, new() { (0x8827, 3, TiffTestBuilder.Shorts(400), 1), (0x927C, 7, new byte[20], 20), (0xA002, 4, TiffTestBuilder.Longs(6000), 1) }));
		Assert.NotNull(CameraRaw.FindPreview(builder.Build(), CodecLimits.Default, out List<PropertyEntry> properties));
		Assert.Equal(new[] { 271, 272, 274, 0x8827 }, properties.Select(p => p.Id).OrderBy(i => i));
		Assert.Equal(6, properties.Single(p => p.Id == 274).Value[0]);
	}

	[Fact]
	public void OtherTiffFilesAreNotRaw()
	{
		// A TIFF page compressed as JPEG is a page, not a preview.
		TiffTestBuilder builder = new();
		builder.AddPage().Basic(48, 32, 8, 3, 6, 7).Chunk(Jpeg(48, 32));
		Assert.Null(Find(builder.Build()));

		// Sensor data without a preview.
		builder = new();
		builder.AddPage().Basic(96, 64, 16, 1, ColorFilterArray, 7).Chunk(Lossless(96, 64));
		Assert.Null(Find(builder.Build()));
		Assert.Null(Find(Jpeg(8, 8)));
	}

	internal static byte[] Jpeg(int width, int height)
	{
		using MemoryStream stream = new();
		JpegEncoder.Encode(PixelTestHelper.Random(width, height, PixelLayout.Format24bppRgb, width), stream, new JpegEncoderOptions());
		return stream.ToArray();
	}

	/// <summary>The start of a lossless JPEG stream (SOF3), larger than the previews.</summary>
	private static byte[] Lossless(int width, int height)
		=> new byte[] { 0xFF, 0xD8, 0xFF, 0xC3, 0, 11, 14, 0, (byte)height, 0, (byte)width, 1, 1, 0x11, 0, 0xFF, 0xDA, 0, 8, 1, 1, 0, 1, 0, 0, 0, 0, 0xFF, 0xD9 };

	private static byte[]? Find(byte[] file) => CameraRaw.FindPreview(file, CodecLimits.Default, out _);
}
