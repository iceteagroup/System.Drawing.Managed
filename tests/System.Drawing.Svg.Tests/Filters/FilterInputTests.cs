// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Filters;
using System.Drawing.Svg.Rendering;
using Xunit;
using static System.Drawing.Svg.Tests.Rendering.RenderTestHelpers;

namespace System.Drawing.Svg.Tests.Filters;

/// <summary>
/// The filter inputs that come from outside the filtered element (BackgroundImage, BackgroundAlpha, FillPaint,
/// StrokePaint), feImage fitting, kernelUnitLength on feConvolveMatrix and the spot light cone smoothing.
/// </summary>
public class FilterInputTests
{
	private const string ShiftBackground =
		"<filter id='bg' filterUnits='userSpaceOnUse' x='0' y='0' width='80' height='40'><feOffset in='BackgroundImage' dx='40'/></filter>";

	private static readonly SvgRenderServices Real = SvgRenderServices.Default;

	[Fact]
	public void BackgroundImageHoldsThePrecedingSiblings()
	{
		using Bitmap b = RenderSvg(
			"<svg width='80' height='40'>" + ShiftBackground +
			"<g enable-background='new'><rect width='20' height='20' fill='blue'/><g filter='url(#bg)'/></g></svg>",
			80,
			40,
			services: Real);
		AssertPixel(b, 10, 10, Rgb(0, 0, 255));
		AssertPixel(b, 50, 10, Rgb(0, 0, 255));
		AssertClear(b, 50, 30);
	}

	[Fact]
	public void BackgroundImageIsTransparentWithoutANewBackground()
	{
		using Bitmap b = RenderSvg(
			"<svg width='80' height='40'>" + ShiftBackground +
			"<g><rect width='20' height='20' fill='blue'/><g filter='url(#bg)'/></g></svg>",
			80,
			40,
			services: Real);
		AssertPixel(b, 10, 10, Rgb(0, 0, 255));
		AssertClear(b, 50, 10);
	}

	[Fact]
	public void BackgroundImageExcludesTheElementAndWhatFollows()
	{
		using Bitmap b = RenderSvg(
			"<svg width='80' height='40'>" + ShiftBackground +
			"<g enable-background='new'><rect width='20' height='20' fill='blue'/>" +
			"<rect y='20' width='20' height='20' fill='lime' filter='url(#bg)'/>" +
			"<rect x='20' width='10' height='10' fill='red'/></g></svg>",
			80,
			40,
			services: Real);

		// The filter ignores SourceGraphic: the lime rectangle is replaced by the shifted background.
		AssertClear(b, 10, 30);
		AssertPixel(b, 50, 10, Rgb(0, 0, 255));
		AssertClear(b, 50, 30);
		AssertClear(b, 65, 5);
	}

	[Fact]
	public void BackgroundImageIgnoresTheOpacityOfIntermediateGroups()
	{
		// SVG 1.1 §15.13: the background of the inner rectangle holds the blue rectangle at full opacity; the
		// filter result is then composited inside the half-transparent group.
		using Bitmap b = RenderSvg(
			"<svg width='80' height='40'>" + ShiftBackground +
			"<g enable-background='new'><g opacity='0.5'><rect width='20' height='20' fill='blue'/>" +
			"<rect y='30' width='1' height='1' fill='none' filter='url(#bg)'/></g></g></svg>",
			80,
			40,
			services: Real);
		Color shifted = b.GetPixel(50, 10);
		Assert.InRange(shifted.A, 120, 135);
		Assert.True(shifted.B > 250 && shifted.R < 5, Describe(shifted));
	}

	[Fact]
	public void BackgroundImageFollowsTransformsAndOffscreenLayers()
	{
		// The new background starts at a translated group; the filtered element sits in another layer (opacity).
		using Bitmap b = RenderSvg(
			"<svg width='80' height='40'>" + ShiftBackground +
			"<g transform='translate(5 5)' enable-background='new'><rect width='10' height='10' fill='blue'/>" +
			"<g opacity='0.999' transform='translate(1 1)'><rect x='-1' y='-1' width='1' height='1' fill='none' filter='url(#bg)'/></g></g></svg>",
			80,
			40,
			services: Real);

		// The filter's user space is translated by (6, 6); the background rectangle (5..15) is drawn at 5 + 40.
		AssertPixel(b, 50, 10, Rgb(0, 0, 255));
		AssertClear(b, 44, 10);
		AssertClear(b, 56, 10);
	}

	[Fact]
	public void BackgroundAlphaIsTheAlphaOfTheBackground()
	{
		using Bitmap b = RenderSvg(
			"<svg width='80' height='40'>" +
			"<filter id='ba' filterUnits='userSpaceOnUse' x='0' y='0' width='80' height='40'><feOffset in='BackgroundAlpha' dx='40'/></filter>" +
			"<g enable-background='new'><rect width='20' height='20' fill='blue' fill-opacity='0.5'/><g filter='url(#ba)'/></g></svg>",
			80,
			40,
			services: Real);
		Color c = b.GetPixel(50, 10);
		Assert.InRange(c.A, 120, 135);
		Assert.True(c.R < 5 && c.G < 5 && c.B < 5, Describe(c));
	}

	[Fact]
	public void EnableBackgroundAccumulateDoesNotStartABackground()
	{
		Assert.False(BackgroundFrame.StartsNewBackground(ElementWith("accumulate")));
		Assert.False(BackgroundFrame.StartsNewBackground(ElementWith("newer")));
		Assert.True(BackgroundFrame.StartsNewBackground(ElementWith("new")));
		Assert.True(BackgroundFrame.StartsNewBackground(ElementWith(" NEW 0 0 100 100")));

		static SvgElement ElementWith(string value)
		{
			var element = new SvgElement("g", SvgNames.SvgNamespace, new SvgDocumentModel(new SvgLoadOptions()));
			element.Specified["enable-background"] = value;
			return element;
		}
	}

	[Fact]
	public void FillPaintIsAnInfinitePlaneWithTheFillOpacity()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><filter id='f' filterUnits='userSpaceOnUse' x='0' y='0' width='40' height='40'><feMerge><feMergeNode in='FillPaint'/></feMerge></filter>" +
			"<circle cx='20' cy='20' r='2' fill='blue' fill-opacity='0.5' filter='url(#f)'/></svg>",
			40,
			40,
			services: Real);
		foreach (Point p in new[] { new Point(1, 1), new Point(20, 20), new Point(38, 38) })
		{
			Color c = b.GetPixel(p.X, p.Y);
			Assert.InRange(c.A, 120, 135);
			Assert.True(c.B > 250 && c.R < 5 && c.G < 5, Describe(c));
		}
	}

	[Fact]
	public void StrokePaintUsesThePaintServer()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><linearGradient id='g' gradientUnits='userSpaceOnUse' x1='0' y1='0' x2='40' y2='0'>" +
			"<stop offset='0' stop-color='red'/><stop offset='1' stop-color='blue'/></linearGradient>" +
			"<filter id='f' filterUnits='userSpaceOnUse' x='0' y='0' width='40' height='40' color-interpolation-filters='sRGB'><feMerge><feMergeNode in='StrokePaint'/></feMerge></filter>" +
			"<rect x='10' y='10' width='20' height='20' fill='lime' stroke='url(#g)' filter='url(#f)'/></svg>",
			40,
			40,
			services: Real);
		Color left = b.GetPixel(1, 20);
		Color right = b.GetPixel(38, 20);
		Assert.True(left.A > 250 && left.R > 230 && left.B < 25, Describe(left));
		Assert.True(right.A > 250 && right.B > 230 && right.R < 25, Describe(right));
	}

	[Fact]
	public void PaintNoneIsTransparent()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><filter id='f' filterUnits='userSpaceOnUse' x='0' y='0' width='40' height='40'><feMerge><feMergeNode in='StrokePaint'/></feMerge></filter>" +
			"<rect x='10' y='10' width='20' height='20' fill='lime' filter='url(#f)'/></svg>",
			40,
			40,
			services: Real);
		AssertClear(b, 20, 20);
		AssertClear(b, 2, 2);
	}

	[Fact]
	public void PaintInputsAreClippedToTheFilterRegion()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><filter id='f' x='0' y='0' width='1' height='1'><feMerge><feMergeNode in='FillPaint'/></feMerge></filter>" +
			"<rect x='10' y='10' width='20' height='20' fill='blue' filter='url(#f)'/></svg>",
			40,
			40,
			services: Real);
		AssertPixel(b, 20, 20, Rgb(0, 0, 255));
		AssertClear(b, 5, 5);
		AssertClear(b, 35, 35);
	}

	[Fact]
	public void EngineUsesTheCallbacksOnceAndClipsThemToTheRegion()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.Filter(("filterUnits", "userSpaceOnUse"), ("x", "1"), ("y", "0"), ("width", "2"), ("height", "1"));
		h.Add(filter, "feMerge");
		SvgElement merge = filter.ChildElements.First();
		h.Add(merge, "feMergeNode", ("in", "BackgroundImage"));
		h.Add(merge, "feMergeNode", ("in", "BackgroundImage"));
		h.Add(merge, "feMergeNode", ("in", "StrokePaint"));
		int backgroundCalls = 0;
		var strokeCalls = new List<bool>();
		SvgFilterContext context = h.Context(new SvgPixelBuffer(4, 1)) with
		{
			RenderBackground = () =>
			{
				backgroundCalls++;
				var buffer = new SvgPixelBuffer(4, 1);
				FilterTestHelper.FillRect(buffer, new Rectangle(0, 0, 4, 1), 0f, 0f, 0.5f, 0.5f);
				return buffer;
			},
			RenderPaint = stroke =>
			{
				strokeCalls.Add(stroke);
				return null;
			},
		};

		SvgPixelBuffer? result = SvgFilterEngine.Apply(filter, context);
		Assert.NotNull(result);
		Assert.Equal(1, backgroundCalls);
		Assert.Equal(new[] { true }, strokeCalls);
		Assert.Equal((0f, 0f, 0f, 0f), FilterTestHelper.Get(result!, 0, 0));
		FilterPrimitiveTests.AssertPixel((0f, 0f, 0.75f, 0.75f), FilterTestHelper.Get(result!, 1, 0));
		Assert.Equal((0f, 0f, 0f, 0f), FilterTestHelper.Get(result!, 3, 0));
	}

	[Fact]
	public void FeImageIsFittedIntoTheUnclippedSubregion()
	{
		using var raster = new Bitmap(2, 2, PixelFormat.Format32bppArgb);
		for (int y = 0; y < 2; y++)
		{
			for (int x = 0; x < 2; x++)
			{
				raster.SetPixel(x, y, Color.Blue);
			}
		}

		using var stream = new MemoryStream();
		raster.Save(stream, ImageFormat.Png);
		string href = "data:image/png;base64," + Convert.ToBase64String(stream.ToArray());

		// The subregion is 40×20 (meet: the square image is 20×20, centered at x = 10..30), clipped to the 20×20 region.
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><filter id='f' x='0' y='0' width='1' height='1'><feImage width='40' height='20' href='" + href + "'/></filter>" +
			"<rect width='20' height='20' fill='red' filter='url(#f)'/></svg>",
			40,
			40,
			services: Real);
		AssertClear(b, 5, 10);
		AssertPixel(b, 15, 10, Rgb(0, 0, 255));
		AssertClear(b, 25, 10);
	}

	[Fact]
	public void ConvolveKernelUnitLengthSpacesTheKernelCells()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(7, 1);
		h.Add(filter, "feConvolveMatrix", ("order", "3 1"), ("kernelMatrix", "0 0 1"), ("divisor", "1"), ("kernelUnitLength", "2 1"), ("edgeMode", "none"));
		var source = new SvgPixelBuffer(7, 1);
		FilterTestHelper.Set(source, 1, 0, 1f, 1f, 1f, 1f);
		SvgPixelBuffer result = FilterPrimitiveTests.Apply(h, filter, source);

		// The kernel is rotated: its last cell weighs the pixel one step (two pixels) to the left.
		Assert.Equal(1f, FilterTestHelper.Get(result, 3, 0).A);
		Assert.Equal(0f, FilterTestHelper.Get(result, 2, 0).A);
		Assert.Equal(0f, FilterTestHelper.Get(result, 1, 0).A);
	}

	[Fact]
	public void ConvolveWithoutKernelUnitLengthUsesPixels()
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(7, 1);
		h.Add(filter, "feConvolveMatrix", ("order", "3 1"), ("kernelMatrix", "0 0 1"), ("divisor", "1"), ("kernelUnitLength", "-1"), ("edgeMode", "none"));
		var source = new SvgPixelBuffer(7, 1);
		FilterTestHelper.Set(source, 1, 0, 1f, 1f, 1f, 1f);
		SvgPixelBuffer result = FilterPrimitiveTests.Apply(h, filter, source);
		Assert.Equal(1f, FilterTestHelper.Get(result, 2, 0).A);
		Assert.Equal(0f, FilterTestHelper.Get(result, 3, 0).A);
	}

	[Theory]
	[InlineData(0.95f, 1f)]
	[InlineData(0.80f, 0f)]
	[InlineData(0.866025f, 0.5f)]
	public void SpotConeCoverageRampsAcrossTheBoundary(float cosAngle, float expected)
	{
		float coneCos = (float)Math.Cos(Math.PI / 6);
		float coneSin = 0.5f;
		Assert.Equal(expected, FilterLighting.ConeCoverage(cosAngle, coneCos, coneSin, 50f), 3);
	}

	[Fact]
	public void SpotConeCoverageWithoutConeIsFull()
	{
		Assert.Equal(1f, FilterLighting.ConeCoverage(-0.5f, -2f, 0f, 10f));
	}

	[Fact]
	public void SpotConeRampIsAboutOnePixelWide()
	{
		// At 50 px from the light, a 30° cone boundary turns by 1/50 rad per pixel: the cosine changes by sin(30°)/50.
		float coneCos = (float)Math.Cos(Math.PI / 6);
		float band = 0.5f / 50f;
		Assert.Equal(0.75f, FilterLighting.ConeCoverage(coneCos + (band / 4f), coneCos, 0.5f, 50f), 3);
		Assert.Equal(0f, FilterLighting.ConeCoverage(coneCos - band, coneCos, 0.5f, 50f), 3);
		Assert.Equal(1f, FilterLighting.ConeCoverage(coneCos + band, coneCos, 0.5f, 50f), 3);
	}
}
