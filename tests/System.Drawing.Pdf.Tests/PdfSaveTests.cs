// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Text;
using Encoder = System.Drawing.Imaging.Encoder;
using Xunit;

namespace System.Drawing.Pdf.Tests;

/// <summary>Saving images as PDF (phase 1 of docs/pdf/PLAN.md: raster pages).</summary>
public sealed class PdfSaveTests
{
	[Fact]
	public void FormatAndEncoder()
	{
		Assert.Equal("Pdf", ImageFormat.Pdf.ToString());
		Assert.Equal(new Guid("a5c1d5f0-7c4b-4e2e-9b8f-5d0f2c3e4a71"), ImageFormat.Pdf.Guid);

		ImageCodecInfo? pdf = ImageCodecInfo.GetEncoder(ImageFormat.Pdf);
		Assert.NotNull(pdf);
		Assert.Equal(ImageFormat.Pdf.Guid, pdf.FormatID);
		Assert.Equal("application/pdf", pdf.MimeType);
		Assert.Equal("*.PDF", pdf.FilenameExtension);
		Assert.True(pdf.Flags.HasFlag(ImageCodecFlags.Encoder));
		Assert.False(pdf.Flags.HasFlag(ImageCodecFlags.Decoder));

		// The GDI+ lists are unchanged.
		Assert.DoesNotContain(ImageCodecInfo.GetImageEncoders(), c => c.FormatID == ImageFormat.Pdf.Guid);
		Assert.DoesNotContain(ImageCodecInfo.GetImageDecoders(), c => c.FormatID == ImageFormat.Pdf.Guid);
		Assert.Equal(ImageFormat.Png.Guid, ImageCodecInfo.GetEncoder(ImageFormat.Png)!.FormatID);
		Assert.Contains(ImageFormat.Pdf, new ImageFormatConverter().GetStandardValues()!.Cast<ImageFormat>());
	}

	[Fact]
	public void RgbBitmapIsOnePageAt96Dpi()
	{
		using Bitmap bitmap = new(40, 20, PixelFormat.Format24bppRgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.FromArgb(10, 20, 30));
			g.FillRectangle(Brushes.Red, 0, 0, 10, 10);
		}

		PdfFileReader pdf = PdfFileReader.FromImage(bitmap);
		PdfFileReader.Page page = Assert.Single(pdf.Pages);
		Assert.Equal(30, page.Width);
		Assert.Equal(15, page.Height);
		Assert.Equal("q\n30 0 0 15 0 0 cm\n/Im0 Do\nQ\n", page.Content);
		Assert.Equal("FlateDecode", page.Image.Filter);
		Assert.Equal("/DeviceRGB", page.Image.ColorSpace);
		Assert.Equal(40, page.Image.Width);
		Assert.Equal(20, page.Image.Height);
		Assert.Null(page.Image.SoftMask);
		Assert.Equal(Color.FromArgb(255, 0, 0).ToArgb(), page.Image.Pixel(2, 2).ToArgb());
		Assert.Equal(Color.FromArgb(10, 20, 30).ToArgb(), page.Image.Pixel(39, 19).ToArgb());
		Assert.Contains("/Producer (System.Drawing.Managed)", pdf.Info);
	}

	[Fact]
	public void ResolutionSizesThePage()
	{
		using Bitmap bitmap = new(300, 150, PixelFormat.Format24bppRgb);
		bitmap.SetResolution(300, 150);
		PdfFileReader.Page page = Assert.Single(PdfFileReader.FromImage(bitmap).Pages);
		Assert.Equal(72, page.Width);
		Assert.Equal(72, page.Height);
	}

	[Fact]
	public void AlphaIsASoftMask()
	{
		using Bitmap bitmap = new(8, 4, PixelFormat.Format32bppArgb);
		bitmap.SetPixel(0, 0, Color.FromArgb(128, 0, 0, 255));
		bitmap.SetPixel(1, 0, Color.FromArgb(255, 0, 255, 0));

		PdfFileReader.ImageXObject image = Assert.Single(PdfFileReader.FromImage(bitmap).Pages).Image;
		Assert.Equal("/DeviceRGB", image.ColorSpace);
		Assert.NotNull(image.SoftMask);
		Assert.Equal("/DeviceGray", image.SoftMask.ColorSpace);
		Assert.Equal(128, image.SoftMask.Samples[0]);
		Assert.Equal(255, image.SoftMask.Samples[1]);
		Assert.Equal(0, image.SoftMask.Samples[2]);
		Assert.Equal(Color.FromArgb(0, 0, 255).ToArgb(), image.Pixel(0, 0).ToArgb());
	}

	[Fact]
	public void GrayPixelsAreDeviceGray()
	{
		using Bitmap bitmap = new(4, 4, PixelFormat.Format24bppRgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.FromArgb(100, 100, 100));
		}

		PdfFileReader.ImageXObject image = Assert.Single(PdfFileReader.FromImage(bitmap).Pages).Image;
		Assert.Equal("/DeviceGray", image.ColorSpace);
		Assert.Equal(16, image.Samples.Length);
		Assert.All(image.Samples, s => Assert.Equal(100, s));
	}

	[Fact]
	public void BlackAndWhiteIsOneBitGray()
	{
		using Bitmap bitmap = new(10, 2, PixelFormat.Format1bppIndexed);
		ColorPalette palette = bitmap.Palette;
		Assert.Equal(Color.Black.ToArgb(), palette.Entries[0].ToArgb());
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, 10, 2), ImageLockMode.WriteOnly, PixelFormat.Format1bppIndexed);
		try
		{
			// Row 0: pixels 0 and 9 white.
			System.Runtime.InteropServices.Marshal.WriteByte(data.Scan0, 0x80);
			System.Runtime.InteropServices.Marshal.WriteByte(data.Scan0 + 1, 0x40);
		}
		finally
		{
			bitmap.UnlockBits(data);
		}

		PdfFileReader.ImageXObject image = Assert.Single(PdfFileReader.FromImage(bitmap).Pages).Image;
		Assert.Equal("/DeviceGray", image.ColorSpace);
		Assert.Equal(1, image.BitsPerComponent);
		Assert.DoesNotContain("/Decode", image.Dictionary);
		Assert.Equal(4, image.Samples.Length);
		Assert.Equal(0x80, image.Samples[0]);
		Assert.Equal(0x40, image.Samples[1] & 0xC0);
	}

	[Fact]
	public void IndexedImageKeepsItsPalette()
	{
		using Bitmap bitmap = new(3, 1, PixelFormat.Format8bppIndexed);
		ColorPalette palette = bitmap.Palette;
		palette.Entries[0] = Color.FromArgb(255, 1, 2, 3);
		palette.Entries[1] = Color.FromArgb(0, 4, 5, 6);
		bitmap.Palette = palette;
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, 3, 1), ImageLockMode.WriteOnly, PixelFormat.Format8bppIndexed);
		try
		{
			System.Runtime.InteropServices.Marshal.Copy(new byte[] { 0, 1, 0 }, 0, data.Scan0, 3);
		}
		finally
		{
			bitmap.UnlockBits(data);
		}

		PdfFileReader.ImageXObject image = Assert.Single(PdfFileReader.FromImage(bitmap).Pages).Image;
		Assert.StartsWith("[/Indexed /DeviceRGB 255 <010203040506", image.ColorSpace);
		Assert.Equal(8, image.BitsPerComponent);
		Assert.Equal(new byte[] { 0, 1, 0 }, image.Samples);
		Assert.NotNull(image.SoftMask);
		Assert.Equal(new byte[] { 255, 0, 255 }, image.SoftMask.Samples);
	}

	[Fact]
	public void UndecodedJpegIsEmbeddedAsItIs()
	{
		byte[] jpeg;
		using (Bitmap bitmap = new(16, 8, PixelFormat.Format24bppRgb))
		{
			using (Graphics g = Graphics.FromImage(bitmap))
			{
				g.Clear(Color.Orange);
			}

			bitmap.SetResolution(144, 144);
			using MemoryStream stream = new();
			bitmap.Save(stream, ImageFormat.Jpeg);
			jpeg = stream.ToArray();
		}

		using Image image = Image.FromStream(new MemoryStream(jpeg));
		PdfFileReader.Page page = Assert.Single(PdfFileReader.FromImage(image).Pages);
		Assert.Equal("DCTDecode", page.Image.Filter);
		Assert.Equal("/DeviceRGB", page.Image.ColorSpace);
		Assert.Equal(jpeg, page.Image.RawData);
		Assert.Equal(8, page.Width);
		Assert.Equal(4, page.Height);
	}

	[Fact]
	public void DecodedJpegIsWrittenAsItsPixels()
	{
		byte[] jpeg;
		using (Bitmap bitmap = new(16, 8, PixelFormat.Format24bppRgb))
		{
			using MemoryStream stream = new();
			bitmap.Save(stream, ImageFormat.Jpeg);
			jpeg = stream.ToArray();
		}

		using Bitmap image = (Bitmap)Image.FromStream(new MemoryStream(jpeg));
		image.SetPixel(0, 0, Color.Red);
		PdfFileReader.ImageXObject pdf = Assert.Single(PdfFileReader.FromImage(image).Pages).Image;
		Assert.Equal("FlateDecode", pdf.Filter);
		Assert.Equal(Color.Red.ToArgb(), pdf.Pixel(0, 0).ToArgb());
	}

	[Fact]
	public void QualityWritesJpegPages()
	{
		using Bitmap bitmap = new(16, 16, PixelFormat.Format24bppRgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.Blue);
		}

		using EncoderParameters parameters = new(1);
		parameters.Param[0] = new EncoderParameter(Encoder.Quality, 80L);
		using MemoryStream stream = new();
		bitmap.Save(stream, ImageCodecInfo.GetEncoder(ImageFormat.Pdf)!, parameters);
		PdfFileReader.ImageXObject image = Assert.Single(new PdfFileReader(stream.ToArray()).Pages).Image;
		Assert.Equal("DCTDecode", image.Filter);
		Assert.Equal(0xFF, image.RawData[0]);
		Assert.Equal(0xD8, image.RawData[1]);
	}

	[Fact]
	public void CompressionNoneLeavesStreamsUncompressed()
	{
		using Bitmap bitmap = new(2, 2, PixelFormat.Format24bppRgb);
		using EncoderParameters parameters = new(1);
		parameters.Param[0] = new EncoderParameter(Encoder.Compression, (long)EncoderValue.CompressionNone);
		using MemoryStream stream = new();
		bitmap.Save(stream, ImageCodecInfo.GetEncoder(ImageFormat.Pdf)!, parameters);
		Assert.DoesNotContain("/FlateDecode", Encoding.Latin1.GetString(stream.ToArray()));
		Assert.Single(new PdfFileReader(stream.ToArray()).Pages);
	}

	[Fact]
	public void MultiPageTiffWritesEveryPage()
	{
		byte[] tiff = MakeTiff(new Size(10, 10), new Size(20, 30), new Size(5, 5));
		using Image image = Image.FromStream(new MemoryStream(tiff));
		Assert.Equal(3, image.GetFrameCount(FrameDimension.Page));
		image.SelectActiveFrame(FrameDimension.Page, 1);

		PdfFileReader pdf = PdfFileReader.FromImage(image);
		Assert.Equal(3, pdf.Pages.Count);
		Assert.Equal(new[] { 10, 20, 5 }, pdf.Pages.Select(p => p.Image.Width));
		Assert.Equal(new[] { 10, 30, 5 }, pdf.Pages.Select(p => p.Image.Height));
		Assert.Equal(Color.FromArgb(0, 128, 0).ToArgb(), pdf.Pages[1].Image.Pixel(0, 0).ToArgb());

		// The active frame is still the one selected.
		Assert.Equal(20, image.Width);
	}

	[Fact]
	public void SaveAddWritesOnePagePerImage()
	{
		using Bitmap first = new(10, 10, PixelFormat.Format24bppRgb);
		using Bitmap second = new(20, 10, PixelFormat.Format32bppArgb);
		using Bitmap third = new(30, 10, PixelFormat.Format8bppIndexed);
		ImageCodecInfo codec = ImageCodecInfo.GetEncoder(ImageFormat.Pdf)!;
		using MemoryStream stream = new();
		using (EncoderParameters start = new(1))
		{
			start.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.MultiFrame);
			first.Save(stream, codec, start);
		}

		Assert.Equal(0, stream.Length);
		using (EncoderParameters page = new(1))
		{
			page.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.FrameDimensionPage);
			first.SaveAdd(second, page);
			first.SaveAdd(third, page);
		}

		using (EncoderParameters flush = new(1))
		{
			flush.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.Flush);
			first.SaveAdd(flush);
		}

		PdfFileReader pdf = new(stream.ToArray());
		Assert.Equal(new[] { 10, 20, 30 }, pdf.Pages.Select(p => p.Image.Width));
		Assert.Equal(new[] { 7.5, 15, 22.5 }, pdf.Pages.Select(p => p.Width));
	}

	[Fact]
	public void SaveToFile()
	{
		string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".pdf");
		try
		{
			using Bitmap bitmap = new(4, 4);
			bitmap.Save(path, ImageFormat.Pdf);
			Assert.Single(new PdfFileReader(File.ReadAllBytes(path)).Pages);
		}
		finally
		{
			File.Delete(path);
		}
	}

	private static byte[] MakeTiff(params Size[] sizes)
	{
		Color[] colors = [Color.FromArgb(255, 0, 0), Color.FromArgb(0, 128, 0), Color.FromArgb(0, 0, 255)];
		List<Bitmap> pages = sizes.Select((s, i) =>
		{
			Bitmap b = new(s.Width, s.Height, PixelFormat.Format24bppRgb);
			using Graphics g = Graphics.FromImage(b);
			g.Clear(colors[i % colors.Length]);
			return b;
		}).ToList();
		try
		{
			ImageCodecInfo tiff = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Tiff.Guid);
			using MemoryStream stream = new();
			using (EncoderParameters start = new(1))
			{
				start.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.MultiFrame);
				pages[0].Save(stream, tiff, start);
			}

			using EncoderParameters add = new(1);
			add.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.FrameDimensionPage);
			for (int i = 1; i < pages.Count; i++)
			{
				pages[0].SaveAdd(pages[i], add);
			}

			using EncoderParameters flush = new(1);
			flush.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.Flush);
			pages[0].SaveAdd(flush);
			return stream.ToArray();
		}
		finally
		{
			pages.ForEach(p => p.Dispose());
		}
	}
}
