// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Geometry;
using System.Numerics;
using System.Drawing.Svg.Rendering;
using System.Drawing.Svg.Styling;
using Xunit;
using static System.Drawing.Svg.Tests.Rendering.RenderTestHelpers;

namespace System.Drawing.Svg.Tests.Rendering;

/// <summary>Painting regressions found by the W3C triage: curve flattening, dash caps, mask and clip details.</summary>
public class PaintingTests
{
	private static readonly Color Blue = Rgb(0, 0, 255);
	private static readonly Color Red = Rgb(255, 0, 0);

	[Fact]
	public void MagnifiedCircleStaysRound()
	{
		// r = 0.2 user units drawn 200× larger: a 40 px circle, not the 4-point polygon of a path-space flattening.
		using Bitmap b = RenderSvg("<svg width='100' height='100'><g transform='scale(200)'><circle cx='0.25' cy='0.25' r='0.2' fill='blue'/></g></svg>", 100, 100);

		// 37 px from the centre at 45°: inside the circle, outside the inscribed square.
		AssertPixel(b, 76, 76, Blue);
		AssertPixel(b, 23, 23, Blue);
		AssertClear(b, 80, 80);
	}

	[Fact]
	public void MagnifiedStrokedCircleStaysRound()
	{
		using Bitmap b = RenderSvg("<svg width='100' height='100'><g transform='scale(200)'><circle cx='0.25' cy='0.25' r='0.18' fill='none' stroke='red' stroke-width='0.02'/></g></svg>", 100, 100);

		// The ring at 45°: radius 36 px → (75.5, 75.5).
		AssertPixel(b, 75, 75, Red);
		AssertClear(b, 64, 64);
	}

	[Fact]
	public void MagnifiedClipPathCircleStaysRound()
	{
		const string Svg = "<svg width='100' height='100'><defs><clipPath id='c' clipPathUnits='objectBoundingBox'><circle cx='0.5' cy='0.5' r='0.4'/></clipPath></defs>"
			+ "<rect width='100' height='100' fill='blue' clip-path='url(#c)'/></svg>";
		using Bitmap b = RenderSvg(Svg, 100, 100);
		AssertPixel(b, 76, 76, Blue);
		AssertClear(b, 82, 82);
	}

	[Theory]
	[InlineData("auto", true)]
	[InlineData("visible", true)]
	[InlineData("hidden", false)]
	[InlineData("scroll", false)]
	public void MarkerOverflowAutoIsVisible(string overflow, bool visible)
	{
		// The marker content extends to x = 8 but markerWidth is 4.
		using Bitmap b = RenderSvg(
			$"<svg width='40' height='20'><marker id='m' markerWidth='4' markerHeight='4' overflow='{overflow}' markerUnits='userSpaceOnUse'><rect width='8' height='4' fill='red'/></marker>"
			+ "<line x1='10' y1='10' x2='20' y2='10' stroke='none' marker-end='url(#m)'/></svg>",
			40,
			20);
		AssertPixel(b, 22, 12, Red);
		if (visible)
		{
			AssertPixel(b, 26, 12, Red);
		}
		else
		{
			AssertClear(b, 26, 12);
		}
	}

	[Fact]
	public void SquareCapsExtendEveryDash()
	{
		// Dashes 10 on / 10 off from x = 10, width 4: each dash grows by 2 at both ends ([8, 22], [28, 42]).
		// Interior pixels only: SDM strokes land half a pixel right of the geometry.
		using Bitmap b = RenderSvg("<svg width='60' height='20'><line x1='10' y1='10' x2='50' y2='10' stroke='blue' stroke-width='4' stroke-dasharray='10 10' stroke-linecap='square'/></svg>", 60, 20);
		AssertPixel(b, 9, 10, Blue);
		AssertPixel(b, 21, 10, Blue);
		AssertClear(b, 25, 10);
		AssertPixel(b, 29, 10, Blue);
		AssertPixel(b, 41, 10, Blue);
		AssertClear(b, 45, 10);
		AssertClear(b, 10, 13);
	}

	[Fact]
	public void SquareCapsOnZeroLengthDashesDrawSquares()
	{
		using Bitmap b = RenderSvg("<svg width='60' height='20'><line x1='10' y1='10' x2='50' y2='10' stroke='blue' stroke-width='6' stroke-dasharray='0 20' stroke-linecap='square'/></svg>", 60, 20);
		AssertPixel(b, 10, 10, Blue);
		AssertPixel(b, 8, 8, Blue);
		AssertPixel(b, 30, 12, Blue);
		AssertClear(b, 20, 10);
		AssertClear(b, 14, 10);
	}

	[Fact]
	public void SplitDashesRestartsOnEachSubpathAndJoinsThroughTheStart()
	{
		// A closed 40×40 square (perimeter 160) with 30 on / 10 off, offset 15: the first dash is 15 long and the
		// last one runs through the start point, so they form a single piece.
		var path = new SvgPath();
		path.MoveTo(new Vector2(0, 0));
		path.LineTo(new Vector2(40, 0));
		path.LineTo(new Vector2(40, 40));
		path.LineTo(new Vector2(0, 40));
		path.Close();

		SvgPath dashed = ShapePainter.SplitDashes(path, [30f, 10f], 15f, 1f);
		int pieces = 0;
		foreach (SvgPathCommand c in dashed.Commands)
		{
			pieces += c == SvgPathCommand.MoveTo ? 1 : 0;
		}

		// Pieces: [15, 45], [55, 85], [95, 125], [135, 160] + [0, 15] joined.
		Assert.Equal(4, pieces);
		Assert.DoesNotContain(SvgPathCommand.Close, dashed.Commands);

		// A second subpath starts the pattern again.
		path.MoveTo(new Vector2(0, 100));
		path.LineTo(new Vector2(20, 100));
		SvgPath twice = ShapePainter.SplitDashes(path, [30f, 10f], 15f, 1f);
		Assert.Equal(new Vector2(15, 100), twice.Points[twice.Points.Count - 1]);
	}

	[Fact]
	public void SplitDashesKeepsAGaplessClosedSubpathClosed()
	{
		var path = new SvgPath();
		path.MoveTo(new Vector2(0, 0));
		path.LineTo(new Vector2(10, 0));
		path.LineTo(new Vector2(10, 10));
		path.Close();

		SvgPath dashed = ShapePainter.SplitDashes(path, [100f, 10f], 0f, 1f);
		Assert.Equal(SvgPathCommand.Close, dashed.Commands[dashed.Commands.Count - 1]);
		Assert.Equal(3, dashed.Points.Count);
	}

	[Theory]
	[InlineData("Canvas", 255, 255, 255)]
	[InlineData("CanvasText", 0, 0, 0)]
	[InlineData("buttonface", 240, 240, 240)]
	[InlineData("ThreeDFace", 240, 240, 240)]
	[InlineData("WINDOWTEXT", 0, 0, 0)]
	[InlineData("AppWorkspace", 255, 255, 255)]
	[InlineData("WindowFrame", 118, 118, 118)]
	public void SystemColorsAreValidColors(string name, int r, int g, int b)
	{
		Assert.True(SvgValueParser.TryParseColor(name, out Color color));
		Assert.Equal(Rgb(r, g, b).ToArgb(), color.ToArgb());

		// A valid fill: no warning, and the shape is painted with it rather than the inherited black.
		using Bitmap bitmap = RenderSvg($"<svg width='10' height='10'><rect width='10' height='10' fill='{name}'/></svg>", 10, 10);
		AssertPixel(bitmap, 5, 5, Rgb(r, g, b));
	}

	[Fact]
	public void UnknownColorNamesStayInvalid()
	{
		Assert.False(SvgValueParser.TryParseColor("ButtonFaces", out _));
		Assert.False(SvgValueParser.TryParseColor("Canvas2", out _));
	}

	[Fact]
	public void FlattenForDeviceKeepsPathWhenNotMagnified()
	{
		var path = new SvgPath();
		path.MoveTo(new Vector2(0, 0));
		path.CubicTo(new Vector2(0, 10), new Vector2(10, 10), new Vector2(10, 0));
		Assert.Same(path, ShapePainter.FlattenForDevice(path, Matrix3x2.Identity));
		Assert.Same(path, ShapePainter.FlattenForDevice(path, Matrix3x2.CreateScale(0.5f)));
	}

	[Fact]
	public void FlattenForDeviceKeepsPathWithoutCurves()
	{
		var path = new SvgPath();
		path.MoveTo(new Vector2(0, 0));
		path.LineTo(new Vector2(1, 1));
		Assert.Same(path, ShapePainter.FlattenForDevice(path, Matrix3x2.CreateScale(100f)));
	}

	[Fact]
	public void FlattenForDeviceFollowsTheCurve()
	{
		var path = new SvgPath();
		path.MoveTo(new Vector2(0, 0));
		path.CubicTo(new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
		path.Close();

		SvgPath flat = ShapePainter.FlattenForDevice(path, Matrix3x2.CreateScale(100f));
		Assert.DoesNotContain(SvgPathCommand.CubicTo, flat.Commands);
		Assert.Equal(SvgPathCommand.Close, flat.Commands[flat.Commands.Count - 1]);
		Assert.True(flat.Points.Count > 8);
		Assert.Equal(new Vector2(1, 0), flat.Points[flat.Points.Count - 1]);

		// The curve peaks at y = 0.75 for x = 0.5; the polyline must come within the device tolerance.
		float peak = 0f;
		foreach (Vector2 p in flat.Points)
		{
			peak = Math.Max(peak, p.Y);
		}

		Assert.InRange(peak, 0.75f - 0.005f, 0.75f);
	}
}
