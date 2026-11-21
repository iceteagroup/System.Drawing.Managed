// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using Xunit;
using static System.Drawing.Svg.Tests.Rendering.RenderTestHelpers;

namespace System.Drawing.Svg.Tests.Rendering;

public class CompositingTests
{
	private static readonly Color Red = Rgb(255, 0, 0);
	private static readonly Color Blue = Rgb(0, 0, 255);
	private static readonly Color Lime = Rgb(0, 255, 0);

	[Fact]
	public void GroupOpacityCompositesChildrenAsOne()
	{
		// Two overlapping opaque rects in a 50% group: the overlap shows only the top rect, at 50%.
		using Bitmap b = RenderSvg("<svg width='30' height='10'><g opacity='0.5'><rect width='20' height='10' fill='red'/><rect x='10' width='20' height='10' fill='blue'/></g></svg>", 30, 10);
		AssertPixel(b, 5, 5, Color.FromArgb(128, 255, 0, 0), 3);
		AssertPixel(b, 15, 5, Color.FromArgb(128, 0, 0, 255), 3);
		AssertPixel(b, 25, 5, Color.FromArgb(128, 0, 0, 255), 3);
	}

	[Fact]
	public void ShapeOpacityWithFillAndStrokeUsesLayer()
	{
		using Bitmap b = RenderSvg("<svg width='30' height='30'><rect x='5' y='5' width='20' height='20' fill='red' stroke='blue' stroke-width='4' opacity='0.5'/></svg>", 30, 30);

		// Where the stroke covers the fill, only the stroke shows (no red bleeding through).
		AssertPixel(b, 6, 15, Color.FromArgb(128, 0, 0, 255), 3);
		AssertPixel(b, 15, 15, Color.FromArgb(128, 255, 0, 0), 3);
	}

	[Fact]
	public void OpacityZeroRendersNothing()
	{
		using Bitmap b = RenderSvg("<svg width='10' height='10'><rect width='10' height='10' fill='red' opacity='0'/></svg>", 10, 10);
		AssertClear(b, 5, 5);
	}

	[Fact]
	public void RectangularClipPathUsesFastPath()
	{
		using Bitmap b = RenderSvg(
			"<svg width='20' height='20'><clipPath id='c'><rect x='5' y='5' width='10' height='10'/></clipPath><rect width='20' height='20' fill='red' clip-path='url(#c)'/></svg>",
			20,
			20);
		AssertPixel(b, 5, 5, Red);
		AssertPixel(b, 14, 14, Red);
		AssertClear(b, 4, 4);
		AssertClear(b, 15, 15);
	}

	[Fact]
	public void CircularClipPathIsAntialiasedCoverage()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><clipPath id='c'><circle cx='20' cy='20' r='10'/></clipPath><rect width='40' height='40' fill='blue' clip-path='url(#c)'/></svg>",
			40,
			40);
		AssertPixel(b, 20, 20, Blue);
		AssertClear(b, 12, 12);
		AssertClear(b, 35, 20);
		Color edge = b.GetPixel(29, 20);
		Assert.True(edge.A > 0, "edge pixel should have coverage");
	}

	[Fact]
	public void ClipPathObjectBoundingBoxUnits()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><clipPath id='c' clipPathUnits='objectBoundingBox'><rect width='0.5' height='1'/></clipPath>" +
			"<rect x='10' y='10' width='20' height='20' fill='red' clip-path='url(#c)'/></svg>",
			40,
			40);
		AssertPixel(b, 15, 15, Red);
		AssertClear(b, 25, 15);
	}

	[Fact]
	public void ClipPathChildClipRuleAndTransform()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><clipPath id='c'><path transform='translate(10,10)' clip-rule='evenodd' d='M0,0 H20 V20 H0 Z M5,5 H15 V15 H5 Z'/></clipPath>" +
			"<rect width='40' height='40' fill='lime' clip-path='url(#c)'/></svg>",
			40,
			40);
		AssertPixel(b, 12, 20, Lime);
		AssertClear(b, 20, 20);
		AssertClear(b, 5, 5);
	}

	[Fact]
	public void ClipPathUnionOfChildrenAndUseChild()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='20'><defs><rect id='r' x='30' width='10' height='20'/></defs><clipPath id='c'><rect width='10' height='20'/><use href='#r'/></clipPath>" +
			"<rect width='40' height='20' fill='red' clip-path='url(#c)'/></svg>",
			40,
			20);
		AssertPixel(b, 5, 10, Red);
		AssertClear(b, 20, 10);
		AssertPixel(b, 35, 10, Red);
	}

	[Fact]
	public void ClipPathOnClipPathIntersects()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><clipPath id='inner'><rect x='20' width='20' height='40'/></clipPath>" +
			"<clipPath id='c' clip-path='url(#inner)'><circle cx='20' cy='20' r='15'/></clipPath>" +
			"<rect width='40' height='40' fill='blue' clip-path='url(#c)'/></svg>",
			40,
			40);
		AssertPixel(b, 25, 20, Blue);
		AssertClear(b, 15, 20);
	}

	[Fact]
	public void ClipPathOnClipPathChild()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><clipPath id='half'><rect width='20' height='40'/></clipPath>" +
			"<clipPath id='c'><rect width='40' height='20' clip-path='url(#half)'/><rect y='30' width='40' height='10'/></clipPath>" +
			"<rect width='40' height='40' fill='blue' clip-path='url(#c)'/></svg>",
			40,
			40);
		AssertPixel(b, 10, 10, Blue);
		AssertClear(b, 30, 10);
		AssertPixel(b, 30, 35, Blue);
		AssertClear(b, 10, 25);
	}

	[Fact]
	public void HiddenClipChildDoesNotContribute()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='20'><clipPath id='c'><circle cx='10' cy='10' r='8'/><circle cx='30' cy='10' r='8' visibility='hidden'/></clipPath>" +
			"<rect width='40' height='20' fill='red' clip-path='url(#c)'/></svg>",
			40,
			20);
		AssertPixel(b, 10, 10, Red);
		AssertClear(b, 30, 10);
	}

	[Fact]
	public void BrokenClipPathIsIgnoredWithWarning()
	{
		(Bitmap b, SvgRenderResult result) = Render(Load("<svg width='10' height='10'><rect width='10' height='10' fill='red' clip-path='url(#nope)'/></svg>"), 10, 10);
		using (b)
		{
			AssertPixel(b, 5, 5, Red);
			Assert.Contains(result.Warnings, w => w.Kind == SvgWarningKind.BrokenReference);
		}
	}

	[Fact]
	public void MaskUsesLuminanceTimesAlpha()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='10'><mask id='m' maskUnits='userSpaceOnUse' x='0' y='0' width='40' height='10'>" +
			"<rect width='10' height='10' fill='white'/><rect x='10' width='10' height='10' fill='black'/><rect x='20' width='10' height='10' fill='white' fill-opacity='0.5'/></mask>" +
			"<rect width='40' height='10' fill='red' mask='url(#m)'/></svg>",
			40,
			10);
		AssertPixel(b, 5, 5, Red);
		AssertClear(b, 15, 5);
		AssertPixel(b, 25, 5, Color.FromArgb(128, 255, 0, 0), 3);
		AssertClear(b, 35, 5);
	}

	[Fact]
	public void MaskRegionDefaultsToBoundingBoxPlusTenPercent()
	{
		// The mask content covers everything; the default region is the bbox (10..30) grown by 10% = 8..32.
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><mask id='m'><rect width='40' height='40' fill='white'/></mask>" +
			"<rect x='10' y='10' width='20' height='20' fill='none' stroke='blue' stroke-width='8' mask='url(#m)'/></svg>",
			40,
			40);
		AssertPixel(b, 9, 20, Blue);
		AssertClear(b, 7, 20);
		AssertClear(b, 20, 20);
	}

	[Fact]
	public void MaskContentUnitsObjectBoundingBox()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><mask id='m' maskContentUnits='objectBoundingBox'><rect width='0.5' height='1' fill='white'/></mask>" +
			"<rect x='10' y='10' width='20' height='20' fill='red' mask='url(#m)'/></svg>",
			40,
			40);
		AssertPixel(b, 15, 20, Red);
		AssertClear(b, 25, 20);
	}

	[Fact]
	public void FilterResultReplacesElement()
	{
		using Bitmap b = RenderSvg("<svg width='40' height='40'><filter id='f' data-test='invert'/><rect x='10' y='10' width='20' height='20' fill='red' filter='url(#f)'/></svg>", 40, 40);
		AssertPixel(b, 20, 20, Blue);
	}

	[Fact]
	public void FilterRegionBoundsTheOutput()
	{
		// The fake flood fills the whole filter region (bbox ± 10% = 8..32).
		using Bitmap b = RenderSvg("<svg width='40' height='40'><filter id='f' data-test='flood'/><rect x='10' y='10' width='20' height='20' fill='red' filter='url(#f)'/></svg>", 40, 40);
		AssertPixel(b, 9, 20, Lime);
		AssertClear(b, 5, 20);
	}

	[Fact]
	public void InvalidFilterDisablesElement()
	{
		using Bitmap b = RenderSvg("<svg width='40' height='40'><filter id='f' data-test='invalid'/><rect x='10' y='10' width='20' height='20' fill='red' filter='url(#f)'/></svg>", 40, 40);
		AssertClear(b, 20, 20);
	}

	[Fact]
	public void FilterThenClipThenOpacity()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><filter id='f' data-test='flood'/><clipPath id='c'><rect x='0' y='0' width='20' height='40'/></clipPath>" +
			"<rect x='10' y='10' width='20' height='20' fill='red' filter='url(#f)' clip-path='url(#c)' opacity='0.5'/></svg>",
			40,
			40);
		AssertPixel(b, 15, 20, Color.FromArgb(128, 0, 255, 0), 3);
		AssertClear(b, 25, 20);
	}

	[Fact]
	public void LocalFilterLayerCoversOnlyTheVisibleArea()
	{
		// A blur only needs the visible area plus its reach: the 1000×1000 filter region does not hit MaxPixels.
		var options = new SvgLoadOptions { Limits = new SvgLimits { MaxPixels = 5000 } };
		(Bitmap b, SvgRenderResult result) = Render(Load("<svg width='20' height='20'><filter id='f'><feGaussianBlur stdDeviation='1'/></filter><rect width='1000' height='1000' fill='red' filter='url(#f)'/></svg>", options), 20, 20);
		using (b)
		{
			Assert.Equal(255, b.GetPixel(10, 10).A);
			Assert.DoesNotContain(result.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded);
		}
	}

	[Fact]
	public void LayerLimitSkipsContentWithWarning()
	{
		// Layers of non-local filters (here feTile) are not limited by the canvas: a 1000×1000 filter region exceeds
		// MaxPixels. (Local filters only render the visible area plus their reach.)
		var options = new SvgLoadOptions { Limits = new SvgLimits { MaxPixels = 1000 } };
		(Bitmap b, SvgRenderResult result) = Render(Load("<svg width='20' height='20'><filter id='f'><feTile/></filter><rect width='1000' height='1000' fill='red' filter='url(#f)'/></svg>", options), 20, 20);
		using (b)
		{
			AssertClear(b, 10, 10);
			Assert.Contains(result.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded);
		}
	}
}
