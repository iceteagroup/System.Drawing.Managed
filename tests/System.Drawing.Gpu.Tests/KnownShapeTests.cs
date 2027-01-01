// Copyright (c) Ice Tea Group LLC.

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
