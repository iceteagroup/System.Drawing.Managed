// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Paint;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using System.Numerics;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Engine.Tests.Raster;

/// <summary>An image drawn by several workers has exactly the pixels of a draw on one thread.</summary>
public class ParallelImageTests
{
	private const int Width = 230;
	private const int Height = 170;

	public static TheoryData<int, int, bool> Cases()
	{
		TheoryData<int, int, bool> data = new();
		foreach (PixelLayout source in new[] { PixelLayout.Format32bppPArgb, PixelLayout.Format32bppArgb, PixelLayout.Format24bppRgb, PixelLayout.Format32bppRgb, PixelLayout.Format64bppPArgb })
		{
			foreach (int mode in new[] { 3, 4, 5, 6, 7 })
			{
				data.Add((int)source, mode, false);
				data.Add((int)source, mode, true);
			}
		}

		return data;
	}

	[Theory]
	[MemberData(nameof(Cases))]
	public void WorkersGiveThePixelsOfOneThread(int sourceLayout, int interpolation, bool rotated)
	{
		PixelBuffer source = Noise(97, 83, (PixelLayout)sourceLayout, 1);
		foreach (float scale in new[] { 2.1f, 0.4f })
		{
			Matrix3x2 toDevice = Matrix3x2.CreateScale(scale) * (rotated ? Matrix3x2.CreateRotation(0.3f) : Matrix3x2.Identity) * Matrix3x2.CreateTranslation(31.25f, -4.5f);
			foreach (PixelLayout target in new[] { PixelLayout.Format32bppPArgb, PixelLayout.Format32bppArgb, PixelLayout.Format24bppRgb, PixelLayout.Format16bppRgb565 })
			{
				Compare(source, target, toDevice, (InterpolationKind)interpolation, _ => { }, 0, true);
			}

			Compare(source, PixelLayout.Format32bppPArgb, toDevice, (InterpolationKind)interpolation, c => c.CompositingMode = CompositingMode.SourceCopy, 0, true);
			Compare(source, PixelLayout.Format32bppArgb, toDevice, (InterpolationKind)interpolation, c => c.CompositingQuality = CompositingQuality.GammaCorrected, 0, false);
			Compare(source, PixelLayout.Format32bppPArgb, toDevice, (InterpolationKind)interpolation, c => c.BoxFilter = true, 0, true);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ClipsApply(bool soft)
	{
		PixelBuffer source = Noise(97, 83, PixelLayout.Format32bppArgb, 2);
		Polygon shape = new(FillRule.EvenOdd);
		shape.Contours.Add([new PointF(10, 5), new PointF(220, 90), new PointF(30, 160)]);
		shape.Contours.Add([new PointF(40, 50), new PointF(90, 60), new PointF(50, 110)]);
		RasterClip clip = RasterClip.FromPolygon(shape, 0.5f, soft, new Rectangle(0, 0, Width, Height));
		Matrix3x2 toDevice = Matrix3x2.CreateScale(2.4f) * Matrix3x2.CreateRotation(0.1f);
		Compare(source, PixelLayout.Format32bppPArgb, toDevice, InterpolationKind.HighQualityBicubic, c => c.Clip = clip, 0, true);
		Compare(source, PixelLayout.Format32bppPArgb, Matrix3x2.CreateScale(2.4f), InterpolationKind.Bilinear, c => c.Clip = clip, 0, false);
	}

	[Fact]
	public void BandsOfAPageApply()
	{
		PixelBuffer source = Noise(97, 83, PixelLayout.Format24bppRgb, 3);
		Compare(source, PixelLayout.Format32bppPArgb, Matrix3x2.CreateScale(5f), InterpolationKind.HighQualityBicubic, _ => { }, 140, true);
	}

	[Fact]
	public void CoordinatesBeyondTheFixedPointPathsShareOneCopy()
	{
		// The rows of a 24 bpp source are converted on demand until the coordinates get too large for that path.
		PixelBuffer source = Noise(97, 83, PixelLayout.Format24bppRgb, 4);
		Matrix3x2 toSource = Matrix3x2.CreateScale(0.5f) * Matrix3x2.CreateTranslation(6e8f, 0);
		Compare(source, PixelLayout.Format32bppPArgb, default, InterpolationKind.Bilinear, _ => { }, 0, false, toSource);
	}

	[Fact]
	public void OnlySamplersOfTheTargetsOwnMemoryReadFromIt()
	{
		PixelBuffer target = Noise(50, 40, PixelLayout.Format32bppPArgb, 5);
		PixelBuffer straight = Noise(50, 40, PixelLayout.Format32bppArgb, 5);
		RectangleF all = new(0, 0, 50, 40);
		using ImageSampler self = new(target, all, Matrix3x2.CreateScale(0.5f), InterpolationKind.Bilinear, snapshot: true);
		using ImageSampler copied = new(straight, all, Matrix3x2.CreateScale(0.5f), InterpolationKind.Bilinear, snapshot: true);
		using ImageSampler lazy = new(straight, all, Matrix3x2.CreateScale(0.5f), InterpolationKind.Bilinear);
		Assert.True(self.ReadsFrom(target));
		Assert.False(copied.ReadsFrom(straight));
		Assert.True(lazy.ReadsFrom(straight));
		Assert.False(lazy.ReadsFrom(target));
	}

	[Theory]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(5)]
	[InlineData(6)]
	[InlineData(7)]
	public void SmallRegionsStayOnOneThread(int interpolation)
	{
		// A large image through a 50 × 50 clip.
		PixelBuffer source = Noise(400, 300, PixelLayout.Format32bppPArgb, 6);
		foreach (float angle in new[] { 0f, 0.3f })
		{
			using ImageSampler sampler = new(source, new RectangleF(0, 0, 400, 300), Matrix3x2.CreateRotation(angle), (InterpolationKind)interpolation);
			Assert.True(50L * 50 * sampler.PixelCost < Compositor.ParallelImageCost);
			Assert.True(1920L * 1080 * sampler.PixelCost > Compositor.ParallelImageCost);
		}
	}

	private static void Compare(PixelBuffer source, PixelLayout layout, Matrix3x2 toDevice, InterpolationKind interpolation, Action<Compositor> setup, int originY, bool antialias, Matrix3x2? deviceToSource = null)
	{
		if (deviceToSource is not { } toSource)
		{
			Assert.True(Matrix3x2.Invert(toDevice, out toSource));
		}

		RectangleF rect = new(1.5f, 2, source.Width - 4, source.Height - 3);
		Polygon polygon = new(FillRule.NonZero);
		polygon.Contours.Add(deviceToSource == null
			? [Map(rect.Left, rect.Top), Map(rect.Right, rect.Top), Map(rect.Right, rect.Bottom), Map(rect.Left, rect.Bottom)]
			: [new PointF(3, 3), new PointF(200, 3), new PointF(200, 150), new PointF(3, 150)]);
		PixelBuffer expected = Noise(Width, Height, layout, 9), actual = Noise(Width, Height, layout, 9);
		foreach (WrapModeKind wrap in new[] { WrapModeKind.Clamp, WrapModeKind.TileFlipXY })
		{
			using ImageSampler one = new(source, rect, toSource, interpolation, true, wrap, 0x80402010);
			Compositor serial = new(expected, originY);
			setup(serial);
			serial.FillPolygon(polygon, (IPaintSource)one, antialias, 0.5f);

			using ImageSampler shared = new(source, rect, toSource, interpolation, true, wrap, 0x80402010);
			Compositor parallel = new(actual, originY);
			setup(parallel);
			parallel.SetSource(shared);
			parallel.FillParallel(polygon, shared, 1000, 4, antialias, 0.5f);
			Assert.True(expected.Span.SequenceEqual(actual.Span), $"{layout} {wrap}");
		}

		Assert.False(expected.Span.SequenceEqual(Noise(Width, Height, layout, 9).Span));

		PointF Map(float x, float y)
		{
			Vector2 p = Vector2.Transform(new Vector2(x, y), toDevice);
			return new PointF(p.X, p.Y);
		}
	}

	private static PixelBuffer Noise(int width, int height, PixelLayout layout, int seed)
	{
		// Smooth colours with noise and translucent texels, converted to the layout.
		Random random = new(seed);
		PixelBuffer buffer = new(width, height, layout);
		uint[] row = new uint[width];
		for (int y = 0; y < height; y++)
		{
			for (int x = 0; x < width; x++)
			{
				uint a = (x + y) % 7 == 0 ? (uint)random.Next(256) : 255;
				row[x] = (a << 24) | ((uint)(x * 255 / width) << 16) | ((uint)(y * 255 / height) << 8) | (uint)random.Next(256);
			}

			PixelConverter.FromArgb(row, layout, buffer.Row(y), 0, null);
		}

		return buffer;
	}
}
