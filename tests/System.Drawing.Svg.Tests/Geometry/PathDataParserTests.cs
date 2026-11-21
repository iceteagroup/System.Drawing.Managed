// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Geometry;
using System.Numerics;
using Xunit;
using static System.Drawing.Svg.Tests.Geometry.GeometryTestHelpers;

namespace System.Drawing.Svg.Tests.Geometry;

public class PathDataParserTests
{
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   \t\r\n ")]
	public void EmptyDataGivesEmptyPathWithoutError(string? data)
	{
		SvgPath path = SvgGeometryParser.ParsePathData(data, out string? error);
		Assert.True(path.IsEmpty);
		Assert.Null(error);
	}

	[Fact]
	public void AbsoluteAndRelativeLines()
	{
		SvgPath path = Parse("M 10 20 L 30 40 l 5 5 H 100 h -10 V 0 v 7 Z");
		Assert.Equal(
			new[] { SvgPathCommand.MoveTo, SvgPathCommand.LineTo, SvgPathCommand.LineTo, SvgPathCommand.LineTo, SvgPathCommand.LineTo, SvgPathCommand.LineTo, SvgPathCommand.LineTo, SvgPathCommand.Close },
			path.Commands);
		Assert.Equal(
			new[] { new Vector2(10, 20), new Vector2(30, 40), new Vector2(35, 45), new Vector2(100, 45), new Vector2(90, 45), new Vector2(90, 0), new Vector2(90, 7) },
			path.Points);
	}

	[Theory]
	[InlineData("M1.5.5", 1.5f, 0.5f)]
	[InlineData("M10-20", 10f, -20f)]
	[InlineData("M1e2-1e-1", 100f, -0.1f)]
	[InlineData("M+1.,-.5", 1f, -0.5f)]
	[InlineData("M 0.5E+1 1E1", 5f, 10f)]
	[InlineData("M10,20", 10f, 20f)]
	[InlineData("M\t10 ,\n20", 10f, 20f)]
	[InlineData("m 3 4", 3f, 4f)]
	public void CompactNumberForms(string data, float x, float y)
	{
		SvgPath path = Parse(data);
		Assert.Equal(new[] { SvgPathCommand.MoveTo }, path.Commands);
		Near(new Vector2(x, y), path.Points[0], 1e-6f);
	}

	[Fact]
	public void ImplicitLinetoAfterMoveto()
	{
		SvgPath path = Parse("M 0 0 10 10 20 0");
		Assert.Equal(new[] { SvgPathCommand.MoveTo, SvgPathCommand.LineTo, SvgPathCommand.LineTo }, path.Commands);

		path = Parse("m 1 1 2 2 3 3");
		Assert.Equal(new[] { new Vector2(1, 1), new Vector2(3, 3), new Vector2(6, 6) }, path.Points);
	}

	[Fact]
	public void ImplicitRepeatsOfHorizontalAndVertical()
	{
		// paths-data-13: H/V with several coordinates.
		SvgPath path = Parse(" M 240.00000 56.00000 H 270.00000 300.00000 320.00000 400.00000 ");
		Assert.Equal(5, path.Commands.Count);
		Assert.Equal(new Vector2(400, 56), path.Points[4]);

		path = Parse(" M 240.00000 156.00000 V 180.00000 200.00000 260.00000 300.00000 ");
		Assert.Equal(new Vector2(240, 300), path.Points[4]);
	}

	[Fact]
	public void SmoothCubicReflectsPreviousControlPoint()
	{
		// paths-data-12.
		SvgPath path = Parse("M 100 100 C 100 20 200 20 200 100 S 300 180 300 100");
		Assert.Equal(new Vector2(200, 180), path.Points[4]);
		Assert.Equal(new Vector2(300, 180), path.Points[5]);
		Assert.Equal(new Vector2(300, 100), path.Points[6]);
	}

	[Fact]
	public void SmoothCubicWithoutPreviousCubicUsesCurrentPoint()
	{
		SvgPath path = Parse("M 100 250 S 200 200 200 250 300 300 300 250");
		Assert.Equal(new Vector2(100, 250), path.Points[1]);

		// The implicit repeat reflects the first S's second control point.
		Assert.Equal(new Vector2(200, 300), path.Points[4]);
	}

	[Fact]
	public void QuadraticIsElevatedExactly()
	{
		SvgPath path = Parse("M 0 0 Q 30 60 90 0");
		Assert.Equal(SvgPathCommand.CubicTo, path.Commands[1]);
		Near(new Vector2(20, 40), path.Points[1]);
		Near(new Vector2(50, 40), path.Points[2]);
		Near(new Vector2(90, 0), path.Points[3]);

		// The cubic matches the quadratic B(t) = (1-t)²P0 + 2t(1-t)C + t²P everywhere.
		foreach (double t in new[] { 0.1, 0.33, 0.5, 0.8 })
		{
			double u = 1 - t;
			var quad = new Vector2((float)((2 * u * t * 30) + (t * t * 90)), (float)(2 * u * t * 60));
			var cubic = new Vector2(
				(float)((3 * u * u * t * path.Points[1].X) + (3 * u * t * t * path.Points[2].X) + (t * t * t * 90)),
				(float)((3 * u * u * t * path.Points[1].Y) + (3 * u * t * t * path.Points[2].Y)));
			Near(quad, cubic, 1e-3f);
		}
	}

	[Fact]
	public void SmoothQuadraticReflectsControlPoint()
	{
		// paths-data-15: "Q 50 10 80 20 110 30 140 20" vs T chains.
		SvgPath path = Parse("M 20 20 Q 50 10 80 20 T 140 20");
		SvgPath expected = Parse("M 20 20 Q 50 10 80 20 Q 110 30 140 20");
		SamePath(expected, path);

		// T without a previous quadratic: the control point is the current point (a straight line).
		path = Parse("M 20 50 T 50 50");
		SamePath(Parse("M 20 50 Q 20 50 50 50"), path);
	}

	[Fact]
	public void ClosePathResetsCurrentPointAndStartsImplicitSubpath()
	{
		SvgPath path = Parse("M 10 10 L 20 10 Z L 30 30");
		Assert.Equal(
			new[] { SvgPathCommand.MoveTo, SvgPathCommand.LineTo, SvgPathCommand.Close, SvgPathCommand.MoveTo, SvgPathCommand.LineTo },
			path.Commands);
		Assert.Equal(new Vector2(10, 10), path.Points[2]);

		path = Parse("M 10 10 L 20 10 z m 5 5");
		Assert.Equal(new Vector2(15, 15), path.Points[2]);
	}

	[Fact]
	public void RelativeCommandsAfterCloseUseSubpathStart()
	{
		SvgPath path = Parse("M 10 10 h 10 z l 5 0");
		Assert.Equal(new Vector2(15, 10), path.Points[3]);
	}

	[Theory]
	[InlineData("M120,120 h25 a25,25 0 1,0 -25,25 z", "M120,120 h25 a25,25 0 10 -25,25z")]
	[InlineData("M200,120 h-25 a25,25 0 1,1 25,25 z", "M200,120 h-25 a25,25 0 1125,25 z")]
	[InlineData("M120,200 h25 a25,25 0 1,1 -25,-25 z", "M120,200 h25 a25,25 0 1 1-25,-25 z")]
	public void ArcFlagsWithoutSeparators(string reference, string compact)
	{
		// paths-data-20.
		SamePath(Parse(reference), Parse(compact));
	}

	[Theory]
	[InlineData("M280,120 h25 a25,25 0 6 0 -25,25 z")]
	[InlineData("M360,120 h-25 a25,25 0 1 -1 25,25 z")]
	[InlineData("M200,200 h-25 a25,2501 025,-25 z")]
	[InlineData("M280,200 h25 a25 25 0 1 7 -25 -25 z")]
	[InlineData("M360,200 h-25 a25,25 0 -1 0 25,-25 z")]
	public void InvalidArcFlagsStopBeforeTheArc(string data)
	{
		// paths-data-20: the red paths must render only up to the error (no fill area).
		SvgPath path = SvgGeometryParser.ParsePathData(data, out string? error);
		Assert.NotNull(error);
		Assert.Equal(new[] { SvgPathCommand.MoveTo, SvgPathCommand.LineTo }, path.Commands);
	}

	[Theory]
	[InlineData("M 20 100 H 40#90", "M 20 100 H 40")]
	[InlineData("M 20 160 H 40#90", "M 20 160 H 40")]
	public void UnknownCharacterRendersUpToTheError(string data, string expected)
	{
		// paths-data-18.
		SvgPath path = SvgGeometryParser.ParsePathData(data, out string? error);
		Assert.NotNull(error);
		SamePath(Parse(expected), path);
	}

	[Theory]
	[InlineData("M 20 120 H 40.5 0.6", "M 20 120 H 40.5.6")]
	[InlineData("M 20 140 h 10 -20", "M 20 140 h 10-20")]
	[InlineData("M 20 80 H 40", "M 20,80 H 40")]
	public void EquivalentSpellings(string a, string b)
	{
		// paths-data-18.
		SamePath(Parse(a), Parse(b));
	}

	[Theory]
	[InlineData("M20 20 H40 H60", "M20 20 H40 60")]
	[InlineData("M20 40 h20 h20", "M20 40 h20 20")]
	[InlineData("M120 20 V40 V60", "M120 20 V40 60")]
	[InlineData("M140 20 v20 v20", "M140 20 v20 20")]
	[InlineData("M220 20 L 240 20 L260 20", "M220 20 L 240 20 260 20 ")]
	[InlineData("M220 40 l 20 0 l 20 0", "M220 40 l 20 0 20 0")]
	[InlineData("M50 150 C50 50 200 50 200 150 C200 50 350 50 350 150", "M50 150 C50 50 200 50 200 150 200 50 350 50 350 150")]
	[InlineData("M50, 200 c0,-100 150,-100 150,0 c0,-100 150,-100 150,0", "M50, 200 c0,-100 150,-100 150,0 0,-100 150,-100 150,0")]
	[InlineData("M50 250 S125 200 200 250 S275, 200 350 250", "M50 250 S125 200 200 250 275, 200 350 250")]
	[InlineData("M50 275 s75 -50 150 0 s75, -50 150 0", "M50 275 s75 -50 150 0 75, -50 150 0")]
	[InlineData("M50 300 Q 125 275 200 300 Q 275 325 350 300", "M50 300 Q 125 275 200 300 275 325 350 300")]
	[InlineData("M50 325 q 75 -25 150 0 q 75 25 150 0", "M50 325 q 75 -25 150 0 75 25 150 0")]
	[InlineData("M425 25 T 425 75 T 425 125", "M425 25 T 425 75 425 125")]
	[InlineData("M 100 0 L 100 80 0 40 100 0", "m 100 0 l 0 80 -100 -40 100 -40")]
	[InlineData(" M 62 56 L 113.96152 146 L 10.03848 146 L 62 56 Z", " M 62 56 113.96152 146 10.03848 146 62 56 Z")]
	public void ImplicitRepeatsMatchExplicitCommands(string explicitForm, string implicitForm)
	{
		// paths-data-19 and friends.
		SamePath(Parse(explicitForm), Parse(implicitForm));
	}

	[Theory]
	[InlineData("L 10 10")]
	[InlineData("10 10")]
	[InlineData("Z")]
	public void MustStartWithMoveto(string data)
	{
		SvgPath path = SvgGeometryParser.ParsePathData(data, out string? error);
		Assert.True(path.IsEmpty);
		Assert.NotNull(error);
	}

	[Theory]
	[InlineData("M 10 10 L 20 20 30", 2)]
	[InlineData("M 10 10 L 20 20 L", 2)]
	[InlineData("M 10 10 L 20 20, L 30 30", 2)]
	[InlineData("M 10 10, L 20 20", 1)]
	[InlineData("M 10 10 C 1 2 3 4 5", 1)]
	[InlineData("M 10 10 L 20 20 Z 5", 3)]
	[InlineData("M 10 10 L 1e39 0", 1)]
	[InlineData("M 10 10 L 1e 0", 1)]
	[InlineData("M 10 10 L 20 20 X 4", 2)]
	[InlineData("M 10 10 A 5 5 0 1", 1)]
	[InlineData("M 10 10 L 20 20 ,", 2)]
	public void ErrorsKeepThePathUpToTheLastValidSegment(string data, int commands)
	{
		SvgPath path = SvgGeometryParser.ParsePathData(data, out string? error);
		Assert.NotNull(error);
		Assert.Equal(commands, path.Commands.Count);
	}

	[Fact]
	public void PathsDataTestsParseWithoutErrors()
	{
		string[] data =
		{
			" M 210 130 C 145 130 110 80 110 80 S 75 25 10 25 m 0 105 c 65 0 100 -50 100 -50 s 35 -55 100 -55 ",
			" M 240 90 c 0 30 7 50 50 0 c 43 -50 50 -30 50 0 c 0 83 -68 -34 -90 -30 C 240 60 240 90 240 90 z ",
			"M372 130Q272 50 422 10zm70 0q50-150-80-90z",
			"M240 296q25-100 47 0t47 0t47 0t47 0t47 0z",
			" M 270 30 A 50 50 0 1 0 345 30 a 50 50 0 1 0 50 0 a 50 50 0 1 0 25 0 z ",
			" M 215 190 A 40 200 10 0 0 265 190 A 40 200 20 0 1 315 190 A 40 200 30 0 0 365 190 ",
			" m 62.00000 190.00000 l 51.96152 90.00000 l -103.92304 0.00000 l 51.96152 -90.00000 z m 0.00000 15.00000 l 38.97114 67.50000 l -77.91228 0.00000 l 38.97114 -67.50000 z ",
		};
		foreach (string d in data)
		{
			SvgPath path = SvgGeometryParser.ParsePathData(d, out string? error);
			Assert.Null(error);
			Assert.False(path.IsEmpty);
		}
	}

	[Fact]
	public void ArcSegmentsAreCubics()
	{
		SvgPath path = Parse("M 25 70 A 40 40 0 1 0 25 69 Z");
		Assert.Equal(SvgPathCommand.MoveTo, path.Commands[0]);
		Assert.Equal(SvgPathCommand.Close, path.Commands[path.Commands.Count - 1]);
		for (int i = 1; i < path.Commands.Count - 1; i++)
		{
			Assert.Equal(SvgPathCommand.CubicTo, path.Commands[i]);
		}

		// Nearly a full circle: 4 or 5 pieces of at most 90°.
		Assert.InRange(path.Commands.Count - 2, 4, 5);
		Assert.Equal(new Vector2(25, 69), path.Points[path.Points.Count - 1]);
	}

	[Fact]
	public void ArcWithIdenticalEndpointsIsOmittedAndZeroRadiusIsALine()
	{
		SvgPath path = Parse("M 10 10 A 5 5 0 0 1 10 10");
		Assert.Equal(new[] { SvgPathCommand.MoveTo }, path.Commands);

		path = Parse("M 10 10 A 0 5 0 0 1 20 10 a 5 0 0 0 1 10 0");
		Assert.Equal(new[] { SvgPathCommand.MoveTo, SvgPathCommand.LineTo, SvgPathCommand.LineTo }, path.Commands);
		Assert.Equal(new Vector2(30, 10), path.Points[2]);
	}

	[Fact]
	public void ParsePointsHandlesSeparatorsAndOddCounts()
	{
		Assert.Equal(new[] { new Vector2(270, -225), new Vector2(300, -245), new Vector2(320, -225) }, SvgGeometryParser.ParsePoints("270-225 300-245 320-225"));
		Assert.Equal(new[] { new Vector2(179, -185), new Vector2(218, -203) }, SvgGeometryParser.ParsePoints("179,-185,218,-203"));
		Assert.Equal(new[] { new Vector2(1, 2) }, SvgGeometryParser.ParsePoints(" 1 2 3 "));
		Assert.Equal(new[] { new Vector2(1, 2) }, SvgGeometryParser.ParsePoints("1,2,3,x,5"));
		Assert.Empty(SvgGeometryParser.ParsePoints(null));
		Assert.Empty(SvgGeometryParser.ParsePoints(""));
		Assert.Empty(SvgGeometryParser.ParsePoints("foo"));
	}
}
