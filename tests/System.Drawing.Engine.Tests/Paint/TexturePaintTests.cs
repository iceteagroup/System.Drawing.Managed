// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Paint;
using System.Drawing.Engine.Pixels;
using System.Numerics;
using Xunit;
using static System.Drawing.Engine.Tests.Paint.PaintTestHelpers;

namespace System.Drawing.Engine.Tests.Paint;

public class TexturePaintTests
{
	// 4 x 2 texture of distinct opaque colours: texel (x, y) = 0xFF0000xy-ish.
	private static uint TexelColor(int x, int y) => 0xFF000000u | (uint)(x * 60) << 16 | (uint)(y * 200) << 8 | (uint)(10 + x + (4 * y));

	private static PixelBuffer Image(int width = 4, int height = 2, PixelLayout layout = PixelLayout.Format32bppPArgb, Func<int, int, uint>? color = null)
	{
		PixelBuffer buffer = new(width, height, layout);
		for (int y = 0; y < height; y++)
		{
			Span<byte> row = buffer.Row(y);
			for (int x = 0; x < width; x++)
			{
				BinaryPrimitives.WriteUInt32LittleEndian(row[(x * 4)..], (color ?? TexelColor)(x, y));
			}
		}

		return buffer;
	}

	private static int Wrap(int i, int n, bool flip)
	{
		int tile = (int)Math.Floor(i / (double)n);
		int m = i - (tile * n);
		return flip && (tile & 1) != 0 ? n - 1 - m : m;
	}

	[Theory]
	[InlineData(0, 0f, 0)]
	[InlineData(0, 0.5f, 3)]
	[InlineData(1, 0f, 5)]
	[InlineData(2, 0.5f, 0)]
	[InlineData(3, 0f, 3)]
	public void UntransformedTextureIsCopiedAndWrapped(int wrap, float offset, int interpolation)
	{
		TextureDescription d = new(Image()) { WrapMode = (PaintWrapMode)wrap };
		IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, offset, (PaintInterpolationMode)interpolation);
		Assert.True(paint.IsOpaque);
		bool fx = wrap is 1 or 3, fy = wrap is 2 or 3;
		for (int y = -5; y < 6; y++)
		{
			uint[] row = Span(paint, -9, y, 25);
			for (int i = 0; i < row.Length; i++)
			{
				Assert.Equal(TexelColor(Wrap(-9 + i, 4, fx), Wrap(y, 2, fy)), row[i]);
			}
		}
	}

	[Theory]
	[InlineData(0f)]
	[InlineData(0.5f)]
	public void ClampPaintsOnlyTheBaseTile(float offset)
	{
		TextureDescription d = new(Image()) { WrapMode = PaintWrapMode.Clamp };
		foreach (int interpolation in new[] { 5, 3 })
		{
			IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, offset, (PaintInterpolationMode)interpolation);
			Assert.False(paint.IsOpaque);
			uint[] row = Span(paint, -3, 1, 10);
			Assert.Equal([0u, 0u, 0u, TexelColor(0, 1), TexelColor(1, 1), TexelColor(2, 1), TexelColor(3, 1), 0u, 0u, 0u], row);
			Assert.All(Span(paint, -3, 2, 10), c => Assert.Equal(0u, c));
			Assert.All(Span(paint, -3, -1, 10), c => Assert.Equal(0u, c));
		}
	}

	[Fact]
	public void IntegerTranslationShiftsTheTexels()
	{
		TextureDescription d = new(Image()) { Transform = Matrix3x2.CreateTranslation(1, 3) };
		IPaintSource paint = d.CreatePaint(Matrix3x2.CreateTranslation(-2, 0), 0.5f);
		for (int x = -4; x < 8; x++)
		{
			Assert.Equal(TexelColor(Wrap(x + 1, 4, false), Wrap(5 - 3, 2, false)), Pixel(paint, x, 5));
		}
	}

	[Theory]
	[InlineData(0f)]
	[InlineData(0.5f)]
	public void NearestNeighbourScalingTakesTheTexelUnderThePixelCentre(float offset)
	{
		TextureDescription d = new(Image()) { Transform = Matrix3x2.CreateScale(2.5f) };
		IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, offset, PaintInterpolationMode.NearestNeighbor);
		for (int y = -3; y < 9; y++)
		{
			for (int x = -6; x < 20; x++)
			{
				// Texel i is centred at i + offset like the device pixels (GDI+ goldens), so the texel under a pixel
				// centre is the nearest texel centre.
				int tx = (int)Math.Floor(((x + offset) / 2.5) - offset + 0.5), ty = (int)Math.Floor(((y + offset) / 2.5) - offset + 0.5);
				Assert.Equal(TexelColor(Wrap(tx, 4, false), Wrap(ty, 2, false)), Pixel(paint, x, y));
			}
		}
	}

	[Fact]
	public void BilinearInterpolatesBetweenTexelCentres()
	{
		// Grey ramp 0, 80, 160, 240 in one row.
		PixelBuffer image = Image(4, 1, color: (x, _) => 0xFF000000u | (uint)(x * 80) * 0x010101u);
		TextureDescription d = new(image) { Transform = Matrix3x2.CreateScale(2, 1), WrapMode = PaintWrapMode.Clamp };
		IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, 0.5f, PaintInterpolationMode.Bilinear);

		// Pixel x samples brush x' = (x + 0.5) / 2; texel centres at i + 0.5. Row 0 has transparent texels above and
		// below in Clamp mode except at the centre line y' = 0.5 (pixel centre y = 0.5 is exactly on it).
		for (int x = 1; x < 7; x++)
		{
			double s = ((x + 0.5) / 2) - 0.5;
			int i0 = (int)Math.Floor(s);
			double f = s - i0;
			double v = (i0 * 80 * (1 - f)) + ((i0 + 1) * 80 * f);
			Near(Expected(255, v, v, v), Pixel(paint, x, 0));
		}

		// Clamp fades to transparent across the edge: pixel 0 samples x' = 0.25, a quarter from outside.
		Near(Expected(255 * 0.75, 0, 0, 0), Pixel(paint, 0, 0));
		Near(Expected(255 * 0.75, 240, 240, 240), Pixel(paint, 7, 0));
	}

	[Fact]
	public void BilinearTileWrapsNeighbours()
	{
		PixelBuffer image = Image(2, 1, color: (x, _) => x == 0 ? 0xFF000000u : 0xFFFFFFFFu);
		TextureDescription d = new(image) { Transform = Matrix3x2.CreateScale(4, 1) };
		IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, 0.5f);

		// Pixel 7 samples x' = 1.875, between texel 1 (centre 1.5) and the wrapped texel 0 (centre 2.5).
		double v = 255 * (1 - 0.375);
		Near(Expected(255, v, v, v), Pixel(paint, 7, 0));
	}

	[Fact]
	public void RotationMapsTexelsAround()
	{
		TextureDescription d = new(Image()) { Transform = Matrix3x2.CreateRotation(MathF.PI / 2) };
		IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, 0.5f, PaintInterpolationMode.NearestNeighbor);

		// Brush (bx, by) -> world (-by, bx); so world (wx, wy) samples brush (wy, -wx).
		for (int y = 0; y < 8; y++)
		{
			for (int x = -6; x < 6; x++)
			{
				double bx = y + 0.5, by = -(x + 0.5);
				Assert.Equal(TexelColor(Wrap((int)Math.Floor(bx), 4, false), Wrap((int)Math.Floor(by), 2, false)), Pixel(paint, x, y));
			}
		}
	}

	[Fact]
	public void SourceRectangleSelectsPartOfTheImage()
	{
		TextureDescription d = new(Image(), new Rectangle(1, 1, 2, 1));
		Assert.Equal(2, d.Width);
		Assert.Equal(1, d.Height);
		IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, 0);
		Assert.Equal([TexelColor(1, 1), TexelColor(2, 1), TexelColor(1, 1), TexelColor(2, 1)], Span(paint, 0, 7, 4));
	}

	[Fact]
	public void StraightAndRgbImagesArePremultiplied()
	{
		PixelBuffer argb = Image(1, 1, PixelLayout.Format32bppArgb, (_, _) => 0x80FF4020u);
		IPaintSource paint = new TextureDescription(argb).CreatePaint(Matrix3x2.Identity, 0);
		Assert.False(paint.IsOpaque);
		Assert.Equal(PaintColor.Premultiply(0x80FF4020u), Pixel(paint, 5, 5));

		PixelBuffer rgb = Image(1, 1, PixelLayout.Format32bppRgb, (_, _) => 0x00123456u);
		paint = new TextureDescription(rgb).CreatePaint(Matrix3x2.Identity, 0);
		Assert.True(paint.IsOpaque);
		Assert.Equal(0xFF123456u, Pixel(paint, 0, 0));
	}

	[Fact]
	public void ColorAdjusterSeesStraightColoursOnce()
	{
		PixelBuffer pargb = Image(2, 1, PixelLayout.Format32bppPArgb, (x, _) => PaintColor.Premultiply(x == 0 ? 0x80FF0000u : 0xFF00FF00u));
		Invert adjuster = new();
		TextureDescription d = new(pargb, null, adjuster);
		Assert.Equal(1, adjuster.Calls);
		Assert.Equal([0x80FF0000u, 0xFF00FF00u], adjuster.Seen);
		IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, 0);
		Assert.Equal(PaintColor.Premultiply(0x8000FFFFu), Pixel(paint, 0, 0));
		Assert.Equal(0xFFFF00FFu, Pixel(paint, 1, 0));
	}

	[Fact]
	public void BrushCopiesTheImage()
	{
		PixelBuffer image = Image();
		TextureDescription d = new(image);
		image.Span.Clear();
		Assert.Equal(TexelColor(0, 0), Pixel(d.CreatePaint(Matrix3x2.Identity, 0), 0, 0));
	}

	[Fact]
	public void InvalidInputsThrowLikeGdiPlus()
	{
		Assert.Throws<OutOfMemoryException>(() => new TextureDescription(Image(), new Rectangle(3, 0, 2, 1)));
		Assert.Throws<OutOfMemoryException>(() => new TextureDescription(Image(), new Rectangle(0, 0, 0, 1)));
		Assert.Throws<OutOfMemoryException>(() => new TextureDescription(Image(), new Rectangle(-1, 0, 2, 1)));
		Assert.Throws<OutOfMemoryException>(() => new TextureDescription(Image(), new Rectangle(int.MaxValue, 0, 2, 1)));
		_ = new TextureDescription(new PixelBuffer(2, 2, PixelLayout.Format24bppRgb));
		TextureDescription d = new(Image());
		Assert.Throws<ArgumentException>(() => d.Transform = Matrix3x2.CreateScale(0, 1));
		Assert.Throws<ArgumentException>(() => d.WrapMode = (PaintWrapMode)(-1));
	}

	[Fact]
	public void ExtremeTransformsDoNotThrow()
	{
		TextureDescription d = new(Image()) { Transform = Matrix3x2.CreateScale(1e-20f) };
		_ = Span(d.CreatePaint(Matrix3x2.Identity, 0.5f), -1000, 3, 100);
		_ = Span(d.CreatePaint(Matrix3x2.Identity, 0.5f, PaintInterpolationMode.NearestNeighbor), int.MinValue + 10, 3, 100);
		Assert.All(Span(d.CreatePaint(new Matrix3x2(float.NaN, 0, 0, 1, 0, 0), 0), 0, 0, 10), c => Assert.Equal(0u, c));
		d.Transform = Matrix3x2.CreateTranslation(1e30f, 0);
		_ = Span(d.CreatePaint(Matrix3x2.Identity, 0), 0, 0, 10);
	}

	[Fact]
	public void SpansMatchSinglePixels()
	{
		TextureDescription d = new(Image(5, 3)) { Transform = Matrix3x2.CreateRotation(0.3f) * Matrix3x2.CreateScale(1.7f), WrapMode = PaintWrapMode.TileFlipXY };
		foreach (int interpolation in new[] { 3, 5 })
		{
			IPaintSource paint = d.CreatePaint(Matrix3x2.CreateTranslation(0.25f, 0), 0.5f, (PaintInterpolationMode)interpolation);
			uint[] span = Span(paint, -50, 9, 300);
			for (int i = 0; i < span.Length; i += 3)
			{
				Assert.Equal(Pixel(paint, -50 + i, 9), span[i]);
			}
		}
	}

	private sealed class Invert : ITextureColorAdjuster
	{
		public int Calls { get; private set; }

		public uint[] Seen { get; private set; } = [];

		public void Adjust(Span<uint> argb, int width, int height)
		{
			this.Calls++;
			this.Seen = argb.ToArray();
			for (int i = 0; i < argb.Length; i++)
			{
				argb[i] ^= 0x00FFFFFFu;
			}
		}
	}
}
