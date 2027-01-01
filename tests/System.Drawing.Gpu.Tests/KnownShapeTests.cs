// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;
using KnownShapes = System.Drawing.Engine.Raster.KnownShapes;

namespace System.Drawing.Gpu.Tests;

/// <summary>Filled paths that are drawn again with the coverage of the last time.</summary>
public class KnownShapeTests : GpuTest
{
	private const int Size = 320;

	/// <summary>The third time has the pixels of the first, and those of the CPU, between other shapes and in another picture.</summary>
	[Theory]
	[InlineData(true, FillMode.Alternate)]
	[InlineData(true, FillMode.Winding)]
	[InlineData(false, FillMode.Alternate)]
	public void TheSamePathAgain(bool smooth, FillMode mode)
	{
		KnownShapes.Clear();
		using GraphicsPath path = Star(mode);
		for (int i = 0; i < 4; i++)
		{
			AssertSame(1, () => Draw(smooth, g =>
			{
				// Data before the shape: its own has another offset every time.
				for (int k = 0; k < i; k++)
				{
					g.FillPie(Brushes.Gold, 20 + (40 * k), 20, 33, 31, 10, 200);
				}

				g.FillPath(Brushes.Navy, path);
				g.FillPath(Brushes.Crimson, path);
			}));
		}

		Assert.True(KnownShapes.Bytes > 0);
	}

	[Fact]
	public void WhatTheCoverageDependsOn()
	{
		KnownShapes.Clear();
		using GraphicsPath path = Star(FillMode.Alternate), other = Star(FillMode.Winding);
		Action<Graphics>[] changes =
		{
			_ => { },
			g => g.TranslateTransform(3.25F, 1),
			g => g.ScaleTransform(0.5F, 0.75F),
			g => g.SetClip(new Rectangle(40, 50, 120, 90)),
			g => g.PixelOffsetMode = PixelOffsetMode.Half,
			g => g.SmoothingMode = SmoothingMode.None,
		};
		for (int i = 0; i < 3; i++)
		{
			foreach (Action<Graphics> change in changes)
			{
				foreach (GraphicsPath one in new[] { path, other })
				{
					AssertSame(1, () => Draw(true, g =>
					{
						g.StrictPixelOffset = true;
						change(g);
						g.FillPath(Brushes.Navy, one);
					}));
				}
			}
		}
	}

	/// <summary>A blurred path too, in other colours, with another blur, and together with others.</summary>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ABlurredPathAgain(bool smooth)
	{
		KnownShapes.Clear();
		using GraphicsPath path = Star(FillMode.Winding);
		using LinearGradientBrush gradient = new(new Point(0, 0), new Point(Size, 0), Color.Navy, Color.Gold);
		Action<Graphics>[] draws =
		{
			g => g.FillPath(Brushes.Navy, path),
			g => g.FillPath(Brushes.Crimson, path),
			g => g.FillPath(gradient, path),
			g => g.BlurRadius = 9,
			g => g.SetClip(new Rectangle(40, 50, 120, 90)),
			g => g.TranslateTransform(-90, 30),
			g => g.AdditiveBlending = true,
		};
		Start();
		GpuAcceleration.Mode = GpuMode.Full;
		Bitmap DrawAll(Action<Graphics> change) => Draw(smooth, g =>
		{
			g.BlurRadius = 6;
			change(g);
			g.FillPath(Brushes.Teal, path);
		});
		foreach (Action<Graphics> change in draws)
		{
			// Every shape is new here, and known from the third time on.
			KnownShapes.Clear();
			using Bitmap first = DrawAll(change);
			uint[] expected = Pixels(first);
			for (int i = 0; i < 3; i++)
			{
				using Bitmap again = DrawAll(change);
				Assert.Equal(expected, Pixels(again));
			}
		}

		Assert.True(KnownShapes.Bytes > 0);
	}

	/// <summary>Strokes, with what else their coverage depends on. The colour is translucent: the GPU calculates the others.</summary>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AStrokeAgain(bool smooth)
	{
		KnownShapes.Clear();
		using GraphicsPath path = Star(FillMode.Winding), curves = new();
		curves.AddEllipse(20, 30, 250, 200);
		curves.AddBezier(10, 10, 300, 40, 20, 250, 280, 300);
		curves.AddEllipse(160, 130, 90, 80);
		using LinearGradientBrush gradient = new(new Point(0, 0), new Point(Size, 0), Color.Navy, Color.Gold);
		Action<Graphics, Pen>[] changes =
		{
			(_, _) => { },
			(_, pen) => pen.Width = 7,
			(_, pen) => (pen.Width, pen.LineJoin) = (7, LineJoin.Round),
			(_, pen) => (pen.Width, pen.EndCap) = (7, LineCap.ArrowAnchor),
			(_, pen) => pen.DashStyle = DashStyle.Dash,
			(_, pen) => pen.DashPattern = new[] { 5F, 2 },
			(_, pen) => pen.DashPattern = new[] { 2F, 5 },
			(_, pen) => pen.ScaleTransform(5, 1),
			(_, pen) => pen.Color = Color.FromArgb(90, Color.Crimson),
			(_, pen) => pen.Brush = gradient,
			(g, _) => g.TranslateTransform(3.25F, 1),
			(g, _) => g.SetClip(new Rectangle(40, 50, 120, 90)),
		};
		for (int i = 0; i < 4; i++)
		{
			foreach (Action<Graphics, Pen> change in changes)
			{
				foreach (GraphicsPath one in new[] { path, curves })
				{
					AssertSame(1, () => Draw(smooth, g =>
					{
						using Pen pen = new(Color.FromArgb(200, Color.Navy));
						change(g, pen);
						g.DrawPath(pen, one);
						g.FillPath(Brushes.Gold, one);
					}));
				}
			}
		}

		Assert.True(KnownShapes.Bytes > 0);
	}

	/// <summary>The data of many known shapes needs more memory than the recording has.</summary>
	[Fact]
	public void ManyAgain()
	{
		KnownShapes.Clear();
		List<GraphicsPath> paths = new();
		for (int i = 0; i < 100; i++)
		{
			GraphicsPath path = new(FillMode.Winding);
			path.AddEllipse((i % 10 * 32) + 1.3F, (i / 10 * 32) + 1.6F, 29, 28);
			path.AddEllipse((i % 10 * 32) + 9.3F, (i / 10 * 32) + 4.6F, 17, 21);
			paths.Add(path);
		}

		// One by one they are kept, all in one picture make it grow.
		foreach (GraphicsPath path in paths)
		{
			AssertSame(1, () => Draw(true, g => g.FillPath(Brushes.Navy, path)));
			AssertSame(1, () => Draw(true, g => g.FillPath(Brushes.Navy, path)));
		}

		AssertSame(1, () => Draw(true, g => paths.ForEach(path => g.FillPath(Brushes.Navy, path))));
		paths.ForEach(path => path.Dispose());
	}

	/// <summary>An ellipse whose edge is not smooth: the GPU calculates it under a wide blur.</summary>
	[Theory]
	[InlineData(8F)]
	[InlineData(12F)]
	[InlineData(16F)]
	[InlineData(40F)]
	public void ABlurredEllipseWithHardEdges(float radius)
		=> AssertSame(7, () => Draw(false, g =>
		{
			g.BlurRadius = radius;
			g.FillEllipse(Brushes.Navy, 60.25F, 70.5F, 130, 120);
			g.FillEllipse(Brushes.Crimson, 200, 200, 90, 91);
		}));

	/// <summary>A changed path is another one.</summary>
	[Fact]
	public void AMovedPoint()
	{
		KnownShapes.Clear();
		PointF[] points = new PointF[40];
		for (int i = 0; i < 12; i++)
		{
			for (int k = 0; k < points.Length; k++)
			{
				points[k] = new PointF(160 + ((60 + (k % 2 * 80) + (i / 3)) * MathF.Cos(k * 0.157F)), 160 + (140 * MathF.Sin(k * 0.157F)));
			}

			AssertSame(1, () => Draw(true, g => g.FillPolygon(Brushes.Navy, points)));
		}
	}

	[Fact]
	public void TheMemoryIsLimited()
	{
		Start();
		KnownShapes.Clear();
		GpuAcceleration.Mode = GpuMode.Full;
		using Bitmap b = new(Size, Size, PixelFormat.Format32bppPArgb);
		using Graphics g = Graphics.FromImage(b);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		for (int i = 0; i < 500; i++)
		{
			using GraphicsPath path = Star(FillMode.Alternate, i);
			for (int k = 0; k < 3; k++)
			{
				g.FillPath(Brushes.Navy, path);
			}
		}

		Assert.InRange(KnownShapes.Bytes, 1, 32L << 20);
		KnownShapes.Clear();
		Assert.Equal(0, KnownShapes.Bytes);
	}

	private static GraphicsPath Star(FillMode mode, int seed = 7)
	{
		Random random = new(seed);
		PointF[] points = new PointF[90];
		for (int i = 0; i < points.Length; i++)
		{
			points[i] = new PointF((float)random.NextDouble() * Size, (float)random.NextDouble() * Size);
		}

		GraphicsPath path = new(mode);
		path.AddPolygon(points);
		path.AddEllipse(50, 60, 200, 150);
		return path;
	}

	private static Bitmap Draw(bool smooth, Action<Graphics> draw)
	{
		Bitmap b = new(Size, Size, PixelFormat.Format32bppPArgb);
		using Graphics g = Graphics.FromImage(b);
		g.SmoothingMode = smooth ? SmoothingMode.AntiAlias : SmoothingMode.None;
		g.Clear(Color.White);
		draw(g);
		return b;
	}
}
