// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Paint;
using Xunit;
using static System.Drawing.Svg.Tests.Rendering.RenderTestHelpers;

namespace System.Drawing.Svg.Tests.Paint;

/// <summary>objectBoundingBox gradients on elements without width or height (SVG 1.1 §13.2.2).</summary>
public class DegenerateBoundingBoxTests
{
	private const string Gradient = "<linearGradient id='g'><stop offset='0' stop-color='black'/><stop offset='1' stop-color='white'/></linearGradient>";

	[Fact]
	public void DetectsUnusableGradients()
	{
		var h = new PaintTestHelpers();
		SvgElement obb = h.Element("linearGradient", "a");
		SvgElement user = h.Element("linearGradient", "b", ("gradientUnits", "userSpaceOnUse"));
		Assert.True(SvgPaintServer.IsUnusableForBoundingBox(obb, new RectangleF(0, 10, 100, 0)));
		Assert.True(SvgPaintServer.IsUnusableForBoundingBox(obb, new RectangleF(0, 10, 0, 100)));
		Assert.False(SvgPaintServer.IsUnusableForBoundingBox(obb, new RectangleF(0, 10, 100, 1)));
		Assert.False(SvgPaintServer.IsUnusableForBoundingBox(user, new RectangleF(0, 10, 100, 0)));
		Assert.False(SvgPaintServer.IsUnusableForBoundingBox(h.Element("rect", "c"), new RectangleF(0, 10, 100, 0)));
	}

	[Fact]
	public void HorizontalLineUsesTheFallbackColor()
	{
		using Bitmap b = RenderSvg($"<svg width='40' height='40'>{Gradient}<line x1='0' y1='20' x2='40' y2='20' stroke='url(#g) lime' stroke-width='10'/></svg>", 40, 40);
		AssertPixel(b, 20, 20, Rgb(0, 255, 0));
	}

	[Fact]
	public void RotatedLineStillUsesItsOwnBoundingBox()
	{
		// The bbox is measured in the element's user space, before its transform.
		using Bitmap b = RenderSvg($"<svg width='40' height='40'>{Gradient}<line x1='0' y1='20' x2='40' y2='20' stroke='url(#g) lime' stroke-width='6' transform='rotate(45 20 20)'/></svg>", 40, 40);
		AssertPixel(b, 20, 20, Rgb(0, 255, 0));
	}

	[Fact]
	public void WithoutFallbackNothingIsPainted()
	{
		using Bitmap b = RenderSvg($"<svg width='40' height='40'>{Gradient}<line x1='0' y1='20' x2='40' y2='20' stroke='url(#g)' stroke-width='10'/></svg>", 40, 40, allowWarnings: true);
		AssertClear(b, 20, 20);
	}

	[Fact]
	public void DiagonalLineIsPaintedWithTheGradient()
	{
		using Bitmap b = RenderSvg($"<svg width='40' height='40'>{Gradient}<line x1='0' y1='0' x2='40' y2='40' stroke='url(#g) lime' stroke-width='6'/></svg>", 40, 40);
		Color c = b.GetPixel(20, 20);
		Assert.True(c.A > 200 && c.R == c.G && c.G == c.B, $"expected a grey gradient pixel, got {c}");
	}
}
