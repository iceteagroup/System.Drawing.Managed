// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Gpu.Tests;

/// <summary>Hatch patterns, which the GPU repeats.</summary>
public sealed class HatchTests : GpuTest
{
	/// <summary>The edges of an ellipse, which the GPU calculates, differ with every brush.</summary>
	[Theory]
	[InlineData(0, 0, 255)]
	[InlineData(3, 5, 255)]
	[InlineData(-11, -2, 90)]
	public void ShapesWithAPattern(int originX, int originY, int alpha)
	{
		AssertSame(1, () =>
		{
			Bitmap bitmap = new(300, 260, PixelFormat.Format32bppPArgb);
			using Graphics g = Graphics.FromImage(bitmap);
			g.RenderingOrigin = new Point(originX, originY);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using HatchBrush cross = new(HatchStyle.DiagonalCross, Color.FromArgb(alpha, Color.DarkGreen), Color.LightYellow);
			using HatchBrush brick = new(HatchStyle.HorizontalBrick, Color.Navy, Color.FromArgb(alpha, 255, 200, 9));
			g.FillEllipse(cross, 10, 10, 200, 150);
			g.FillRectangle(brick, 40, 60, 181, 120);
			g.FillPolygon(cross, new[] { new Point(120, 30), new Point(250, 90), new Point(130, 250) });
			using Pen pen = new(brick, 9);
			g.DrawLine(pen, 5, 200, 240, 170);
			return bitmap;
		}, others: 1000);
	}

	[Fact]
	public void APatternOverTheWholePicture()
	{
		AssertSame(0, () =>
		{
			Bitmap bitmap = new(300, 260, PixelFormat.Format32bppPArgb);
			using Graphics g = Graphics.FromImage(bitmap);
			using HatchBrush hatch = new(HatchStyle.Plaid, Color.Navy, Color.White);
			g.FillRectangle(hatch, -5, -5, 2000, 2000);
			return bitmap;
		});
	}
}
