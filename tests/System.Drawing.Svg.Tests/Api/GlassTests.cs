// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Svg.Tests.Api;

/// <summary><see cref="ImageEffects.DrawGlass"/> and <see cref="ImageEffects.MeasureBrightness"/>.</summary>
public class GlassTests
{
	private static readonly GlassStyle Clear = new() { BlurRadius = 0, Tint = Color.Transparent, Saturation = 1, Highlight = 0, ShadowColor = Color.Transparent };

	[Theory]
	[InlineData(PixelFormat.Format32bppPArgb)]
	[InlineData(PixelFormat.Format32bppArgb)]
	[InlineData(PixelFormat.Format24bppRgb)]
	public void TheMiddleShowsThePictureAndTheEdgeBendsIt(PixelFormat format)
	{
		using Bitmap b = Stripes(format), before = (Bitmap)b.Clone();
		using (Graphics g = Graphics.FromImage(b))
		{
			ImageEffects.DrawGlass(g, new RectangleF(20, 20, 160, 80), 20, Clear);
		}

		// Flat glass: inside the edge nothing moves, and outside the glass nothing changes.
		for (int x = 40; x < 160; x++)
		{
			Assert.Equal(before.GetPixel(x, 60).ToArgb(), b.GetPixel(x, 60).ToArgb());
			Assert.Equal(before.GetPixel(x, 19).ToArgb(), b.GetPixel(x, 19).ToArgb());
			Assert.Equal(before.GetPixel(x, 100).ToArgb(), b.GetPixel(x, 100).ToArgb());
		}

		int moved = Enumerable.Range(20, 10).Count(x => before.GetPixel(x, 60).ToArgb() != b.GetPixel(x, 60).ToArgb());
		Assert.True(moved >= 3, $"{moved} pixels moved");
	}

	[Fact]
	public void TheEdgeShowsWhatIsFurtherInside()
	{
		using Bitmap b = new(200, 120, PixelFormat.Format32bppPArgb);
		using (Graphics g = Graphics.FromImage(b))
		{
			g.Clear(Color.White);
			g.FillRectangle(Brushes.Red, 30, 0, 20, 120);
			ImageEffects.DrawGlass(g, new RectangleF(20, 20, 160, 80), 10, Clear);
		}

		// The red stripe starts ten pixels from the rim, and the rim bends it outwards.
		Assert.Equal(Color.White.ToArgb(), b.GetPixel(19, 60).ToArgb());
		Assert.Contains(Enumerable.Range(20, 10), x => b.GetPixel(x, 60) is { R: 255, G: 0 });
	}

	[Fact]
	public void TintSaturationLightAndShadow()
	{
		using Bitmap b = new(200, 120, PixelFormat.Format32bppPArgb);
		using Graphics g = Graphics.FromImage(b);
		g.Clear(Color.FromArgb(100, 100, 100));
		ImageEffects.DrawGlass(g, new RectangleF(40, 30, 120, 50), 25, GlassStyle.Light);
		Assert.InRange(b.GetPixel(100, 55).R, 165, 175);
		Assert.True(b.GetPixel(100, 30).R > b.GetPixel(100, 55).R + 40, "the upper rim is lit");
		Assert.True(b.GetPixel(100, 85).R < 95, "there is a shadow below");

		g.Clear(Color.FromArgb(160, 120, 100));
		ImageEffects.DrawGlass(g, new RectangleF(40, 30, 120, 50), 25, new GlassStyle { Tint = Color.Transparent, Saturation = 0 });
		Color gray = b.GetPixel(100, 55);
		Assert.Equal((gray.R, gray.R), (gray.G, gray.B));
	}

	[Fact]
	public void ItStaysInTheClipAndReadsAroundIt()
	{
		using Bitmap whole = Stripes(PixelFormat.Format32bppPArgb), part = Stripes(PixelFormat.Format32bppPArgb), before = Stripes(PixelFormat.Format32bppPArgb);
		RectangleF glass = new(20, 20, 160, 80);
		using (Graphics g = Graphics.FromImage(whole))
		{
			ImageEffects.DrawGlass(g, glass, 20, GlassStyle.Dark);
		}

		using (Graphics g = Graphics.FromImage(part))
		{
			g.SetClip(new Rectangle(0, 0, 90, 120));
			ImageEffects.DrawGlass(g, glass, 20, GlassStyle.Dark);
		}

		for (int y = 0; y < 120; y += 3)
		{
			for (int x = 0; x < 200; x++)
			{
				Assert.Equal((x < 90 ? whole : before).GetPixel(x, y).ToArgb(), part.GetPixel(x, y).ToArgb());
			}
		}
	}

	[Fact]
	public void AWideGlassIsANarrowOneWithMoreInTheMiddle()
	{
		// Only the corners of the lens are stored: a glass wide enough for that has the same ends as one that is not.
		using Bitmap narrow = Gray(140), wide = Gray(700);
		using (Graphics g = Graphics.FromImage(narrow))
		{
			ImageEffects.DrawGlass(g, new RectangleF(20, 20, 100, 90), 12, GlassStyle.Light);
		}

		using (Graphics g = Graphics.FromImage(wide))
		{
			ImageEffects.DrawGlass(g, new RectangleF(20, 20, 660, 90), 12, GlassStyle.Light);
		}

		for (int y = 0; y < 130; y++)
		{
			for (int x = 0; x < 50; x++)
			{
				Assert.InRange(wide.GetPixel(x, y).R - narrow.GetPixel(x, y).R, -1, 1);
				Assert.InRange(wide.GetPixel(699 - x, y).R - narrow.GetPixel(139 - x, y).R, -1, 1);
			}
		}

		static Bitmap Gray(int width)
		{
			Bitmap b = new(width, 130, PixelFormat.Format32bppPArgb);
			using Graphics g = Graphics.FromImage(b);
			g.Clear(Color.Gray);
			return b;
		}
	}

	[Fact]
	public void PartlyOrFullyOutsideThePicture()
	{
		using Bitmap b = Stripes(PixelFormat.Format32bppPArgb);
		using Graphics g = Graphics.FromImage(b);
		ImageEffects.DrawGlass(g, new RectangleF(-30, -30, 90, 70), 20, GlassStyle.Light);
		ImageEffects.DrawGlass(g, new RectangleF(170, 100, 90, 70), 200, GlassStyle.Light);
		ImageEffects.DrawGlass(g, new RectangleF(900, 900, 90, 70), 20, GlassStyle.Light);
		ImageEffects.DrawGlass(g, new RectangleF(50, 50, 0.3F, 70), 20, GlassStyle.Light);
		ImageEffects.DrawGlass(g, new RectangleF(50, 50, 0, 70), 20, GlassStyle.Light);
		ImageEffects.DrawGlass(g, new RectangleF(50, 50, 1, 1), 0, GlassStyle.Light);
		ImageEffects.DrawGlass(g, new RectangleF(float.NaN, 50, 10, 10), 0, GlassStyle.Light);
	}

	[Fact]
	public void ARotatedGlassIsATintedShape()
	{
		using Bitmap b = new(100, 100, PixelFormat.Format32bppPArgb);
		using Graphics g = Graphics.FromImage(b);
		g.Clear(Color.Black);
		g.TranslateTransform(50, 50);
		g.RotateTransform(45);
		ImageEffects.DrawGlass(g, new RectangleF(-20, -20, 40, 40), 0, new GlassStyle { Tint = Color.FromArgb(128, Color.White) });
		Assert.InRange(b.GetPixel(50, 50).R, 127, 129);
		Assert.InRange(b.GetPixel(50, 28).R, 120, 129);
		Assert.Equal(0, b.GetPixel(30, 30).R);
	}

	[Fact]
	public void BrightnessOfAnArea()
	{
		using Bitmap b = new(400, 200, PixelFormat.Format32bppPArgb);
		using Graphics g = Graphics.FromImage(b);
		g.Clear(Color.White);
		g.FillRectangle(Brushes.Black, 200, 0, 200, 200);
		Assert.Equal(1F, ImageEffects.MeasureBrightness(g, new RectangleF(0, 0, 200, 200))!.Value, 0.001F);
		Assert.Equal(0F, ImageEffects.MeasureBrightness(g, new RectangleF(200, 0, 200, 200))!.Value, 0.001F);
		Assert.Equal(0.5F, ImageEffects.MeasureBrightness(g, new RectangleF(0, 0, 400, 200))!.Value, 0.02F);
		g.ScaleTransform(2, 2);
		Assert.Equal(0F, ImageEffects.MeasureBrightness(g, new RectangleF(100, 0, 100, 100))!.Value, 0.001F);
		Assert.Null(ImageEffects.MeasureBrightness(g, new RectangleF(900, 0, 10, 10)));
	}

	[Fact]
	public void TheMarginCoversWhatTheGlassReadsAndDraws()
	{
		GlassStyle style = GlassStyle.Light;
		RectangleF glass = new(60, 60, 80, 40), reach = RectangleF.Inflate(glass, style.Margin, style.Margin);
		using Bitmap b = new(200, 160, PixelFormat.Format32bppPArgb), other = new(200, 160, PixelFormat.Format32bppPArgb);
		foreach (Bitmap bitmap in new[] { b, other })
		{
			using Graphics g = Graphics.FromImage(bitmap);
			g.Clear(Color.White);
			if (bitmap == other)
			{
				g.SetClip(reach, CombineMode.Exclude);
				g.Clear(Color.Black);
				g.ResetClip();
			}

			ImageEffects.DrawGlass(g, glass, 20, style);
		}

		for (int y = 60; y < 100; y++)
		{
			for (int x = 60; x < 140; x++)
			{
				Assert.Equal(b.GetPixel(x, y).ToArgb(), other.GetPixel(x, y).ToArgb());
			}
		}

		Assert.Equal(Color.White.ToArgb(), b.GetPixel((int)reach.Right + 1, 80).ToArgb());
		Assert.Equal(Color.White.ToArgb(), b.GetPixel(100, (int)reach.Bottom + 1).ToArgb());
	}

	[Fact]
	public void WrongArguments()
	{
		using Bitmap b = new(10, 10);
		using Graphics g = Graphics.FromImage(b);
		Assert.Throws<ArgumentNullException>(() => ImageEffects.DrawGlass(null!, default, 0, GlassStyle.Light));
		Assert.Throws<ArgumentNullException>(() => ImageEffects.DrawGlass(g, default, 0, null!));
		Assert.Throws<ArgumentOutOfRangeException>(() => ImageEffects.DrawGlass(g, new RectangleF(0, 0, 5, 5), -1, GlassStyle.Light));
		Assert.Throws<ArgumentOutOfRangeException>(() => new GlassStyle { BlurRadius = -1 });
		Assert.Throws<ArgumentOutOfRangeException>(() => new GlassStyle { Refraction = float.NaN });
	}

	private static Bitmap Stripes(PixelFormat format)
	{
		Bitmap b = new(200, 120, format);
		using Graphics g = Graphics.FromImage(b);
		g.Clear(Color.White);
		for (int x = 0; x < 200; x += 7)
		{
			g.FillRectangle(x % 2 == 0 ? Brushes.Navy : Brushes.Orange, x, 0, 3, 120);
		}

		return b;
	}
}
