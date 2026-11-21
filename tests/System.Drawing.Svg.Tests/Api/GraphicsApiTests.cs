// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using Xunit;

namespace System.Drawing.Svg.Tests.Api;

/// <summary>Graphics behaviours of real GDI+ ported from 4.2.</summary>
public class GraphicsApiTests
{
	[Fact]
	public void DrawPieWithAZeroSweepDrawsNothing()
	{
		// GDI+ draws nothing, not the radius to the start angle.
		using Bitmap bitmap = new(60, 60);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			using Pen pen = new(Color.Black, 3);
			g.DrawPie(pen, 10, 10, 40, 40, 0, 0);
			g.DrawPie(pen, new Rectangle(10, 10, 40, 40), 45, 0);
			g.DrawPie(pen, 10, 10, 40, 40, 90, 0);
		}

		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				Assert.Equal(0, bitmap.GetPixel(x, y).A);
			}
		}
	}

	[Theory]
	[InlineData(FillMode.Alternate)]
	[InlineData(FillMode.Winding)]
	public void DrawClosedCurveWithAFillModeIgnoresIt(FillMode fillMode)
	{
		// The overloads exist and, as documented for GDI+, the fill mode is required but ignored.
		PointF[] pointsF = [new(5, 5), new(55, 10), new(30, 55), new(10, 40)];
		Point[] points = Array.ConvertAll(pointsF, Point.Round);
		Assert.Equal(Draw(g => g.DrawClosedCurve(Pens.Black, pointsF, 0.3f)), Draw(g => g.DrawClosedCurve(Pens.Black, pointsF, 0.3f, fillMode)));
		Assert.Equal(Draw(g => g.DrawClosedCurve(Pens.Black, points, 0.7f)), Draw(g => g.DrawClosedCurve(Pens.Black, points, 0.7f, fillMode)));
	}

	private static int[] Draw(Action<Graphics> draw)
	{
		using Bitmap bitmap = new(60, 60);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			draw(g);
		}

		int[] argb = new int[bitmap.Width * bitmap.Height];
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				argb[(y * bitmap.Width) + x] = bitmap.GetPixel(x, y).ToArgb();
			}
		}

		Assert.Contains(argb, v => v != 0);
		return argb;
	}
}
