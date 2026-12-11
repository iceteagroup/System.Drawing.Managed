// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Printing;
using Xunit;

namespace System.Drawing.Pdf.Tests;

/// <summary><see cref="PdfPrintController.VectorPages"/>: printed pages written as vector PDF pages.</summary>
public sealed class PdfPrintTests
{
	[Fact]
	public void VectorPagesHaveTextAndPathsInsteadOfImages()
	{
		using PrintDocument document = new() { DocumentName = "Vector print" };
		int index = 0;
		document.PrintPage += (_, e) =>
		{
			Graphics g = e.Graphics!;
			g.FillRectangle(Brushes.Red, 100, 100, 200, 100);
			using Font font = new(FontFamily.GenericSansSerif, 12);
			g.DrawString("Page " + (index + 1).ToString(Globalization.CultureInfo.InvariantCulture), font, Brushes.Black, 100, 250);
			e.HasMorePages = ++index < 2;
		};

		using MemoryStream stream = new();
		PdfPrintController controller = new(stream) { VectorPages = true };
		document.PrintController = controller;
		document.Print();

		Assert.Equal(2, controller.PageCount);
		PdfFileReader reader = new(stream.ToArray());
		Assert.Contains("/Title (Vector print)", reader.Info);
		Assert.Equal(2, reader.Pages.Count);
		foreach (PdfFileReader.Page page in reader.Pages)
		{
			// Letter, in points.
			Assert.Equal((612D, 792D), (page.Width, page.Height));
			Assert.Empty(page.Images);
			Assert.Contains("1 0 0 rg\n", page.Content);
			Assert.Contains("] TJ\n", page.Content);
			Assert.Contains("/Font <<", page.Dictionary);
		}
	}
}
