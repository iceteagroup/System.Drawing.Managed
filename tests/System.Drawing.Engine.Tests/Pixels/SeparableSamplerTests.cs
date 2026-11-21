// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Numerics;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Engine.Tests.Pixels;

/// <summary>The separable kernel path of <see cref="ImageSampler"/> (row ring, lazy conversion, box pre-reduction).</summary>
public class SeparableSamplerTests
{
	[Theory]
	[InlineData(3f, 1)]
	[InlineData(12f, 3)]
	[InlineData(40f, 10)]
	public void HighQualityBicubicMatchesDirectKernel(float scale, int box)
	{
		// A smooth image with some detail: the box pre-reduction stays within a few levels of the exact kernel.
		int w = (int)(48 * scale / 4) + 7, h = (int)(36 * scale / 4) + 5;
		PixelBuffer src = Smooth(w, h, PixelLayout.Format32bppArgb);
		Matrix3x2 m = Matrix3x2.CreateScale(scale, scale);
		using ImageSampler s = new ImageSampler(src, new RectangleF(0, 0, w, h), m, InterpolationKind.HighQualityBicubic, true, WrapModeKind.TileFlipXY);
		Assert.Equal((box, box), s.BoxSize);
		int ow = (int)(w / scale), oh = (int)(h / scale);
		uint[] row = new uint[ow];
		int worst = 0;
		for (int y = 0; y < oh; y++)
		{
			s.Sample(y, 0, row);
			for (int x = 0; x < ow; x++)
			{
				uint expected = Reference(src, scale, x, y);
				worst = Math.Max(worst, MaxChannelDifference(expected, row[x]));
			}
		}

		Assert.True(worst <= (box == 1 ? 1 : 4), $"max difference {worst}");
	}

	[Theory]
	[InlineData(3, 0.4f, 0f, false)]
	[InlineData(3, 1.7f, 0f, true)]
	[InlineData(3, 25f, 0f, false)]
	[InlineData(0, 3.3f, 0f, true)]
	[InlineData(1, 0.75f, 0f, false)]
	[InlineData(5, 0.4f, 0f, true)]
	[InlineData(5, 3.3f, 0f, false)]
	[InlineData(3, 2f, 6e8f, false)]
	[InlineData(5, 2f, 6e8f, true)]
	public void NearestAndBilinearRowsConvertedOnDemandMatchCopiedTexels(int interpolation, float scale, float shift, bool tile)
	{
		// An axis-aligned nearest or bilinear draw of a 24bpp source converts the two rows it reads instead of the
		// whole source; a premultiplied copy is sampled in place. Coordinates too large for the fixed-point row paths
		// (shift) fall back to the general path, which then copies the texels.
		InterpolationKind mode = (InterpolationKind)interpolation;
		PixelBuffer rgb = Smooth(120, 90, PixelLayout.Format24bppRgb);
		PixelBuffer pargb = new PixelBuffer(120, 90, PixelLayout.Format32bppPArgb);
		for (int y = 0; y < 90; y++)
		{
			PixelConverter.ToPArgb(rgb.Layout, rgb.Row(y), 0, default, MemoryMarshal.Cast<byte, uint>(pargb.Row(y)));
		}

		WrapModeKind wrap = tile ? WrapModeKind.TileFlipXY : WrapModeKind.Clamp;
		Matrix3x2 m = Matrix3x2.CreateScale(scale, scale) * Matrix3x2.CreateTranslation(1.5f + shift, -2f);
		RectangleF r = new RectangleF(3, 2, 110, 85);
		using ImageSampler lazy = new ImageSampler(rgb, r, m, mode, true, wrap, 0xFF102030);
		using ImageSampler direct = new ImageSampler(pargb, r, m, mode, true, wrap, 0xFF102030);
		int rows = (int)(90 / scale) + 2;
		int cols = (int)(120 / scale) + 2;
		uint[] a = new uint[cols], c = new uint[cols];
		Random random = new Random(11);
		for (int i = 0; i < rows * 2; i++)
		{
			int y = random.Next(-1, rows);
			int x0 = random.Next(0, 2);
			int n = cols - x0 - random.Next(0, 2);
			lazy.Sample(y, x0, a.AsSpan(0, n));
			direct.Sample(y, x0, c.AsSpan(0, n));
			Assert.Equal(c.AsSpan(0, n).ToArray(), a.AsSpan(0, n).ToArray());
		}
	}

	[Theory]
	[InlineData(7, 2.5f)]
	[InlineData(7, 20f)]
	[InlineData(6, 20f)]
	[InlineData(4, 3f)]
	[InlineData(7, 0.4f)]
	public void LazyRowsMatchCopiedTexelsInAnyRowOrder(int interpolation, float scale)
	{
		InterpolationKind mode = (InterpolationKind)interpolation;

		// 24bpp is converted row by row; the snapshot and a premultiplied copy convert everything up front.
		PixelBuffer rgb = Smooth(120, 90, PixelLayout.Format24bppRgb);
		PixelBuffer pargb = new PixelBuffer(120, 90, PixelLayout.Format32bppPArgb);
		for (int y = 0; y < 90; y++)
		{
			PixelConverter.ToPArgb(rgb.Layout, rgb.Row(y), 0, default, MemoryMarshal.Cast<byte, uint>(pargb.Row(y)));
		}

		Matrix3x2 m = Matrix3x2.CreateScale(scale, scale) * Matrix3x2.CreateTranslation(1.5f, -2f);
		RectangleF r = new RectangleF(0, 0, 120, 90);
		using ImageSampler lazy = new ImageSampler(rgb, r, m, mode, true, WrapModeKind.Clamp);
		using ImageSampler snap = new ImageSampler(rgb, r, m, mode, true, WrapModeKind.Clamp, snapshot: true);
		using ImageSampler direct = new ImageSampler(pargb, r, m, mode, true, WrapModeKind.Clamp);
		int rows = (int)(90 / scale) + 2;
		int cols = (int)(120 / scale) + 2;
		uint[] a = new uint[cols], b = new uint[cols], c = new uint[cols];
		Random random = new Random(7);
		for (int i = 0; i < rows * 2; i++)
		{
			// Rows in random order, sometimes a shorter span.
			int y = random.Next(-1, rows);
			int x0 = random.Next(0, 2);
			int n = cols - x0 - random.Next(0, 2);
			lazy.Sample(y, x0, a.AsSpan(0, n));
			snap.Sample(y, x0, b.AsSpan(0, n));
			direct.Sample(y, x0, c.AsSpan(0, n));
			Assert.Equal(c.AsSpan(0, n).ToArray(), a.AsSpan(0, n).ToArray());
			Assert.Equal(c.AsSpan(0, n).ToArray(), b.AsSpan(0, n).ToArray());
		}
	}

	[Fact]
	public void BoxPathKeepsSolidColourAndTransparentBorder()
	{
		// A solid image reduced 16x: interior pixels are exact; with Clamp the edges fade to the transparent border.
		PixelBuffer src = new PixelBuffer(320, 160, PixelLayout.Format32bppArgb);
		MemoryMarshal.Cast<byte, uint>(src.Data.AsSpan()).Fill(0xFF336699);
		using ImageSampler s = new ImageSampler(src, new RectangleF(0, 0, 320, 160), Matrix3x2.CreateScale(16), InterpolationKind.HighQualityBicubic, true, WrapModeKind.Clamp);
		Assert.Equal((4, 4), s.BoxSize);
		uint[] row = new uint[20];
		s.Sample(5, 0, row);
		Assert.Equal(0xFF336699u, row[10]);
		Assert.True(row[0] >> 24 < 0xFF);
		using ImageSampler f = new ImageSampler(src, new RectangleF(0, 0, 320, 160), Matrix3x2.CreateScale(16), InterpolationKind.HighQualityBicubic, true, WrapModeKind.TileFlipXY);
		f.Sample(0, 0, row);
		Assert.All(row, p => Assert.Equal(0xFF336699u, p));
	}

	private static PixelBuffer Smooth(int w, int h, PixelLayout layout)
	{
		PixelBuffer b = new PixelBuffer(w, h, layout);
		for (int y = 0; y < h; y++)
		{
			for (int x = 0; x < w; x++)
			{
				int r = (int)(127.5 + (127.5 * Math.Sin(x * 0.05) * Math.Cos(y * 0.07)));
				int g = (x * 255) / w;
				int bl = (int)(127.5 + (127.5 * Math.Sin((x + y) * 0.21)));
				int a = layout == PixelLayout.Format24bppRgb ? 255 : 128 + ((y * 127) / h);
				PixelOperations.SetPixel(b, x, y, ((uint)a << 24) | ((uint)r << 16) | ((uint)g << 8) | (uint)bl);
			}
		}

		return b;
	}

	/// <summary>High-quality bicubic of one pixel in double precision (half-pixel offset, TileFlipXY).</summary>
	private static uint Reference(PixelBuffer src, float scale, int x, int y)
	{
		double u = ((x + 0.5) * scale) - 0.5, v = ((y + 0.5) * scale) - 0.5;
		double[] acc = new double[4];
		double sumX = 0, sumY = 0;
		double radius = 2 * scale;
		for (int j = (int)Math.Floor(v - radius) + 1; j <= (int)Math.Floor(v + radius); j++)
		{
			double wy = ImageSampler.Cubic((float)((j - v) / scale));
			sumY += wy;
		}

		for (int i = (int)Math.Floor(u - radius) + 1; i <= (int)Math.Floor(u + radius); i++)
		{
			sumX += ImageSampler.Cubic((float)((i - u) / scale));
		}

		for (int j = (int)Math.Floor(v - radius) + 1; j <= (int)Math.Floor(v + radius); j++)
		{
			double wy = ImageSampler.Cubic((float)((j - v) / scale)) / sumY;
			for (int i = (int)Math.Floor(u - radius) + 1; i <= (int)Math.Floor(u + radius); i++)
			{
				double wx = ImageSampler.Cubic((float)((i - u) / scale)) / sumX;
				uint p = ColorMath.Premultiply(PixelOperations.GetPixel(src, Mirror(i, src.Width), Mirror(j, src.Height)));
				for (int ch = 0; ch < 4; ch++)
				{
					acc[ch] += wx * wy * ((p >> (8 * ch)) & 0xFF);
				}
			}
		}

		uint result = 0;
		for (int ch = 0; ch < 4; ch++)
		{
			result |= (uint)Math.Clamp(Math.Round(acc[ch], MidpointRounding.AwayFromZero), 0, 255) << (8 * ch);
		}

		return result;
	}

	private static int Mirror(int i, int n)
	{
		int p = ((i % (2 * n)) + (2 * n)) % (2 * n);
		return p < n ? p : (2 * n) - 1 - p;
	}

	private static int MaxChannelDifference(uint a, uint b)
	{
		int d = 0;
		for (int ch = 0; ch < 4; ch++)
		{
			d = Math.Max(d, Math.Abs((int)((a >> (8 * ch)) & 0xFF) - (int)((b >> (8 * ch)) & 0xFF)));
		}

		return d;
	}
}
