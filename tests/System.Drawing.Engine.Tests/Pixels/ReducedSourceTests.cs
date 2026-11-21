// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Numerics;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Engine.Tests.Pixels;

/// <summary>
/// Sampling a source reduced beforehand (a JPEG decoded at 1/2, 1/4 or 1/8 scale) and the in-place reads of opaque
/// sources by rotated draws.
/// </summary>
public class ReducedSourceTests
{
	[Theory]
	[InlineData(7, 7.9f, 1)]
	[InlineData(7, 8f, 2)]
	[InlineData(7, 15.9f, 2)]
	[InlineData(7, 16f, 4)]
	[InlineData(7, 35f, 8)]
	[InlineData(7, 196f, 8)]
	[InlineData(7, 198f, 1)]
	[InlineData(2, 20f, 4)]
	[InlineData(6, 20f, 4)]
	[InlineData(3, 20f, 1)]
	[InlineData(4, 20f, 1)]
	[InlineData(5, 20f, 1)]
	[InlineData(0, 20f, 1)]
	public void ReductionNeedsAHighQualityFilterAndABoxOfThatSize(int interpolation, float scale, int expected)
	{
		Matrix3x2 m = Matrix3x2.CreateScale(scale, scale * 1.3f) * Matrix3x2.CreateTranslation(3, 4);
		Assert.Equal(expected, ImageSampler.ReducedSourceScale(m, (InterpolationKind)interpolation));
	}

	[Fact]
	public void RotatedOrMirroredDrawsAreHandledByAxis()
	{
		Assert.Equal(1, ImageSampler.ReducedSourceScale(Matrix3x2.CreateRotation(0.3f) * Matrix3x2.CreateScale(40), InterpolationKind.HighQualityBicubic));
		Assert.Equal(8, ImageSampler.ReducedSourceScale(Matrix3x2.CreateScale(-40, 40), InterpolationKind.HighQualityBicubic));

		// The smaller reduction decides.
		Assert.Equal(2, ImageSampler.ReducedSourceScale(Matrix3x2.CreateScale(100, 9), InterpolationKind.HighQualityBicubic));
	}

	[Theory]
	[InlineData(2, 9f, true)]
	[InlineData(4, 17f, true)]
	[InlineData(8, 33f, true)]
	[InlineData(4, 17f, false)]
	[InlineData(8, 40f, false)]
	public void ReducedSourceGivesNearlyTheFullResult(int factor, float scale, bool halfPixel)
	{
		int w = (int)(30 * scale), h = (int)(20 * scale);
		PixelBuffer full = Smooth(w, h);
		PixelBuffer reduced = BoxReduce(full, factor);
		Matrix3x2 m = Matrix3x2.CreateScale(scale, scale);
		using ImageSampler a = new(full, new RectangleF(0, 0, w, h), m, InterpolationKind.HighQualityBicubic, halfPixel, WrapModeKind.TileFlipXY);
		using ImageSampler b = new(reduced, new RectangleF(0, 0, (float)w / factor, (float)h / factor), m * ImageSampler.ReducedSourceTransform(factor, halfPixel), InterpolationKind.HighQualityBicubic, halfPixel, WrapModeKind.TileFlipXY);
		uint[] ra = new uint[30];
		uint[] rb = new uint[30];
		int worst = 0;
		for (int y = 0; y < 20; y++)
		{
			a.Sample(y, 0, ra);
			b.Sample(y, 0, rb);
			for (int x = 0; x < 30; x++)
			{
				for (int c = 0; c < 32; c += 8)
				{
					worst = Math.Max(worst, Math.Abs((int)((ra[x] >> c) & 255) - (int)((rb[x] >> c) & 255)));
				}
			}
		}

		Assert.True(worst <= 3, $"worst {worst}");
	}

	[Theory]
	[InlineData((int)PixelLayout.Format24bppRgb, 3, 0)]
	[InlineData((int)PixelLayout.Format24bppRgb, 5, 4)]
	[InlineData((int)PixelLayout.Format24bppRgb, 3, 3)]
	[InlineData((int)PixelLayout.Format32bppRgb, 3, 0)]
	[InlineData((int)PixelLayout.Format32bppRgb, 5, 1)]
	public void RotatedDrawsReadOpaqueSourcesInPlace(int pixelLayout, int interpolation, int wrap)
	{
		PixelLayout layout = (PixelLayout)pixelLayout;
		// The in-place reads of a 24/32 bpp source give exactly what sampling a premultiplied copy gives.
		PixelBuffer source = new(37, 23, layout);
		PixelBuffer pargb = new(37, 23, PixelLayout.Format32bppPArgb);
		var random = new Random(3);
		for (int y = 0; y < 23; y++)
		{
			random.NextBytes(source.Row(y));
			PixelConverter.ToPArgb(layout, source.Row(y), 0, default, MemoryMarshal.Cast<byte, uint>(pargb.Row(y)));
		}

		Matrix3x2 m = Matrix3x2.CreateRotation(0.4f) * Matrix3x2.CreateScale(0.7f, 1.2f) * Matrix3x2.CreateTranslation(-6, 3);
		RectangleF rect = new(0, 0, 37, 23);
		using ImageSampler inPlace = new(source, rect, m, (InterpolationKind)interpolation, true, (WrapModeKind)wrap, 0x80FF0000u);
		using ImageSampler copy = new(pargb, rect, m, (InterpolationKind)interpolation, true, (WrapModeKind)wrap, 0x80FF0000u);
		uint[] a = new uint[60];
		uint[] b = new uint[60];
		for (int y = -5; y < 50; y++)
		{
			inPlace.Sample(y, -5, a);
			copy.Sample(y, -5, b);
			Assert.Equal(b, a);
		}
	}

	private static PixelBuffer Smooth(int w, int h)
	{
		PixelBuffer b = new(w, h, PixelLayout.Format24bppRgb);
		for (int y = 0; y < h; y++)
		{
			Span<byte> row = b.Row(y);
			for (int x = 0; x < w; x++)
			{
				row[x * 3] = (byte)(127.5 + (127.5 * Math.Sin(x * 0.05) * Math.Cos(y * 0.07)));
				row[(x * 3) + 1] = (byte)((x * 255) / w);
				row[(x * 3) + 2] = (byte)(127.5 + (127.5 * Math.Sin((x + (2 * y)) * 0.03)));
			}
		}

		return b;
	}

	private static PixelBuffer BoxReduce(PixelBuffer full, int f)
	{
		int w = (full.Width + f - 1) / f, h = (full.Height + f - 1) / f;
		PixelBuffer r = new(w, h, PixelLayout.Format24bppRgb);
		for (int y = 0; y < h; y++)
		{
			for (int x = 0; x < w; x++)
			{
				for (int c = 0; c < 3; c++)
				{
					int sum = 0, n = 0;
					for (int yy = y * f; yy < Math.Min(full.Height, (y + 1) * f); yy++)
					{
						for (int xx = x * f; xx < Math.Min(full.Width, (x + 1) * f); xx++)
						{
							sum += full.Row(yy)[(xx * 3) + c];
							n++;
						}
					}

					r.Row(y)[(x * 3) + c] = (byte)((sum + (n / 2)) / n);
				}
			}
		}

		return r;
	}
}
