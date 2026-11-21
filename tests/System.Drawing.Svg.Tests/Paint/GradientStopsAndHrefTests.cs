// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Filters;
using System.Drawing.Svg.Paint;
using System.Drawing.Svg.Styling;
using System.Numerics;
using Xunit;
using static System.Drawing.Svg.Tests.Paint.PaintTestHelpers;

namespace System.Drawing.Svg.Tests.Paint;

public class GradientStopsAndHrefTests
{
	[Fact]
	public void EqualOffsetsGiveAHardEdge()
	{
		var h = new PaintTestHelpers();
		SvgElement g = h.Linear(null);
		Stop(g, "0", Color.Red);
		Stop(g, "0.5", Color.Red);
		Stop(g, "0.5", Color.Blue);
		Stop(g, "1", Color.Blue);
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 100, 1)))!;
		AssertPixel(buffer, 49, 0, 1, 0, 0);
		AssertPixel(buffer, 50, 0, 0, 0, 1);
	}

	[Fact]
	public void HardEdgeExactlyAtPixelCentreTakesTheLaterStop()
	{
		var h = new PaintTestHelpers();
		SvgElement g = h.Linear(null);
		Stop(g, "0.5", Color.Red);
		Stop(g, "0.5", Color.Lime);
		Stop(g, "0.5", Color.Blue);
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 1, 1)))!;
		AssertPixel(buffer, 0, 0, 0, 0, 1);
	}

	[Fact]
	public void OffsetsAreMadeMonotonic()
	{
		var h = new PaintTestHelpers();
		SvgElement g = h.Linear(null);
		Stop(g, "0.8", Color.Red);
		Stop(g, "0.2", Color.Blue);

		// The second offset becomes 0.8: hard edge at 0.8.
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 100, 1)))!;
		AssertPixel(buffer, 50, 0, 1, 0, 0);
		AssertPixel(buffer, 79, 0, 1, 0, 0);
		AssertPixel(buffer, 80, 0, 0, 0, 1);
	}

	[Theory]
	[InlineData("50%", 0.5f)]
	[InlineData(" 0.25 ", 0.25f)]
	[InlineData("1.5", 1f)]
	[InlineData("-3", 0f)]
	[InlineData("150%", 1f)]
	[InlineData("abc", 0f)]
	[InlineData("", 0f)]
	[InlineData(null, 0f)]
	[InlineData("2e-1", 0.2f)]
	[InlineData("10px", 0f)]
	public void OffsetParsing(string? text, float expected)
		=> Assert.Equal(expected, SvgGradient.ParseOffset(text), 5);

	[Fact]
	public void SingleStopIsSolid()
	{
		var h = new PaintTestHelpers();
		SvgElement g = h.Radial(null);
		Stop(g, "0.3", Color.Orange, 0.5f);
		Assert.True(SvgPaintServer.TryGetSolidColor(g, out Color solid, out bool nothing));
		Assert.False(nothing);
		Assert.Equal(Color.FromArgb(128, Color.Orange).ToArgb(), solid.ToArgb());
		SvgPixelBuffer buffer = SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 4, 4), opacity: 0.5f))!;
		AssertPixel(buffer, 3, 3, 1f, 165 / 255f, 0f, 0.25f, 0.01f);
	}

	[Fact]
	public void ZeroStopsPaintNothing()
	{
		var h = new PaintTestHelpers();
		SvgElement g = h.Linear(null);
		Assert.False(SvgPaintServer.TryGetSolidColor(g, out Color solid, out bool nothing));
		Assert.True(nothing);
		Assert.True(solid.IsEmpty);
		Assert.Null(SvgPaintServer.Render(g, h.Context(new RectangleF(0, 0, 4, 4))));
	}

	[Fact]
	public void NonStopChildrenAreIgnored()
	{
		var h = new PaintTestHelpers();
		SvgElement g = h.Linear(null);
		g.AppendChild(new SvgElement("rect", SvgNames.SvgNamespace, h.Model));
		g.AppendChild(new SvgElement("stop", "http://example.com/other", h.Model));
		Stop(g, "0", Color.Lime);
		Assert.True(SvgPaintServer.TryGetSolidColor(g, out Color solid, out _));
		Assert.Equal(Color.Lime.ToArgb(), solid.ToArgb());
	}

	[Fact]
	public void NotAPaintServer()
	{
		var h = new PaintTestHelpers();
		SvgElement rect = h.Element("rect");
		Assert.False(SvgPaintServer.TryGetSolidColor(rect, out _, out bool nothing));
		Assert.False(nothing);
		Assert.Null(SvgPaintServer.Render(rect, h.Context(new RectangleF(0, 0, 4, 4))));
	}

	[Fact]
	public void HrefInheritsStopsAndAttributes()
	{
		var h = new PaintTestHelpers();
		SvgElement a = h.Linear("a", ("x2", "0.5"), ("gradientUnits", "userSpaceOnUse"));
		Stop(a, "0", Color.Red);
		Stop(a, "1", Color.Blue);
		SvgElement b = h.Linear("b", ("xlink:href", "#a"), ("spreadMethod", "repeat"));
		SvgElement c = h.Linear("c", ("href", "#b"), ("x2", "50"));

		// c: x2 = 50 (own), units userSpaceOnUse (from a), repeat (from b), stops (from a).
		SvgPixelBuffer buffer = SvgPaintServer.Render(c, h.Context(new RectangleF(0, 0, 100, 1)))!;
		AssertPixel(buffer, 25, 0, 0.49f, 0, 0.51f);
		AssertPixel(buffer, 75, 0, 0.49f, 0, 0.51f);
		Assert.Empty(h.Warnings);
	}

	[Fact]
	public void OwnStopsWinOverReferencedStops()
	{
		var h = new PaintTestHelpers();
		SvgElement a = h.Linear("a");
		Stop(a, "0", Color.Red);
		SvgElement b = h.Linear("b", ("href", "#a"));
		Stop(b, "0", Color.Lime);
		Assert.True(SvgPaintServer.TryGetSolidColor(b, out Color solid, out _));
		Assert.Equal(Color.Lime.ToArgb(), solid.ToArgb());
	}

	[Fact]
	public void HrefWithoutStopsAnywherePaintsNothing()
	{
		var h = new PaintTestHelpers();
		h.Linear("a");
		SvgElement b = h.Linear("b", ("href", "#a"));
		Assert.False(SvgPaintServer.TryGetSolidColor(b, out _, out bool nothing));
		Assert.True(nothing);
	}

	[Fact]
	public void LinearInheritsOnlyCommonAttributesFromRadial()
	{
		var h = new PaintTestHelpers();
		SvgElement radial = h.Radial("r", ("gradientUnits", "userSpaceOnUse"), ("cx", "0"), ("r", "10"), ("x2", "10"), ("spreadMethod", "reflect"));
		Stop(radial, "0", Color.Red);
		Stop(radial, "1", Color.Blue);
		SvgElement linear = h.Linear("l", ("href", "#r"));

		SvgGradient resolved = SvgGradient.Resolve(linear, null)!;
		Assert.False(resolved.IsRadial);
		Assert.True(resolved.UserSpaceOnUse);
		Assert.Equal(SvgSpreadMethod.Reflect, resolved.Spread);
		Assert.Equal(2, resolved.Colors.Length);

		// x2 on the radial gradient is not a radial attribute and is not inherited: default 100% of the viewport (200).
		Assert.Equal(new SvgLength(100f, SvgLengthUnit.Percent), resolved.X2.Length);
		SvgPixelBuffer buffer = SvgPaintServer.Render(linear, h.Context(new RectangleF(0, 0, 200, 1)))!;
		AssertPixel(buffer, 100, 0, 0.4975f, 0, 0.5025f);
	}

	[Fact]
	public void RadialInheritsRadialAttributes()
	{
		var h = new PaintTestHelpers();
		SvgElement a = h.Radial("a", ("cx", "0.2"), ("fx", "0.3"), ("fr", "0.1"), ("r", "0.4"));
		Stop(a, "0", Color.Red);
		SvgElement b = h.Radial("b", ("href", "#a"), ("cx", "0.6"));
		SvgGradient resolved = SvgGradient.Resolve(b, null)!;
		Assert.Equal(new SvgLength(0.6f), resolved.Cx.Length);
		Assert.Equal(new SvgLength(0.3f), resolved.Fx!.Value.Length);
		Assert.Null(resolved.Fy);
		Assert.Equal(new SvgLength(0.1f), resolved.Fr.Length);
		Assert.Equal(new SvgLength(0.4f), resolved.R.Length);
	}

	[Fact]
	public void RadialDoesNotInheritLinearGeometry()
	{
		var h = new PaintTestHelpers();
		SvgElement a = h.Linear("a", ("r", "0.1"), ("gradientTransform", "scale(2)"));
		Stop(a, "0", Color.Red);
		Stop(a, "1", Color.Blue);
		SvgElement b = h.Radial("b", ("href", "#a"));
		SvgGradient resolved = SvgGradient.Resolve(b, null)!;
		Assert.Equal(new SvgLength(50f, SvgLengthUnit.Percent), resolved.R.Length);
		Assert.Equal(Matrix3x2.CreateScale(2f), resolved.GradientTransform);
	}

	[Fact]
	public void HrefCycleIsDetected()
	{
		var h = new PaintTestHelpers();
		SvgElement a = h.Linear("a", ("href", "#b"));
		SvgElement b = h.Linear("b", ("href", "#a"), ("x2", "0.5"));
		Stop(b, "0", Color.Red);
		Stop(b, "1", Color.Blue);

		SvgPixelBuffer buffer = SvgPaintServer.Render(a, h.Context(new RectangleF(0, 0, 100, 1)))!;
		Assert.Contains(h.Warnings, w => w.Kind == SvgWarningKind.Cycle);
		AssertPixel(buffer, 24, 0, 0.51f, 0, 0.49f);
		AssertPixel(buffer, 60, 0, 0, 0, 1);

		Assert.True(SvgPaintServer.TryGetSolidColor(a, out _, out _));
	}

	[Fact]
	public void SelfReferenceIsACycle()
	{
		var h = new PaintTestHelpers();
		SvgElement a = h.Linear("a", ("href", "#a"));
		Stop(a, "0", Color.Red);
		Stop(a, "1", Color.Blue);
		Assert.NotNull(SvgPaintServer.Render(a, h.Context(new RectangleF(0, 0, 10, 1))));
		Assert.Contains(h.Warnings, w => w.Kind == SvgWarningKind.Cycle);
	}

	[Fact]
	public void LongChainsAreCut()
	{
		var h = new PaintTestHelpers();
		for (int i = 0; i < 200; i++)
		{
			h.Linear("g" + i, ("href", "#g" + (i + 1)));
		}

		SvgElement last = h.Linear("g200");
		Stop(last, "0", Color.Red);
		Assert.False(SvgPaintServer.TryGetSolidColor(h.Model.GetElementById("g0")!, out _, out bool nothing));
		Assert.True(nothing);
		Assert.Null(SvgPaintServer.Render(h.Model.GetElementById("g0")!, h.Context(new RectangleF(0, 0, 10, 1))));
		Assert.Contains(h.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded);
	}

	[Fact]
	public void BrokenHrefAndNonGradientTargetsAreIgnored()
	{
		var h = new PaintTestHelpers();
		SvgElement rect = h.Element("rect", "notagradient");
		SvgElement a = h.Linear("a", ("href", "#notagradient"));
		Stop(a, "0", Color.Red);
		SvgElement b = h.Linear("b", ("href", "#missing"));
		Stop(b, "0", Color.Blue);
		Assert.True(SvgPaintServer.TryGetSolidColor(a, out Color ca, out _));
		Assert.Equal(Color.Red.ToArgb(), ca.ToArgb());
		Assert.NotNull(SvgPaintServer.Render(b, h.Context(new RectangleF(0, 0, 2, 2))));
		Assert.Contains(h.Warnings, w => w.Kind == SvgWarningKind.BrokenReference);
		Assert.NotNull(rect);
	}

	[Fact]
	public void LinearRgbComesFromTheReferencedElement()
	{
		var h = new PaintTestHelpers();
		SvgElement a = h.Linear("a");
		Stop(a, "0", Color.Black);
		Stop(a, "1", Color.White);
		a.Style = ComputedStyle.Initial with { ColorInterpolation = SvgColorInterpolation.LinearRgb };
		SvgElement b = h.Linear("b", ("href", "#a"));

		// b keeps its own (default sRGB) color-interpolation.
		SvgPixelBuffer buffer = SvgPaintServer.Render(b, h.Context(new RectangleF(0, 0, 1, 1)))!;
		AssertPixel(buffer, 0, 0, 0.5f, 0.5f, 0.5f, 1f, 0.002f);
	}
}
