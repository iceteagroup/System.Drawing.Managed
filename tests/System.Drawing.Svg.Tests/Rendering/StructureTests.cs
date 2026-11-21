// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using Xunit;
using static System.Drawing.Svg.Tests.Rendering.RenderTestHelpers;

namespace System.Drawing.Svg.Tests.Rendering;

public class StructureTests
{
	private static readonly Color Red = Rgb(255, 0, 0);
	private static readonly Color Blue = Rgb(0, 0, 255);
	private static readonly Color Lime = Rgb(0, 255, 0);

	[Fact]
	public void RootViewBoxScalesToViewport()
	{
		using Bitmap b = RenderSvg("<svg viewBox='0 0 10 10'><rect x='5' width='5' height='5' fill='red'/></svg>", 40, 40);
		AssertPixel(b, 30, 10, Red);
		AssertClear(b, 10, 10);
		AssertClear(b, 30, 30);
	}

	[Fact]
	public void RootPreserveAspectRatioMeetCentres()
	{
		using Bitmap b = RenderSvg("<svg viewBox='0 0 10 10'><rect width='10' height='10' fill='red'/></svg>", 40, 20);
		AssertClear(b, 5, 10);
		AssertPixel(b, 20, 10, Red);
		AssertClear(b, 35, 10);
	}

	[Fact]
	public void RootPreserveAspectRatioNoneStretches()
	{
		using Bitmap b = RenderSvg("<svg viewBox='0 0 10 10' preserveAspectRatio='none'><rect width='10' height='10' fill='red'/></svg>", 40, 20);
		AssertPixel(b, 2, 10, Red);
		AssertPixel(b, 38, 10, Red);
	}

	[Fact]
	public void RootWithoutViewBoxIsScaledFromIntrinsicSize()
	{
		using Bitmap b = RenderSvg("<svg width='10' height='10'><rect width='5' height='5' fill='red'/></svg>", 20, 20);
		AssertPixel(b, 8, 8, Red);
		AssertClear(b, 12, 12);
	}

	[Fact]
	public void RootContentIsClippedToViewport()
	{
		SvgDocumentModel model = Load("<svg width='10' height='10' overflow='visible'><rect x='-5' y='-5' width='20' height='20' fill='red'/></svg>");
		using var bitmap = new Bitmap(30, 30);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			Svg.Rendering.SvgRenderer.Render(model, g, new RectangleF(10, 10, 10, 10), new SvgRenderOptions(), Services);
		}

		AssertPixel(bitmap, 10, 10, Red);
		AssertPixel(bitmap, 19, 19, Red);
		AssertClear(bitmap, 8, 8);
		AssertClear(bitmap, 21, 21);
	}

	[Fact]
	public void NestedSvgEstablishesViewportAndClips()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><svg x='10' y='10' width='20' height='20' viewBox='0 0 10 10'>" +
			"<rect x='-10' y='-10' width='30' height='30' fill='red'/><rect width='50%' height='50%' fill='blue'/></svg></svg>",
			40,
			40);
		AssertClear(b, 5, 5);
		AssertPixel(b, 11, 11, Blue);
		AssertPixel(b, 19, 19, Blue);
		AssertPixel(b, 25, 25, Red);
		AssertClear(b, 35, 35);
	}

	[Fact]
	public void NestedSvgOverflowVisibleDoesNotClip()
	{
		using Bitmap b = RenderSvg("<svg width='40' height='40'><svg x='10' y='10' width='10' height='10' overflow='visible'><rect x='-5' y='-5' width='20' height='20' fill='red'/></svg></svg>", 40, 40);
		AssertPixel(b, 6, 6, Red);
	}

	[Fact]
	public void NestedSvgRotatedClipIsAntialiasedCoverage()
	{
		using Bitmap b = RenderSvg("<svg width='40' height='40'><g transform='rotate(45 20 20)'><svg x='10' y='10' width='20' height='20'><rect x='-20' y='-20' width='60' height='60' fill='red'/></svg></g></svg>", 40, 40);
		AssertPixel(b, 20, 20, Red);
		AssertPixel(b, 20, 7, Red);
		AssertClear(b, 8, 8);
	}

	[Fact]
	public void NestedSvgZeroSizeDisablesRendering()
	{
		using Bitmap b = RenderSvg("<svg width='20' height='20'><svg width='0' height='10' overflow='visible'><rect width='10' height='10' fill='red'/></svg></svg>", 20, 20);
		AssertClear(b, 5, 5);
	}

	[Fact]
	public void ClipPropertyRestrictsViewport()
	{
		using Bitmap b = RenderSvg("<svg width='40' height='40'><svg width='40' height='40' style='clip: rect(10px, 30px, 30px, 10px)'><rect width='40' height='40' fill='red'/></svg></svg>", 40, 40);
		AssertClear(b, 5, 5);
		AssertPixel(b, 20, 20, Red);
		AssertClear(b, 35, 20);
	}

	[Fact]
	public void SwitchRendersFirstMatchingChild()
	{
		const string Svg =
			"<svg width='10' height='10'><switch>" +
			"<rect width='10' height='10' fill='red' requiredExtensions='http://example.org/ext'/>" +
			"<rect width='10' height='10' fill='red' requiredFeatures='http://www.w3.org/TR/SVG11/feature#Animation'/>" +
			"<rect width='10' height='10' fill='red' systemLanguage='xx'/>" +
			"<rect width='10' height='10' fill='lime' systemLanguage='fr, de' requiredFeatures='http://www.w3.org/TR/SVG11/feature#Shape'/>" +
			"<rect width='10' height='10' fill='blue'/>" +
			"</switch></svg>";
		using Bitmap german = RenderSvg(Svg, 10, 10, loadOptions: new SvgLoadOptions { Languages = ["de-CH"] });
		using Bitmap english = RenderSvg(Svg, 10, 10, loadOptions: new SvgLoadOptions { Languages = ["en"] });
		AssertPixel(german, 5, 5, Lime);
		AssertPixel(english, 5, 5, Blue);
	}

	[Fact]
	public void ConditionalAttributesApplyOutsideSwitch()
	{
		using Bitmap b = RenderSvg("<svg width='10' height='10'><rect width='10' height='10' fill='red' systemLanguage=''/></svg>", 10, 10, loadOptions: new SvgLoadOptions { Languages = ["en"] });
		AssertClear(b, 5, 5);
	}

	[Fact]
	public void UseTranslatesAndInheritsFromUse()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='20'><defs><rect id='r' width='10' height='10'/></defs><use href='#r' x='20' y='5' fill='lime'/></svg>",
			40,
			20);
		AssertPixel(b, 25, 10, Lime);
		AssertClear(b, 5, 5);
	}

	[Fact]
	public void UseSupportsXlinkHrefAndTransform()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='20' xmlns:xlink='http://www.w3.org/1999/xlink'><rect id='r' width='5' height='5' fill='red'/><use xlink:href='#r' transform='translate(20,0) scale(2)' x='1'/></svg>",
			40,
			20);
		AssertPixel(b, 25, 5, Red);
		AssertClear(b, 21, 5);
	}

	[Fact]
	public void UseOfSymbolAppliesViewBoxAndSize()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><symbol id='s' viewBox='0 0 10 10'><rect width='10' height='10' fill='blue'/><rect x='10' width='10' height='10' fill='red'/></symbol>" +
			"<use href='#s' x='10' y='10' width='20' height='20'/></svg>",
			40,
			40);
		AssertPixel(b, 15, 15, Blue);
		AssertPixel(b, 29, 29, Blue);
		AssertClear(b, 35, 15);
	}

	[Fact]
	public void SymbolIsNotRenderedDirectly()
	{
		using Bitmap b = RenderSvg("<svg width='10' height='10'><symbol id='s'><rect width='10' height='10' fill='red'/></symbol></svg>", 10, 10);
		AssertClear(b, 5, 5);
	}

	[Fact]
	public void UseOfSvgOverridesSize()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><defs><svg id='v' width='5' height='5' viewBox='0 0 1 1'><rect width='1' height='1' fill='lime'/></svg></defs>" +
			"<use href='#v' width='20' height='20'/></svg>",
			40,
			40);
		AssertPixel(b, 15, 15, Lime);
		AssertClear(b, 25, 25);
	}

	[Fact]
	public void UseOfGroupRestylesDescendants()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='20'><defs><g id='g'><rect width='10' height='10'/><rect x='10' width='10' height='10' fill='blue'/></g></defs>" +
			"<use href='#g' fill='lime'/><use href='#g' x='20' fill='red'/></svg>",
			40,
			20);
		AssertPixel(b, 5, 5, Lime);
		AssertPixel(b, 15, 5, Blue);
		AssertPixel(b, 25, 5, Red);
	}

	[Fact]
	public void UseCyclesAreBrokenWithWarning()
	{
		SvgDocumentModel model = Load(
			"<svg width='20' height='20'><g id='a'><rect width='5' height='5' fill='lime'/><use href='#b'/></g><g id='b'><use href='#a'/></g><use id='self' href='#self'/></svg>");
		(Bitmap b, SvgRenderResult result) = Render(model, 20, 20);
		using (b)
		{
			AssertPixel(b, 2, 2, Lime);
			Assert.Contains(result.Warnings, w => w.Kind == SvgWarningKind.Cycle);
		}
	}

	[Fact]
	public void BrokenUseReferenceWarns()
	{
		(Bitmap b, SvgRenderResult result) = Render(Load("<svg width='10' height='10'><use href='#missing'/></svg>"), 10, 10);
		b.Dispose();
		Assert.Contains(result.Warnings, w => w.Kind == SvgWarningKind.BrokenReference);
	}

	[Fact]
	public void UseInstanceLimitIsEnforced()
	{
		// 4 levels of 4 uses each → 4^4 = 256 rect instances (plus groups), far above the limit of 50.
		string svg = "<svg width='10' height='10'><defs><rect id='l0' width='1' height='1' fill='red'/>" +
			"<g id='l1'><use href='#l0'/><use href='#l0'/><use href='#l0'/><use href='#l0'/></g>" +
			"<g id='l2'><use href='#l1'/><use href='#l1'/><use href='#l1'/><use href='#l1'/></g>" +
			"<g id='l3'><use href='#l2'/><use href='#l2'/><use href='#l2'/><use href='#l2'/></g>" +
			"<g id='l4'><use href='#l3'/><use href='#l3'/><use href='#l3'/><use href='#l3'/></g></defs><use href='#l4'/></svg>";
		var options = new SvgLoadOptions { Limits = new SvgLimits { MaxUseInstances = 50 } };
		(Bitmap b, SvgRenderResult result) = Render(Load(svg, options), 10, 10);
		b.Dispose();
		Assert.Contains(result.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded);
	}

	[Fact]
	public void LinkElementRendersAsGroup()
	{
		using Bitmap b = RenderSvg("<svg width='10' height='10'><a href='http://example.org'><rect width='10' height='10' fill='lime'/></a></svg>", 10, 10);
		AssertPixel(b, 5, 5, Lime);
	}
}
