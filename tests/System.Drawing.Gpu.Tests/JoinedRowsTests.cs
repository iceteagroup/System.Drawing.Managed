// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Gpu.Tests;

/// <summary>Shapes whose rows become a few pieces with slanted sides: they cover the same pixels.</summary>
public class JoinedRowsTests : GpuTest
{
	private const int Size = 320;

	public static TheoryData<int, bool> Polygons()
	{
		TheoryData<int, bool> data = new();
		for (int seed = 0; seed < 24; seed++)
		{
			data.Add(seed, false);
			data.Add(seed, true);
		}

		return data;
	}

	[Theory]
	[MemberData(nameof(Polygons))]
	public void APolygon(int seed, bool smooth)
	{
		Random random = new(seed);
		PointF[] points = new PointF[3 + (seed % 7)];
		for (int i = 0; i < points.Length; i++)
		{
			// Some are outside, some are close to the next one: long thin tips.
			points[i] = i > 0 && random.Next(4) == 0
				? new PointF(points[i - 1].X + (random.Next(40) / 10F), points[i - 1].Y + (random.Next(40) / 10F))
				: new PointF((random.Next(Size * 12) / 10F) - 30, (random.Next(Size * 12) / 10F) - 30);
		}

		AssertSame(smooth ? 1 : 0, () => Draw(smooth, g => g.FillPolygon(Brushes.Navy, points, FillMode.Alternate)));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void CurvesAndLines(bool smooth)
	{
		AssertSame(smooth ? 1 : 0, () => Draw(smooth, g =>
		{
			// The GPU works out the coverage of smooth opaque ones itself.
			int alpha = smooth ? 250 : 255;
			using Pen wide = new(Color.FromArgb(alpha, 20, 120, 60), 23), thin = new(Color.FromArgb(alpha, Color.Red), 1);
			g.DrawBezier(wide, 10, 300, 100, -200, 190, 500, 310, 20);
			g.DrawBezier(thin, 10, 20, 100, 500, 190, -200, 310, 280);
			g.FillPie(Brushes.Purple, 60, 60, 171, 143, 20, 250);
			if (!smooth)
			{
				// And that of a single smooth one whatever its colour.
				g.DrawLine(thin, 3, 5, 9, 317);
				g.DrawLine(thin, 3, 5, 317, 9);
			}
		}));
	}

	[Theory]
	[InlineData(45F)]
	[InlineData(0.3F)]
	[InlineData(89.6F)]
	[InlineData(-21F)]
	public void ARotatedPhotoIsAFewPieces(float angle)
	{
		using Bitmap photo = Picture(200, 150);
		AssertSame(2, () =>
		{
			Bitmap b = new(Size, Size, PixelFormat.Format32bppPArgb);
			using Graphics g = Graphics.FromImage(b);
			g.TranslateTransform(Size / 2, Size / 2);
			g.RotateTransform(angle);
			g.DrawImage(photo, -100, -75, 200, 150);
			if (b.Raster.Remote is GpuPicture picture)
			{
				Assert.InRange(picture.Recorded, 1, 24);
			}

			return b;
		});
	}

	[Theory]
	[InlineData(PixelFormat.Format32bppPArgb)]
	[InlineData(PixelFormat.Format32bppArgb)]
	public void AMaskedLayerStaysOnTheGpu(PixelFormat format)
	{
		AssertSame(2, () =>
		{
			Bitmap b = new(Size, Size, format);
			using (Graphics g = Graphics.FromImage(b))
			{
				g.Clear(Color.SteelBlue);
				g.FillEllipse(Brushes.Orange, 30, 40, 200, 220);
			}

			using LinearGradientBrush fade = new(new Point(0, 0), new Point(Size, 0), Color.Black, Color.Transparent);
			ImageEffects.ApplyOpacityMask(b, new Rectangle(0, 0, Size, Size), fade);
			return b;
		});
	}

	private static Bitmap Draw(bool smooth, Action<Graphics> draw)
	{
		Bitmap b = new(Size, Size, PixelFormat.Format32bppPArgb);
		using Graphics g = Graphics.FromImage(b);
		g.Clear(Color.White);
		g.SmoothingMode = smooth ? SmoothingMode.AntiAlias : SmoothingMode.None;
		draw(g);
		return b;
	}
}
