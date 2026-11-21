// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using Xunit;

namespace System.Drawing.Engine.Tests.W2;

/// <summary>Tests of the raster pieces added for wiring Graphics to the engine (stream W2).</summary>
public class RasterWiringTests
{
	[Fact]
	public void PolylinesRasterizeLikeContours()
	{
		PointF[] star = { new(10, 2), new(14, 18), new(2, 7), new(18, 7), new(6, 18) };
		var lines = new Polylines();
		lines.BeginFigure();
		foreach (PointF p in star)
		{
			lines.Add(p);
		}

		lines.EndFigure(true);
		foreach (bool aa in new[] { true, false })
		{
			var a = new Grid(20, 20);
			var b = new Grid(20, 20);
			new Rasterizer().Rasterize(new[] { star }, FillRule.EvenOdd, new Rectangle(0, 0, 20, 20), aa, 0.5f, ref a);
			new Rasterizer().Rasterize(lines, FillRule.EvenOdd, new Rectangle(0, 0, 20, 20), aa, 0.5f, ref b);
			Assert.Equal(a.Cells, b.Cells);
		}
	}

	[Fact]
	public void BoxFilterCoverageHas32LevelsAndFullInteriors()
	{
		var grid = new Grid(10, 10);
		var lines = Figure(new(1, 1), new(7.5f, 1), new(7.5f, 6.25f), new(1, 6.25f));
		new SupersampleRasterizer().Rasterize(lines, FillRule.NonZero, new Rectangle(0, 0, 10, 10), 0.5f, ref grid);
		Assert.Equal(255, grid[3, 3]);
		Assert.Equal(0, grid[8, 3]);
		Assert.Equal(0, grid[0, 3]);

		// Half a pixel wide on the right: 4 of 8 sample columns; a quarter pixel tall at the bottom: 1 of 4 sample rows.
		Assert.Equal(128, grid[7, 3]);
		Assert.Equal(64, grid[3, 6]);
		foreach (byte v in grid.Cells)
		{
			int samples = (v * 32 + 127) / 255;
			Assert.Equal(v, (byte)(((samples * 255) + 16) / 32));
		}
	}

	[Fact]
	public void BoxFilterFollowsTheFillRule()
	{
		var grid = new Grid(12, 12);
		var lines = Figure(new(1, 1), new(11, 1), new(11, 11), new(1, 11));
		lines.BeginFigure();
		foreach (PointF p in new PointF[] { new(3, 3), new(9, 3), new(9, 9), new(3, 9) })
		{
			lines.Add(p);
		}

		lines.EndFigure(true);
		new SupersampleRasterizer().Rasterize(lines, FillRule.EvenOdd, new Rectangle(0, 0, 12, 12), 0.5f, ref grid);
		Assert.Equal(0, grid[5, 5]);
		Assert.Equal(255, grid[2, 5]);
		var winding = new Grid(12, 12);
		new SupersampleRasterizer().Rasterize(lines, FillRule.NonZero, new Rectangle(0, 0, 12, 12), 0.5f, ref winding);
		Assert.Equal(255, winding[5, 5]);
	}

	[Fact]
	public void AliasedHairlinesDrawOnePixelPerStep()
	{
		var grid = new Grid(20, 20);
		var lines = new Polylines();
		lines.BeginFigure();
		lines.Add(new PointF(2, 5));
		lines.Add(new PointF(12, 5));
		lines.Add(new PointF(12, 15));
		lines.EndFigure(false);
		new HairlineRasterizer().Rasterize(lines, new Rectangle(0, 0, 20, 20), false, 0f, ref grid);
		for (int x = 0; x < 20; x++)
		{
			Assert.Equal(x is >= 2 and <= 12 ? 255 : 0, grid[x, 5]);
		}

		for (int y = 5; y <= 15; y++)
		{
			Assert.Equal(255, grid[12, y]);
		}

		Assert.Equal(0, grid[12, 16]);
		Assert.Equal(0, grid[13, 10]);
	}

	[Fact]
	public void AntialiasedHairlineSplitsCoverageBetweenTwoPixels()
	{
		var grid = new Grid(20, 20);
		var lines = new Polylines();
		lines.BeginFigure();
		lines.Add(new PointF(2, 5.25f));
		lines.Add(new PointF(12, 5.25f));
		lines.EndFigure(false);
		new HairlineRasterizer().Rasterize(lines, new Rectangle(0, 0, 20, 20), true, 0f, ref grid);
		Assert.InRange(grid[6, 5], 190, 192);
		Assert.InRange(grid[6, 6], 63, 65);
		Assert.Equal(0, grid[6, 4]);
	}

	[Theory]
	[InlineData((int)PixelLayout.Format16bppRgb565)]
	[InlineData((int)PixelLayout.Format16bppRgb555)]
	[InlineData((int)PixelLayout.Format48bppRgb)]
	[InlineData((int)PixelLayout.Format64bppArgb)]
	[InlineData((int)PixelLayout.Format64bppPArgb)]
	public void WideAndPackedLayoutsAreDrawnThroughSpanConversion(int layoutValue)
	{
		var layout = (PixelLayout)layoutValue;
		var buffer = new PixelBuffer(8, 4, layout);
		var compositor = new Compositor(buffer);
		compositor.FillRectangle(new Rectangle(0, 0, 8, 4), 0xFF204080);
		compositor.FillRectangle(new Rectangle(2, 1, 3, 2), 0x80FFFFFF);
		uint[] row = new uint[8];
		PixelConverter.ToArgb(layout, buffer.Row(1), 0, default, row);
		Assert.InRange((int)(row[0] & 0xFF), 0x78, 0x88);
		Assert.InRange((int)(row[3] & 0xFF), 0xB8, 0xC8);
		Assert.Equal(0xFFu, row[3] >> 24);
	}

	[Fact]
	public void TranslucentCopyOnOpaqueLayoutsIsOverBlack()
	{
		var buffer = new PixelBuffer(4, 1, PixelLayout.Format24bppRgb);
		var compositor = new Compositor(buffer);
		compositor.Clear(0x80FF0000);
		Assert.Equal(0x80, buffer.Row(0)[2]);
		Assert.Equal(0, buffer.Row(0)[1]);
	}

	[Fact]
	public void SolidOverStraightArgbMatchesThePremultipliedPath()
	{
		uint[] colours = { 0x00000000, 0xFF102030, 0x80FF8000, 0x01020304, 0xFEFFFFFF, 0x40404040 };
		foreach (uint dest in colours)
		{
			foreach (uint source in colours)
			{
				foreach (byte coverage in new byte[] { 255, 128, 3 })
				{
					var direct = new PixelBuffer(9, 1, PixelLayout.Format32bppArgb);
					var reference = new PixelBuffer(9, 1, PixelLayout.Format32bppPArgb);
					for (int x = 0; x < 9; x++)
					{
						Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(direct.Row(0))[x] = dest;
						Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(reference.Row(0))[x] = PixelMath.Premultiply(dest);
					}

					var a = new Compositor(direct);
					a.SetSource(source);
					a.BlendRun(0, 0, 9, coverage);
					var b = new Compositor(reference);
					b.SetSource(source);
					b.BlendRun(0, 0, 9, coverage);
					uint got = Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(direct.Row(0))[4];
					uint expected = Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(reference.Row(0))[4];
					Assert.True(PixelMath.Premultiply(got) == expected || got == dest, $"dest {dest:X8} source {source:X8} coverage {coverage}");
				}
			}
		}
	}

	private static Polylines Figure(params PointF[] points)
	{
		var lines = new Polylines();
		lines.BeginFigure();
		foreach (PointF p in points)
		{
			lines.Add(p);
		}

		lines.EndFigure(true);
		return lines;
	}

	private struct Grid : ICoverageSink
	{
		public Grid(int width, int height)
		{
			this.Width = width;
			this.Cells = new byte[width * height];
		}

		public int Width { get; }

		public byte[] Cells { get; }

		public readonly byte this[int x, int y] => this.Cells[(y * this.Width) + x];

		public void Span(int y, int x, ReadOnlySpan<byte> coverage) => coverage.CopyTo(this.Cells.AsSpan((y * this.Width) + x));

		public void Run(int y, int x, int length, byte coverage) => this.Cells.AsSpan((y * this.Width) + x, length).Fill(coverage);
	}
}
