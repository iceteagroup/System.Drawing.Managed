// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Concurrency;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// Subpixel (ClearType) text (<see cref="Graphics.TextSubpixelOrder"/>), the gamma of text blending
/// (<see cref="Graphics.TextGamma"/>) and the enhanced contrast (<see cref="Graphics.TextEnhancedContrast"/>).
/// </summary>
public class SubpixelTextTests
{
	private const string Text = "Hamburgefonstiv 0123 WAVE";

	private static readonly string Family = RegisterFamily();

	private static string RegisterFamily()
	{
		string family = "SDM Subpixel Test";
		FontRegistry.AddMemoryFont(TestFontFiles.LiberationSansAs(family));
		return family;
	}

	private static Bitmap Draw(TextSubpixelOrder order, float gamma = 1F, Color? back = null, Color? fore = null, PointF? at = null, TextRenderingHint hint = TextRenderingHint.ClearTypeGridFit, bool transparent = false, float contrast = 0F)
	{
		Bitmap bitmap = new(240, 24, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(transparent ? Color.Transparent : back ?? Color.White);
		g.TextRenderingHint = hint;
		g.TextSubpixelOrder = order;
		g.TextGamma = gamma;
		g.TextEnhancedContrast = contrast;
		using Font font = new(Family, 12, GraphicsUnit.Pixel);
		using SolidBrush brush = new(fore ?? Color.Black);
		PointF p = at ?? new PointF(2, 3);
		g.DrawString(Text, font, brush, p.X, p.Y);
		return bitmap;
	}

	private static IEnumerable<Color> Pixels(Bitmap b)
	{
		for (int y = 0; y < b.Height; y++)
		{
			for (int x = 0; x < b.Width; x++)
			{
				yield return b.GetPixel(x, y);
			}
		}
	}

	private static long Ink(Bitmap b, Color back) => Pixels(b).Sum(c => (long)Math.Abs(c.R - back.R) + Math.Abs(c.G - back.G) + Math.Abs(c.B - back.B));

	[Fact]
	public void DefaultsAreOff_AndSaveRestoreKeepsTheValues()
	{
		using Bitmap bitmap = new(4, 4);
		using Graphics g = Graphics.FromImage(bitmap);
		Assert.Equal(TextSubpixelOrder.None, g.TextSubpixelOrder);
		Assert.Equal(1F, g.TextGamma);
		Assert.Equal(0F, g.TextEnhancedContrast);
		g.TextSubpixelOrder = TextSubpixelOrder.Bgr;
		g.TextGamma = 1.4F;
		g.TextEnhancedContrast = 1F;
		GraphicsState state = g.Save();
		g.TextSubpixelOrder = TextSubpixelOrder.None;
		g.TextGamma = 1F;
		g.TextEnhancedContrast = 0F;
		g.Restore(state);
		Assert.Equal(TextSubpixelOrder.Bgr, g.TextSubpixelOrder);
		Assert.Equal(1.4F, g.TextGamma);
		Assert.Equal(1F, g.TextEnhancedContrast);
		Assert.Throws<ArgumentOutOfRangeException>(() => g.TextGamma = 0.5F);
		Assert.Throws<ArgumentOutOfRangeException>(() => g.TextEnhancedContrast = -1F);
		Assert.Throws<ArgumentOutOfRangeException>(() => g.TextSubpixelOrder = (TextSubpixelOrder)7);
	}

	[Fact]
	public void None_DrawsGrayscale()
	{
		using Bitmap b = Draw(TextSubpixelOrder.None);
		Assert.All(Pixels(b), c => Assert.True(c.R == c.G && c.G == c.B, $"colored pixel {c}"));
		Assert.True(Ink(b, Color.White) > 0);
	}

	[Fact]
	public void Rgb_DrawsSubpixelText_WithAboutTheInkOfGrayscale()
	{
		using Bitmap gray = Draw(TextSubpixelOrder.None);
		using Bitmap rgb = Draw(TextSubpixelOrder.Rgb);
		int colored = Pixels(rgb).Count(c => c.R != c.B);
		Assert.True(colored > 50, $"{colored} colored pixels");
		Assert.All(Pixels(rgb), c => Assert.Equal(255, c.A));

		// Black on white: the left edge of a stem has its red subpixel covered last (the left side of the pixel is
		// outside), so it is red-ish where the stem starts inside the pixel: some pixels have R > B, others B > R.
		Assert.Contains(Pixels(rgb), c => c.R > c.B + 30);
		Assert.Contains(Pixels(rgb), c => c.B > c.R + 30);
		double ratio = Ink(rgb, Color.White) / (double)Ink(gray, Color.White);
		Assert.InRange(ratio, 0.75, 1.35);
	}

	[Fact]
	public void Bgr_SwapsTheRedAndBlueSubpixels()
	{
		using Bitmap rgb = Draw(TextSubpixelOrder.Rgb);
		using Bitmap bgr = Draw(TextSubpixelOrder.Bgr);
		Color[] a = [.. Pixels(rgb)], b = [.. Pixels(bgr)];
		for (int i = 0; i < a.Length; i++)
		{
			Assert.True(a[i].R == b[i].B && a[i].G == b[i].G && a[i].B == b[i].R, $"pixel {i}: {a[i]} / {b[i]}");
		}
	}

	[Fact]
	public void TransparentDestination_GetsTheGrayscaleCoverage()
	{
		using Bitmap b = Draw(TextSubpixelOrder.Rgb, transparent: true);
		Assert.Contains(Pixels(b), c => c.A is > 0 and < 255);
		Assert.All(Pixels(b), c => Assert.True(c.A == 0 || (c.R == c.G && c.G == c.B), $"colored pixel {c} over transparency"));
	}

	[Fact]
	public void Subpixel_PlacesGlyphsAtFractionalHorizontalPositions_OnWholeRows()
	{
		using Bitmap a = Draw(TextSubpixelOrder.Rgb, at: new PointF(2, 3));
		using Bitmap half = Draw(TextSubpixelOrder.Rgb, at: new PointF(2.5F, 3));
		using Bitmap row = Draw(TextSubpixelOrder.Rgb, at: new PointF(2, 3.3F));
		Assert.NotEqual(Pixels(a).Select(c => c.ToArgb()), Pixels(half).Select(c => c.ToArgb()));

		// A third of a pixel down: the same pixels, on the same rows or one row lower (the baseline is snapped to a whole
		// row, hinting is vertical): never blended across rows.
		bool Shifted(int k)
		{
			for (int y = 0; y < a.Height; y++)
			{
				for (int x = 0; x < a.Width; x++)
				{
					int expected = y - k >= 0 ? a.GetPixel(x, y - k).ToArgb() : Color.White.ToArgb();
					if (row.GetPixel(x, y).ToArgb() != expected)
					{
						return false;
					}
				}
			}

			return true;
		}

		Assert.True(Shifted(0) || Shifted(1), "the text moved by a fraction of a row");
	}

	[Fact]
	public void Gamma_DarkensDarkTextAndThinsLightText()
	{
		using Bitmap linear = Draw(TextSubpixelOrder.None);
		using Bitmap corrected = Draw(TextSubpixelOrder.None, gamma: 1.8F);
		Assert.True(Ink(corrected, Color.White) > Ink(linear, Color.White) * 1.05, "dark text is not denser");

		using Bitmap light = Draw(TextSubpixelOrder.Rgb, back: Color.Black, fore: Color.White);
		using Bitmap lightCorrected = Draw(TextSubpixelOrder.Rgb, gamma: 1.8F, back: Color.Black, fore: Color.White);
		Assert.True(Ink(lightCorrected, Color.Black) < Ink(light, Color.Black), "light text is not thinner");

		// Fully covered pixels keep the text color whatever the gamma.
		Assert.Contains(Pixels(corrected), c => c.ToArgb() == Color.Black.ToArgb());
	}

	[Fact]
	public void EnhancedContrast_DarkensPartialCoverage_KeepsFullAndEmptyPixels_AndSparesLightText()
	{
		foreach (TextSubpixelOrder order in new[] { TextSubpixelOrder.None, TextSubpixelOrder.Rgb })
		{
			using Bitmap plain = Draw(order);
			using Bitmap boosted = Draw(order, contrast: 1F);
			double ratio = Ink(boosted, Color.White) / (double)Ink(plain, Color.White);
			Assert.InRange(ratio, 1.05, 1.6);

			// Empty pixels stay empty, full ones stay full, partial ones only get darker.
			Color[] a = [.. Pixels(plain)], b = [.. Pixels(boosted)];
			for (int i = 0; i < a.Length; i++)
			{
				Assert.True(b[i].R <= a[i].R && b[i].G <= a[i].G && b[i].B <= a[i].B, $"pixel {i}: {a[i]} -> {b[i]}");
				if (a[i].ToArgb() == Color.White.ToArgb() || a[i].ToArgb() == Color.Black.ToArgb())
				{
					Assert.Equal(a[i].ToArgb(), b[i].ToArgb());
				}
			}
		}

		// White text: no boost (DirectWrite's light-on-dark reduction); the coverage formula itself.
		using Bitmap light = Draw(TextSubpixelOrder.Rgb, back: Color.Black, fore: Color.White);
		using Bitmap lightBoosted = Draw(TextSubpixelOrder.Rgb, back: Color.Black, fore: Color.White, contrast: 1F);
		Assert.Equal(Pixels(light).Select(c => c.ToArgb()), Pixels(lightBoosted).Select(c => c.ToArgb()));
		Assert.Equal(1F, System.Drawing.Engine.Raster.TextContrastTable.Effective(1F, Color.Black));
		Assert.Equal(0F, System.Drawing.Engine.Raster.TextContrastTable.Effective(1F, Color.White));
		Assert.Equal((byte)170, System.Drawing.Engine.Raster.TextContrastTable.Get(1F, Color.Black)![128]);
	}

	[Fact]
	public void OtherHints_IgnoreTheSubpixelOrder()
	{
		using Bitmap a = Draw(TextSubpixelOrder.Rgb, hint: TextRenderingHint.AntiAliasGridFit);
		using Bitmap b = Draw(TextSubpixelOrder.None, hint: TextRenderingHint.AntiAliasGridFit);
		Assert.Equal(Pixels(a).Select(c => c.ToArgb()), Pixels(b).Select(c => c.ToArgb()));
	}
}
