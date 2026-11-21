// Copyright (c) Ice Tea Group LLC.

using Xunit;
using static System.Drawing.Svg.Tests.Rendering.RenderTestHelpers;

namespace System.Drawing.Svg.Tests.Rendering;

/// <summary>Outermost viewport sizing, through the public loader.</summary>
public class ViewportTests
{
	[Fact]
	public void PercentageRootSizeIsNotScaledToTheViewport()
	{
		// No viewBox and 100% sizes: no intrinsic dimensions, so user units stay pixels (no synthesized viewBox).
		SvgDocument doc = SvgDocument.Parse("<svg xmlns='http://www.w3.org/2000/svg' width='100%' height='100%' x='1000' y='1000'><rect x='10' y='10' width='20' height='20' fill='blue'/></svg>");
		using Bitmap b = doc.ToBitmap(200, 100);
		AssertPixel(b, 15, 15, Rgb(0, 0, 255));
		AssertPixel(b, 29, 29, Rgb(0, 0, 255));
		AssertClear(b, 35, 35);
	}

	[Fact]
	public void MissingRootSizeIsNotScaledToTheViewport()
	{
		SvgDocument doc = SvgDocument.Parse("<svg xmlns='http://www.w3.org/2000/svg'><rect x='10' y='10' width='20' height='20' fill='blue'/></svg>");
		using Bitmap b = doc.ToBitmap(200, 100);
		AssertPixel(b, 29, 29, Rgb(0, 0, 255));
		AssertClear(b, 35, 35);
	}

	[Fact]
	public void AbsoluteRootSizeIsScaledToTheViewport()
	{
		SvgDocument doc = SvgDocument.Parse("<svg xmlns='http://www.w3.org/2000/svg' width='50' height='50'><rect x='10' y='10' width='20' height='20' fill='blue'/></svg>");
		using Bitmap b = doc.ToBitmap(100, 100);
		AssertPixel(b, 55, 55, Rgb(0, 0, 255));
		AssertClear(b, 65, 65);
	}

	[Fact]
	public void SvgImageWithoutViewBoxIsNotScaledButClipped()
	{
		// A 50×50 document without viewBox in a 25×25 image: drawn at its own scale, clipped to the image viewport.
		const string inner = "<svg xmlns='http://www.w3.org/2000/svg' width='50' height='50'><rect width='50' height='50' fill='lime'/><rect width='10' height='10' fill='blue'/></svg>";
		string svg = "<svg xmlns='http://www.w3.org/2000/svg' width='100' height='100'><image x='10' y='10' width='25' height='25' href='data:image/svg+xml;base64,"
			+ Convert.ToBase64String(global::System.Text.Encoding.UTF8.GetBytes(inner)) + "'/></svg>";
		using Bitmap b = RenderSvg(svg, 100, 100);
		AssertPixel(b, 15, 15, Rgb(0, 0, 255));
		AssertPixel(b, 19, 19, Rgb(0, 0, 255));
		AssertPixel(b, 22, 22, Rgb(0, 255, 0));
		AssertPixel(b, 33, 33, Rgb(0, 255, 0));
		AssertClear(b, 37, 37);
	}

	[Fact]
	public void CurvesStayRoundUnderLargeScales()
	{
		// r = 0.4 user units drawn at 100×: the circle must not degrade into a polygon (SDM flattens before the transform).
		using Bitmap b = RenderSvg("<svg width='100' height='100'><circle cx='0.5' cy='0.5' r='0.4' fill='blue' transform='scale(100)'/></svg>", 100, 100);
		AssertPixel(b, 23, 23, Rgb(0, 0, 255), 40);
		AssertClear(b, 18, 18);
		AssertPixel(b, 50, 12, Rgb(0, 0, 255), 40);
	}

	[Fact]
	public void StrokedCurvesStayRoundUnderLargeScales()
	{
		using Bitmap b = RenderSvg("<svg width='100' height='100'><circle cx='0.5' cy='0.5' r='0.4' fill='none' stroke='blue' stroke-width='0.04' transform='scale(100)'/></svg>", 100, 100);
		AssertPixel(b, 22, 22, Rgb(0, 0, 255), 60);
		AssertClear(b, 50, 50);
	}
}
