// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Rendering;
using Xunit;
using static System.Drawing.Svg.Tests.Rendering.RenderTestHelpers;

namespace System.Drawing.Svg.Tests.Rendering;

public class EdgeCaseTests
{
	private static readonly Color Red = Rgb(255, 0, 0);
	private static readonly Color Blue = Rgb(0, 0, 255);
	private static readonly Color Lime = Rgb(0, 255, 0);

	[Fact]
	public void RotatedRasterImageMapsExactly()
	{
		using var source = new Bitmap(2, 1, PixelFormat.Format32bppArgb);
		source.SetPixel(0, 0, Color.Red);
		source.SetPixel(1, 0, Color.Blue);
		using var stream = new MemoryStream();
		source.Save(stream, ImageFormat.Png);
		string uri = "data:image/png;base64," + Convert.ToBase64String(stream.ToArray());

		// 20×10 image rotated 90° about (20,20): red half lands at y 10..20, blue at y 20..30, x 15..25.
		using Bitmap b = RenderSvg(
			$"<svg width='40' height='40'><image x='10' y='15' width='20' height='10' preserveAspectRatio='none' image-rendering='optimizeSpeed' href='{uri}' transform='rotate(90 20 20)'/></svg>",
			40,
			40);
		AssertPixel(b, 20, 13, Red);
		AssertPixel(b, 20, 27, Blue);
		AssertClear(b, 10, 20);
	}

	[Fact]
	public void ExternalUseResolvesThroughFetchedDocument()
	{
		var options = new SvgLoadOptions { BaseUri = new Uri("file:///docs/main.svg") };
		SvgDocumentModel model = Load("<svg width='20' height='20'><use href='lib.svg#r' fill='lime'/></svg>", options);
		SvgDocumentModel external = Load("<svg><rect id='r' width='10' height='10'/></svg>", new SvgLoadOptions { BaseUri = new Uri("file:///docs/lib.svg") });
		model.AddExternalDocument("file:///docs/lib.svg", external);
		(Bitmap b, SvgRenderResult result) = Render(model, 20, 20);
		using (b)
		{
			Assert.Empty(result.Warnings);
			AssertPixel(b, 5, 5, Lime);
			AssertClear(b, 15, 15);
		}
	}

	[Fact]
	public void MaskLinearRgbDarkensMidGray()
	{
		const string Template = "<svg width='10' height='10'><mask id='m' maskUnits='userSpaceOnUse' x='0' y='0' width='10' height='10' {0}><rect width='10' height='10' fill='#808080'/></mask><rect width='10' height='10' fill='red' mask='url(#m)'/></svg>";
		using Bitmap srgb = RenderSvg(string.Format(Template, ""), 10, 10);
		using Bitmap linear = RenderSvg(string.Format(Template, "color-interpolation='linearRGB'"), 10, 10);
		Assert.InRange(srgb.GetPixel(5, 5).A, 125, 131);
		Assert.InRange(linear.GetPixel(5, 5).A, 50, 58);
	}

	[Fact]
	public void MarkerViewBoxMapsContent()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><marker id='m' viewBox='0 0 100 100' markerWidth='10' markerHeight='10' refX='50' refY='50' markerUnits='userSpaceOnUse'>" +
			"<rect width='50' height='100' fill='blue'/></marker><line x1='5' y1='20' x2='20' y2='20' stroke='none' marker-end='url(#m)'/></svg>",
			40,
			40);
		AssertPixel(b, 17, 20, Blue);
		AssertClear(b, 23, 20);
	}

	[Fact]
	public void MarkerOverflowVisibleIsNotClipped()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><marker id='m' markerWidth='2' markerHeight='2' overflow='visible' markerUnits='userSpaceOnUse'><rect width='10' height='2' fill='red'/></marker>" +
			"<line x1='5' y1='20' x2='20' y2='20' stroke='none' marker-end='url(#m)'/></svg>",
			40,
			40);
		AssertPixel(b, 27, 21, Red);
	}

	[Fact]
	public void MarkersOnPolygonClosePath()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><marker id='m' markerWidth='4' markerHeight='4' refX='2' refY='2' markerUnits='userSpaceOnUse'><rect width='4' height='4' fill='red'/></marker>" +
			"<polygon points='10,10 30,10 30,30' fill='none' marker-mid='url(#m)'/></svg>",
			40,
			40);
		AssertPixel(b, 30, 10, Red);
		AssertPixel(b, 30, 30, Red);
	}

	[Fact]
	public void SwitchSkipsNonMatchingForeignObject()
	{
		using Bitmap b = RenderSvg(
			"<svg width='10' height='10'><switch><foreignObject width='10' height='10' requiredExtensions='http://www.w3.org/1999/xhtml'/><rect width='10' height='10' fill='lime'/></switch></svg>",
			10,
			10);
		AssertPixel(b, 5, 5, Lime);
	}

	[Fact]
	public void SwitchPicksForeignObjectWhenItMatches()
	{
		// A matching foreignObject is chosen (and renders nothing), so the fallback is not drawn.
		using Bitmap b = RenderSvg("<svg width='10' height='10'><switch><foreignObject width='10' height='10'/><rect width='10' height='10' fill='red'/></switch></svg>", 10, 10);
		AssertClear(b, 5, 5);
	}

	[Fact]
	public void BrokenFilterReferenceIsIgnored()
	{
		(Bitmap b, SvgRenderResult result) = Render(Load("<svg width='10' height='10'><rect width='10' height='10' fill='lime' filter='url(#nope)'/></svg>"), 10, 10);
		using (b)
		{
			AssertPixel(b, 5, 5, Lime);
			Assert.Contains(result.Warnings, w => w.Kind == SvgWarningKind.BrokenReference);
		}
	}

	[Fact]
	public void ClipPathReferencingItselfIsACycle()
	{
		(Bitmap b, SvgRenderResult result) = Render(Load("<svg width='10' height='10'><clipPath id='c' clip-path='url(#c)'><circle cx='5' cy='5' r='5'/></clipPath><rect width='10' height='10' fill='red' clip-path='url(#c)'/></svg>"), 10, 10);
		using (b)
		{
			Assert.Contains(result.Warnings, w => w.Kind == SvgWarningKind.Cycle);
		}
	}

	[Fact]
	public void PatternContentReferencingPatternDoesNotRecurse()
	{
		(Bitmap b, SvgRenderResult result) = Render(
			Load("<svg width='20' height='20'><pattern id='p' patternUnits='userSpaceOnUse' width='10' height='10'><rect width='5' height='5' fill='url(#p)'/><rect x='5' width='5' height='5' fill='blue'/></pattern><rect width='20' height='20' fill='url(#p)'/></svg>"),
			20,
			20);
		using (b)
		{
			AssertPixel(b, 7, 2, Blue);
			Assert.Contains(result.Warnings, w => w.Kind == SvgWarningKind.Cycle);
		}
	}

	[Fact]
	public void NegativeDashValueDrawsSolid()
	{
		(Bitmap b, SvgRenderResult result) = Render(Load("<svg width='40' height='10'><line x1='0' y1='5' x2='40' y2='5' stroke='blue' stroke-width='2' stroke-dasharray='4 -1'/></svg>"), 40, 10);
		using (b)
		{
			AssertPixel(b, 6, 5, Blue);
		}
	}

	[Fact]
	public void UseWidthZeroDisablesSymbol()
	{
		using Bitmap b = RenderSvg("<svg width='20' height='20'><symbol id='s'><rect width='10' height='10' fill='red'/></symbol><use href='#s' width='0'/></svg>", 20, 20);
		AssertClear(b, 5, 5);
	}

	[Fact]
	public void SingularTransformIsNotRendered()
	{
		using Bitmap b = RenderSvg("<svg width='20' height='20'><rect width='10' height='10' fill='red' transform='scale(0)'/></svg>", 20, 20);
		AssertClear(b, 0, 0);
	}

	[Fact]
	public void ObjectBoundingBoxOfGroupIsUnionOfChildren()
	{
		// Gradient across the group's bbox (10..30): left child is red-ish, right child blue-ish.
		using Bitmap b = RenderSvg(
			"<svg width='40' height='20'><linearGradient id='g'><stop offset='0' stop-color='red'/><stop offset='1' stop-color='blue'/></linearGradient>" +
			"<clipPath id='c' clipPathUnits='objectBoundingBox'><rect width='0.5' height='1'/></clipPath>" +
			"<g clip-path='url(#c)'><rect x='10' width='5' height='20' fill='red'/><rect x='25' width='5' height='20' fill='blue'/></g></svg>",
			40,
			20);
		AssertPixel(b, 12, 10, Red);
		AssertClear(b, 27, 10);
	}

	[Fact]
	public void ConditionalProcessingLanguageMatching()
	{
		Assert.True(ConditionalProcessing.EvaluateLanguage("en", ["en-US"]));
		Assert.True(ConditionalProcessing.EvaluateLanguage("en-GB, fr", ["fr"]));
		Assert.False(ConditionalProcessing.EvaluateLanguage("eng", ["en"]));
		Assert.False(ConditionalProcessing.EvaluateLanguage("", ["en"]));
		Assert.True(ConditionalProcessing.EvaluateFeatures("http://www.w3.org/TR/SVG11/feature#Shape http://www.w3.org/TR/SVG11/feature#Gradient"));
		Assert.False(ConditionalProcessing.EvaluateFeatures("http://www.w3.org/TR/SVG11/feature#Script"));
		Assert.False(ConditionalProcessing.EvaluateFeatures(" "));
	}

	[Fact]
	public void OrientParsing()
	{
		Assert.Equal(45f, MarkerRenderer.ParseOrient("45", out _));
		Assert.Equal(45f, MarkerRenderer.ParseOrient("45deg", out _));
		Assert.Equal(90f, MarkerRenderer.ParseOrient("100grad", out _), 3);
		Assert.Equal(180f, MarkerRenderer.ParseOrient("0.5turn", out _), 3);
		Assert.Equal(180f, MarkerRenderer.ParseOrient("3.14159265rad", out _), 3);
		Assert.True(float.IsNaN(MarkerRenderer.ParseOrient("auto-start-reverse", out bool reverse)) && reverse);
		Assert.Equal(0f, MarkerRenderer.ParseOrient("bogus", out _));
	}

	[Fact]
	public void DataUriDecoding()
	{
		DataUri text = DataUri.Parse("data:text/plain,a%20b", 100)!;
		Assert.Equal("text/plain", text.MediaType);
		Assert.Equal("a b", global::System.Text.Encoding.UTF8.GetString(text.Data));
		Assert.Equal(new byte[] { 0, 1, 2, 3, 4 }, DataUri.Parse("data:image/png;base64,AAEC\n AwQ=", 100)!.Data);
		Assert.Null(DataUri.Parse("data:image/png;base64,!!!", 100));
		Assert.Null(DataUri.Parse("data:image/png;base64,AAECAwQ=", 3));
	}
}
