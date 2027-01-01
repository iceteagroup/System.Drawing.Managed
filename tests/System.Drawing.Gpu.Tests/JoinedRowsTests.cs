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

	/// <summary>A large upright rectangle of a photo or a polygon has the pixels whose centres are inside, with any fraction.</summary>
	[Theory]
	[InlineData(PixelOffsetMode.None)]
	[InlineData(PixelOffsetMode.Half)]
	public void AnUprightRectangleAtAFraction(PixelOffsetMode offset)
	{
		foreach (float move in new[] { -20.5F, -0.25F, 0F, 0.499F, 0.5F, 0.501F, 7.75F })
		{
			AssertSame(2, () => Draw(false, g =>
			{
				using Bitmap photo = new(280, 270, PixelFormat.Format32bppPArgb);
				using (Graphics on = Graphics.FromImage(photo))
				{
					on.Clear(Color.Teal);
				}

				g.PixelOffsetMode = offset;
				g.InterpolationMode = InterpolationMode.NearestNeighbor;
				g.DrawImage(photo, move, move + 3, 280, 270);
				g.SetClip(new Rectangle(0, 0, 300, 290));
				using SolidBrush brush = new(Color.FromArgb(90, Color.Red));
				g.FillPolygon(brush, [new PointF(move + 30, move + 5), new PointF(move + 30, move + 300), new PointF(move + 290.5F, move + 300), new PointF(move + 290.5F, move + 5)]);
			}));
		}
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
	[InlineData("turned", 1)]
	[InlineData("over the edge", 1)]
	[InlineData("skewed", 1)]
	[InlineData("mirrored", 1)]
	[InlineData("half a pixel", 1)]
	[InlineData("replaces", 1)]
	[InlineData("colour", 1)]
	[InlineData("gradient", 1)]
	[InlineData("clip around it", 1)]
	[InlineData("clip", 50)]
	[InlineData("other clip", 50)]
	public void ALargeTurnedRectangleIsOnePiece(string name, int most)
	{
		using Bitmap photo = Picture(360, 260);
		AssertSame(2, others: 30, draw: () =>
		{
			Bitmap b = new(480, 480, PixelFormat.Format32bppPArgb);
			using Graphics g = Graphics.FromImage(b);
			g.FillRectangle(Brushes.SteelBlue, 100, 0, 200, 480);
			switch (name)
			{
				case "clip around it": g.SetClip(new Rectangle(1, 1, 478, 478)); break;
				case "clip": g.SetClip(new Rectangle(90, 80, 200, 330)); break;
				case "other clip": g.ExcludeClip(new Rectangle(150, 180, 90, 90)); break;
				case "half a pixel": g.PixelOffsetMode = PixelOffsetMode.Half; break;
				case "replaces": g.CompositingMode = CompositingMode.SourceCopy; break;
			}

			g.TranslateTransform(name == "over the edge" ? 130 : 240, 240);
			if (name == "skewed")
			{
				using Matrix skew = new(1, 0.1F, 0.3F, 1, 0, 0);
				g.MultiplyTransform(skew);
			}
			else
			{
				g.RotateTransform(33);
			}

			if (name == "mirrored")
			{
				g.ScaleTransform(-1, 1);
			}

			Rectangle place = new(-180, -130, 360, 260);
			using SolidBrush color = new(Color.FromArgb(120, 200, 30, 90));
			using LinearGradientBrush gradient = new(place, Color.Red, Color.FromArgb(90, Color.Navy), 20F);
			switch (name)
			{
				case "colour": g.FillRectangle(color, place); break;
				case "gradient": g.FillRectangle(gradient, place); break;
				default: g.DrawImage(photo, place); break;
			}

			if (b.Raster.Remote is GpuPicture picture)
			{
				Assert.InRange(picture.Recorded, 1, 1 + most);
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
