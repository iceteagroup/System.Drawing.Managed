// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine.Geometry;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.WinForms.Tests;

public class RoundedRectangleTests
{
	// GDI+ (System.Drawing.Common 9.0.23) golden paths/rounded-rectangle-points-corner-20: 19 points, from the top-right
	// arc; the -90..0 arc gets a second, degenerate Bézier.
	[Fact]
	public void PathIsFourArcsFromTheTopRightCornerClosed()
	{
		using GraphicsPath path = new();
		path.AddRoundedRectangle(new RectangleF(10, 10, 100, 50), new SizeF(20, 20));
		PointF[] points = path.PathPoints;
		byte[] types = path.PathTypes;

		Assert.Equal(19, points.Length);
		Assert.Equal(new byte[] { 0, 3, 3, 3, 3, 3, 3, 1, 3, 3, 3, 1, 3, 3, 3, 1, 3, 3, 131 }, types);
		Assert.Equal(new PointF(100, 10), Round(points[0]));
		Assert.Equal(new PointF(110, 20), Round(points[3]));
		Assert.Equal(new PointF(110, 20), Round(points[6]));
		Assert.Equal(new PointF(110, 50), Round(points[7]));
		Assert.Equal(new PointF(100, 60), Round(points[10]));
		Assert.Equal(new PointF(20, 60), Round(points[11]));
		Assert.Equal(new PointF(10, 50), Round(points[14]));
		Assert.Equal(new PointF(10, 20), Round(points[15]));
		Assert.Equal(new PointF(20, 10), Round(points[18]));
		RectangleF bounds = path.GetBounds();
		Assert.Equal(10, bounds.X, 3);
		Assert.Equal(10, bounds.Y, 3);
		Assert.Equal(100, bounds.Width, 3);
		Assert.Equal(50, bounds.Height, 3);
	}

	// GDI+ golden paths/rounded-rectangle-points-corner-30x10: on an ellipse the 90..180 arc also gets a degenerate
	// second Bézier (22 points).
	[Fact]
	public void EllipticalCornersHaveTwoDegenerateBeziers()
	{
		using GraphicsPath path = new();
		path.AddRoundedRectangle(new RectangleF(10, 10, 100, 50), new SizeF(30, 10));
		Assert.Equal(new byte[] { 0, 3, 3, 3, 3, 3, 3, 1, 3, 3, 3, 1, 3, 3, 3, 3, 3, 3, 1, 3, 3, 131 }, path.PathTypes);
		Assert.Equal(new PointF(95, 10), Round(path.PathPoints[0]));
	}

	[Fact]
	public void IntegerOverloadMatchesFloat()
	{
		using GraphicsPath a = new();
		using GraphicsPath b = new();
		a.AddRoundedRectangle(new Rectangle(3, 4, 50, 30), new Size(8, 6));
		b.AddRoundedRectangle(new RectangleF(3, 4, 50, 30), new SizeF(8, 6));
		Assert.Equal(b.PathPoints, a.PathPoints);
		Assert.Equal(b.PathTypes, a.PathTypes);
	}

	[Fact]
	public void PublicPathFollowsTheEngineGeometryApartFromDegeneratePieces()
	{
		using GraphicsPath path = new();
		path.AddRoundedRectangle(new RectangleF(5, 7, 61, 33), new SizeF(14, 9));
		var geometry = new PathGeometry();
		geometry.AddRoundedRectangle(new RectangleF(5, 7, 61, 33), new SizeF(14, 9));
		Assert.Equal(path.PathPoints[0].X, geometry.Points[0].X, 3);
		Assert.Equal(path.PathPoints[0].Y, geometry.Points[0].Y, 3);
		Assert.Equal(path.GetBounds().Width, geometry.GetBounds().Width, 3);
		Assert.Equal(path.GetBounds().Height, geometry.GetBounds().Height, 3);
	}

	// GDI+ golden paths/rounded-rectangle-points-corner-larger-than-rect: no clamping, bounds (-40, -40, 200, 150).
	[Fact]
	public void CornerLargerThanTheRectangleIsNotClamped()
	{
		using GraphicsPath path = new();
		path.AddRoundedRectangle(new RectangleF(10, 10, 100, 50), new SizeF(300, 200));
		RectangleF bounds = path.GetBounds();
		Assert.Equal(-40, bounds.X, 2);
		Assert.Equal(-40, bounds.Y, 2);
		Assert.Equal(200, bounds.Width, 2);
		Assert.Equal(150, bounds.Height, 2);
		Assert.Equal(22, path.PointCount);
	}

	// GDI+ goldens paths/rounded-rectangle-points-corner-zero, -zero-width and -negative: AddArc throws, nothing added.
	[Theory]
	[InlineData(0, 0)]
	[InlineData(0, 12)]
	[InlineData(10, 0)]
	[InlineData(-20, -20)]
	public void EmptyOrNegativeCornerThrows(float w, float h)
	{
		using GraphicsPath path = new();
		ArgumentException ex = Assert.Throws<ArgumentException>(() => path.AddRoundedRectangle(new RectangleF(1, 2, 30, 20), new SizeF(w, h)));
		Assert.Equal("Parameter is not valid.", ex.Message);
		Assert.Equal(0, path.PointCount);

		using Bitmap bitmap = new(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		Assert.Throws<ArgumentException>(() => g.FillRoundedRectangle(Brushes.Red, new RectangleF(1, 2, 30, 20), new SizeF(w, h)));
		Assert.Throws<ArgumentException>(() => g.DrawRoundedRectangle(Pens.Red, new RectangleF(1, 2, 30, 20), new SizeF(w, h)));
	}

	// GDI+ golden paths/rounded-rectangle-points-after-open-figure: a new closed figure, then AddLine starts another.
	[Fact]
	public void NewFigureAfterAnOpenFigure()
	{
		using GraphicsPath path = new();
		path.AddLine(0, 0, 5, 5);
		path.AddRoundedRectangle(new RectangleF(10, 10, 40, 20), new SizeF(8, 8));
		path.AddLine(60, 60, 70, 70);
		Assert.Equal(23, path.PointCount);
		Assert.Equal((byte)PathPointType.Start, path.PathTypes[2]);
		Assert.Equal(131, path.PathTypes[20]);
		Assert.Equal((byte)PathPointType.Start, path.PathTypes[21]);
	}

	[Fact]
	public void FillAndDrawPixels()
	{
		using Bitmap bitmap = new(80, 60, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.FillRoundedRectangle(Brushes.Red, new Rectangle(10, 10, 60, 40), new Size(30, 30));
			g.DrawRoundedRectangle(Pens.Blue, new RectangleF(10, 10, 60, 40), new SizeF(30, 30));
		}

		Assert.Equal(0, bitmap.GetPixel(11, 11).A);
		Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(40, 30).ToArgb());
		Assert.Equal(Color.Blue.ToArgb(), bitmap.GetPixel(40, 10).ToArgb());
		Assert.Equal(Color.Blue.ToArgb(), bitmap.GetPixel(10, 30).ToArgb());
		Assert.Equal(Color.Red.ToArgb(), bitmap.GetPixel(12, 30).ToArgb());
	}

	[Fact]
	public void FillMatchesFillPathOfTheSamePath()
	{
		using Bitmap a = new(50, 40, PixelFormat.Format32bppArgb);
		using Bitmap b = new(50, 40, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(a))
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			g.FillRoundedRectangle(Brushes.Green, new RectangleF(2.5F, 3, 40, 30), new SizeF(12, 8));
		}

		using (Graphics g = Graphics.FromImage(b))
		using (GraphicsPath path = new())
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			path.AddRoundedRectangle(new RectangleF(2.5F, 3, 40, 30), new SizeF(12, 8));
			g.FillPath(Brushes.Green, path);
		}

		Assert.Equal(Pixels(b), Pixels(a));
	}

	[Fact]
	public void NullArgumentsThrow()
	{
		using Bitmap bitmap = new(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		Assert.Throws<ArgumentNullException>(() => g.FillRoundedRectangle(null!, new Rectangle(0, 0, 5, 5), new Size(2, 2)));
		Assert.Throws<ArgumentNullException>(() => g.DrawRoundedRectangle(null!, new RectangleF(0, 0, 5, 5), new SizeF(2, 2)));
	}

	internal static int[] Pixels(Bitmap bitmap)
	{
		int[] result = new int[bitmap.Width * bitmap.Height];
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				result[(y * bitmap.Width) + x] = bitmap.GetPixel(x, y).ToArgb();
			}
		}

		return result;
	}

	private static PointF Round(PointF p) => new(MathF.Round(p.X, 3), MathF.Round(p.Y, 3));
}
