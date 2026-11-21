// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Geometry;
using System.Drawing.Svg.Styling;
using System.Numerics;
using Xunit;
using static System.Drawing.Svg.Tests.Geometry.GeometryTestHelpers;

namespace System.Drawing.Svg.Tests.Geometry;

public class ShapeBuilderTests
{
	// Viewport 200×100: percentages of "other" lengths use sqrt((200² + 100²) / 2) = 158.1139.
	private static readonly SvgLengthContext Context = new(200, 100, 16, 16);

	private static SvgElement Element(string name, params (string Name, string Value)[] attributes)
	{
		var model = new SvgDocumentModel(new SvgLoadOptions());
		var element = new SvgElement(name, SvgNames.SvgNamespace, model);
		foreach ((string n, string v) in attributes)
		{
			element.SetAttribute(n, v);
		}

		return element;
	}

	private static SvgPath? Build(string name, params (string Name, string Value)[] attributes)
		=> SvgShapeBuilder.Build(Element(name, attributes), Context);

	[Fact]
	public void PlainRect()
	{
		SvgPath path = Build("rect", ("x", "10"), ("y", "20"), ("width", "30"), ("height", "40"))!;
		Assert.Equal(
			new[] { SvgPathCommand.MoveTo, SvgPathCommand.LineTo, SvgPathCommand.LineTo, SvgPathCommand.LineTo, SvgPathCommand.Close },
			path.Commands);
		Assert.Equal(new[] { new Vector2(10, 20), new Vector2(40, 20), new Vector2(40, 60), new Vector2(10, 60) }, path.Points);
		Assert.Equal(new RectangleF(10, 20, 30, 40), path.GetBounds());
	}

	[Fact]
	public void RectUsesPercentagesOfTheRightAxis()
	{
		SvgPath path = Build("rect", ("x", "10%"), ("y", "10%"), ("width", "50%"), ("height", "50%"))!;
		Assert.Equal(new RectangleF(20, 10, 100, 50), path.GetBounds());
	}

	[Theory]
	[InlineData("0", "10")]
	[InlineData("10", "0")]
	[InlineData("-10", "10")]
	[InlineData("10", "-1")]
	[InlineData(null, "10")]
	[InlineData("auto", "10")]
	[InlineData("abc", "10")]
	public void DisabledOrInvalidRectGivesNull(string? width, string height)
	{
		var attributes = new List<(string, string)> { ("height", height) };
		if (width != null)
		{
			attributes.Add(("width", width));
		}

		Assert.Null(Build("rect", attributes.ToArray()));
	}

	[Fact]
	public void RoundedRectFollowsTheEquivalentPath()
	{
		SvgPath path = Build("rect", ("width", "100"), ("height", "50"), ("rx", "10"), ("ry", "5"))!;
		Assert.Equal(
			new[]
			{
				SvgPathCommand.MoveTo, SvgPathCommand.LineTo, SvgPathCommand.CubicTo, SvgPathCommand.LineTo, SvgPathCommand.CubicTo,
				SvgPathCommand.LineTo, SvgPathCommand.CubicTo, SvgPathCommand.LineTo, SvgPathCommand.CubicTo, SvgPathCommand.Close,
			},
			path.Commands);
		Assert.Equal(new Vector2(10, 0), path.Points[0]);
		Assert.Equal(new Vector2(90, 0), path.Points[1]);
		Assert.Equal(new Vector2(100, 5), path.Points[4]);
		Assert.Equal(new RectangleF(0, 0, 100, 50), path.GetBounds());

		// Each corner lies on the ellipse with radii (10, 5) centred inside the corner.
		foreach (Vector2 p in SampleCubics(path))
		{
			Vector2 center = new(p.X < 50 ? 10 : 90, p.Y < 25 ? 5 : 45);
			float u = (p.X - center.X) / 10, v = (p.Y - center.Y) / 5;
			Near(1f, MathF.Sqrt((u * u) + (v * v)), 2e-3f);
		}
	}

	private static (float Rx, float Ry) Radii(SvgPath path, float x = 0, float y = 0)
	{
		// The first point is (x + rx, y); the second corner's arc ends at (x + w, y + ry).
		return (path.Points[0].X - x, path.Points[4].Y - y);
	}

	[Theory]
	[InlineData("10", null, 10, 10)]
	[InlineData(null, "10", 10, 10)]
	[InlineData("10", "auto", 10, 10)]
	[InlineData("auto", "7", 7, 7)]
	[InlineData("-5", "8", 8, 8)]
	[InlineData("8", "-5", 8, 8)]
	[InlineData("150", null, 100, 50)]
	[InlineData("100", null, 100, 50)]
	[InlineData("150", "50", 100, 50)]
	[InlineData("100", "75", 100, 50)]
	[InlineData("10%", null, 20, 20)]
	public void RectRadiiAutoAndClamping(string? rx, string? ry, float expectedRx, float expectedRy)
	{
		// shapes-rect-04, -06 and -07: a missing radius copies the other, then both clamp to half the size.
		var attributes = new List<(string, string)> { ("width", "200"), ("height", "100") };
		if (rx != null)
		{
			attributes.Add(("rx", rx));
		}

		if (ry != null)
		{
			attributes.Add(("ry", ry));
		}

		SvgPath path = Build("rect", attributes.ToArray())!;
		(float actualRx, float actualRy) = Radii(path);
		Near(expectedRx, actualRx);
		Near(expectedRy, actualRy);
	}

	[Theory]
	[InlineData("0", "10")]
	[InlineData("10", "0")]
	[InlineData("auto", "auto")]
	[InlineData("-1", "-1")]
	public void RectWithoutRoundingIsPlain(string rx, string ry)
	{
		SvgPath path = Build("rect", ("width", "20"), ("height", "10"), ("rx", rx), ("ry", ry))!;
		Assert.Equal(5, path.Commands.Count);
	}

	[Fact]
	public void CircleIsFourQuarterArcs()
	{
		SvgPath path = Build("circle", ("cx", "50"), ("cy", "40"), ("r", "20"))!;
		Assert.Equal(6, path.Commands.Count);
		Assert.Equal(new Vector2(70, 40), path.Points[0]);
		Assert.Equal(new Vector2(50, 60), path.Points[3]);
		Assert.Equal(new RectangleF(30, 20, 40, 40), path.GetBounds());
		foreach (Vector2 p in SampleCubics(path))
		{
			Near(20f, Vector2.Distance(p, new Vector2(50, 40)), 0.01f);
		}

		Assert.True(Math.Abs(path.GetLength() - (2 * Math.PI * 20)) / (2 * Math.PI * 20) < 0.001);
	}

	[Fact]
	public void CircleRadiusPercentageUsesTheDiagonal()
	{
		SvgPath path = Build("circle", ("r", "10%"))!;
		Near(15.81139f, path.Points[0].X, 1e-3f);
	}

	[Theory]
	[InlineData("0")]
	[InlineData("-5")]
	[InlineData(null)]
	[InlineData("x")]
	public void DisabledCircleGivesNull(string? r)
	{
		Assert.Null(r == null ? Build("circle", ("cx", "5")) : Build("circle", ("r", r)));
	}

	[Theory]
	[InlineData("30", "20", 30, 20)]
	[InlineData("auto", "20", 20, 20)]
	[InlineData(null, "20", 20, 20)]
	[InlineData("30", "auto", 30, 30)]
	[InlineData("30", null, 30, 30)]
	[InlineData("10%", "10%", 20, 10)]
	public void EllipseRadiiIncludingAuto(string? rx, string? ry, float expectedRx, float expectedRy)
	{
		var attributes = new List<(string, string)> { ("cx", "100"), ("cy", "50") };
		if (rx != null)
		{
			attributes.Add(("rx", rx));
		}

		if (ry != null)
		{
			attributes.Add(("ry", ry));
		}

		SvgPath path = Build("ellipse", attributes.ToArray())!;
		Assert.Equal(new RectangleF(100 - expectedRx, 50 - expectedRy, 2 * expectedRx, 2 * expectedRy), path.GetBounds());
	}

	[Theory]
	[InlineData(null, null)]
	[InlineData("auto", "auto")]
	[InlineData("0", "10")]
	[InlineData("10", "0")]
	[InlineData("-10", "10")]
	[InlineData("10", "-10")]
	public void DisabledEllipseGivesNull(string? rx, string? ry)
	{
		var attributes = new List<(string, string)>();
		if (rx != null)
		{
			attributes.Add(("rx", rx));
		}

		if (ry != null)
		{
			attributes.Add(("ry", ry));
		}

		Assert.Null(Build("ellipse", attributes.ToArray()));
	}

	[Fact]
	public void LineAndDefaults()
	{
		SvgPath path = Build("line", ("x1", "10"), ("y1", "20"), ("x2", "50%"), ("y2", "50%"))!;
		Assert.Equal(new[] { new Vector2(10, 20), new Vector2(100, 50) }, path.Points);

		// A line without attributes is a zero-length line at the origin (it still renders caps).
		path = Build("line")!;
		Assert.Equal(new[] { SvgPathCommand.MoveTo, SvgPathCommand.LineTo }, path.Commands);
	}

	[Fact]
	public void PolylineAndPolygon()
	{
		SvgPath polyline = Build("polyline", ("points", "0,0 10,0 10,10 5"))!;
		Assert.Equal(new[] { SvgPathCommand.MoveTo, SvgPathCommand.LineTo, SvgPathCommand.LineTo }, polyline.Commands);

		SvgPath polygon = Build("polygon", ("points", "0 0 10 0 10 10"))!;
		Assert.Equal(new[] { SvgPathCommand.MoveTo, SvgPathCommand.LineTo, SvgPathCommand.LineTo, SvgPathCommand.Close }, polygon.Commands);

		// SVG 2: for polygons the last vertex is the first one again.
		Assert.Equal(4, polygon.GetVertices().Count);

		Assert.Null(Build("polygon", ("points", "")));
		Assert.Null(Build("polyline"));
	}

	[Fact]
	public void PathElement()
	{
		SvgPath path = Build("path", ("d", "M 0 0 L 10 10 oops"))!;
		Assert.Equal(2, path.Commands.Count);
		Assert.Null(Build("path", ("d", "")));
		Assert.Null(Build("path"));
		Assert.Null(Build("path", ("d", "L 10 10")));
	}

	[Fact]
	public void CssGeometryPropertiesWinOverAttributes()
	{
		SvgElement rect = Element("rect", ("width", "10"), ("height", "10"));
		rect.Specified["width"] = "20";
		Assert.Equal(new RectangleF(0, 0, 20, 10), SvgShapeBuilder.Build(rect, Context)!.GetBounds());

		SvgElement path = Element("path");
		path.Specified["d"] = "path('M 0 0 L 5 5')";
		Assert.Equal(2, SvgShapeBuilder.Build(path, Context)!.Commands.Count);
	}

	[Fact]
	public void NonShapesGiveNull()
	{
		Assert.Null(Build("g"));
		Assert.Null(Build("text", ("x", "1")));
		var model = new SvgDocumentModel(new SvgLoadOptions());
		var foreign = new SvgElement("rect", "http://example.com/ns", model);
		foreign.SetAttribute("width", "10");
		foreign.SetAttribute("height", "10");
		Assert.Null(SvgShapeBuilder.Build(foreign, Context));
	}

	[Theory]
	[InlineData(null, 1f)]
	[InlineData("50", 2f)]
	[InlineData("200", 0.5f)]
	[InlineData(" 100 ", 1f)]
	[InlineData("-1", 1f)]
	[InlineData("abc", 1f)]
	[InlineData("0", float.PositiveInfinity)]
	public void PathLengthScale(string? pathLength, float expected)
	{
		SvgElement line = pathLength == null
			? Element("line", ("x2", "100"))
			: Element("line", ("x2", "100"), ("pathLength", pathLength));
		SvgPath path = SvgShapeBuilder.Build(line, Context)!;
		Assert.Equal(expected, SvgShapeBuilder.GetPathLengthScale(line, path));
	}
}
