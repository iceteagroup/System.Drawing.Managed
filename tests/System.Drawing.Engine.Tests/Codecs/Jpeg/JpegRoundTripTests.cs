// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.Jpeg;

public class JpegRoundTripTests
{
	[Theory]
	[InlineData(10, 25)]
	[InlineData(50, 30)]
	[InlineData(75, 33)]
	[InlineData(90, 36)]
	[InlineData(100, 37)]
	public void ColourPsnrGrowsWithQuality(int quality, double minimumPsnr)
	{
		PixelBuffer source = JpegTestImages.Colour(203, 117);
		byte[] file = JpegEncoder.Encode(source, new JpegEncoderOptions { Quality = quality });
		PixelBuffer decoded = JpegTestImages.DecodePixels(file);
		Assert.Equal(PixelLayout.Format24bppRgb, decoded.Layout);
		Assert.Equal(203, decoded.Width);
		Assert.Equal(117, decoded.Height);
		double psnr = JpegTestImages.Psnr(source, decoded);
		Assert.True(psnr >= minimumPsnr, $"PSNR {psnr:F2} dB at quality {quality}");
	}

	[Theory]
	[InlineData((int)JpegChromaSubsampling.Ratio444, "1x1,1x1,1x1")]
	[InlineData((int)JpegChromaSubsampling.Ratio422, "2x1,1x1,1x1")]
	[InlineData((int)JpegChromaSubsampling.Ratio420, "2x2,1x1,1x1")]
	public void AllSubsamplingsRoundTrip(int subsampling, string factors)
	{
		PixelBuffer source = JpegTestImages.Colour(61, 37, 3);
		byte[] file = JpegEncoder.Encode(source, new JpegEncoderOptions { Quality = 90, Subsampling = (JpegChromaSubsampling)subsampling });
		DecodedImage image = JpegDecoder.Decode(file, null, out JpegInfo info);
		Assert.Equal(factors, info.SamplingFactors);
		Assert.False(info.HadErrors);
		Assert.True(JpegTestImages.Psnr(source, image.Frames[0].Pixels) > 30);
	}

	/// <summary>
	/// Colour at quality 100 (4:4:4): every coefficient is coded with quantizer 1; the remaining error comes from the
	/// 8-bit Y, Cb, Cr samples between the inverse DCT and the colour conversion (up to about ±0.5 × (1 + 1.772)).
	/// </summary>
	[Fact]
	public void Quality100WithoutSubsamplingIsWithinThreeLevels()
	{
		PixelBuffer source = JpegTestImages.Colour(64, 48, 5);
		byte[] file = JpegEncoder.Encode(source, new JpegEncoderOptions { Quality = 100, Subsampling = JpegChromaSubsampling.Ratio444 });
		int max = JpegTestImages.MaxDifference(source, JpegTestImages.DecodePixels(file));
		Assert.True(max <= 3, $"max {max}");
	}

	[Fact]
	public void GreyQuality100IsWithinTwoLevels()
	{
		PixelBuffer source = JpegTestImages.Grey(77, 41);
		byte[] file = JpegEncoder.Encode(source, new JpegEncoderOptions { Quality = 100 });
		DecodedImage image = JpegDecoder.Decode(file, null, out JpegInfo info);
		PixelBuffer decoded = image.Frames[0].Pixels;
		Assert.Equal(JpegColorSpace.Grayscale, info.ColorSpace);
		Assert.Equal(PixelLayout.Format8bppIndexed, decoded.Layout);
		Assert.Equal(0xFF808080u, decoded.Palette![128]);
		Assert.True(JpegTestImages.MaxDifference(source, decoded) <= 2);
	}

	[Theory]
	[InlineData(1, false)]
	[InlineData(3, false)]
	[InlineData(7, true)]
	[InlineData(0, true)]
	public void RestartIntervalsAndOptimizedTablesDecodeIdentically(int restartInterval, bool optimize)
	{
		PixelBuffer source = JpegTestImages.Colour(90, 70, 7);
		byte[] reference = JpegEncoder.Encode(source, new JpegEncoderOptions { Quality = 80 });
		byte[] file = JpegEncoder.Encode(source, new JpegEncoderOptions { Quality = 80, RestartInterval = restartInterval, OptimizeHuffman = optimize });
		Assert.Equal(0, JpegTestImages.MaxDifference(JpegTestImages.DecodePixels(reference), JpegTestImages.DecodePixels(file)));
		if (optimize)
		{
			Assert.True(file.Length < reference.Length + (restartInterval > 0 ? 200 : 0));
		}
	}

	[Theory]
	[InlineData(1, 1)]
	[InlineData(1, 17)]
	[InlineData(17, 1)]
	[InlineData(15, 16)]
	[InlineData(16, 15)]
	[InlineData(33, 9)]
	public void OddSizesRoundTrip(int width, int height)
	{
		PixelBuffer source = JpegTestImages.Colour(width, height, width + height);
		PixelBuffer decoded = JpegTestImages.DecodePixels(JpegEncoder.Encode(source, new JpegEncoderOptions { Quality = 95 }));
		Assert.Equal(width, decoded.Width);
		Assert.Equal(height, decoded.Height);
		Assert.True(JpegTestImages.Psnr(source, decoded) > 25);
	}

	[Fact]
	public void DpiIsWrittenToJfifAndReadBack()
	{
		PixelBuffer source = JpegTestImages.Colour(16, 16);
		source.DpiX = 300;
		source.DpiY = 150;
		PixelBuffer decoded = JpegTestImages.DecodePixels(JpegEncoder.Encode(source));
		Assert.Equal(300f, decoded.DpiX);
		Assert.Equal(150f, decoded.DpiY);
	}

	[Theory]
	[InlineData((int)PixelLayout.Format32bppArgb)]
	[InlineData((int)PixelLayout.Format32bppPArgb)]
	[InlineData((int)PixelLayout.Format32bppRgb)]
	[InlineData((int)PixelLayout.Format16bppRgb565)]
	[InlineData((int)PixelLayout.Format16bppRgb555)]
	[InlineData((int)PixelLayout.Format48bppRgb)]
	[InlineData((int)PixelLayout.Format4bppIndexed)]
	public void OtherLayoutsEncode(int layout)
	{
		var buffer = new PixelBuffer(20, 10, (PixelLayout)layout);
		if (buffer.Palette is not null)
		{
			buffer.Palette[1] = 0xFFFF0000;
		}

		buffer.Span.Fill(0x11);
		byte[] file = JpegEncoder.Encode(buffer);
		PixelBuffer decoded = JpegTestImages.DecodePixels(file);
		Assert.Equal(20, decoded.Width);
	}

	[Fact]
	public void QualityScalingFollowsTheCustomaryFormula()
	{
		Span<ushort> table = stackalloc ushort[64];
		JpegTables.ScaleQuantization(JpegTables.LuminanceQuantization, 50, table);
		Assert.Equal(16, table[0]);
		JpegTables.ScaleQuantization(JpegTables.LuminanceQuantization, 75, table);
		Assert.Equal(8, table[0]);
		JpegTables.ScaleQuantization(JpegTables.LuminanceQuantization, 100, table);
		Assert.Equal(1, table[63]);
		JpegTables.ScaleQuantization(JpegTables.LuminanceQuantization, 0, table);
		Assert.Equal(255, table[63]);
		JpegTables.ScaleQuantization(JpegTables.LuminanceQuantization, 25, table);
		Assert.Equal(32, table[0]);
	}

	[Fact]
	public void AnnexKTablesCoverEverySymbol()
	{
		var expected = new HashSet<byte> { 0x00, 0xF0 };
		for (int r = 0; r < 16; r++)
		{
			for (int s = 1; s <= 10; s++)
			{
				expected.Add((byte)((r << 4) | s));
			}
		}

		Assert.True(expected.SetEquals(JpegTables.AcLuminanceValues.ToArray()));
		Assert.True(expected.SetEquals(JpegTables.AcChrominanceValues.ToArray()));
		Assert.Equal(162, JpegTables.AcLuminanceValues.Length);
		Assert.Equal(162, JpegTables.AcChrominanceValues.Length);
		int sum = 0;
		foreach (byte b in JpegTables.AcLuminanceBits)
		{
			sum += b;
		}

		Assert.Equal(162, sum);
	}
}
