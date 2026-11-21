// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Filters;
using System.Drawing.Svg.Paint;
using System.Numerics;
using Xunit;
using static System.Drawing.Svg.Tests.Paint.PaintTestHelpers;

namespace System.Drawing.Svg.Tests.Paint;

public class RadialGradientTests
{
	private static SvgElement RedToBlue(PaintTestHelpers h, params (string, string)[] attributes)
	{
		SvgElement g = h.Radial(null, attributes);
		Stop(g, "0", Color.Red);
		Stop(g, "1", Color.Blue);
		return g;
	}

	private static void AssertRedBlue(SvgPixelBuffer buffer, int x, int y, double t, float tolerance = 0.006f)
		=> AssertPixel(buffer, x, y, (float)(1 - t), 0f, (float)t, 1f, tolerance);

	/// <summary>
	/// Reference for a focal point inside the circle (fr = 0): t = |p − f| / |e − f|, with e where the ray from
	/// f through p leaves the circle.
	/// </summary>
	private static double FocalT(double px, double py, double fx, double fy, double cx, double cy, double r)
	{
		double dx = px - fx;
		double dy = py - fy;
		double dist = Math.Sqrt((dx * dx) + (dy * dy));
		dx /= dist;
		dy /= dist;
		double ox = fx - cx;
		double oy = fy - cy;
		double b = (dx * ox) + (dy * oy);
		double s = -b + Math.Sqrt((b * b) - ((ox * ox) + (oy * oy) - (r * r)));
		return dist / s;
	}

	[Fact]
	public void CenteredDefaults()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h);
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 100, 100)))!;
		AssertRedBlue(buffer, 50, 50, Math.Sqrt(0.5) / 50);
		AssertRedBlue(buffer, 99, 50, Math.Sqrt((49.5 * 49.5) + 0.25) / 50);
		AssertRedBlue(buffer, 50, 20, Math.Sqrt(0.25 + (29.5 * 29.5)) / 50);

		// Outside the circle: pad.
		AssertRedBlue(buffer, 2, 2, 1);
	}

	[Fact]
	public void FocalPointInside()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h, ("fx", "0.25"), ("fy", "40%"));
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 100, 100)))!;
		foreach ((int x, int y) in new[] { (12, 50), (25, 40), (80, 50), (50, 90), (30, 10), (70, 30) })
		{
			AssertRedBlue(buffer, x, y, FocalT(x + 0.5, y + 0.5, 25, 40, 50, 50, 50));
		}
	}

	[Fact]
	public void FocalPointOutsideIsMovedOntoTheCircle()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h, ("fx", "2"));
		var warnings = h.Warnings;
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 100, 100)))!;

		// The focal point lands at (50 + 0.999 · 50, 50).
		double fx = 50 + (0.999 * 50);
		foreach ((int x, int y) in new[] { (95, 50), (50, 50), (10, 50), (60, 20), (70, 85) })
		{
			AssertRedBlue(buffer, x, y, FocalT(x + 0.5, y + 0.5, fx, 50, 50, 50, 50), 0.01f);
		}

		// No NaN anywhere inside the circle.
		for (int i = 0; i < buffer.Data.Length; i++)
		{
			Assert.False(float.IsNaN(buffer.Data[i]));
		}

		Assert.Empty(warnings);
	}

	[Fact]
	public void FocalRadius()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h, ("fr", "0.25"));
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 100, 100)))!;

		// Concentric: t = (d − fr) / (r − fr) with fr = 25, r = 50; inside the focal circle t < 0 → pad.
		foreach ((int x, int y) in new[] { (87, 50), (50, 80), (60, 60), (30, 30) })
		{
			double d = Math.Sqrt(Math.Pow(x + 0.5 - 50, 2) + Math.Pow(y + 0.5 - 50, 2));
			AssertRedBlue(buffer, x, y, Math.Max(0, (d - 25) / 25));
		}

		AssertRedBlue(buffer, 55, 45, 0);
	}

	[Fact]
	public void FocalRadiusWithReflectInside()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h, ("fr", "0.25"), ("spreadMethod", "reflect"));
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 100, 100)))!;

		// Inside the focal circle t is negative and reflects: d = 12.5 → t = −0.5 → 0.5.
		AssertRedBlue(buffer, 62, 49, 0.5, 0.03f);
	}

	[Theory]
	[InlineData("repeat", 0.5)]
	[InlineData("reflect", 0.5)]
	[InlineData("pad", 1.0)]
	public void SpreadOutsideTheCircle(string spread, double t)
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h, ("r", "0.2"), ("spreadMethod", spread));
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 100, 100), new Rectangle(0, 0, 101, 101)))!;

		// d = 30 at pixel centre (79.5, 49.5)… use (80, 50) → centre (80.5, 50.5): d ≈ 30.504 → t ≈ 1.525.
		double d = Math.Sqrt((30.5 * 30.5) + 0.25);
		double raw = d / 20;
		double expected = spread switch
		{
			"repeat" => raw - Math.Floor(raw),
			"reflect" => 2 - raw,
			_ => 1,
		};
		Assert.InRange(expected, t - 0.1, t + 0.1);
		AssertRedBlue(buffer, 80, 50, expected);
	}

	[Fact]
	public void ObjectBoundingBoxMakesAnEllipse()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h);
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 200, 100)))!;

		// In bbox space the circle has r = 0.5: (150, 50) and (100, 75) are both about half way.
		AssertRedBlue(buffer, 150, 50, Math.Sqrt(Math.Pow((150.5 / 200) - 0.5, 2) + Math.Pow(0.505 - 0.5, 2)) / 0.5);
		AssertRedBlue(buffer, 100, 75, Math.Sqrt(Math.Pow(0.5025 - 0.5, 2) + Math.Pow(0.755 - 0.5, 2)) / 0.5);

		// (180, 50) is inside the ellipse; (100, 5) also.
		AssertRedBlue(buffer, 180, 50, Math.Sqrt(Math.Pow((180.5 / 200) - 0.5, 2) + Math.Pow(0.005, 2)) / 0.5);
		AssertRedBlue(buffer, 100, 5, Math.Sqrt(Math.Pow(0.0025, 2) + Math.Pow(0.055 - 0.5, 2)) / 0.5);
	}

	[Fact]
	public void ObjectBoundingBoxEllipseWithRotatedDevice()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h);

		// Rotate the user space by 90° about the origin and move it into view: device = (−y + 100, x).
		Matrix3x2 toDevice = Matrix3x2.CreateRotation((float)(Math.PI / 2)) * Matrix3x2.CreateTranslation(100, 0);
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 200, 100), new Rectangle(0, 0, 100, 200), toDevice))!;

		// Device (50.5, 150.5) → user (150.5, 49.5).
		AssertRedBlue(buffer, 50, 150, Math.Sqrt(Math.Pow((150.5 / 200) - 0.5, 2) + Math.Pow(0.495 - 0.5, 2)) / 0.5);
	}

	[Fact]
	public void UserSpaceRadiusPercentUsesTheDiagonal()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h, ("gradientUnits", "userSpaceOnUse"), ("cx", "0"), ("cy", "0"), ("r", "10%"));
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 20, 1)))!;

		// Viewport 200 × 100: r = 10% · sqrt((200² + 100²) / 2).
		double r = 0.1 * Math.Sqrt(((200.0 * 200) + (100 * 100)) / 2);
		AssertRedBlue(buffer, 10, 0, Math.Sqrt((10.5 * 10.5) + 0.25) / r);
	}

	[Fact]
	public void ZeroRadiusPaintsTheLastStop()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h, ("r", "0"));
		Assert.True(SvgPaintServer.TryGetSolidColor(g, out Color solid, out bool nothing));
		Assert.False(nothing);
		Assert.Equal(Color.Blue.ToArgb(), solid.ToArgb());
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 10, 10)))!;
		AssertPixel(buffer, 5, 5, 0, 0, 1);
	}

	[Fact]
	public void NegativeRadiusDisablesTheGradient()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h, ("r", "-1"));
		Assert.Null(SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 10, 10))));
		Assert.Contains(h.Warnings, w => w.Kind == SvgWarningKind.InvalidValue);
	}

	[Fact]
	public void FocalCircleLargerThanEndCircle()
	{
		var h = new PaintTestHelpers();

		// fr > r: the gradient runs inwards. d = 30 → t = (30 − 40) / (20 − 40) = 0.5.
		SvgElement g = RedToBlue(h, ("r", "0.2"), ("fr", "0.4"));
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 100, 100)))!;
		double d = Math.Sqrt((30.5 * 30.5) + 0.25);
		AssertRedBlue(buffer, 80, 50, Math.Min(1, Math.Max(0, (d - 40) / -20)));
		AssertRedBlue(buffer, 50, 50, 1);
		AssertRedBlue(buffer, 98, 50, 0);
	}

	[Fact]
	public void GradientTransformScalesTheCircle()
	{
		var h = new PaintTestHelpers();
		SvgElement g = RedToBlue(h, ("gradientUnits", "userSpaceOnUse"), ("cx", "0"), ("cy", "0"), ("r", "10"), ("gradientTransform", "translate(50 50) scale(4 2)"));
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 100, 100)))!;

		// Ellipse with radii 40 × 20 centred at (50, 50).
		AssertRedBlue(buffer, 70, 50, Math.Sqrt(Math.Pow(20.5 / 40, 2) + Math.Pow(0.5 / 20, 2)));
		AssertRedBlue(buffer, 50, 60, Math.Sqrt(Math.Pow(0.5 / 40, 2) + Math.Pow(10.5 / 20, 2)));
	}
}
