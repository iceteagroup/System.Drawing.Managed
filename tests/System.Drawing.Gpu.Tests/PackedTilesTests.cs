// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Gpu.Tests;

/// <summary>Shapes of many small rectangles, which become tiles: they cover the same pixels.</summary>
public class PackedTilesTests : GpuTest
{
	private const int Width = 331;
	private const int Height = 203;

	[Theory]
	[InlineData(255, CompositingMode.SourceOver, CompositingQuality.Default)]
	[InlineData(90, CompositingMode.SourceOver, CompositingQuality.Default)]
	[InlineData(90, CompositingMode.SourceCopy, CompositingQuality.Default)]
	[InlineData(200, CompositingMode.SourceOver, CompositingQuality.GammaCorrected)]
	public void RingsAndStars(int alpha, CompositingMode mode, CompositingQuality quality)
	{
		AssertSame(mode == CompositingMode.SourceOver && quality == CompositingQuality.Default ? 1 : 2, () => Draw(true, g =>
		{
			g.CompositingMode = mode;
			g.CompositingQuality = quality;
			using SolidBrush brush = new(Color.FromArgb(alpha, 200, 40, 90));
			using GraphicsPath path = Shapes();
			g.FillPath(brush, path);
		}));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ThroughAClip(bool smooth)
	{
		AssertSame(1, () => Draw(smooth, g =>
		{
			using GraphicsPath circle = new();
			circle.AddEllipse(40, -20, 250, 210);
			g.SetClip(circle);
			using GraphicsPath path = Shapes();
			g.FillPath(Brushes.Navy, path);
		}));
	}

	[Fact]
	public void TheyAreFewer()
	{
		AssertSame(1, () =>
		{
			Bitmap b = Draw(true, g =>
			{
				using GraphicsPath path = Shapes();
				g.FillPath(Brushes.Navy, path);
			});
			if (b.Raster.Remote is GpuPicture picture)
			{
				// There are 21 x 13 tiles.
				Assert.InRange(picture.Recorded, 1, 1000);
			}

			return b;
		});
	}

	[Theory]
	[InlineData(250)]
	[InlineData(110)]
	public void OutlinedText(int alpha)
	{
		AssertSame(1, () => Draw(true, g =>
		{
			// Another font takes its place where it is missing.
			using Font font = new("DejaVu Sans", 15);
			FontFamily family = font.FontFamily;
			using GraphicsPath path = new();
			for (int i = 0; i < 12; i++)
			{
				path.AddString("The outlines of a page of text", family, 0, 15, new PointF(3.3F, i * 16.4F), StringFormat.GenericDefault);
			}

			// The GPU works out the coverage of opaque lines itself.
			using Pen pen = new(Color.FromArgb(alpha, 20, 30, 140), 1);
			g.FillPath(Brushes.Gold, path);
			g.DrawPath(pen, path);
		}));
	}

	[Fact]
	public void PartsOfAPictureFollowEachOther()
	{
		AssertSame(1, () => Draw(false, g =>
		{
			// More than the first parts hold, each over those before.
			Random random = new(3);
			for (int i = 0; i < 7000; i++)
			{
				using SolidBrush brush = new(Color.FromArgb(255, random.Next(256), random.Next(256), random.Next(256)));
				g.FillRectangle(brush, random.Next(Width), random.Next(Height), 1 + random.Next(30), 1 + random.Next(30));
			}
		}));
	}

	[Fact]
	public void ALargePicture()
	{
		AssertSame(1, () =>
		{
			// More than the 16 million pixels that other operations take.
			Bitmap b = new(4352, 4096, PixelFormat.Format32bppPArgb);
			using (Graphics g = Graphics.FromImage(b))
			{
				g.SmoothingMode = SmoothingMode.AntiAlias;
				g.Clear(Color.White);
				g.FillPolygon(Brushes.Navy, [new PointF(3.5F, 7.25F), new PointF(4300, 900), new PointF(3100.5F, 4090), new PointF(60, 2500)]);
			}

			Assert.Equal(GpuAcceleration.Mode == GpuMode.Full, b.Raster.Remote is not null);
			return b;
		});
	}

	private static GraphicsPath Shapes()
	{
		Random random = new(7);
		GraphicsPath path = new(FillMode.Alternate);
		for (int i = 0; i < 400; i++)
		{
			float x = random.Next(-50, Width * 10) / 10F, y = random.Next(-50, Height * 10) / 10F, size = 3 + (random.Next(120) / 10F);
			if (i % 2 == 0)
			{
				path.AddEllipse(x, y, size, size);
				path.AddEllipse(x + 1, y + 1, size - 2, size - 2);
			}
			else
			{
				path.AddPolygon(new[] { new PointF(x, y), new PointF(x + size, y + 3), new PointF(x + 2, y + size) });
			}
		}

		return path;
	}

	private static Bitmap Draw(bool smooth, Action<Graphics> draw)
	{
		Bitmap b = new(Width, Height, PixelFormat.Format32bppPArgb);
		using Graphics g = Graphics.FromImage(b);
		g.Clear(Color.FromArgb(255, 240, 230, 200));
		g.SmoothingMode = smooth ? SmoothingMode.AntiAlias : SmoothingMode.None;
		draw(g);
		return b;
	}
}
