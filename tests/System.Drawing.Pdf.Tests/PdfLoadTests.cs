// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Pdf;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Encoder = System.Drawing.Imaging.Encoder;
using Xunit;

namespace System.Drawing.Pdf.Tests;

/// <summary>Loading PDF files as images (phase 3 of docs/pdf/PLAN.md). The files are written by SDM's own encoder.</summary>
public sealed class PdfLoadTests
{
	[Fact]
	public void PdfDataLoadsAsPdfImage()
	{
		using Image image = Image.FromStream(new MemoryStream(SavePdf(MakeBitmap(40, 20, Color.Red))));
		PdfImage pdf = Assert.IsType<PdfImage>(image);
		Assert.Equal(40, pdf.Width);
		Assert.Equal(20, pdf.Height);
		Assert.Equal(96F, pdf.HorizontalResolution);
		Assert.Equal(ImageFormat.Pdf, pdf.RawFormat);
		Assert.Equal(1, pdf.PageCount);
		Assert.Equal(1, pdf.GetFrameCount(FrameDimension.Page));
		Assert.True(((ImageFlags)pdf.Flags).HasFlag(ImageFlags.Scalable));

		using Bitmap pixels = new(pdf);
		Assert.Equal(Color.Red.ToArgb(), pixels.GetPixel(20, 10).ToArgb());
	}

	[Fact]
	public void PagesAreFrames()
	{
		byte[] data = SaveMultiPage(MakeBitmap(40, 20, Color.Red), MakeBitmap(30, 50, Color.Blue));
		using PdfImage pdf = new(new MemoryStream(data));
		Assert.Equal(2, pdf.GetFrameCount(FrameDimension.Page));
		Assert.Equal(new Size(40, 20), pdf.Size);
		using (Bitmap first = new(pdf))
		{
			Assert.Equal(Color.Red.ToArgb(), first.GetPixel(5, 5).ToArgb());
		}

		Assert.Equal(0, pdf.SelectActiveFrame(FrameDimension.Page, 1));
		Assert.Equal(new Size(30, 50), pdf.Size);
		using (Bitmap second = new(pdf))
		{
			Assert.Equal(new Size(30, 50), second.Size);
			Assert.Equal(Color.Blue.ToArgb(), second.GetPixel(5, 5).ToArgb());
		}

		using Image clone = (Image)pdf.Clone();
		Assert.Equal(new Size(30, 50), clone.Size);
	}

	[Fact]
	public void SavingAsPdfWritesTheOriginalBytes()
	{
		byte[] data = SavePdf(MakeBitmap(10, 10, Color.Green));
		using Image image = Image.FromStream(new MemoryStream(data));
		using MemoryStream saved = new();
		image.Save(saved, ImageFormat.Pdf);
		Assert.Equal(data, saved.ToArray());

		using MemoryStream raw = new();
		image.Save(raw);
		Assert.Equal(data, raw.ToArray());
	}

	[Fact]
	public void SavingAsPngWritesTheActivePage()
	{
		using Image image = Image.FromStream(new MemoryStream(SavePdf(MakeBitmap(12, 8, Color.Blue))));
		using MemoryStream png = new();
		image.Save(png, ImageFormat.Png);
		png.Position = 0;
		using Bitmap loaded = new(png);
		Assert.Equal(new Size(12, 8), loaded.Size);
		Assert.Equal(Color.Blue.ToArgb(), loaded.GetPixel(6, 4).ToArgb());
	}

	[Fact]
	public void BitmapFromPdfDataRendersTheFirstPage()
	{
		using Bitmap bitmap = new(new MemoryStream(SavePdf(MakeBitmap(16, 16, Color.Red))));
		Assert.Equal(new Size(16, 16), bitmap.Size);
		Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(8, 8).ToArgb());
	}

	[Fact]
	public void DrawImageRendersAtTheDestinationResolution()
	{
		// A vector page whose red rectangle ends halfway through pixel 10.
		MemoryStream stream = new();
		using (Metafile recording = new(stream, IntPtr.Zero, new Rectangle(0, 0, 20, 20), MetafileFrameUnit.Pixel, EmfType.EmfPlusDual))
		using (Graphics g = Graphics.FromImage(recording))
		{
			g.FillRectangle(Brushes.Red, 0, 0, 10.5F, 20);
		}

		stream.Position = 0;
		using Metafile metafile = new(stream);
		using Image pdf = Image.FromStream(new MemoryStream(SavePdf(metafile)));
		using Bitmap target = new(80, 80);
		using (Graphics g = Graphics.FromImage(target))
		{
			g.DrawImage(pdf, new Rectangle(0, 0, 80, 80));
		}

		// At 4x the edge is at x = 42: sharp, not the blur of a 96 dpi raster stretched.
		Assert.Equal(Color.Red.ToArgb(), target.GetPixel(40, 40).ToArgb());
		Assert.Equal(Color.White.ToArgb(), target.GetPixel(43, 40).ToArgb());
	}

	[Fact]
	public void DrawImageIntoAMetafileRecordsVectors()
	{
		using Image pdf = Image.FromStream(new MemoryStream(SavePdf(HalfPixelRectangle())));
		MemoryStream stream = new();
		using (Metafile recording = new(stream, IntPtr.Zero, new Rectangle(0, 0, 20, 20), MetafileFrameUnit.Pixel, EmfType.EmfPlusDual))
		using (Graphics g = Graphics.FromImage(recording))
		{
			g.DrawImage(pdf, new Rectangle(0, 0, 20, 20));
		}

		stream.Position = 0;
		using Metafile metafile = new(stream);
		using Bitmap target = new(160, 160);
		using (Graphics g = Graphics.FromImage(target))
		{
			g.Clear(Color.White);
			g.DrawImage(metafile, new Rectangle(0, 0, 160, 160));
		}

		// At 8x the edge is at x = 84: still sharp, so the metafile holds the rectangle, not a 96 dpi raster.
		Assert.Equal(Color.Red.ToArgb(), target.GetPixel(82, 80).ToArgb());
		Assert.Equal(Color.White.ToArgb(), target.GetPixel(86, 80).ToArgb());
	}

	[Fact]
	public void PdfImageSavedThroughTheEncoderHasVectorPages()
	{
		byte[] data = SaveMultiPage(HalfPixelRectangle(), HalfPixelRectangle());
		using Image pdf = Image.FromStream(new MemoryStream(data));
		ImageCodecInfo encoder = ImageCodecInfo.GetEncoder(ImageFormat.Pdf)!;
		using MemoryStream stream = new();
		using (EncoderParameters parameters = new(1))
		{
			parameters.Param[0] = new EncoderParameter(Encoder.Compression, (long)EncoderValue.CompressionNone);
			pdf.Save(stream, encoder, parameters);
		}

		PdfFileReader reader = new(stream.ToArray());
		Assert.Equal(2, reader.Pages.Count);
		foreach (PdfFileReader.Page page in reader.Pages)
		{
			Assert.Equal(15, page.Width);
			Assert.Empty(page.Images);
			Assert.Contains("1 0 0 rg\n", FormContent(reader, page, out _));
		}
	}

	[Fact]
	public void JpegImagesOfALoadedPdfAreEmbeddedAsTheyAre()
	{
		byte[] jpeg;
		using (Bitmap photo = new(24, 16, PixelFormat.Format24bppRgb))
		{
			using (Graphics g = Graphics.FromImage(photo))
			{
				using LinearGradientBrush brush = new(new Point(0, 0), new Point(24, 0), Color.Orange, Color.Teal);
				g.FillRectangle(brush, 0, 0, 24, 16);
			}

			using MemoryStream file = new();
			photo.Save(file, ImageFormat.Jpeg);
			jpeg = file.ToArray();
		}

		// A PDF page that shows the JPEG file, loaded and saved again through the encoder (vector pages).
		byte[] pdfData;
		using (Image photo = Image.FromStream(new MemoryStream(jpeg)))
		using (MemoryStream file = new())
		{
			photo.Save(file, ImageFormat.Pdf);
			pdfData = file.ToArray();
		}

		using Image pdf = Image.FromStream(new MemoryStream(pdfData));
		using MemoryStream stream = new();
		using (EncoderParameters parameters = new(1))
		{
			parameters.Param[0] = new EncoderParameter(Encoder.Compression, (long)EncoderValue.CompressionNone);
			pdf.Save(stream, ImageCodecInfo.GetEncoder(ImageFormat.Pdf)!, parameters);
		}

		Assert.NotEqual(pdfData, stream.ToArray());
		// The page is copied with its image as it is.
		PdfFileReader reader = new(stream.ToArray());
		FormContent(reader, Assert.Single(reader.Pages), out string resources);
		Match imageReference = Regex.Match(resources, @"/Im\d+ (\d+) 0 R");
		Assert.True(imageReference.Success, resources);
		PdfFileReader.ImageXObject image = new(reader, int.Parse(imageReference.Groups[1].Value, CultureInfo.InvariantCulture));
		Assert.Equal("DCTDecode", image.Filter);
		Assert.Equal(jpeg, image.RawData);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void SoftMasksOfALoadedPdfAreKeptInVectorPages(bool group)
	{
		// A red square under a luminosity soft mask that is white on the left half and black on the right half, painted
		// directly or as a transparency group.
		string paint = group ? "/Fm0 Do" : "1 0 0 rg 0 0 40 40 re f";
		byte[] data = BuildPdf(
			"<< /Type /Catalog /Pages 2 0 R >>",
			"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
			"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 40 40] /Contents 4 0 R /Resources << /ExtGState << /GS0 5 0 R >> /XObject << /Fm0 7 0 R >> >> >>",
			Stream("", "/GS0 gs " + paint),
			"<< /Type /ExtGState /SMask << /Type /Mask /S /Luminosity /G 6 0 R >> >>",
			Stream("/Type /XObject /Subtype /Form /BBox [0 0 40 40] /Group << /S /Transparency /CS /DeviceGray >>", "1 g 0 0 20 40 re f 0 g 20 0 20 40 re f"),
			Stream("/Type /XObject /Subtype /Form /BBox [0 0 40 40] /Group << /S /Transparency >>", "1 0 0 rg 0 0 40 40 re f"));

		using Image pdf = Image.FromStream(new MemoryStream(data));
		using MemoryStream stream = new();
		using (EncoderParameters parameters = new(1))
		{
			parameters.Param[0] = new EncoderParameter(Encoder.Compression, (long)EncoderValue.CompressionNone);
			pdf.Save(stream, ImageCodecInfo.GetEncoder(ImageFormat.Pdf)!, parameters);
		}

		// The page is copied with its soft mask; rendered again, the left half is red and the right half empty.
		PdfFileReader reader = new(stream.ToArray());
		FormContent(reader, Assert.Single(reader.Pages), out string resources);
		Assert.Contains("/SMask", reader.Dictionary(PdfFileReader.Reference(resources, "GS0")));
		stream.Position = 0;
		using Image saved = Image.FromStream(stream);
		using Bitmap pixels = new(saved);
		Color red = pixels.GetPixel(pixels.Width / 4, pixels.Height / 2);
		Color empty = pixels.GetPixel(pixels.Width * 3 / 4, pixels.Height / 2);
		Assert.True(red.R > 240 && red.G < 16 && red.A > 240, red.ToString());
		Assert.True(empty.A < 16 || (empty.R > 240 && empty.G > 240), empty.ToString());
	}

	[Fact]
	public void TextOfALoadedPdfStaysTextWithItsFonts()
	{
		byte[] data;
		using (Metafile metafile = RecordText())
		using (MemoryStream file = new())
		{
			metafile.Save(file, ImageFormat.Pdf);
			data = file.ToArray();
		}

		// The same page twice: one copy of the page and of its font.
		using Image first = Image.FromStream(new MemoryStream(data));
		using Image second = Image.FromStream(new MemoryStream(data));
		PdfFileReader reader = new(SaveMultiPage(first, second));
		Assert.Equal(2, reader.Pages.Count);
		string content = FormContent(reader, reader.Pages[0], out string resources);
		Assert.Contains("] TJ", content);
		Assert.Contains("/Font", resources);
		Assert.Empty(reader.Pages[0].Images);
	}

	[Fact]
	public void LayersAnnotationsBlendModesAndRotationOfALoadedPdfAreKept()
	{
		// A 40 x 60 page shown rotated (80 x 40 after rotation would be 60 x 40): a red multiply-blended rectangle, a blue
		// rectangle in a hidden layer, and an annotation whose appearance is a green square.
		byte[] data = BuildPdf(
			"<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [6 0 R] /D << /OFF [6 0 R] >> >> >>",
			"<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
			"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 40 60] /Rotate 90 /Contents 4 0 R /Annots [7 0 R] /Resources << /ExtGState << /GS1 5 0 R >> /Properties << /L1 6 0 R >> >> >>",
			Stream("", "/GS1 gs 1 0 0 rg 0 0 40 30 re f /OC /L1 BDC 0 0 1 rg 0 30 40 30 re f EMC"),
			"<< /Type /ExtGState /BM /Multiply >>",
			"<< /Type /OCG /Name (Hidden) >>",
			"<< /Type /Annot /Subtype /Square /Rect [10 40 30 50] /P 3 0 R /AP << /N 8 0 R >> >>",
			Stream("/Type /XObject /Subtype /Form /BBox [0 0 20 10]", "0 1 0 rg 0 0 20 10 re f"));

		using Image pdf = Image.FromStream(new MemoryStream(data));
		Assert.Equal(80, pdf.Width);
		using MemoryStream stream = new();
		using (EncoderParameters parameters = new(1))
		{
			parameters.Param[0] = new EncoderParameter(Encoder.Compression, (long)EncoderValue.CompressionNone);
			pdf.Save(stream, ImageCodecInfo.GetEncoder(ImageFormat.Pdf)!, parameters);
		}

		PdfFileReader reader = new(stream.ToArray());
		PdfFileReader.Page page = Assert.Single(reader.Pages);
		Assert.Equal(60, page.Width);
		Assert.Equal(40, page.Height);
		string content = FormContent(reader, page, out string resources);
		Assert.Contains("/SDMAnnot0 Do", content);
		Assert.Contains("/BM /Multiply", reader.Dictionary(PdfFileReader.Reference(resources, "GS1")));
		int layer = PdfFileReader.Reference(resources, "L1");
		Assert.Contains("/OFF [ " + layer.ToString(CultureInfo.InvariantCulture) + " 0 R ]", reader.Catalog);
		Assert.DoesNotContain("/Type /Page ", reader.Dictionary(layer));

		// Rendered again: red where the page shows it, the hidden layer white, the annotation green.
		stream.Position = 0;
		using Image saved = Image.FromStream(stream);
		using Bitmap pixels = new(saved);
		using Bitmap original = new(pdf);
		foreach (Point p in new[] { new Point(60, 25), new Point(20, 25), new Point(32, 13) })
		{
			Assert.Equal(original.GetPixel(p.X, p.Y), pixels.GetPixel(p.X, p.Y));
		}

		Color hidden = pixels.GetPixel(20, 40);
		Assert.True(hidden.B < 250 || hidden.R > 250, hidden.ToString());
	}

	private static Metafile RecordText()
	{
		MemoryStream stream = new();
		using (Metafile recording = new(stream, IntPtr.Zero, new Rectangle(0, 0, 200, 40), MetafileFrameUnit.Pixel, EmfType.EmfPlusDual))
		using (Graphics g = Graphics.FromImage(recording))
		using (Font font = new(FontFamily.GenericSansSerif, 12))
		{
			g.DrawString("Copied text", font, Brushes.Black, 2, 2);
		}

		stream.Position = 0;
		return new Metafile(stream);
	}

	/// <summary>The decoded content of the form XObject a page draws, and its resources.</summary>
	private static string FormContent(PdfFileReader reader, PdfFileReader.Page page, out string resources)
	{
		Match form = Regex.Match(page.Dictionary, @"/Fm\d+ (\d+) 0 R");
		Assert.True(form.Success, page.Dictionary);
		Assert.Contains(" Do\n", page.Content);
		byte[] content = reader.Stream(int.Parse(form.Groups[1].Value, CultureInfo.InvariantCulture), out string dictionary);
		Assert.Contains("/Subtype /Form", dictionary);
		int start = dictionary.IndexOf("/Resources <<", StringComparison.Ordinal) + 11;
		int depth = 0, end = start;
		for (; end < dictionary.Length - 1; end++)
		{
			if (dictionary[end] == '<' && dictionary[end + 1] == '<')
			{
				depth++;
				end++;
			}
			else if (dictionary[end] == '>' && dictionary[end + 1] == '>')
			{
				depth--;
				end++;
				if (depth == 0)
				{
					break;
				}
			}
		}

		resources = dictionary[start..(end + 1)];
		return Encoding.Latin1.GetString(content);
	}

	private static string Stream(string entries, string content) => "<< " + entries + " /Length " + content.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "\nendstream";

	private static byte[] BuildPdf(params string[] objects)
	{
		StringBuilder pdf = new("%PDF-1.7\n");
		List<int> offsets = [];
		for (int i = 0; i < objects.Length; i++)
		{
			offsets.Add(pdf.Length);
			pdf.Append(i + 1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n");
		}

		int xref = pdf.Length;
		pdf.Append("xref\n0 ").Append(objects.Length + 1).Append("\n0000000000 65535 f \n");
		foreach (int offset in offsets)
		{
			pdf.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
		}

		pdf.Append("trailer\n<< /Size ").Append(objects.Length + 1).Append(" /Root 1 0 R >>\nstartxref\n").Append(xref).Append("\n%%EOF\n");
		return Encoding.ASCII.GetBytes(pdf.ToString());
	}

	private static Metafile HalfPixelRectangle()
	{
		// A vector page whose red rectangle ends halfway through pixel 10.
		MemoryStream stream = new();
		using (Metafile recording = new(stream, IntPtr.Zero, new Rectangle(0, 0, 20, 20), MetafileFrameUnit.Pixel, EmfType.EmfPlusDual))
		using (Graphics g = Graphics.FromImage(recording))
		{
			g.FillRectangle(Brushes.Red, 0, 0, 10.5F, 20);
		}

		stream.Position = 0;
		return new Metafile(stream);
	}

	[Fact]
	public void InvalidPdfDataThrows()
	{
		Assert.Throws<ArgumentException>(() => Image.FromStream(new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.7\nnot a pdf"))));
	}

	private static Bitmap MakeBitmap(int width, int height, Color color)
	{
		Bitmap bitmap = new(width, height, PixelFormat.Format24bppRgb);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(color);
		return bitmap;
	}

	private static byte[] SavePdf(Image image)
	{
		using (image)
		{
			using MemoryStream stream = new();
			image.Save(stream, ImageFormat.Pdf);
			return stream.ToArray();
		}
	}

	private static byte[] SaveMultiPage(Image first, Image second)
	{
		using (first)
		using (second)
		{
			ImageCodecInfo pdf = ImageCodecInfo.GetEncoder(ImageFormat.Pdf)!;
			using MemoryStream stream = new();
			using (EncoderParameters start = new(1))
			{
				start.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.MultiFrame);
				first.Save(stream, pdf, start);
			}

			using (EncoderParameters add = new(1))
			{
				add.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.FrameDimensionPage);
				first.SaveAdd(second, add);
			}

			using (EncoderParameters flush = new(1))
			{
				flush.Param[0] = new EncoderParameter(Encoder.SaveFlag, (long)EncoderValue.Flush);
				first.SaveAdd(flush);
			}

			return stream.ToArray();
		}
	}
}
