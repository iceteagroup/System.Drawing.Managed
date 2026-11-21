// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Drawing.Svg.Dom;
using Xunit;
using static System.Drawing.Svg.Tests.Rendering.RenderTestHelpers;

namespace System.Drawing.Svg.Tests.Rendering;

public class PaintMarkerImageTextTests
{
	private static readonly Color Red = Rgb(255, 0, 0);
	private static readonly Color Blue = Rgb(0, 0, 255);
	private static readonly Color Lime = Rgb(0, 255, 0);

	[Fact]
	public void LinearGradientFillIsCoveredByShape()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='20'><linearGradient id='g'><stop offset='0' stop-color='red'/><stop offset='1' stop-color='blue'/></linearGradient>" +
			"<rect x='0' y='5' width='40' height='10' fill='url(#g)'/></svg>",
			40,
			20);
		Color left = b.GetPixel(1, 10), right = b.GetPixel(38, 10);
		Assert.True(left.R > 200 && left.B < 50, Describe(left));
		Assert.True(right.B > 200 && right.R < 50, Describe(right));
		AssertClear(b, 20, 2);
	}

	[Fact]
	public void GradientStrokeIsCoveredByStroke()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><linearGradient id='g'><stop offset='0' stop-color='lime'/><stop offset='1' stop-color='lime'/></linearGradient>" +
			"<rect x='10' y='10' width='20' height='20' fill='none' stroke='url(#g)' stroke-width='4'/></svg>",
			40,
			40);
		AssertPixel(b, 10, 20, Lime);
		AssertClear(b, 20, 20);
	}

	[Fact]
	public void SingleStopGradientIsSolid()
	{
		using Bitmap b = RenderSvg("<svg width='10' height='10'><linearGradient id='g'><stop stop-color='lime'/></linearGradient><rect width='10' height='10' fill='url(#g)' fill-opacity='0.5'/></svg>", 10, 10);
		AssertPixel(b, 5, 5, Color.FromArgb(128, 0, 255, 0), 3);
	}

	[Fact]
	public void GradientWithoutStopsPaintsNothing()
	{
		using Bitmap b = RenderSvg("<svg width='10' height='10'><linearGradient id='g'/><rect width='10' height='10' fill='url(#g) red'/></svg>", 10, 10);
		AssertClear(b, 5, 5);
	}

	[Fact]
	public void BrokenPaintReferenceUsesFallback()
	{
		using Bitmap withFallback = RenderSvg("<svg width='10' height='10'><rect width='10' height='10' fill='url(#nope) lime'/></svg>", 10, 10);
		AssertPixel(withFallback, 5, 5, Lime);
		(Bitmap without, SvgRenderResult result) = Render(Load("<svg width='10' height='10'><rect width='10' height='10' fill='url(#nope)'/></svg>"), 10, 10);
		using (without)
		{
			AssertClear(without, 5, 5);
			Assert.Contains(result.Warnings, w => w.Kind == SvgWarningKind.BrokenReference);
		}
	}

	[Fact]
	public void PatternFillRendersTiles()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><pattern id='p' patternUnits='userSpaceOnUse' width='10' height='10'><rect width='5' height='10' fill='blue'/></pattern>" +
			"<rect width='40' height='40' fill='url(#p)'/></svg>",
			40,
			40);
		AssertPixel(b, 2, 5, Blue);
		AssertClear(b, 7, 5);
		AssertPixel(b, 22, 25, Blue);
		AssertClear(b, 27, 25);
	}

	[Fact]
	public void MarkersArePlacedAtStartMidAndEnd()
	{
		using Bitmap b = RenderSvg(
			"<svg width='60' height='20'><marker id='m' markerWidth='4' markerHeight='4' refX='2' refY='2' markerUnits='userSpaceOnUse'><rect width='4' height='4' fill='red'/></marker>" +
			"<path d='M5,10 L30,10 L55,10' stroke='none' fill='none' marker-start='url(#m)' marker-mid='url(#m)' marker-end='url(#m)'/></svg>",
			60,
			20);
		AssertPixel(b, 5, 10, Red);
		AssertPixel(b, 30, 10, Red);
		AssertPixel(b, 54, 10, Red);
		AssertClear(b, 18, 10);
	}

	[Fact]
	public void MarkerUnitsStrokeWidthScales()
	{
		using Bitmap b = RenderSvg(
			"<svg width='60' height='40'><marker id='m' markerWidth='4' markerHeight='4' refX='2' refY='2'><rect width='4' height='4' fill='blue'/></marker>" +
			"<line x1='20' y1='20' x2='40' y2='20' stroke='red' stroke-width='3' marker-end='url(#m)'/></svg>",
			60,
			40);

		// 4×4 marker × stroke width 3 = 12×12, centred on (40,20).
		AssertPixel(b, 45, 25, Blue);
		AssertClear(b, 47, 27);
	}

	[Fact]
	public void MarkerOrientAutoRotatesAndOverflowClips()
	{
		// The marker content extends to x=8 but markerWidth is 4: clipped. Oriented along the vertical line.
		using Bitmap b = RenderSvg(
			"<svg width='40' height='40'><marker id='m' markerWidth='4' markerHeight='2' orient='auto' markerUnits='userSpaceOnUse'><rect width='8' height='2' fill='lime'/></marker>" +
			"<line x1='20' y1='5' x2='20' y2='20' stroke='none' marker-end='url(#m)'/></svg>",
			40,
			40);

		// Rotated 90°: x' = -y, y' = x → the marker covers x 18..20, y 20..24.
		AssertPixel(b, 19, 22, Lime);
		AssertClear(b, 19, 26);
	}

	[Fact]
	public void MarkerAutoStartReverseFlipsStart()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='20'><marker id='m' markerWidth='6' markerHeight='2' refY='1' orient='auto-start-reverse' markerUnits='userSpaceOnUse'><rect width='6' height='2' fill='red'/></marker>" +
			"<line x1='10' y1='10' x2='30' y2='10' stroke='none' marker-start='url(#m)'/></svg>",
			40,
			20);
		AssertPixel(b, 7, 10, Red);
		AssertClear(b, 13, 10);
	}

	[Fact]
	public void MarkerContextFillUsesShapePaint()
	{
		using Bitmap b = RenderSvg(
			"<svg width='40' height='20'><marker id='m' markerWidth='6' markerHeight='6' refX='3' refY='3' markerUnits='userSpaceOnUse'><rect width='6' height='6' fill='context-stroke'/></marker>" +
			"<line x1='10' y1='10' x2='30' y2='10' stroke='blue' marker-end='url(#m)'/></svg>",
			40,
			20);
		AssertPixel(b, 31, 8, Blue);
	}

	[Fact]
	public void RasterImageFromDataUri()
	{
		using var source = new Bitmap(2, 2, PixelFormat.Format32bppArgb);
		source.SetPixel(0, 0, Color.Red);
		source.SetPixel(1, 0, Color.Lime);
		source.SetPixel(0, 1, Color.Blue);
		source.SetPixel(1, 1, Color.Red);
		using var stream = new MemoryStream();
		source.Save(stream, ImageFormat.Png);
		string uri = "data:image/png;base64," + Convert.ToBase64String(stream.ToArray());
		using Bitmap b = RenderSvg($"<svg width='40' height='40'><image x='10' y='10' width='20' height='20' href='{uri}' image-rendering='optimizeSpeed'/></svg>", 40, 40);
		AssertPixel(b, 14, 14, Red);
		AssertPixel(b, 25, 14, Lime);
		AssertPixel(b, 14, 25, Blue);
		AssertClear(b, 5, 5);
	}

	[Fact]
	public void RasterImagePreserveAspectRatioMeet()
	{
		using var source = new Bitmap(2, 1, PixelFormat.Format32bppArgb);
		source.SetPixel(0, 0, Color.Red);
		source.SetPixel(1, 0, Color.Red);
		using var stream = new MemoryStream();
		source.Save(stream, ImageFormat.Png);
		string uri = "data:image/png;base64," + Convert.ToBase64String(stream.ToArray());
		using Bitmap b = RenderSvg($"<svg width='40' height='40'><image width='40' height='40' href='{uri}'/></svg>", 40, 40);
		AssertPixel(b, 20, 20, Red);
		AssertClear(b, 20, 5);
	}

	[Fact]
	public void SvgImageFromDataUriRendersNestedDocument()
	{
		const string Inner = "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 2 2'><rect width='1' height='2' fill='lime'/></svg>";
		string uri = "data:image/svg+xml;base64," + Convert.ToBase64String(global::System.Text.Encoding.UTF8.GetBytes(Inner));
		var services = new Svg.Rendering.SvgRenderServices
		{
			LayoutText = Services.LayoutText,
			GetFilterRegion = Services.GetFilterRegion,
			ApplyFilter = Services.ApplyFilter,
			LoadNestedDocument = (stream, options, _) =>
			{
				using var reader = new StreamReader(stream);
				return Load(reader.ReadToEnd(), options);
			},
		};
		using Bitmap b = RenderSvg($"<svg width='40' height='40'><image width='40' height='40' href='{uri}'/></svg>", 40, 40, services: services);
		AssertPixel(b, 10, 20, Lime);
		AssertClear(b, 30, 20);
	}

	[Fact]
	public void BrokenImageWarns()
	{
		(Bitmap b, SvgRenderResult result) = Render(Load("<svg width='10' height='10'><image width='10' height='10' href='missing.png'/></svg>"), 10, 10);
		b.Dispose();
		Assert.Contains(result.Warnings, w => w.Kind == SvgWarningKind.BrokenReference);
	}

	[Fact]
	public void TextRunsArePaintedLikeShapes()
	{
		using Bitmap b = RenderSvg("<svg width='60' height='20'><text x='5' y='15' fill='blue' stroke='red' stroke-width='2'>abc</text></svg>", 60, 20);
		AssertPixel(b, 15, 10, Blue);
		AssertPixel(b, 5, 10, Red);
		AssertClear(b, 45, 10);
	}

	[Fact]
	public void TextGradientUsesTextBoundingBox()
	{
		using Bitmap b = RenderSvg(
			"<svg width='60' height='20'><linearGradient id='g'><stop offset='0' stop-color='red'/><stop offset='1' stop-color='blue'/></linearGradient>" +
			"<text x='0' y='15' fill='url(#g)'>abcdef</text></svg>",
			60,
			20);
		Color left = b.GetPixel(1, 10), right = b.GetPixel(58, 10);
		Assert.True(left.R > 200, Describe(left));
		Assert.True(right.B > 200, Describe(right));
	}

	[Fact]
	public void TextInClipPath()
	{
		using Bitmap b = RenderSvg(
			"<svg width='60' height='20'><clipPath id='c'><text x='0' y='15'>ab</text></clipPath><rect width='60' height='20' fill='lime' clip-path='url(#c)'/></svg>",
			60,
			20);
		AssertPixel(b, 10, 10, Lime);
		AssertClear(b, 30, 10);
	}
}
