// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Gpu.Tests;

/// <summary>Opaque lines, whose segments the GPU calculates the coverage of.</summary>
public class StrokeTests : GpuTest
{
	private const int Size = 300;

	private static readonly Dictionary<string, Action<Graphics, Pen>> Lines = new()
	{
		["zigzag"] = (g, pen) =>
		{
			PointF[] points = new PointF[18];
			for (int i = 0; i < points.Length; i++)
			{
				points[i] = new PointF(12.3F + (i * 15), i % 2 == 0 ? 30.2F : 60 + (i * 9));
			}

			g.DrawLines(pen, points);
		},
		["wave"] = (g, pen) =>
		{
			PointF[] points = new PointF[150];
			for (int i = 0; i < points.Length; i++)
			{
				points[i] = new PointF(10.2F + (i * 1.8F), 140.4F + (60 * MathF.Sin(i * 0.17F)));
			}

			g.DrawLines(pen, points);
		},
		["closed"] = (g, pen) =>
		{
			g.DrawPolygon(pen, new PointF[] { new(20.3F, 20.1F), new(160, 30), new(100, 170.7F), new(60, 60) });
			g.DrawEllipse(pen, 180, 180, 90, 70);
			using GraphicsPath path = new();
			path.AddRectangle(new RectangleF(190.5F, 40.25F, 60, 51));
			path.AddPie(200, 105, 70, 60, 20, 250);
			g.DrawPath(pen, path);
		},
		["curves"] = (g, pen) =>
		{
			g.DrawBezier(pen, 10, 290, 50, -60, 120, 320, 290, 15);
			g.DrawArc(pen, 40, 40, 200, 220, 20, 250);
		},
		["short"] = (g, pen) =>
		{
			for (int i = 0; i < 100; i++)
			{
				float x = 15.13F + (i % 10 * 28.37F), y = 15.2F + (i / 10 * 28.3F);
				g.DrawLines(pen, new PointF[] { new(x, y), new(x + (4 * MathF.Cos(i)), y + (4 * MathF.Sin(i))), new(x + (7 * MathF.Cos(i + 0.7F)), y + (7 * MathF.Sin(i + 0.7F))) });
			}
		},
	};

	public static TheoryData<string, LineJoin, LineCap, float> Pens()
	{
		TheoryData<string, LineJoin, LineCap, float> data = new();
		foreach (string name in Lines.Keys)
		{
			data.Add(name, LineJoin.Round, LineCap.Flat, 1);
			data.Add(name, LineJoin.Round, LineCap.Round, 1.5F);
			data.Add(name, LineJoin.Miter, LineCap.Square, 3);
			data.Add(name, LineJoin.Round, LineCap.Round, 8);
			data.Add(name, LineJoin.Miter, LineCap.Flat, 8);
		}

		return data;
	}

	/// <summary>The pixels are close to the covered area, which the average of a picture of eight times the size gives.</summary>
	[Theory]
	[MemberData(nameof(Pens))]
	public void TheCoverageIsTheArea(string name, LineJoin join, LineCap cap, float width)
	{
		const int Scale = 8;
		Start();
		Bitmap Draw(int scale, float line)
		{
			Bitmap b = new(Size * scale, Size * scale, PixelFormat.Format32bppPArgb);
			using Graphics g = Graphics.FromImage(b);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			g.PixelOffsetMode = PixelOffsetMode.Half;
			g.StrictPixelOffset = true;
			g.Clear(Color.White);
			g.ScaleTransform(scale, scale);
			using Pen pen = new(Color.Black, line) { LineJoin = join, StartCap = cap, EndCap = cap, MiterLimit = 30 };
			Lines[name](g, pen);
			return b;
		}

		GpuAcceleration.Mode = GpuMode.Off;

		// A line of one pixel is not one pixel wide in the large picture, but one of its pixels.
		using Bitmap large = Draw(Scale, width <= 1 ? 1.0001F : width);
		uint[] exact = Pixels(large);
		GpuAcceleration.Mode = GpuMode.Full;
		using Bitmap gpu = Draw(1, width);
		Assert.NotNull(gpu.Raster.Remote);
		uint[] pixels = Pixels(gpu);
		double sum = 0;
		int edges = 0, far = 0;
		for (int i = 0; i < pixels.Length; i++)
		{
			double area = 0;
			for (int y = 0; y < Scale; y++)
			{
				for (int x = 0; x < Scale; x++)
				{
					area += exact[(((i / Size * Scale) + y) * Size * Scale) + (i % Size * Scale) + x] & 255;
				}
			}

			area /= Scale * Scale;
			double difference = Math.Abs((pixels[i] & 255) - area);
			sum += difference;
			edges += area is > 0 and < 255 ? 1 : 0;
			far += difference > 32 ? 1 : 0;

			// Inside a sharp corner a pixel has parts of two segments, and the GPU takes the nearest.
			Assert.True(difference <= 90, $"({i % Size}, {i / Size}): {area:0.0} expected, GPU {pixels[i] & 255}");
		}

		Assert.True(sum <= 8 * edges && far <= Math.Max(4, edges / 20), $"{edges} pixels at the edges: the mean difference is {sum / edges:0.00}, {far} are far off");
	}

	[Fact]
	public void TheClipCutsLines()
	{
		Start();
		GpuAcceleration.Mode = GpuMode.Full;
		using Bitmap b = new(Size, Size, PixelFormat.Format32bppPArgb);
		using Graphics g = Graphics.FromImage(b);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.Clear(Color.White);
		g.SetClip(new Rectangle(50, 60, 100, 90));
		using Pen pen = new(Color.Red, 9);
		g.DrawLines(pen, new PointF[] { new(-500, 20), new(140, 100), new(20, 400), new(70, 70) });
		Assert.NotNull(b.Raster.Remote);
		uint[] pixels = Pixels(b);
		int inside = 0;
		for (int i = 0; i < pixels.Length; i++)
		{
			if (pixels[i] != 0xFFFFFFFF)
			{
				Assert.True(new Rectangle(50, 60, 100, 90).Contains(i % Size, i / Size), $"({i % Size}, {i / Size}) changed");
				inside++;
			}
		}

		Assert.InRange(inside, 800, 5000);
	}

	/// <summary>Shapes before and after the lines stay below and above them.</summary>
	[Fact]
	public void LinesKeepTheirOrder()
	{
		Start();
		GpuAcceleration.Mode = GpuMode.Full;
		using Bitmap b = new(Size, Size, PixelFormat.Format32bppPArgb);
		using Graphics g = Graphics.FromImage(b);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		using Pen red = new(Color.Red, 20), blue = new(Color.Blue, 20);
		g.Clear(Color.White);
		g.FillRectangle(Brushes.Green, 0, 0, 200, 200);
		g.DrawLines(red, new PointF[] { new(10, 100), new(150, 100), new(290, 100) });
		g.FillRectangle(Brushes.Gold, 90, 80, 20, 40);
		g.DrawLines(blue, new PointF[] { new(150, 10), new(150, 150), new(150, 290) });
		Assert.NotNull(b.Raster.Remote);
		Assert.Equal(Color.Red.ToArgb(), b.GetPixel(50, 100).ToArgb());
		Assert.Equal(Color.Gold.ToArgb(), b.GetPixel(100, 100).ToArgb());
		Assert.Equal(Color.Blue.ToArgb(), b.GetPixel(150, 100).ToArgb());
		Assert.Equal(Color.Red.ToArgb(), b.GetPixel(250, 100).ToArgb());
		Assert.Equal(Color.Green.ToArgb(), b.GetPixel(20, 20).ToArgb());
	}

	/// <summary>A centre that is as far from every segment of a closed line still belongs to one.</summary>
	[Theory]
	[InlineData(4)]
	[InlineData(12)]
	public void AWideClosedLineHasNoHole(int corners)
	{
		Start();
		GpuAcceleration.Mode = GpuMode.Full;
		using Bitmap b = new(Size, Size, PixelFormat.Format32bppPArgb);
		using Graphics g = Graphics.FromImage(b);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.PixelOffsetMode = PixelOffsetMode.Half;
		g.StrictPixelOffset = true;
		g.Clear(Color.White);
		PointF[] points = new PointF[corners];
		for (int i = 0; i < corners; i++)
		{
			points[i] = new PointF(150.5F + (20 * MathF.Cos(i * 2 * MathF.PI / corners)), 150.5F + (20 * MathF.Sin(i * 2 * MathF.PI / corners)));
		}

		using Pen pen = new(Color.Black, 60) { LineJoin = LineJoin.Round };
		g.DrawPolygon(pen, points);
		for (int y = 135; y < 166; y++)
		{
			for (int x = 135; x < 166; x++)
			{
				Assert.Equal(Color.Black.ToArgb(), b.GetPixel(x, y).ToArgb());
			}
		}
	}
}
