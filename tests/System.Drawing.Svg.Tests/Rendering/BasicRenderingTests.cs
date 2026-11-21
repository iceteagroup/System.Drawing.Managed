// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Rendering;
using Xunit;
using static System.Drawing.Svg.Tests.Rendering.RenderTestHelpers;

namespace System.Drawing.Svg.Tests.Rendering;

public class BasicRenderingTests
{
	private static readonly Color Red = Rgb(255, 0, 0);
	private static readonly Color Blue = Rgb(0, 0, 255);
	private static readonly Color Lime = Rgb(0, 255, 0);

	[Fact]
	public void FillsRectangle()
	{
		using Bitmap b = RenderSvg("<svg width='20' height='20'><rect x='5' y='5' width='10' height='10' fill='red'/></svg>", 20, 20);
		AssertPixel(b, 10, 10, Red);
		AssertPixel(b, 5, 5, Red);
		AssertClear(b, 4, 10);
		AssertClear(b, 15, 10);
	}

	[Fact]
	public void DefaultFillIsBlackAndNoStroke()
	{
		using Bitmap b = RenderSvg("<svg width='20' height='20'><rect x='5' y='5' width='10' height='10'/></svg>", 20, 20);
		AssertPixel(b, 10, 10, Rgb(0, 0, 0));
		AssertClear(b, 4, 4);
	}

	[Fact]
	public void FillRuleEvenOddMakesHole()
	{
		const string Path = "M2,2 H18 V18 H2 Z M6,6 H14 V14 H6 Z";
		using Bitmap nonzero = RenderSvg($"<svg width='20' height='20'><path d='{Path}' fill='blue'/></svg>", 20, 20);
		using Bitmap evenodd = RenderSvg($"<svg width='20' height='20'><path d='{Path}' fill='blue' fill-rule='evenodd'/></svg>", 20, 20);
		AssertPixel(nonzero, 10, 10, Blue);
		AssertClear(evenodd, 10, 10);
		AssertPixel(evenodd, 3, 10, Blue);
	}

	[Fact]
	public void FillOpacityBlends()
	{
		using Bitmap b = RenderSvg("<svg width='20' height='20'><rect width='20' height='20' fill='red' fill-opacity='0.5'/></svg>", 20, 20);
		Color c = b.GetPixel(10, 10);
		Assert.InRange(c.A, 125, 130);
		Assert.Equal(255, c.R);
	}

	[Fact]
	public void StrokeIsCenteredOnGeometry()
	{
		using Bitmap b = RenderSvg("<svg width='40' height='40'><rect x='10' y='10' width='20' height='20' fill='none' stroke='lime' stroke-width='4'/></svg>", 40, 40);
		AssertPixel(b, 9, 20, Lime);
		AssertPixel(b, 11, 20, Lime);
		AssertClear(b, 7, 20);
		AssertClear(b, 20, 20);
	}

	[Fact]
	public void SquareCapsExtendLine()
	{
		using Bitmap butt = RenderSvg("<svg width='40' height='20'><line x1='10' y1='10' x2='30' y2='10' stroke='red' stroke-width='6'/></svg>", 40, 20);
		using Bitmap square = RenderSvg("<svg width='40' height='20'><line x1='10' y1='10' x2='30' y2='10' stroke='red' stroke-width='6' stroke-linecap='square'/></svg>", 40, 20);
		AssertClear(butt, 8, 10);
		AssertPixel(square, 8, 10, Red);
		AssertPixel(square, 31, 10, Red);
		AssertClear(square, 34, 10);
	}

	[Fact]
	public void DashArrayLeavesGaps()
	{
		// 4 on, 4 off from x=0; odd-length list "4" repeats to "4 4".
		using Bitmap b = RenderSvg("<svg width='40' height='10'><line x1='0' y1='5' x2='40' y2='5' stroke='blue' stroke-width='2' stroke-dasharray='4'/></svg>", 40, 10);
		AssertPixel(b, 2, 5, Blue);
		AssertClear(b, 6, 5);
		AssertPixel(b, 10, 5, Blue);
	}

	[Fact]
	public void DashOffsetShiftsPattern()
	{
		using Bitmap b = RenderSvg("<svg width='40' height='10'><line x1='0' y1='5' x2='40' y2='5' stroke='blue' stroke-width='2' stroke-dasharray='4 4' stroke-dashoffset='4'/></svg>", 40, 10);
		AssertClear(b, 2, 5);
		AssertPixel(b, 6, 5, Blue);
	}

	[Fact]
	public void PathLengthScalesDashes()
	{
		// Actual length 40, pathLength 4: dash "1 1" becomes 10 on / 10 off.
		using Bitmap b = RenderSvg("<svg width='40' height='10'><path d='M0,5 H40' pathLength='4' stroke='blue' stroke-width='2' stroke-dasharray='1 1'/></svg>", 40, 10);
		AssertPixel(b, 5, 5, Blue);
		AssertClear(b, 15, 5);
		AssertPixel(b, 25, 5, Blue);
	}

	[Fact]
	public void ZeroLengthSubpathWithRoundCapDrawsDot()
	{
		using Bitmap round = RenderSvg("<svg width='20' height='20'><path d='M10,10 L10,10' stroke='red' stroke-width='8' stroke-linecap='round'/></svg>", 20, 20);
		using Bitmap butt = RenderSvg("<svg width='20' height='20'><path d='M10,10 L10,10' stroke='red' stroke-width='8'/></svg>", 20, 20);
		AssertPixel(round, 10, 10, Red);
		AssertPixel(round, 7, 10, Red);
		AssertClear(round, 15, 10);
		AssertClear(butt, 10, 10);
	}

	[Fact]
	public void ZeroLengthSubpathWithSquareCapDrawsSquare()
	{
		using Bitmap b = RenderSvg("<svg width='20' height='20'><path d='M10,10 z' stroke='red' stroke-width='8' stroke-linecap='square'/></svg>", 20, 20);
		AssertPixel(b, 7, 7, Red);
		AssertPixel(b, 12, 12, Red);
		AssertClear(b, 15, 15);
	}

	[Fact]
	public void PaintOrderStrokeFirst()
	{
		const string Rect = "<rect x='5' y='5' width='10' height='10' fill='red' stroke='blue' stroke-width='6' {0}/>";
		using Bitmap normal = RenderSvg("<svg width='20' height='20'>" + string.Format(Rect, "") + "</svg>", 20, 20);
		using Bitmap strokeFirst = RenderSvg("<svg width='20' height='20'>" + string.Format(Rect, "paint-order='stroke'") + "</svg>", 20, 20);
		AssertPixel(normal, 6, 10, Blue);
		AssertPixel(strokeFirst, 6, 10, Red);
		AssertPixel(strokeFirst, 3, 10, Blue);
	}

	[Fact]
	public void NonScalingStrokeKeepsDeviceWidth()
	{
		using Bitmap b = RenderSvg("<svg width='40' height='40'><g transform='scale(4)'><line x1='0' y1='5' x2='10' y2='5' stroke='red' stroke-width='1' vector-effect='non-scaling-stroke'/></g></svg>", 40, 40);
		AssertPixel(b, 20, 20, Red);
		AssertClear(b, 20, 22);
		AssertClear(b, 20, 18);
	}

	[Fact]
	public void TransformsCompose()
	{
		using Bitmap b = RenderSvg("<svg width='40' height='40'><g transform='translate(20,0)'><rect transform='scale(2)' width='5' height='5' fill='red'/></g></svg>", 40, 40);
		AssertPixel(b, 21, 1, Red);
		AssertPixel(b, 29, 9, Red);
		AssertClear(b, 31, 5);
		AssertClear(b, 18, 5);
	}

	[Fact]
	public void RotationRendersAroundOrigin()
	{
		using Bitmap b = RenderSvg("<svg width='40' height='40'><rect x='0' y='0' width='10' height='4' fill='red' transform='rotate(90 20 20)'/></svg>", 40, 40);

		// (0..10, 0..4) rotated 90° about (20,20) → x in (36..40), y in (0..10).
		AssertPixel(b, 38, 5, Red);
		AssertClear(b, 5, 2);
	}

	[Fact]
	public void TransformOriginAppliesToTransform()
	{
		using Bitmap b = RenderSvg("<svg width='40' height='40'><rect x='10' y='10' width='10' height='10' fill='red' transform='scale(2)' style='transform-origin: 10px 10px'/></svg>", 40, 40);
		AssertPixel(b, 11, 11, Red);
		AssertPixel(b, 28, 28, Red);
		AssertClear(b, 9, 9);
	}

	[Fact]
	public void DisplayNoneHidesSubtreeButVisibilityCanBeOverridden()
	{
		using Bitmap b = RenderSvg(
			"<svg width='30' height='10'>" +
			"<g display='none'><rect width='10' height='10' fill='red'/></g>" +
			"<g visibility='hidden'><rect x='10' width='10' height='10' fill='red'/><rect x='20' width='10' height='10' fill='lime' visibility='visible'/></g>" +
			"</svg>",
			30,
			10);
		AssertClear(b, 5, 5);
		AssertClear(b, 15, 5);
		AssertPixel(b, 25, 5, Lime);
	}

	[Fact]
	public void NonRenderingElementsAreSkipped()
	{
		using Bitmap b = RenderSvg(
			"<svg width='10' height='10'><defs><rect width='10' height='10' fill='red'/></defs><title>x</title><foo width='10' height='10'/></svg>",
			10,
			10);
		AssertClear(b, 5, 5);
	}

	[Fact]
	public void ShapeRenderingCrispEdgesDisablesAntialiasing()
	{
		using Bitmap b = RenderSvg("<svg width='20' height='20'><rect x='2.5' y='2.5' width='10' height='10' fill='red' shape-rendering='crispEdges'/></svg>", 20, 20);
		Color edge = b.GetPixel(2, 6);
		Assert.True(edge.A == 0 || edge.A == 255, "aliased edge expected, got " + Describe(edge));
	}

	[Fact]
	public void GraphicsStateIsRestored()
	{
		SvgDocumentModel model = Load("<svg width='10' height='10'><rect width='10' height='10' fill='red' opacity='0.5'/></svg>");
		using var bitmap = new Bitmap(20, 20);
		using Graphics g = Graphics.FromImage(bitmap);
		using var m = new Matrix(1, 0, 0, 1, 5, 5);
		g.Transform = m;
		g.SmoothingMode = SmoothingMode.None;
		g.SetClip(new Rectangle(0, 0, 12, 12));
		SvgRenderer.Render(model, g, new RectangleF(0, 0, 10, 10), new SvgRenderOptions(), Services);
		using Matrix after = g.Transform;
		Assert.Equal(new float[] { 1, 0, 0, 1, 5, 5 }, after.Elements);
		Assert.Equal(SmoothingMode.None, g.SmoothingMode);

		// The caller's transform and clip were honoured: drawn at (5,5), clipped at 12 (world) = 17 device.
		AssertPixel(bitmap, 6, 6, Color.FromArgb(128, 255, 0, 0), 3);
		AssertClear(bitmap, 18, 18);
		AssertClear(bitmap, 4, 4);
	}

	[Fact]
	public void EmptyDocumentRendersNothing()
	{
		var model = new SvgDocumentModel(new SvgLoadOptions());
		(Bitmap b, SvgRenderResult result) = Render(model, 5, 5);
		using (b)
		{
			Assert.Empty(result.Warnings);
			AssertClear(b, 2, 2);
		}
	}

	[Fact]
	public void ConcurrentRendersProduceIdenticalResults()
	{
		SvgDocumentModel model = Load(
			"<svg width='40' height='40'><defs><linearGradient id='g'><stop offset='0' stop-color='red'/><stop offset='1' stop-color='blue'/></linearGradient></defs>" +
			"<g opacity='0.7'><circle cx='20' cy='20' r='15' fill='url(#g)' stroke='lime' stroke-width='3'/></g></svg>");
		Bitmap[] results = new Bitmap[6];
		global::System.Threading.Tasks.Parallel.For(0, results.Length, i => results[i] = Render(model, 40, 40).Bitmap);
		for (int i = 1; i < results.Length; i++)
		{
			for (int y = 0; y < 40; y += 3)
			{
				for (int x = 0; x < 40; x += 3)
				{
					Assert.Equal(results[0].GetPixel(x, y), results[i].GetPixel(x, y));
				}
			}
		}

		foreach (Bitmap b in results)
		{
			b.Dispose();
		}
	}
}
