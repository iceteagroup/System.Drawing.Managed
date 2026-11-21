// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Filters;
using System.Drawing.Svg.Paint;
using System.Drawing.Svg.Styling;
using System.Numerics;
using Xunit;
using static System.Drawing.Svg.Tests.Paint.PaintTestHelpers;

namespace System.Drawing.Svg.Tests.Paint;

public class LinearGradientTests
{
	private static SvgElement RedToBlue(PaintTestHelpers h, string? id = null, params (string, string)[] attributes)
	{
		SvgElement g = h.Linear(id, attributes);
		Stop(g, "0", Color.Red);
		Stop(g, "1", Color.Blue);
		return g;
	}

	private static void AssertRedBlue(SvgPixelBuffer buffer, int x, int y, double t, float tolerance = 0.006f)
		=> AssertPixel(buffer, x, y, (float)(1 - t), 0f, (float)t, 1f, tolerance);

	[Fact]
	public void HorizontalObjectBoundingBox()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h);
		SvgPixelBuffer? buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 100, 10)));
		Assert.NotNull(buffer);
		Assert.Equal(100, buffer!.Width);
		Assert.Equal(10, buffer.Height);
		AssertRedBlue(buffer, 0, 5, 0.005);
		AssertRedBlue(buffer, 49, 0, 0.495);
		AssertRedBlue(buffer, 99, 9, 0.995);
	}

	[Fact]
	public void BoundingBoxOffsetAndDeviceTransform()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h);

		// bbox 10..60 in user space, device = user * 2 + (5, 0); device bounds start at 25.
		var context = h.Context(new RectangleF(10, 0, 50, 10), new Rectangle(25, 0, 100, 20), Matrix3x2.CreateScale(2f) * Matrix3x2.CreateTranslation(5, 0));
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, context)!;

		// Device x = 25 + i + 0.5 → user (x - 5) / 2 → t = (user - 10) / 50.
		for (int i = 0; i < 100; i += 13)
		{
			double user = (25 + i + 0.5 - 5) / 2.0;
			AssertRedBlue(buffer, i, 3, (user - 10) / 50.0);
		}
	}

	[Fact]
	public void DiagonalOnSquare()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h, null, ("x2", "1"), ("y2", "1"));
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 100, 100)))!;
		AssertRedBlue(buffer, 25, 75, (25.5 + 75.5) / 200.0);
		AssertRedBlue(buffer, 10, 10, 21.0 / 200.0);
		AssertRedBlue(buffer, 90, 80, 171.0 / 200.0);
	}

	[Fact]
	public void DiagonalOnNonSquareBoxFollowsTheBox()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h, null, ("x2", "100%"), ("y2", "100%"));

		// In bbox space the gradient vector is (1,1); t = (u + v) / 2 with u, v the bbox fractions.
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 200, 50)))!;
		AssertRedBlue(buffer, 100, 10, ((100.5 / 200.0) + (10.5 / 50.0)) / 2.0);
		AssertRedBlue(buffer, 150, 40, ((150.5 / 200.0) + (40.5 / 50.0)) / 2.0);
	}

	[Fact]
	public void GradientTransformRotate()
	{
		var h = new PaintTestHelpers();

		// Rotating the horizontal vector by 90° about the bbox origin makes it vertical.
		SvgElement g = RedToBlue(h, null, ("gradientTransform", "rotate(90)"));
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 100, 100)))!;
		AssertRedBlue(buffer, 10, 80, 0.805);
		AssertRedBlue(buffer, 90, 80, 0.805);
		AssertRedBlue(buffer, 50, 20, 0.205);
	}

	[Fact]
	public void GradientTransformSkewUserSpace()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h, null, ("gradientUnits", "userSpaceOnUse"), ("x1", "0"), ("x2", "100"), ("gradientTransform", "skewX(45)"));
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 100, 100)))!;

		// skewX(45): user (x, y) = (gx + gy, gy) → gx = x - y.
		AssertRedBlue(buffer, 60, 20, 0.40);
		AssertRedBlue(buffer, 80, 10, 0.70);

		// Left of the skewed start line: pad with the first color.
		AssertRedBlue(buffer, 10, 50, 0.0);
	}

	[Fact]
	public void UserSpaceOnUseIgnoresTheBoundingBoxAndResolvesPercentages()
	{
		var h = new PaintTestHelpers();

		// Viewport is 200 × 100: x2 = 50% → 100 user units.
		SvgElement g = RedToBlue(h, null, ("gradientUnits", "userSpaceOnUse"), ("x1", "0"), ("x2", "50%"));
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(50, 0, 10, 10), new Rectangle(0, 0, 150, 4)))!;
		AssertRedBlue(buffer, 25, 1, 0.255);
		AssertRedBlue(buffer, 75, 1, 0.755);
		AssertRedBlue(buffer, 120, 1, 1.0);
	}

	[Fact]
	public void UserSpaceUnitsAreConverted()
	{
		var h = new PaintTestHelpers();

		// 1in = 96 user units.
		SvgElement g = RedToBlue(h, null, ("gradientUnits", "userSpaceOnUse"), ("x2", "1in"));
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 96, 4)))!;
		AssertRedBlue(buffer, 47, 1, 47.5 / 96);
	}

	[Fact]
	public void PadExtendsEndColors()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h, null, ("x1", "0.25"), ("x2", "0.75"));
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 100, 1)))!;
		AssertRedBlue(buffer, 5, 0, 0);
		AssertRedBlue(buffer, 50, 0, 0.51);
		AssertRedBlue(buffer, 95, 0, 1);
	}

	[Theory]
	[InlineData("reflect", 30, 0.78)]
	[InlineData("repeat", 30, 0.22)]
	[InlineData("reflect", 60, 0.42)]
	[InlineData("repeat", 60, 0.42)]
	[InlineData("reflect", 80, 0.78)]
	[InlineData("repeat", 80, 0.22)]
	[InlineData("pad", 80, 1.0)]
	public void SpreadMethodBands(string spread, int x, double t)
	{
		var h = new PaintTestHelpers();

		// One cycle is 25 px; pixel centre x + 0.5.
		SvgElement g = RedToBlue(h, null, ("x2", "0.25"), ("spreadMethod", spread));
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 100, 1)))!;
		AssertRedBlue(buffer, x, 0, t);
	}

	[Fact]
	public void SpreadBeforeStart()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h, null, ("x1", "0.5"), ("x2", "0.75"), ("spreadMethod", "repeat"));
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 100, 1)))!;

		// x = 40.5 → t = (40.5 - 50) / 25 = -0.38 → repeat 0.62.
		AssertRedBlue(buffer, 40, 0, 0.62);
	}

	[Fact]
	public void CoincidentEndPointsPaintTheLastStop()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h, null, ("x1", "0.5"), ("x2", "50%"), ("y1", "0"), ("y2", "0"));
		Assert.True(SvgPaintServer.TryGetSolidColor(g, out Color solid, out bool nothing));
		Assert.False(nothing);
		Assert.Equal(Color.Blue.ToArgb(), solid.ToArgb());

		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 10, 10)))!;
		AssertPixel(buffer, 0, 0, 0, 0, 1);
		AssertPixel(buffer, 9, 9, 0, 0, 1);
	}

	[Fact]
	public void CoincidentUserSpaceEndPointsResolvedAtRenderTime()
	{
		var h = new PaintTestHelpers();

		// 1in and 96 are only equal once resolved.
		SvgElement g = RedToBlue(h, null, ("gradientUnits", "userSpaceOnUse"), ("x1", "1in"), ("x2", "96"));
		Assert.True(SvgPaintServer.TryGetSolidColor(g, out Color solid, out _));
		Assert.True(solid.IsEmpty);
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 10, 10)))!;
		AssertPixel(buffer, 3, 3, 0, 0, 1);
	}

	[Fact]
	public void DefaultsAreHorizontalAcrossTheBox()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h);
		Assert.True(SvgPaintServer.TryGetSolidColor(g, out Color solid, out bool nothing));
		Assert.True(solid.IsEmpty);
		Assert.False(nothing);
	}

	[Fact]
	public void DegenerateBoundingBoxDoesNotRender()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h);
		Assert.Null(SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 100, 0), new Rectangle(0, 0, 100, 1))));
		Assert.Null(SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 0, 10), new Rectangle(0, 0, 1, 10))));
	}

	[Fact]
	public void DegenerateBoundingBoxIsFineForUserSpace()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h, null, ("gradientUnits", "userSpaceOnUse"), ("x2", "100"));
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 5, 100, 0), new Rectangle(0, 4, 100, 2)))!;
		AssertRedBlue(buffer, 50, 1, 0.505);
	}

	[Fact]
	public void NonInvertibleGradientTransformDoesNotRender()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h, null, ("gradientTransform", "scale(0)"));
		Assert.Null(SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 10, 10))));
	}

	[Fact]
	public void InvalidAttributesUseDefaults()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h, null, ("x2", "bogus"), ("gradientUnits", "nope"), ("spreadMethod", "mirror"), ("gradientTransform", "rotate("));
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 100, 1)))!;
		AssertRedBlue(buffer, 49, 0, 0.495);
	}

	[Fact]
	public void OpacityIsMultipliedAndPremultiplied()
	{
		var h = new PaintTestHelpers();
		SvgElement g = h.Linear(null);
		Stop(g, "0", Color.Red, 0.5f);
		Stop(g, "1", Color.Blue);
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 100, 1), opacity: 0.5f))!;

		// t = 0.005: color and alpha interpolate separately, then premultiply and apply opacity 0.5.
		// Stop alpha 0.5 is stored as 128 / 255.
		double a0 = 128 / 255.0;
		double alpha = (a0 + ((1 - a0) * 0.005)) * 0.5;
		(float r, float gg, float b, float a) = Premultiplied(buffer, 0, 0);
		Assert.Equal(0.995 * alpha, r, 4);
		Assert.Equal(0, gg, 4);
		Assert.Equal(0.005 * alpha, b, 4);
		Assert.Equal(alpha, a, 4);
	}

	[Fact]
	public void TransparentStopStillInterpolatesItsColor()
	{
		var h = new PaintTestHelpers();
		SvgElement g = h.Linear(null);
		Stop(g, "0", Color.FromArgb(0, 255, 0, 0));
		Stop(g, "1", Color.Blue);
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 100, 1)))!;

		// Non-premultiplied interpolation, as in the W3C reference images (pservers-grad-05).
		AssertPixel(buffer, 49, 0, 0.505f, 0, 0.495f, 0.495f);
	}

	[Fact]
	public void SingleRowAndHugeBoundsDoNotAllocatePerPixel()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h);
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 1000, 1000)))!;
		AssertRedBlue(buffer, 500, 999, 0.5005);

		// Parallel and serial evaluation agree.
		SvgPixelBuffer small = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 1000, 1000), new Rectangle(0, 999, 1000, 1)))!;
		for (int x = 0; x < 1000; x += 37)
		{
			int o = x * 4;
			int big = ((999 * 1000) + x) * 4;
			Assert.Equal(buffer.Data[big], small.Data[o]);
			Assert.Equal(buffer.Data[big + 2], small.Data[o + 2]);
		}
	}

	[Fact]
	public void EmptyDeviceBounds()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h);
		SvgPixelBuffer? buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 10, 10), Rectangle.Empty));
		Assert.NotNull(buffer);
		Assert.Equal(0, buffer!.Width);
	}

	[Fact]
	public void LinearRgbInterpolationMidpoint()
	{
		var h = new PaintTestHelpers();
		SvgElement g = h.Linear(null);
		g.Style = ComputedStyle.Initial with { ColorInterpolation = SvgColorInterpolation.LinearRgb };
		Stop(g, "0", Color.Black);
		Stop(g, "1", Color.White);
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 2, 1)))!;

		// Pixel centres t = 0.25 and 0.75 in linear light, encoded back to sRGB.
		float q1 = SvgGradientColorTable.LinearToSrgb(0.25f);
		float q3 = SvgGradientColorTable.LinearToSrgb(0.75f);
		AssertPixel(buffer, 0, 0, q1, q1, q1, 1f, 0.002f);
		AssertPixel(buffer, 1, 0, q3, q3, q3, 1f, 0.002f);
		Assert.Equal(0.537, q1, 2);

		// And the exact midpoint: linear 0.5 → sRGB ≈ 0.735 (sRGB interpolation would give 0.5).
		SvgPixelBuffer mid = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 1, 1)))!;
		AssertPixel(mid, 0, 0, 0.7354f, 0.7354f, 0.7354f, 1f, 0.002f);

		g.Style = ComputedStyle.Initial;
		SvgPixelBuffer srgb = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 1, 1)))!;
		AssertPixel(srgb, 0, 0, 0.5f, 0.5f, 0.5f, 1f, 0.002f);
	}

	[Fact]
	public void LinearRgbMidpointRedBlue()
	{
		var h = new PaintTestHelpers();
		SvgElement g = h.Linear(null);
		g.Style = ComputedStyle.Initial with { ColorInterpolation = SvgColorInterpolation.LinearRgb };
		Stop(g, "0", Color.Red);
		Stop(g, "1", Color.Blue);
		SvgPixelBuffer mid = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 1, 1)))!;
		AssertPixel(mid, 0, 0, 0.7354f, 0f, 0.7354f, 1f, 0.002f);
	}

	[Fact]
	public void ColorConversionsRoundTrip()
	{
		for (int i = 0; i <= 255; i += 5)
		{
			float v = i / 255f;
			Assert.Equal(v, SvgGradientColorTable.LinearToSrgb(SvgGradientColorTable.SrgbToLinear(v)), 4);
		}
	}
}
