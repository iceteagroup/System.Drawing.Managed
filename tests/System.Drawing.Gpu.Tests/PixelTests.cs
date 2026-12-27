// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Gpu.Tests;

/// <summary>The GPU draws what the CPU draws.</summary>
public class PixelTests : GpuTest
{
	[Theory]
	[InlineData(2F, BlurEdgeMode.Transparent)]
	[InlineData(2.7F, BlurEdgeMode.Duplicate)]
	[InlineData(5F, BlurEdgeMode.Transparent)]
	[InlineData(12F, BlurEdgeMode.Duplicate)]
	[InlineData(24F, BlurEdgeMode.Transparent)]
	[InlineData(60F, BlurEdgeMode.Duplicate)]
	[InlineData(135F, BlurEdgeMode.Transparent)]
	public void Blur(float radius, BlurEdgeMode edge)
	{
		using Bitmap picture = Picture(301, 187);
		Compare(1, () =>
		{
			Bitmap b = (Bitmap)picture.Clone();
			ImageEffects.GaussianBlur(b, new Rectangle(0, 0, b.Width, b.Height), radius, edge);
			return b;
		});
	}

	[Theory]
	[InlineData(PixelFormat.Format32bppPArgb)]
	[InlineData(PixelFormat.Format32bppArgb)]
	[InlineData(PixelFormat.Format24bppRgb)]
	public void BlurOfAnAreaLeavesTheRest(PixelFormat format)
	{
		using Bitmap picture = Picture(200, 150, format);
		Rectangle area = new(31, 17, 97, 85);
		uint[] before = Pixels(picture);
		Compare(1, () =>
		{
			Bitmap b = (Bitmap)picture.Clone();
			ImageEffects.GaussianBlur(b, area, 6, BlurEdgeMode.Duplicate);
			uint[] after = Pixels(b);
			for (int i = 0; i < after.Length; i++)
			{
				if (!area.Contains(i % b.Width, i / b.Width))
				{
					Assert.Equal(before[i], after[i]);
				}
			}

			return b;
		});
	}

	[Theory]
	[InlineData(1, 1)]
	[InlineData(1, 90)]
	[InlineData(3, 2)]
	[InlineData(67, 1)]
	public void BlurOfFewPixels(int width, int height)
	{
		using Bitmap picture = Picture(width, height);
		Compare(1, () =>
		{
			Bitmap b = (Bitmap)picture.Clone();
			ImageEffects.GaussianBlur(b, new Rectangle(0, 0, width, height), 8, BlurEdgeMode.Transparent);
			return b;
		});
	}

	[Theory]
	[InlineData(3F, 1F)]
	[InlineData(10F, 1.5F)]
	[InlineData(40F, 1F)]
	public void Shadow(float radius, float scale) => Compare(1, () =>
	{
		Bitmap b = new(311, 223, PixelFormat.Format32bppPArgb);
		using Graphics g = Graphics.FromImage(b);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.ScaleTransform(scale, scale);
		g.RotateTransform(10);
		using GraphicsPath path = new();
		path.AddEllipse(60, 20, 100, 70);
		path.AddRectangle(new Rectangle(50, 60, 40, 60));
		ImageEffects.DropShadow(g, path, Color.FromArgb(180, 40, 90, 200), radius, new PointF(6, 9));
		return b;
	});

	public static TheoryData<InterpolationMode, float, float, PixelOffsetMode, PixelFormat> Images()
	{
		TheoryData<InterpolationMode, float, float, PixelOffsetMode, PixelFormat> data = new();
		foreach (InterpolationMode mode in new[] { InterpolationMode.HighQualityBicubic, InterpolationMode.Bicubic, InterpolationMode.Bilinear })
		{
			foreach (float angle in new[] { 0F, 13F, 90F, 200F })
			{
				if (mode == InterpolationMode.Bilinear && angle == 0)
				{
					continue;
				}

				foreach (float scale in mode == InterpolationMode.Bilinear ? new[] { 0.7F, 0.9F, 1.9F } : new[] { mode == InterpolationMode.Bicubic ? 0.55F : 0.3F, 0.77F, 1.9F })
				{
					data.Add(mode, scale, angle, PixelOffsetMode.Default, PixelFormat.Format32bppPArgb);
				}

				data.Add(mode, 1.3F, angle, PixelOffsetMode.Half, PixelFormat.Format24bppRgb);
				data.Add(mode, 0.6F, angle, PixelOffsetMode.HighQuality, PixelFormat.Format32bppArgb);
			}
		}

		// Enlarged, the high-quality bilinear filter is the bilinear one.
		foreach (float angle in new[] { 0F, 13F, 90F, 200F })
		{
			foreach (float scale in new[] { 0.3F, 0.77F, 0.95F })
			{
				data.Add(InterpolationMode.HighQualityBilinear, scale, angle, PixelOffsetMode.Default, PixelFormat.Format32bppPArgb);
			}

			data.Add(InterpolationMode.HighQualityBilinear, 0.6F, angle, PixelOffsetMode.Half, PixelFormat.Format24bppRgb);
		}

		return data;
	}

	/// <summary>Over a picture, with a transformed source rectangle and a clip that cuts the image.</summary>
	[Theory]
	[MemberData(nameof(Images))]
	public void Image(InterpolationMode mode, float scale, float angle, PixelOffsetMode offset, PixelFormat format)
	{
		using Bitmap source = Picture(983, 819, format);
		using Bitmap background = Picture(1200, 900);
		foreach (ImagePixelConvention convention in new[] { ImagePixelConvention.GdiPlus, ImagePixelConvention.Legacy })
		{
			Compare(1, () =>
			{
				Bitmap b = (Bitmap)background.Clone();
				using Graphics g = Graphics.FromImage(b);
				g.ImagePixelConvention = convention;
				g.InterpolationMode = mode;
				g.PixelOffsetMode = offset;
				g.SetClip(new Rectangle(60, 30, 1020, 810));
				g.ExcludeClip(new Rectangle(450, 300, 90, 90));
				g.TranslateTransform(600.3F, 450.6F);
				g.RotateTransform(angle);
				g.ScaleTransform(scale, scale * 0.9F);
				g.DrawImage(source, new RectangleF(-500, -400, 950, 790), new RectangleF(10.5F, 3, 950, 790), GraphicsUnit.Pixel);
				return b;
			});
		}
	}

	[Theory]
	[InlineData(CompositingMode.SourceCopy)]
	[InlineData(CompositingMode.SourceOver)]
	public void CompositingModeAndFlips(CompositingMode compositing)
	{
		using Bitmap source = Picture(150, 120);
		using Bitmap background = Picture(600, 450);
		Compare(2, () =>
		{
			Bitmap b = (Bitmap)background.Clone();
			using Graphics g = Graphics.FromImage(b);
			g.InterpolationMode = InterpolationMode.HighQualityBicubic;
			g.CompositingMode = compositing;
			g.DrawImage(source, new[] { new PointF(300, 10), new PointF(20, 20), new PointF(300, 210) });
			g.DrawImage(source, new[] { new PointF(330, 420), new PointF(580, 370), new PointF(390, 210) });
			return b;
		});
	}

	/// <summary>A small part of a large image: only the texels it needs go to the GPU.</summary>
	[Theory]
	[InlineData(3F, 0.5F)]
	[InlineData(-60F, 1.7F)]
	[InlineData(181F, 0.2F)]
	public void PartOfALargeImage(float angle, float scale)
	{
		using Bitmap source = Picture(1500, 1100);
		Compare(1, () =>
		{
			Bitmap b = new(400, 300, PixelFormat.Format32bppPArgb);
			using Graphics g = Graphics.FromImage(b);
			g.InterpolationMode = InterpolationMode.HighQualityBicubic;
			g.SetClip(new Rectangle(60, 40, 280, 210));
			g.TranslateTransform(200, 150);
			g.RotateTransform(angle);
			g.ScaleTransform(scale, scale);
			g.DrawImage(source, new Rectangle(-750, -550, 1500, 1100));
			return b;
		});
	}

	/// <summary>The graphics draws its own bitmap: the result depends on the order of the rows, so the CPU does it.</summary>
	[Fact]
	public void ImageOntoItself()
	{
		using Bitmap picture = Picture(300, 200);
		Compare(0, () =>
		{
			Bitmap b = (Bitmap)picture.Clone();
			using Graphics g = Graphics.FromImage(b);
			g.InterpolationMode = InterpolationMode.HighQualityBicubic;
			g.RotateTransform(-8);
			g.DrawImage(b, new Rectangle(10, 30, 250, 170));
			return b;
		});
	}

	/// <summary>A result read in every way an application reads it, and drawn over black and white.</summary>
	[Fact]
	public void ResultIsAnOrdinaryBitmap()
	{
		using Bitmap source = Picture(200, 160);
		Start();
		foreach (Color back in new[] { Color.Black, Color.White })
		{
			Compare(1, () =>
			{
				using Bitmap layer = new(300, 240);
				using (Graphics g = Graphics.FromImage(layer))
				{
					g.InterpolationMode = InterpolationMode.HighQualityBicubic;
					g.RotateTransform(9);
					g.DrawImage(source, new Rectangle(30, 0, 260, 200));
				}

				using MemoryStream stream = new();
				layer.Save(stream, ImageFormat.Png);
				stream.Position = 0;
				using Bitmap loaded = new(stream);
				Assert.Equal(layer.GetPixel(37, 41), loaded.GetPixel(37, 41));
				Bitmap b = new(300, 240, PixelFormat.Format32bppPArgb);
				using Graphics target = Graphics.FromImage(b);
				target.Clear(back);
				target.DrawImageUnscaled(loaded, 0, 0);
				return b;
			});
		}
	}
}
