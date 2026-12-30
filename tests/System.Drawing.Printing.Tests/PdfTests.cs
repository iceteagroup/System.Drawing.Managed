// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Printing.Tests;

/// <summary><see cref="PdfPrintController"/>: structure, pages, page sizes and decoded pixels.</summary>
public class PdfTests
{
	[Fact]
	public void Pdf_HasOnePageOfThePageSizePerPrintedPage_WithExactPixels()
	{
		using PrintDocument document = TestUtil.CreateDocument(3);
		using MemoryStream stream = new();
		CapturingPdf pdf = new(stream) { Dpi = 100 };
		document.PrintController = pdf;
		document.Print();

		Assert.Equal(3, pdf.PageCount);
		PdfReader reader = new(stream.ToArray());
		Assert.Contains("/Title (Test document)", reader.Info);
		Assert.Contains("/Producer (System.Drawing.Managed)", reader.Info);
		Assert.Equal(3, reader.Pages.Count);
		for (int i = 0; i < 3; i++)
		{
			PdfReader.Page page = reader.Pages[i];
			Assert.Equal((612D, 792D), (page.Width, page.Height));
			Assert.Equal((850, 1100), (page.ImageWidth, page.ImageHeight));
			Assert.Equal("DeviceRGB", page.ColorSpace);
			Assert.Equal("q\n612 0 0 792 0 0 cm\n/Im0 Do\nQ\n", page.Content);

			// The decoded samples are exactly the pixels of the page bitmap.
			byte[] samples = page.DecodeSamples();
			int[] expected = pdf.Pages[i];
			for (int p = 0; p < expected.Length; p++)
			{
				Color c = Color.FromArgb(expected[p]);
				Assert.True(samples[p * 3] == c.R && samples[(p * 3) + 1] == c.G && samples[(p * 3) + 2] == c.B, $"page {i} pixel {p}");
			}

			// The red rectangle at the 1-inch margins, 2 x 1 inches: 100..299 x 100..199 at 100 dpi.
			Assert.Equal(Color.Red.ToArgb(), PdfReader.Page.Pixel(samples, 850, 100, 100).ToArgb());
			Assert.Equal(Color.Red.ToArgb(), PdfReader.Page.Pixel(samples, 850, 299, 199).ToArgb());
			Assert.Equal(Color.White.ToArgb(), PdfReader.Page.Pixel(samples, 850, 99, 150).ToArgb());
			Assert.Equal(Color.White.ToArgb(), PdfReader.Page.Pixel(samples, 850, 300, 150).ToArgb());
		}

		// Different pages have different text.
		Assert.NotEqual(reader.Pages[0].ImageData, reader.Pages[1].ImageData);
	}

	[Fact]
	public void Pdf_PageSizesFollowQueryPageSettings_AndGrayPagesAreGray()
	{
		using PrintDocument document = new();
		int index = 0;
		document.QueryPageSettings += (_, e) =>
		{
			if (index == 1)
			{
				e.PageSettings.PaperSize = new PrinterSettings().PaperSizes.Cast<PaperSize>().Single(p => p.Kind == PaperKind.A4);
				e.PageSettings.Landscape = true;
				e.PageSettings.Color = false;
			}
		};
		document.PrintPage += (_, e) =>
		{
			e.Graphics!.FillRectangle(Brushes.Red, 0, 0, 100, 100);
			e.HasMorePages = ++index < 2;
		};
		using MemoryStream stream = new();
		document.PrintController = new PdfPrintController(stream) { Dpi = 50 };
		document.Print();

		PdfReader reader = new(stream.ToArray());
		Assert.Equal(2, reader.Pages.Count);
		Assert.Equal((612D, 792D), (reader.Pages[0].Width, reader.Pages[0].Height));
		Assert.Equal((841.68, 595.44), (reader.Pages[1].Width, reader.Pages[1].Height));
		Assert.Equal((585, 414), (reader.Pages[1].ImageWidth, reader.Pages[1].ImageHeight));
		Assert.Equal("DeviceGray", reader.Pages[1].ColorSpace);
		byte[] gray = reader.Pages[1].DecodeSamples();
		Assert.Equal(76, gray[0]); // BT.601 luma of red: 0.299 * 255.
		Assert.Equal(255, gray[(100 * 585) + 100]);
	}

	[Fact]
	public void Pdf_Jpeg()
	{
		using PrintDocument document = TestUtil.CreateDocument(1);
		using MemoryStream stream = new();
		document.PrintController = new PdfPrintController(stream) { Dpi = 72, ImageCompression = PdfImageCompression.Jpeg, JpegQuality = 80 };
		document.Print();
		PdfReader.Page page = Assert.Single(new PdfReader(stream.ToArray()).Pages);
		Assert.Equal("DCTDecode", page.Filter);
		Assert.Equal(0xFF, page.ImageData[0]);
		Assert.Equal(0xD8, page.ImageData[1]);
		using Bitmap decoded = new(new MemoryStream(page.ImageData));
		Assert.Equal((612, 792), (decoded.Width, decoded.Height));
		Color red = decoded.GetPixel(72 + 50, 72 + 30);
		Assert.True(red.R > 200 && red.G < 60 && red.B < 60, red.ToString());
	}

	[Fact]
	public void Pdf_IsDeterministic_AndWritesToFilesAndUnseekableStreams()
	{
		byte[] Print(Func<PdfPrintController> create)
		{
			using PrintDocument document = TestUtil.CreateDocument(2);
			document.PrintController = create();
			document.Print();
			return [];
		}

		using MemoryStream first = new(), second = new();
		Print(() => new PdfPrintController(first) { Dpi = 40 });
		Print(() => new PdfPrintController(new UnseekableStream(second)) { Dpi = 40 });
		Assert.Equal(first.ToArray(), second.ToArray());

		string path = Path.Combine(Path.GetTempPath(), "sdm-printing-" + Guid.NewGuid().ToString("N") + ".pdf");
		try
		{
			Print(() => new PdfPrintController(path) { Dpi = 40 });
			Assert.Equal(first.ToArray(), File.ReadAllBytes(path));
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void Pdf_StreamOwnershipAndReuse()
	{
		using MemoryStream stream = new();
		PdfPrintController pdf = new(stream, leaveOpen: false) { Dpi = 20 };
		using PrintDocument document = TestUtil.CreateDocument(1);
		document.PrintController = pdf;
		document.Print();
		Assert.False(stream.CanWrite);
		Assert.Throws<ObjectDisposedException>(document.Print);

		// Left open (the default): each print appends a complete PDF.
		using MemoryStream open = new();
		document.PrintController = new PdfPrintController(open) { Dpi = 20 };
		document.Print();
		long one = open.Length;
		document.Print();
		Assert.Equal(2 * one, open.Length);
	}

	[Fact]
	public void Pdf_Validation_AndCancel()
	{
		Assert.Throws<ArgumentNullException>(() => new PdfPrintController((Stream)null!));
		Assert.Throws<ArgumentNullException>(() => new PdfPrintController((string)null!));
		Assert.Throws<ArgumentException>(() => new PdfPrintController(string.Empty));
		Assert.Throws<ArgumentException>(() => new PdfPrintController(new MemoryStream(new byte[1], writable: false)));
		PdfPrintController pdf = new(new MemoryStream());
		Assert.Equal(300F, pdf.Dpi);
		Assert.Equal(PdfImageCompression.Deflate, pdf.ImageCompression);
		Assert.Equal(90, pdf.JpegQuality);
		Assert.False(pdf.UseAntiAlias);
		Assert.False(pdf.IsPreview);
		Assert.Throws<ArgumentOutOfRangeException>(() => pdf.Dpi = 0);
		Assert.Throws<ArgumentOutOfRangeException>(() => pdf.Dpi = 2401);
		Assert.Throws<ArgumentOutOfRangeException>(() => pdf.Dpi = float.NaN);
		Assert.Throws<ArgumentOutOfRangeException>(() => pdf.JpegQuality = 101);
		Assert.Throws<ArgumentOutOfRangeException>(() => pdf.ImageCompression = (PdfImageCompression)2);

		// A canceled print still writes a valid PDF with the pages printed until then.
		using MemoryStream stream = new();
		using PrintDocument document = new();
		int pages = 0;
		document.PrintPage += (_, e) =>
		{
			e.HasMorePages = true;
			e.Cancel = ++pages == 2;
		};
		document.PrintController = new PdfPrintController(stream) { Dpi = 20 };
		document.Print();
		Assert.Equal(2, new PdfReader(stream.ToArray()).Pages.Count);
	}

	[Fact]
	public void Pdf_LargePagesAreStoredAtALowerResolution()
	{
		using PrintDocument document = new();
		document.DefaultPageSettings.PaperSize = new PaperSize("Banner", 10000, 10000);
		Size? size = null;
		document.PrintPage += (_, _) => { };
		using MemoryStream stream = new();
		document.PrintController = new CapturingPdf(stream) { Dpi = 300, OnPage = b => size = b.Size };
		document.Print();
		Assert.True((long)size!.Value.Width * size.Value.Height <= 1L << 26);
		Assert.Equal(size.Value.Width, new PdfReader(stream.ToArray()).Pages[0].ImageWidth);
	}

	[SkippableFact]
	public void Pdf_OpensInPoppler_AndRasterizesToTheSamePixels()
	{
		// pdftoppm (poppler) is used when installed; the structure is checked by PdfReader in any case.
		if (!ToolExists("pdftoppm"))
		{
			throw new SkipException("pdftoppm (poppler) is not installed.");
		}

		using PrintDocument document = TestUtil.CreateDocument(2);
		string dir = Path.Combine(Path.GetTempPath(), "sdm-printing-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(dir);
		try
		{
			string pdfPath = Path.Combine(dir, "doc.pdf");
			CapturingPdf pdf = new(pdfPath) { Dpi = 72 };
			document.PrintController = pdf;
			document.Print();

			Run("pdfinfo", $"\"{pdfPath}\"", out string info);
			Assert.Matches(@"Pages:\s+2\n", info);
			Assert.Contains("612 x 792 pts", info);
			Assert.DoesNotContain("Error", info, StringComparison.OrdinalIgnoreCase);
			Run("pdftoppm", $"-r 72 -png \"{pdfPath}\" \"{Path.Combine(dir, "page")}\"", out string errors);
			Assert.Equal(string.Empty, errors);
			string[] pngs = Directory.GetFiles(dir, "page*.png").Order(StringComparer.Ordinal).ToArray();
			Assert.Equal(2, pngs.Length);
			for (int i = 0; i < 2; i++)
			{
				using Bitmap raster = new(pngs[i]);
				Assert.Equal((612, 792), (raster.Width, raster.Height));
				int[] actual = TestUtil.Pixels(raster);
				int[] expected = pdf.Pages[i];

				// Poppler resamples the image even at 1:1 and blends the pixels of sharp edges with their neighbours: a
				// pixel matches when each channel is within the range of the expected 3 x 3 neighbourhood (and exact
				// away from edges).
				int different = 0, exact = 0;
				for (int y = 0; y < 792; y++)
				{
					for (int x = 0; x < 612; x++)
					{
						Color a = Color.FromArgb(actual[(y * 612) + x]);
						int minR = 255, minG = 255, minB = 255, maxR = 0, maxG = 0, maxB = 0;
						for (int dy = -1; dy <= 1; dy++)
						{
							for (int dx = -1; dx <= 1; dx++)
							{
								int nx = Math.Clamp(x + dx, 0, 611), ny = Math.Clamp(y + dy, 0, 791);
								Color e = Color.FromArgb(expected[(ny * 612) + nx]);
								(minR, minG, minB) = (Math.Min(minR, e.R), Math.Min(minG, e.G), Math.Min(minB, e.B));
								(maxR, maxG, maxB) = (Math.Max(maxR, e.R), Math.Max(maxG, e.G), Math.Max(maxB, e.B));
							}
						}

						if (a.R < minR - 2 || a.R > maxR + 2 || a.G < minG - 2 || a.G > maxG + 2 || a.B < minB - 2 || a.B > maxB + 2)
						{
							different++;
						}

						exact += a.ToArgb() == expected[(y * 612) + x] ? 1 : 0;
					}
				}

				Assert.True(exact > 612 * 792 * 0.98, $"{exact} exact pixels");
				Assert.Equal(0, different);
			}
		}
		finally
		{
			Directory.Delete(dir, true);
		}
	}

	private static bool ToolExists(string name)
	{
		try
		{
			Run(name, "-v", out _);
			return true;
		}
		catch (System.ComponentModel.Win32Exception)
		{
			return false;
		}
	}

	private static void Run(string tool, string arguments, out string output)
	{
		using Process process = Process.Start(new ProcessStartInfo(tool, arguments)
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
		})!;
		output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
		process.WaitForExit();
	}

	/// <summary>A PDF controller that keeps the pixels of each page (a subclass, through the page hook).</summary>
	/// <summary>
	/// A <see cref="PdfPrintController"/> that does not ask for the page bitmaps records each page and rasterizes it in
	/// bands of bounded memory: the samples are exactly those of the page drawn on one bitmap (a subclass that overrides
	/// OnPageCompleted gets the whole bitmap, drawn directly). At 300 dpi a Letter page is three bands of 16 MB.
	/// </summary>
	[Theory]
	[InlineData(true, false)]
	[InlineData(false, false)]
	[InlineData(true, true)]
	public void Pdf_BandedPages_HaveThePixelsOfTheWholePage(bool color, bool antiAlias)
	{
		static PrintDocument Document(bool color)
		{
			PrintDocument document = new() { DocumentName = "Bands", OriginAtMargins = true };
			document.DefaultPageSettings.Color = color;
			int page = 0;
			document.PrintPage += (_, e) =>
			{
				Graphics g = e.Graphics!;
				TestUtil.Draw(g, page, e.MarginBounds);
				using (Drawing2D.HatchBrush hatch = new(Drawing2D.HatchStyle.LargeConfetti, Color.DarkOrange, Color.LightBlue))
				{
					g.FillEllipse(hatch, 10.5F, 300.25F, 400, 520);
				}

				using (Drawing2D.LinearGradientBrush gradient = new(new PointF(0, 0), new PointF(0, 900), Color.Navy, Color.Gold))
				{
					g.FillRectangle(gradient, 450, 0, 150, 900);
				}

				using Font font = new("Arial", 18);
				g.DrawString("Banded pages " + page, font, Brushes.DarkGreen, 20, 850);
				page++;
				e.HasMorePages = page < 2;
			};
			return document;
		}

		using MemoryStream banded = new(), whole = new();
		using (PrintDocument document = Document(color))
		{
			document.PrintController = new PdfPrintController(banded) { Dpi = 300, UseAntiAlias = antiAlias };
			document.Print();
		}

		using (PrintDocument document = Document(color))
		{
			document.PrintController = new CapturingPdf(whole) { Dpi = 300, UseAntiAlias = antiAlias };
			document.Print();
		}

		PdfReader a = new(banded.ToArray()), b = new(whole.ToArray());
		Assert.Equal(2, a.Pages.Count);
		Assert.Equal(b.Pages.Count, a.Pages.Count);
		for (int i = 0; i < a.Pages.Count; i++)
		{
			Assert.Equal((2550, 3300), (a.Pages[i].ImageWidth, a.Pages[i].ImageHeight));
			Assert.Equal(b.Pages[i].ColorSpace, a.Pages[i].ColorSpace);
			Assert.Equal(b.Pages[i].Content, a.Pages[i].Content);
			Assert.True(b.Pages[i].DecodeSamples().AsSpan().SequenceEqual(a.Pages[i].DecodeSamples()), $"page {i}");
		}
	}

	private sealed class CapturingPdf : PdfPrintController
	{
		public CapturingPdf(Stream stream)
			: base(stream)
		{
		}

		public CapturingPdf(string path)
			: base(path)
		{
		}

		public List<int[]> Pages { get; } = [];

		public Action<Bitmap>? OnPage { get; set; }

		protected override void OnPageCompleted(Bitmap page, PageSettings pageSettings)
		{
			this.Pages.Add(TestUtil.Pixels(page));
			this.OnPage?.Invoke(page);
		}
	}

	private sealed class UnseekableStream(Stream inner) : Stream
	{
		public override bool CanRead => false;

		public override bool CanSeek => false;

		public override bool CanWrite => true;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override void Flush() => inner.Flush();

		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
	}
}
