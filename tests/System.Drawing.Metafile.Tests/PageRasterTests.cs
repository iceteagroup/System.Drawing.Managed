// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.Drawing.Text;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Metafile.Tests;

/// <summary>
/// The banded raster pages of printing (<see cref="PageRaster"/>): a page recorded once and played into bands of
/// bounded memory gives the same pixels as the page played at once.
/// </summary>
public class PageRasterTests(ITestOutputHelper output)
{
	/// <summary>A page that exercises every kind of drawing, across band boundaries.</summary>
	internal static void DrawPage(Graphics g, bool antialias, bool images)
	{
		// Hundredths of an inch, as a printed page.
		g.PageUnit = GraphicsUnit.Inch;
		g.PageScale = 0.01F;
		g.TranslateTransform(1.5F, 2.25F);
		if (antialias)
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			g.TextRenderingHint = TextRenderingHint.AntiAlias;
		}

		g.FillRectangle(Brushes.LightYellow, 10, 10, 330, 480);
		using (Pen pen = new(Color.Navy, 3) { DashStyle = DashStyle.Dash })
		{
			g.DrawEllipse(pen, 20, 20, 300, 450);
		}

		using (HatchBrush hatch = new(HatchStyle.DiagonalCross, Color.DarkGreen, Color.White))
		{
			g.FillPie(hatch, 40, 60, 200, 200, 10, 300);
		}

		using (LinearGradientBrush gradient = new(new PointF(0, 200), new PointF(0, 420), Color.Red, Color.Blue))
		{
			g.FillRectangle(gradient, 60, 200, 220, 220);
		}

		using (Font font = new("Arial", 14F))
		{
			g.DrawString("Banded page 0123456789", font, Brushes.Black, new RectangleF(30, 120, 280, 300));
		}

		GraphicsState state = g.Save();
		g.RotateTransform(17);
		g.SetClip(new RectangleF(100, 100, 150, 250));
		g.FillPolygon(Brushes.Purple, [new PointF(90, 90), new PointF(300, 160), new PointF(130, 400)]);
		g.Restore(state);
		g.DrawLine(Pens.Black, 0, 0, 350, 500);
		if (!images)
		{
			return;
		}

		using Bitmap image = new(16, 16);
		using (Graphics ig = Graphics.FromImage(image))
		{
			ig.Clear(Color.Orange);
			ig.FillEllipse(Brushes.Teal, 2, 2, 12, 12);
		}

		g.DrawImage(image, new RectangleF(200, 300, 120, 160));
		g.InterpolationMode = InterpolationMode.HighQualityBicubic;
		g.DrawImage(image, new RectangleF(20, 330, 90, 150));
		g.InterpolationMode = InterpolationMode.NearestNeighbor;
		g.DrawImage(image, new RectangleF(120, 410, 64, 70));
	}

	/// <summary>
	/// Shapes, pens, hatches, gradients, text, clips and transformations: the bands are exactly the page played at once,
	/// which is exactly the page drawn directly on a bitmap.
	/// </summary>
	[Theory]
	[InlineData(false, 7)]
	[InlineData(true, 7)]
	[InlineData(false, 64)]
	[InlineData(true, 333)]
	public void BandedPage_IsPixelIdentical_ToThePagePlayedAtOnce(bool antialias, int bandRows)
		=> this.CompareBands(antialias, false, bandRows, 0);

	/// <summary>At 300 dpi with the origin at a fractional printable area (a printer's hard margins).</summary>
	[Fact]
	public void BandedPage_At300Dpi_WithAFractionalOrigin_IsPixelIdentical()
		=> this.CompareBands(true, true, 100, 0, 300F, new PointF(-16.6667F, -4.2333F));

	/// <summary>Resampled images (bilinear, bicubic and nearest neighbour), whose samples fall on every texel phase.</summary>
	[Theory]
	[InlineData(false, 7)]
	[InlineData(true, 64)]
	public void BandedPage_WithResampledImages_IsPixelIdentical(bool antialias, int bandRows)
		=> this.CompareBands(antialias, true, bandRows, 0);

	private void CompareBands(bool antialias, bool images, int bandRows, int tolerance, float dpi = 100F, PointF origin = default)
	{
		float Dpi = dpi;
		int Width = (int)(350 * dpi / 100), Height = (int)(500 * dpi / 100);
		using Imaging.Metafile page = PageRaster.CreatePage(Width, Height, Dpi);
		using (Graphics g = Graphics.FromImage(page))
		{
			Assert.Equal(Dpi, g.DpiX);
			g.TranslateTransform(origin.X, origin.Y);
			DrawPage(g, antialias, images);
		}

		Assert.Equal(new Size(Width, Height), page.Size);
		using Bitmap whole = PageRaster.RenderPage(page, Width, Height, Dpi);
		using Bitmap banded = new(Width, Height, PixelFormat.Format32bppArgb);
		int bands = 0, covered = 0;
		PageRaster.Render(page, Width, Height, Dpi, bandRows * Width * 4L, (band, top, rows) =>
		{
			Assert.Equal(covered, top);
			Assert.True(rows <= band.Height);
			for (int y = 0; y < rows; y++)
			{
				for (int x = 0; x < Width; x++)
				{
					banded.SetPixel(x, top + y, band.GetPixel(x, y));
				}
			}

			covered += rows;
			bands++;
		});

		Assert.Equal(Height, covered);
		Assert.Equal((Height + bandRows - 1) / bandRows, bands);
		int different = CountDifferent(whole, banded);
		output.WriteLine($"{different} pixels differ between the bands and the page played at once");
		Assert.True(different <= tolerance, $"{different} pixels differ");

		// For information: the page drawn directly on a bitmap (the recording round trip of EMF+).
		using Bitmap direct = new(Width, Height, PixelFormat.Format32bppArgb);
		direct.SetResolution(Dpi, Dpi);
		using (Graphics g = Graphics.FromImage(direct))
		{
			g.Clear(Color.White);
			g.TranslateTransform(origin.X, origin.Y);
			DrawPage(g, antialias, images);
		}

		int fromDirect = CountDifferent(whole, direct);
		output.WriteLine($"{bands} bands; {fromDirect} of {Width * Height} pixels differ from the page drawn directly");
		if (!images && origin.IsEmpty)
		{
			Assert.Equal(0, fromDirect);
		}
	}

	internal static int CountDifferent(Bitmap a, Bitmap b)
	{
		int count = 0;
		for (int y = 0; y < a.Height; y++)
		{
			for (int x = 0; x < a.Width; x++)
			{
				if (a.GetPixel(x, y).ToArgb() != b.GetPixel(x, y).ToArgb())
				{
					count++;
				}
			}
		}

		return count;
	}
}
