// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Svg.Tests.Api;

/// <summary>Frame dimensions and frame selection of memory bitmaps and decoded multi-page TIFFs.</summary>
public class FrameApiTests
{
	private static readonly Color[] PageColors = [Color.Red, Color.Lime, Color.Blue];

	[Fact]
	public void MultiPageTiffListsThePageDimension()
	{
		using Image tiff = LoadTiff();
		Assert.Equal([FrameDimension.Page.Guid], tiff.FrameDimensionsList);
		Assert.Equal(PageColors.Length, tiff.GetFrameCount(FrameDimension.Page));
		Assert.Equal(PageColors.Length, tiff.GetFrameCount(new FrameDimension(FrameDimension.Page.Guid)));
	}

	[Fact]
	public void MemoryBitmapHasOneFrameInEveryDimension()
	{
		using Bitmap bitmap = new(4, 4);
		Assert.Equal(1, bitmap.GetFrameCount(FrameDimension.Page));
		Assert.Equal(1, bitmap.GetFrameCount(FrameDimension.Time));
		Assert.Equal(1, bitmap.GetFrameCount(FrameDimension.Resolution));
		Assert.Equal(1, bitmap.GetFrameCount(new FrameDimension(new Guid("0F1E2D3C-4B5A-6978-8796-A5B4C3D2E1F0"))));
	}

	[Fact]
	public void DecodedImageThrowsForADimensionItDoesNotHave()
	{
		// Current 4.2 behaviour (GDI+ parity per review): a decoded image only answers for its own dimension.
		using Image tiff = LoadTiff();
		Assert.Throws<ExternalException>(() => tiff.GetFrameCount(FrameDimension.Resolution));
		Assert.Throws<ExternalException>(() => tiff.GetFrameCount(FrameDimension.Time));

		using MemoryStream png = new();
		using (Bitmap bitmap = new(3, 3))
		{
			bitmap.Save(png, ImageFormat.Png);
		}

		png.Position = 0;
		using Image decoded = Image.FromStream(png);
		Assert.Equal(1, decoded.GetFrameCount(FrameDimension.Page));
		Assert.Throws<ExternalException>(() => decoded.GetFrameCount(FrameDimension.Resolution));
	}

	[Fact]
	public void SelectActiveFrameOfATiffIgnoresTheDimension()
	{
		using Image tiff = LoadTiff();
		var bitmap = (Bitmap)tiff;
		for (int i = PageColors.Length - 1; i >= 0; i--)
		{
			Assert.Equal(0, tiff.SelectActiveFrame(FrameDimension.Time, i));
			Assert.Equal(PageColors[i].ToArgb(), bitmap.GetPixel(1, 1).ToArgb());
		}

		// Page and Time select the same pages.
		tiff.SelectActiveFrame(FrameDimension.Time, 2);
		int time = bitmap.GetPixel(0, 0).ToArgb();
		tiff.SelectActiveFrame(FrameDimension.Page, 2);
		Assert.Equal(time, bitmap.GetPixel(0, 0).ToArgb());

		Assert.Throws<ExternalException>(() => tiff.SelectActiveFrame(FrameDimension.Time, PageColors.Length));
	}

	/// <summary>Writes a three-page TIFF (Save with MultiFrame, SaveAdd, Flush) and loads it.</summary>
	private static Image LoadTiff()
	{
		ImageCodecInfo codec = Array.Find(ImageCodecInfo.GetImageEncoders(), c => c.FormatID == ImageFormat.Tiff.Guid)!;
		Bitmap[] pages = Array.ConvertAll(PageColors, color =>
		{
			Bitmap page = new(6, 5, PixelFormat.Format24bppRgb);
			using Graphics g = Graphics.FromImage(page);
			g.Clear(color);
			return page;
		});

		MemoryStream stream = new();
		try
		{
			using EncoderParameters parameters = new(1);
			parameters.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.MultiFrame);
			pages[0].Save(stream, codec, parameters);
			parameters.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.FrameDimensionPage);
			for (int i = 1; i < pages.Length; i++)
			{
				pages[0].SaveAdd(pages[i], parameters);
			}

			parameters.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.Flush);
			pages[0].SaveAdd(parameters);
		}
		finally
		{
			foreach (Bitmap page in pages)
			{
				page.Dispose();
			}
		}

		stream.Position = 0;
		return Image.FromStream(stream);
	}
}
