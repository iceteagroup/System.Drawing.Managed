// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Printing.Tests;

/// <summary><see cref="PreviewPrintController"/>: page count, sizes and pixels of the recorded pages.</summary>
public class PreviewTests
{
	[Fact]
	public void Preview_RecordsOneMetafilePerPage_OfThePageSize()
	{
		using PrintDocument document = TestUtil.CreateDocument(3);
		PreviewPrintController preview = new();
		Assert.True(preview.IsPreview);
		Assert.False(preview.UseAntiAlias);
		document.PrintController = preview;
		document.Print();

		PreviewPageInfo[] pages = preview.GetPreviewPageInfo();
		Assert.Equal(3, pages.Length);
		foreach (PreviewPageInfo page in pages)
		{
			Metafile metafile = Assert.IsType<Metafile>(page.Image);
			Assert.Equal(new Size(850, 1100), page.PhysicalSize);

			// The page at 96 dpi.
			Assert.Equal((816, 1056), (metafile.Width, metafile.Height));
		}

		// GetPreviewPageInfo can be called again; a new print starts a new list.
		Assert.Equal(pages, preview.GetPreviewPageInfo());
		document.Print();
		Assert.Equal(3, preview.GetPreviewPageInfo().Length);
		Assert.NotSame(pages[0], preview.GetPreviewPageInfo()[0]);
	}

	[Fact]
	public void Preview_KeepsThePageWhoseHandlerThrew()
	{
		// System.Drawing.Common 8 on Windows ("sequence", throw-page1 and throw-page2): the page is in the preview.
		using PrintDocument document = new();
		int pages = 0;
		document.PrintPage += (_, e) =>
		{
			e.Graphics!.FillRectangle(Brushes.Red, 100, 100, 200, 100);
			e.HasMorePages = true;
			if (++pages == 2)
			{
				throw new InvalidOperationException("page 2");
			}
		};
		PreviewPrintController preview = new();
		document.PrintController = preview;
		Assert.Throws<InvalidOperationException>(document.Print);
		PreviewPageInfo[] info = preview.GetPreviewPageInfo();
		Assert.Equal(2, info.Length);
		using Bitmap second = TestUtil.Render(info[1].Image);
		Assert.Equal(Color.Red.ToArgb(), second.GetPixel(150, 150).ToArgb());
	}

	[Fact]
	public void Preview_PixelsAreInHundredthsOfAnInch()
	{
		using PrintDocument document = new();
		document.PrintPage += (_, e) =>
		{
			// 1 inch from the corner, 2 x 1 inches: 96 x 96 to 288 x 192 at 96 dpi.
			e.Graphics!.FillRectangle(Brushes.Red, 100, 100, 200, 100);
			Assert.Equal(GraphicsUnit.Display, e.Graphics.PageUnit);
		};
		PreviewPrintController preview = new();
		document.PrintController = preview;
		document.Print();

		using Bitmap page = TestUtil.Render(preview.GetPreviewPageInfo()[0].Image);
		Assert.Equal(Color.Red.ToArgb(), page.GetPixel(96, 96).ToArgb());
		Assert.Equal(Color.Red.ToArgb(), page.GetPixel(287, 191).ToArgb());
		Assert.Equal(Color.White.ToArgb(), page.GetPixel(95, 150).ToArgb());
		Assert.Equal(Color.White.ToArgb(), page.GetPixel(288, 150).ToArgb());
		Assert.Equal(Color.White.ToArgb(), page.GetPixel(150, 192).ToArgb());

		// Nothing else was drawn: the page is transparent outside the rectangle.
		using Bitmap raw = new(816, 1056, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(raw))
		{
			g.DrawImage(preview.GetPreviewPageInfo()[0].Image, 0, 0, 816, 1056);
		}

		Assert.Equal(0, raw.GetPixel(10, 10).A);
	}

	[Fact]
	public void Preview_LandscapeAndPageSizesFromQueryPageSettings()
	{
		using PrintDocument document = new();
		document.DefaultPageSettings.Landscape = true;
		int page = 0;
		document.QueryPageSettings += (_, e) =>
		{
			if (page == 1)
			{
				e.PageSettings.Landscape = false;
				e.PageSettings.PaperSize = new PrinterSettings().PaperSizes.Cast<PaperSize>().Single(p => p.Kind == PaperKind.A5);
			}
		};
		document.PrintPage += (_, e) =>
		{
			e.Graphics!.FillRectangle(Brushes.Blue, e.PageBounds);
			e.HasMorePages = ++page < 2;
		};
		PreviewPrintController preview = new();
		document.PrintController = preview;
		document.Print();

		PreviewPageInfo[] pages = preview.GetPreviewPageInfo();
		Assert.Equal(new Size(1100, 850), pages[0].PhysicalSize);
		Assert.Equal((1056, 816), (pages[0].Image.Width, pages[0].Image.Height));
		Assert.Equal(new Size(583, 827), pages[1].PhysicalSize);
		Assert.Equal((560, 794), (pages[1].Image.Width, pages[1].Image.Height));

		// The fill covers the whole page and is clipped to it.
		using Bitmap first = TestUtil.Render(pages[0].Image);
		Assert.Equal(Color.Blue.ToArgb(), first.GetPixel(0, 0).ToArgb());
		Assert.Equal(Color.Blue.ToArgb(), first.GetPixel(1055, 815).ToArgb());
	}

	[Fact]
	public void Preview_OriginAtMargins()
	{
		using PrintDocument document = new() { OriginAtMargins = true };
		document.DefaultPageSettings.Margins = new Margins(50, 50, 200, 50);
		document.PrintPage += (_, e) => e.Graphics!.FillRectangle(Brushes.Green, 0, 0, 100, 100);
		PreviewPrintController preview = new();
		document.PrintController = preview;
		document.Print();

		using Bitmap page = TestUtil.Render(preview.GetPreviewPageInfo()[0].Image);
		Assert.Equal(Color.Green.ToArgb(), page.GetPixel(48, 192).ToArgb());
		Assert.Equal(Color.Green.ToArgb(), page.GetPixel(48 + 95, 192 + 95).ToArgb());
		Assert.Equal(Color.White.ToArgb(), page.GetPixel(46, 200).ToArgb());
		Assert.Equal(Color.White.ToArgb(), page.GetPixel(60, 190).ToArgb());
	}

	[Fact]
	public void Preview_UseAntiAlias_SmoothsTheEdges()
	{
		int CountPartialPixels(bool antiAlias)
		{
			using PrintDocument document = new();
			document.PrintPage += (_, e) =>
			{
				Assert.Equal(antiAlias, e.Graphics!.SmoothingMode == Drawing2D.SmoothingMode.AntiAlias);
				Assert.Equal(antiAlias, e.Graphics.TextRenderingHint == Text.TextRenderingHint.AntiAlias);
				e.Graphics.FillEllipse(Brushes.Black, 100, 100, 300, 300);
			};
			PreviewPrintController preview = new() { UseAntiAlias = antiAlias };
			document.PrintController = preview;
			document.Print();
			using Bitmap page = TestUtil.Render(preview.GetPreviewPageInfo()[0].Image);
			return TestUtil.Pixels(page).Count(p => (p & 0xFF) is > 0 and < 255);
		}

		Assert.Equal(0, CountPartialPixels(false));
		Assert.True(CountPartialPixels(true) > 100);
	}

	[Fact]
	public void Preview_SubclassSeesEachPageAndTheEnd()
	{
		using PrintDocument document = TestUtil.CreateDocument(4);
		StreamingPreview preview = new();
		document.PrintController = preview;
		document.Print();
		Assert.Equal(["page 1 850x1100", "page 2 850x1100", "page 3 850x1100", "page 4 850x1100", "end 4 False"], preview.Events);
	}

	/// <summary>A preview that streams its pages, as a server would.</summary>
	private sealed class StreamingPreview : PreviewPrintController
	{
		public List<string> Events { get; } = [];

		protected override void OnPageCompleted(PreviewPageInfo page, PageSettings pageSettings)
		{
			// The page is complete: it can be drawn now.
			using Bitmap bitmap = TestUtil.Render(page.Image);
			this.Events.Add($"page {this.Events.Count + 1} {page.PhysicalSize.Width}x{page.PhysicalSize.Height}");
		}

		protected override void OnDocumentCompleted(PrintDocument document, PrintEventArgs e)
			=> this.Events.Add($"end {this.GetPreviewPageInfo().Length} {e.Cancel}");
	}
}
