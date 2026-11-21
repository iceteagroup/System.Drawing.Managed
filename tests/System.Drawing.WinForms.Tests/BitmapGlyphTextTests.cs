// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Tests.Text.OpenType;
using System.Drawing.Imaging;
using System.Drawing.Text;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// Glyphs of color fonts with bitmaps only (CBDT): DrawString draws the bitmap scaled from the strike, in its own
/// colors, in both layout modes; outlined glyphs still take the brush.
/// </summary>
public class BitmapGlyphTextTests
{
	private static readonly string Family = RegisterFamily();

	private static string RegisterFamily()
	{
		string family = "SDM Bitmap Glyph Test";
		FontRegistry.AddMemoryFont(TestBitmapTables.ColorBitmapFont(family, 8, 0, 0, 255));
		return family;
	}

	private static Bitmap Draw(string text, TextLayoutMode mode, float rotate = 0F, Brush? brush = null, RectangleF? rect = null)
	{
		Bitmap bitmap = new(80, 60, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.White);
		g.TextLayoutMode = mode;
		g.TextRenderingHint = TextRenderingHint.AntiAlias;
		if (rotate != 0)
		{
			g.TranslateTransform(20, 10);
			g.RotateTransform(rotate);
		}

		using Font font = new(Family, 32, GraphicsUnit.Pixel);
		g.DrawString(text, font, brush ?? Brushes.Red, rect ?? new RectangleF(4, 4, 0, 0));
		return bitmap;
	}

	private static (int Blue, int Red) Count(Bitmap b)
	{
		int blue = 0, red = 0;
		for (int y = 0; y < b.Height; y++)
		{
			for (int x = 0; x < b.Width; x++)
			{
				Color c = b.GetPixel(x, y);
				if (c.B > 200 && c.R < 60 && c.G < 60)
				{
					blue++;
				}
				else if (c.R > 200 && c.G < 60 && c.B < 60)
				{
					red++;
				}
			}
		}

		return (blue, red);
	}

	[Theory]
	[InlineData(TextLayoutMode.Gdi)]
	[InlineData(TextLayoutMode.Css)]
	public void BitmapOnlyGlyph_DrawsTheScaledStrikeInItsOwnColors(TextLayoutMode mode)
	{
		// 'A' is an 8 px blue square in an 8 ppem strike: 32 x 32 blue pixels at 32 px; the red brush is not used.
		using Bitmap b = Draw("A", mode);
		(int blue, int red) = Count(b);
		Assert.InRange(blue, 30 * 30, 33 * 33);
		Assert.Equal(0, red);
	}

	[Fact]
	public void OutlinedGlyphs_StillTakeTheBrush()
	{
		using Bitmap b = Draw("AB", TextLayoutMode.Css);
		(int blue, int red) = Count(b.Clone(new Rectangle(0, 0, 80, 60), PixelFormat.Format32bppArgb));
		Assert.True(blue > 900, $"blue {blue}");
		Assert.True(red > 0, $"red {red}");
	}

	[Fact]
	public void RotatedAndClippedText_ResamplesTheStrike()
	{
		using Bitmap rotated = Draw("A", TextLayoutMode.Css, rotate: 30F);
		Assert.InRange(Count(rotated).Blue, 700, 1100);

		// A layout rectangle 16 px wide clips the glyph to its left half.
		using Bitmap clipped = Draw("A", TextLayoutMode.Css, rect: new RectangleF(4, 4, 16, 50));
		(int blue, _) = Count(clipped);
		Assert.InRange(blue, 12 * 28, 16 * 33);
	}

	[Fact]
	public void TranslucentSolidBrush_MakesColorGlyphsTranslucent()
	{
		using SolidBrush half = new(Color.FromArgb(128, Color.Black));
		using Bitmap b = Draw("A", TextLayoutMode.Css, brush: half);

		// Half of the blue over white: (127, 127, 255) inside the glyph.
		int inside = 0;
		for (int y = 0; y < b.Height; y++)
		{
			for (int x = 0; x < b.Width; x++)
			{
				Color c = b.GetPixel(x, y);
				if (c.R is >= 120 and <= 135 && c.G is >= 120 and <= 135 && c.B == 255)
				{
					inside++;
				}

				Assert.False(c.B > 200 && c.R < 100, $"opaque blue at {x}, {y}");
			}
		}

		Assert.InRange(inside, 28 * 28, 33 * 33);
	}
}
