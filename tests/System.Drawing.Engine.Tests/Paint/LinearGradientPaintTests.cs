// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Paint;
using System.Numerics;
using Xunit;
using static System.Drawing.Engine.Tests.Paint.PaintTestHelpers;

namespace System.Drawing.Engine.Tests.Paint;

public class LinearGradientPaintTests
{
	private const uint Red = 0xFFFF0000;
	private const uint Blue = 0xFF0000FF;

	private static double Frac(double t) => t - Math.Floor(t);

	private static void AssertT(IPaintSource paint, int x, int y, double t, uint c1 = Red, uint c2 = Blue)
	{
		uint actual = Pixel(paint, x, y);
		if (t < 1e-6 || t > 1 - 1e-6)
		{
			// On a tile seam either end colour is right.
			if (actual == Lerp(c1, c2, 1) || actual == Lerp(c1, c2, 0))
			{
				return;
			}
		}

		Near(Lerp(c1, c2, t), actual);
	}

	[Theory]
	[InlineData(0f)]
	[InlineData(0.5f)]
	public void HorizontalGradientFollowsThePixelCentres(float offset)
	{
		LinearGradientDescription d = LinearGradientDescription.FromRectangle(new RectangleF(0, 0, 100, 10), Red, Blue, PaintLinearGradientMode.Horizontal);
		IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, offset);
		Assert.True(paint.IsOpaque);
		uint[] row = Span(paint, 0, 3, 100);
		for (int x = 0; x < 100; x++)
		{
			Near(Lerp(Red, Blue, (x + offset) / 100.0), row[x]);
		}

		// Independent of y.
		Assert.Equal(row, Span(paint, 0, 77, 100));
	}

	[Fact]
	public void VerticalModeRunsTopToBottom()
	{
		IPaintSource paint = LinearGradientDescription.FromRectangle(new RectangleF(0, 0, 10, 100), Red, Blue, PaintLinearGradientMode.Vertical)
			.CreatePaint(Matrix3x2.Identity, 0.5f);
		for (int y = 0; y < 100; y += 7)
		{
			uint[] row = Span(paint, -20, y, 50);
			Assert.All(row, c => Near(Lerp(Red, Blue, (y + 0.5) / 100), c));
		}
	}

	[Theory]
	[InlineData(0, 0)]
	[InlineData(1, 1)]
	[InlineData(2, 0)]
	[InlineData(3, 1)]
	public void WrapModesRepeatOrMirrorTheBand(int wrap, int mirrored)
	{
		LinearGradientDescription d = LinearGradientDescription.FromAngle(new RectangleF(10, 0, 100, 10), Red, Blue, 0, false);
		d.WrapMode = (PaintWrapMode)wrap;
		IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, 0.5f);
		foreach (int x in new[] { -250, -95, -30, 0, 9, 10, 60, 109, 110, 150, 215, 333, 1000 })
		{
			double u = (x + 0.5 - 10) / 100;
			double t = Frac(u);
			if (mirrored == 1 && ((long)Math.Floor(u) & 1) != 0)
			{
				t = 1 - t;
			}

			AssertT(paint, x, 4, t);
		}
	}

	[Fact]
	public void ClampIsRejectedForLinearGradients()
	{
		LinearGradientDescription d = LinearGradientDescription.FromAngle(new RectangleF(0, 0, 10, 10), Red, Blue, 0, false);
		Assert.Throws<ArgumentException>(() => d.WrapMode = PaintWrapMode.Clamp);
		Assert.Throws<ArgumentException>(() => d.WrapMode = (PaintWrapMode)5);
		Assert.Equal(PaintWrapMode.Tile, d.WrapMode);
	}

	[Theory]
	[InlineData(0f)]
	[InlineData(30f)]
	[InlineData(45f)]
	[InlineData(90f)]
	[InlineData(135f)]
	[InlineData(200f)]
	[InlineData(-60f)]
	[InlineData(390f)]
	public void AngleGradientSpansTheProjectionOfTheRectangle(float angle)
	{
		RectangleF rect = new(20, 10, 120, 60);
		IPaintSource paint = LinearGradientDescription.FromAngle(rect, Red, Blue, angle, false).CreatePaint(Matrix3x2.Identity, 0.5f);
		double rad = angle * Math.PI / 180;
		double ux = Math.Cos(rad), uy = Math.Sin(rad);
		double[] proj =
		[
			(rect.Left * ux) + (rect.Top * uy), (rect.Right * ux) + (rect.Top * uy),
			(rect.Left * ux) + (rect.Bottom * uy), (rect.Right * ux) + (rect.Bottom * uy),
		];
		double min = proj.Min(), max = proj.Max();
		for (int y = 10; y < 70; y += 9)
		{
			for (int x = 20; x < 140; x += 11)
			{
				double t = ((((x + 0.5) * ux) + ((y + 0.5) * uy)) - min) / (max - min);
				AssertT(paint, x, y, Frac(t));
			}
		}
	}

	[Fact]
	public void ScaleableAngleRunsCornerToCornerWithTheMiddleOnTheOtherDiagonal()
	{
		RectangleF rect = new(0, 0, 200, 100);
		IPaintSource scaled = LinearGradientDescription.FromAngle(rect, Red, Blue, 45, true).CreatePaint(Matrix3x2.Identity, 0);
		IPaintSource mode = LinearGradientDescription.FromRectangle(rect, Red, Blue, PaintLinearGradientMode.ForwardDiagonal).CreatePaint(Matrix3x2.Identity, 0);
		for (int y = 0; y < 100; y += 13)
		{
			for (int x = 0; x < 200; x += 17)
			{
				double t = ((x / 200.0) + (y / 100.0)) / 2;
				AssertT(scaled, x, y, t);
				Assert.Equal(Pixel(scaled, x, y), Pixel(mode, x, y));
			}
		}

		// Backward diagonal: from the upper right corner to the lower left one.
		IPaintSource backward = LinearGradientDescription.FromRectangle(rect, Red, Blue, PaintLinearGradientMode.BackwardDiagonal).CreatePaint(Matrix3x2.Identity, 0);
		AssertT(backward, 199, 1, ((1 / 200.0) + (1 / 100.0)) / 2);
		AssertT(backward, 100, 50, 0.5);
		AssertT(backward, 1, 99, 1 - ((1 / 200.0) + (1 / 100.0)) / 2);

		// Non-scaleable 45 degrees on the same rectangle: the projection on (1, 1).
		IPaintSource plain = LinearGradientDescription.FromAngle(rect, Red, Blue, 45, false).CreatePaint(Matrix3x2.Identity, 0);
		AssertT(plain, 150, 20, (150 + 20) / 300.0);
	}

	[Theory]
	[InlineData(10f, 10f, 110f, 60f)]
	[InlineData(110f, 60f, 10f, 10f)]
	[InlineData(5f, 0f, 5f, 100f)]
	[InlineData(0f, 7f, 50f, 7f)]
	[InlineData(-30f, 40f, 30f, -40f)]
	public void PointGradientPutsTheColoursOnThePoints(float x1, float y1, float x2, float y2)
	{
		LinearGradientDescription d = LinearGradientDescription.FromPoints(new PointF(x1, y1), new PointF(x2, y2), Red, Blue);
		IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, 0);
		double dx = x2 - x1, dy = y2 - y1, len2 = (dx * dx) + (dy * dy);
		for (int y = -50; y < 120; y += 13)
		{
			for (int x = -40; x < 130; x += 11)
			{
				double t = (((x - x1) * dx) + ((y - y1) * dy)) / len2;
				AssertT(paint, x, y, Frac(t));
			}
		}
	}

	[Fact]
	public void PointGradientRectangleIsTheSquaredBoundingBox()
	{
		Assert.Equal(new RectangleF(10, 10, 100, 50), LinearGradientDescription.FromPoints(new PointF(10, 10), new PointF(110, 60), Red, Blue).Rectangle);
		Assert.Equal(new RectangleF(-45, 0, 100, 100), LinearGradientDescription.FromPoints(new PointF(5, 0), new PointF(5, 100), Red, Blue).Rectangle);
		Assert.Equal(new RectangleF(0, -18, 50, 50), LinearGradientDescription.FromPoints(new PointF(0, 7), new PointF(50, 7), Red, Blue).Rectangle);
	}

	[Fact]
	public void BlendShapesTheRamp()
	{
		LinearGradientDescription d = LinearGradientDescription.FromAngle(new RectangleF(0, 0, 100, 10), Red, Blue, 0, false);
		d.Blend = new GradientBlend([0f, 1f, 0.25f], [0f, 0.5f, 1f]);
		IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, 0);
		AssertT(paint, 25, 0, 0.5);
		AssertT(paint, 50, 0, 1);
		AssertT(paint, 75, 0, 0.625);

		d.Blend = GradientBlend.Triangular(0.3f, 0.8f);
		paint = d.CreatePaint(Matrix3x2.Identity, 0);
		AssertT(paint, 15, 0, 0.4);
		AssertT(paint, 30, 0, 0.8);
		AssertT(paint, 65, 0, 0.4);

		d.Blend = GradientBlend.SigmaBell(0.5f, 1f);
		paint = d.CreatePaint(Matrix3x2.Identity, 0);
		AssertT(paint, 50, 0, 1);
		AssertT(paint, 25, 0, 0.5);
		AssertT(paint, 75, 0, 0.5);
		AssertT(paint, 0, 0, 0);
	}

	[Fact]
	public void InterpolationColorsReplaceTheTwoColours()
	{
		LinearGradientDescription d = LinearGradientDescription.FromAngle(new RectangleF(0, 0, 100, 10), Red, Blue, 0, false);
		d.Blend = GradientBlend.Triangular(0.5f, 1);
		d.InterpolationColors = new GradientColorBlend([0xFF00FF00, 0xFFFFFFFF, 0xFF000000], [0f, 0.2f, 1f]);
		IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, 0);
		AssertT(paint, 10, 0, 0.5, 0xFF00FF00, 0xFFFFFFFF);
		AssertT(paint, 20, 0, 0, 0xFFFFFFFF, 0xFF000000);
		AssertT(paint, 60, 0, 0.5, 0xFFFFFFFF, 0xFF000000);
	}

	[Fact]
	public void TranslucentColoursInterpolatePremultiplied()
	{
		// GDI+ goldens (brushes/linear-alpha-colors): from transparent red to opaque blue there is no red at all.
		LinearGradientDescription d = LinearGradientDescription.FromAngle(new RectangleF(0, 0, 100, 10), 0x00FF0000, 0xFF0000FF, 0, false);
		IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, 0);
		Assert.False(paint.IsOpaque);
		Near(Expected(127.5, 0, 0, 255), Pixel(paint, 50, 0));
		Near(Expected(63.75, 0, 0, 255), Pixel(paint, 25, 0));
		Assert.Equal(0u, Pixel(paint, 0, 0) & 0xFF000000u);
	}

	[Fact]
	public void GammaCorrectionInterpolatesInLinearLight()
	{
		LinearGradientDescription d = LinearGradientDescription.FromAngle(new RectangleF(0, 0, 100, 10), 0xFF000000, 0xFFFFFFFF, 0, false);
		d.GammaCorrection = true;
		IPaintSource paint = d.CreatePaint(Matrix3x2.Identity, 0);
		foreach (int x in new[] { 10, 25, 50, 80 })
		{
			double v = 255 * Math.Pow(x / 100.0, 1 / 2.2);
			Near(Expected(255, v, v, v), Pixel(paint, x, 0), 2);
		}
	}

	[Fact]
	public void BrushTransformRotatesAndScales()
	{
		LinearGradientDescription d = LinearGradientDescription.FromAngle(new RectangleF(0, 0, 100, 100), Red, Blue, 0, false);
		d.Transform = Matrix3x2.CreateRotation(MathF.PI / 2);
		IPaintSource rotated = d.CreatePaint(Matrix3x2.Identity, 0.5f);
		for (int y = 0; y < 100; y += 9)
		{
			AssertT(rotated, -37, y, (y + 0.5) / 100);
			AssertT(rotated, 61, y, (y + 0.5) / 100);
		}

		d.Transform = Matrix3x2.CreateScale(2, 1) * Matrix3x2.CreateTranslation(30, 0);
		IPaintSource scaled = d.CreatePaint(Matrix3x2.Identity, 0);
		for (int x = 30; x < 230; x += 13)
		{
			AssertT(scaled, x, 5, (x - 30) / 200.0);
		}
	}

	[Fact]
	public void WorldTransformAndPixelOffsetApply()
	{
		LinearGradientDescription d = LinearGradientDescription.FromAngle(new RectangleF(0, 0, 100, 100), Red, Blue, 0, false);
		Matrix3x2 world = Matrix3x2.CreateScale(4) * Matrix3x2.CreateTranslation(-40, 10);
		IPaintSource none = d.CreatePaint(world, 0);
		IPaintSource half = d.CreatePaint(world, 0.5f);
		for (int x = -40; x < 360; x += 17)
		{
			AssertT(none, x, 0, (x + 40) / 400.0);
			AssertT(half, x, 0, (x + 40.5) / 400.0);
		}
	}

	[Fact]
	public void LongSpansMatchSinglePixels()
	{
		LinearGradientDescription d = LinearGradientDescription.FromAngle(new RectangleF(0, 0, 37.3f, 20), Red, Blue, 17, false);
		d.WrapMode = PaintWrapMode.TileFlipX;
		IPaintSource paint = d.CreatePaint(Matrix3x2.CreateRotation(0.3f), 0.5f);
		uint[] span = Span(paint, -1500, 33, 5000);
		for (int i = 0; i < span.Length; i += 97)
		{
			Assert.Equal(Pixel(paint, -1500 + i, 33), span[i]);
		}
	}

	[Fact]
	public void SampledRampIsCachedAndInvalidated()
	{
		LinearGradientDescription d = LinearGradientDescription.FromAngle(new RectangleF(0, 0, 10, 10), Red, Blue, 0, false);
		uint[] lut = d.GetLut(false);
		Assert.Same(lut, d.GetLut(false));
		Assert.Equal(LinearGradientDescription.LutSize, lut.Length);
		Assert.Equal(2 * LinearGradientDescription.LutSize, d.GetLut(true).Length);
		d.GammaCorrection = true;
		Assert.NotSame(lut, d.GetLut(false));
		d.InterpolationColors = new GradientColorBlend([0x80000000, 0xFF000000], [0, 1]);
		Assert.False(d.IsOpaque);
	}

	[Fact]
	public void DegenerateInputsThrowLikeGdiPlus()
	{
		Assert.Throws<ArgumentException>(() => LinearGradientDescription.FromAngle(new RectangleF(0, 0, 0, 10), Red, Blue, 0, false));
		Assert.Throws<ArgumentException>(() => LinearGradientDescription.FromRectangle(new RectangleF(0, 0, 10, 0), Red, Blue, PaintLinearGradientMode.Vertical));
		Assert.Throws<ArgumentException>(() => LinearGradientDescription.FromRectangle(new RectangleF(0, 0, 10, 10), Red, Blue, (PaintLinearGradientMode)4));
		Assert.Throws<ArgumentException>(() => LinearGradientDescription.FromAngle(new RectangleF(0, float.NaN, 10, 10), Red, Blue, 0, false));
		Assert.Throws<ArgumentException>(() => LinearGradientDescription.FromAngle(new RectangleF(0, 0, 10, 10), Red, Blue, float.PositiveInfinity, false));
		Assert.Throws<OutOfMemoryException>(() => LinearGradientDescription.FromPoints(new PointF(3, 4), new PointF(3, 4), Red, Blue));
		Assert.Throws<ArgumentException>(() => LinearGradientDescription.FromPoints(new PointF(float.NaN, 4), new PointF(3, 4), Red, Blue));

		LinearGradientDescription d = LinearGradientDescription.FromAngle(new RectangleF(0, 0, 10, 10), Red, Blue, 0, false);
		Assert.Throws<ArgumentException>(() => d.Transform = new Matrix3x2(1, 2, 2, 4, 0, 0));
		Assert.Throws<ArgumentException>(() => d.Transform = new Matrix3x2(float.NaN, 0, 0, 1, 0, 0));
		Assert.Equal(Matrix3x2.Identity, d.Transform);
		Assert.Throws<ArgumentOutOfRangeException>(() => d.CreatePaint(Matrix3x2.Identity, float.NaN));
	}

	[Fact]
	public void SingularOrNonFiniteWorldTransformPaintsNothing()
	{
		LinearGradientDescription d = LinearGradientDescription.FromAngle(new RectangleF(0, 0, 10, 10), Red, Blue, 0, false);
		Assert.All(Span(d.CreatePaint(Matrix3x2.CreateScale(0, 1), 0), 0, 0, 20), c => Assert.Equal(0u, c));
		Assert.All(Span(d.CreatePaint(new Matrix3x2(float.NaN, 0, 0, 1, 0, 0), 0), 0, 0, 20), c => Assert.Equal(0u, c));
		_ = Span(d.CreatePaint(Matrix3x2.CreateScale(1e-30f), 0), 0, 0, 20);
	}

	[Fact]
	public void TinyAndHugeBandsStayFinite()
	{
		LinearGradientDescription tiny = LinearGradientDescription.FromAngle(new RectangleF(0, 0, 1e-3f, 1e-3f), Red, Blue, 0, false);
		_ = Span(tiny.CreatePaint(Matrix3x2.Identity, 0.5f), -100000, 0, 300);
		LinearGradientDescription huge = LinearGradientDescription.FromAngle(new RectangleF(-1e9f, 0, 2e9f, 10), Red, Blue, 0, false);
		AssertT(huge.CreatePaint(Matrix3x2.Identity, 0), 0, 0, 0.5);
	}
}
