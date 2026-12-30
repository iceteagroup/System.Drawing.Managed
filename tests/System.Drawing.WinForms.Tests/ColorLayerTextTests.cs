// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Tests.Text.OpenType;
using System.Drawing.Imaging;
using System.Drawing.Text;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// Layered color glyphs (COLR/CPAL): DrawString fills each layer with its palette color, the layers with palette index
/// 0xFFFF with the brush, in both layout modes and on every drawing path (masks, outlines, clipped glyphs).
/// </summary>
public class ColorLayerTextTests
{
	private static readonly string Family = RegisterFamily();

	private static string RegisterFamily()
	{
		string family = "SDM Color Layer Test";
		FontRegistry.AddMemoryFont(TestBitmapTables.ColorLayerFont(family, 0xFFFF0000));
		return family;
	}

	[Theory]
	[InlineData(TextLayoutMode.Gdi, 0F)]
	[InlineData(TextLayoutMode.Css, 0F)]
	[InlineData(TextLayoutMode.Gdi, 10F)]
	[InlineData(TextLayoutMode.Css, 10F)]
	public void LayersTakeThePaletteColorAndTheBrush(TextLayoutMode mode, float rotate)
	{
		using Bitmap bitmap = Draw("A", mode, rotate, Brushes.Blue, null);
		(int red, int blue) = Count(bitmap);
		Assert.True(red > 150, $"{red} red pixels");
		Assert.True(blue > 150, $"{blue} blue pixels");

		// An ordinary glyph of the same font takes the brush only.
		using Bitmap plain = Draw("B", mode, rotate, Brushes.Blue, null);
		(int plainRed, int plainBlue) = Count(plain);
		Assert.Equal(0, plainRed);
		Assert.True(plainBlue > 300);
	}

	[Fact]
	public void ClippedGlyphsKeepTheirLayers()
	{
		// The layout rectangle cuts the right layer (GDI+ starts the text em / 6 in): the left (red) layer is whole, the
		// right (brush) one clipped at x 40.
		using Bitmap whole = Draw("A", TextLayoutMode.Gdi, 0F, Brushes.Blue, null);
		using Bitmap bitmap = Draw("A", TextLayoutMode.Gdi, 0F, Brushes.Blue, new RectangleF(4, 4, 36, 50));
		(int red, int blue) = Count(bitmap);
		Assert.Equal(Count(whole).Red, red);
		Assert.InRange(blue, 1, Count(whole).Blue - 50);
		for (int y = 0; y < bitmap.Height; y++)
		{
			Assert.Equal(Color.White.ToArgb(), bitmap.GetPixel(41, y).ToArgb());
		}
	}

	[Fact]
	public void TranslucentBrushMakesTheLayersTranslucent()
	{
		using SolidBrush half = new(Color.FromArgb(128, 0, 0, 255));
		using Bitmap bitmap = Draw("A", TextLayoutMode.Gdi, 0F, half, null);
		Color c = bitmap.GetPixel(22, 24);
		Assert.InRange(c.R, 240, 255);
		Assert.InRange(c.G, 110, 145);
	}

	[SkippableFact]
	public void EmojiFallBackToTheColorEmojiFont()
	{
		// Liberation Sans is bundled; the emoji come from Noto Color Emoji (CBDT) by fallback, when it is installed.
		if (!File.Exists("/usr/share/fonts/truetype/noto/NotoColorEmoji.ttf"))
		{
			throw new SkipException("Noto Color Emoji is not installed.");
		}

		using Bitmap bitmap = new(80, 80, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.White);
			g.TextLayoutMode = TextLayoutMode.Css;
			using Font font = new("Liberation Sans", 48, GraphicsUnit.Pixel);
			g.DrawString("\U0001F600", font, Brushes.Black, new PointF(4, 4));
		}

		int yellow = 0;
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				Color c = bitmap.GetPixel(x, y);
				yellow += c.R > 200 && c.G > 150 && c.B < 100 ? 1 : 0;
			}
		}

		Assert.True(yellow > 300, $"{yellow} yellow pixels");
	}

	private static Bitmap Draw(string text, TextLayoutMode mode, float rotate, Brush brush, RectangleF? rect)
	{
		Bitmap bitmap = new(80, 60, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.White);
		g.TextLayoutMode = mode;
		g.TextRenderingHint = TextRenderingHint.AntiAlias;
		if (rotate != 0)
		{
			g.TranslateTransform(10, 0);
			g.RotateTransform(rotate);
		}

		using Font font = new(Family, 40, GraphicsUnit.Pixel);
		g.DrawString(text, font, brush, rect ?? new RectangleF(4, 4, 0, 0));
		return bitmap;
	}

	private static (int Red, int Blue) Count(Bitmap b)
	{
		int red = 0, blue = 0;
		for (int y = 0; y < b.Height; y++)
		{
			for (int x = 0; x < b.Width; x++)
			{
				Color c = b.GetPixel(x, y);
				if (c.R > 200 && c.G < 60 && c.B < 60)
				{
					red++;
				}
				else if (c.B > 200 && c.R < 60 && c.G < 60)
				{
					blue++;
				}
			}
		}

		return (red, blue);
	}
}
