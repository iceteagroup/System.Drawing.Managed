// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Svg.Tests.Api;

/// <summary><see cref="ImageEffects"/>: the blur, drop shadow and opacity mask of user interfaces.</summary>
public class ImageEffectsTests
{
	[Fact]
	public void GaussianBlurSoftensAnEdgeSymmetricallyAndKeepsTheRest()
	{
		using Bitmap b = new(80, 40, PixelFormat.Format32bppPArgb);
		using (Graphics g = Graphics.FromImage(b))
		{
			g.Clear(Color.White);
			g.FillRectangle(Brushes.Black, 40, 0, 40, 40);
		}

		ImageEffects.GaussianBlur(b, new Rectangle(10, 0, 60, 40), 4, BlurEdgeMode.Duplicate);

		// Mirror pixels around the edge (between columns 39 and 40) sum to white.
		for (int d = 0; d < 10; d++)
		{
			int left = b.GetPixel(39 - d, 20).R;
			int right = b.GetPixel(40 + d, 20).R;
			Assert.InRange(left + right, 254, 256);
		}

		Assert.InRange(b.GetPixel(39, 20).R, 120, 200);
		Assert.Equal(Color.White.ToArgb(), b.GetPixel(12, 20).ToArgb());
		Assert.Equal(Color.Black.ToArgb(), b.GetPixel(67, 20).ToArgb());

		// Outside the area: untouched.
		Assert.Equal(Color.White.ToArgb(), b.GetPixel(9, 20).ToArgb());
		Assert.Equal(Color.Black.ToArgb(), b.GetPixel(70, 20).ToArgb());
	}

	[Theory]
	[InlineData(PixelFormat.Format32bppArgb)]
	[InlineData(PixelFormat.Format24bppRgb)]
	[InlineData(PixelFormat.Format32bppPArgb)]
	public void GaussianBlurWorksOnEveryFormatAndFadesTransparentEdges(PixelFormat format)
	{
		using Bitmap b = new(30, 30, format);
		using (Graphics g = Graphics.FromImage(b))
		{
			g.Clear(Color.FromArgb(255, 200, 100, 50));
		}

		ImageEffects.GaussianBlur(b, new Rectangle(0, 0, 30, 30), 3);
		Color centre = b.GetPixel(15, 15);
		Color corner = b.GetPixel(0, 0);
		Assert.Equal(Color.FromArgb(255, 200, 100, 50).ToArgb(), centre.ToArgb());
		if (format == PixelFormat.Format24bppRgb)
		{
			// No alpha: the faded alpha is dropped when the pixels are written back, the colour stays.
			Assert.Equal(255, corner.A);
			Assert.InRange(corner.R, 190, 210);
		}
		else
		{
			Assert.True(corner.A < 150, $"corner {corner}");
			Assert.InRange(corner.R, 190, 210);
		}
	}

	[Fact]
	public void GaussianBlurOfZeroChangesNothingAndNegativeThrows()
	{
		using Bitmap b = new(8, 8, PixelFormat.Format32bppPArgb);
		b.SetPixel(3, 3, Color.Red);
		ImageEffects.GaussianBlur(b, new Rectangle(0, 0, 8, 8), 0);
		Assert.Equal(Color.Red.ToArgb(), b.GetPixel(3, 3).ToArgb());
		Assert.Throws<ArgumentOutOfRangeException>(() => ImageEffects.GaussianBlur(b, new Rectangle(0, 0, 8, 8), -1));
		Assert.Throws<ArgumentOutOfRangeException>(() => ImageEffects.GaussianBlur(b, new Rectangle(0, 0, 8, 8), float.NaN));
		Assert.Throws<ArgumentNullException>(() => ImageEffects.GaussianBlur(null!, new Rectangle(0, 0, 8, 8), 1));
	}

	[Fact]
	public void DropShadowIsBlurredOffsetAndClipped()
	{
		using Bitmap b = new(200, 120, PixelFormat.Format32bppPArgb);
		using Graphics g = Graphics.FromImage(b);
		g.Clear(Color.White);
		using GraphicsPath shape = new();
		shape.AddRectangle(new RectangleF(50, 30, 100, 50));
		ImageEffects.DropShadow(g, shape, Color.FromArgb(128, 0, 0, 0), 4, new PointF(0, 10));

		// Under the shape (moved down by 10): half-transparent black over white.
		Assert.InRange(b.GetPixel(100, 60).R, 125, 129);

		// The blurred edge below the shadow, and nothing far away.
		int edge = b.GetPixel(100, 90).R;
		Assert.InRange(edge, 140, 230);
		Assert.Equal(Color.White.ToArgb(), b.GetPixel(100, 115).ToArgb());
		Assert.Equal(Color.White.ToArgb(), b.GetPixel(10, 60).ToArgb());

		// With a clip, nothing outside it changes.
		g.Clear(Color.White);
		g.SetClip(new Rectangle(0, 0, 100, 120));
		ImageEffects.DropShadow(g, shape, Color.Black, 2, PointF.Empty);
		Assert.Equal(Color.White.ToArgb(), b.GetPixel(120, 55).ToArgb());
		Assert.Equal(Color.Black.ToArgb(), b.GetPixel(80, 55).ToArgb());
	}

	[Fact]
	public void DropShadowFollowsTheWorldTransformation()
	{
		using Bitmap a = new(200, 200, PixelFormat.Format32bppPArgb);
		using Bitmap b = new(200, 200, PixelFormat.Format32bppPArgb);
		using GraphicsPath shape = new();
		shape.AddEllipse(new RectangleF(20, 20, 40, 40));
		using (Graphics g = Graphics.FromImage(a))
		{
			g.ScaleTransform(2, 2);
			ImageEffects.DropShadow(g, shape, Color.Navy, 3, new PointF(5, 5));
		}

		using (Graphics g = Graphics.FromImage(b))
		{
			using GraphicsPath scaled = new();
			scaled.AddEllipse(new RectangleF(40, 40, 80, 80));
			ImageEffects.DropShadow(g, scaled, Color.Navy, 6, new PointF(10, 10));
		}

		for (int y = 0; y < 200; y += 7)
		{
			for (int x = 0; x < 200; x += 7)
			{
				Assert.InRange(a.GetPixel(x, y).A - b.GetPixel(x, y).A, -2, 2);
			}
		}
	}

	[Fact]
	public void OpacityMaskMultipliesByTheAlphaOfTheBrush()
	{
		using Bitmap b = new(100, 10, PixelFormat.Format32bppPArgb);
		using (Graphics g = Graphics.FromImage(b))
		{
			g.Clear(Color.FromArgb(255, 0, 128, 255));
		}

		using LinearGradientBrush fade = new(new Rectangle(0, 0, 100, 10), Color.Black, Color.Transparent, LinearGradientMode.Horizontal);
		ImageEffects.ApplyOpacityMask(b, new Rectangle(0, 0, 100, 10), fade);
		Assert.True(b.GetPixel(1, 5).A > 245);
		Assert.InRange(b.GetPixel(50, 5).A, 115, 140);
		Assert.True(b.GetPixel(98, 5).A < 10);

		// The colour stays (straight colour of a premultiplied pixel, up to rounding).
		Color mid = b.GetPixel(50, 5);
		Assert.InRange(mid.B, 250, 255);
		Assert.InRange(mid.G, 120, 136);
	}
}
