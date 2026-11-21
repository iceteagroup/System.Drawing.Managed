// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Geometry;
using System.Numerics;
using Xunit;
using static System.Drawing.Svg.Tests.Geometry.GeometryTestHelpers;

namespace System.Drawing.Svg.Tests.Geometry;

public class TransformAndViewBoxTests
{
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("  \n ")]
	[InlineData("none")]
	public void EmptyTransformListIsIdentity(string? text)
	{
		Assert.Equal(Matrix3x2.Identity, SvgGeometryParser.ParseTransform(text));
	}

	[Theory]
	[InlineData("translate(10)", 1, 1, 11, 1)]
	[InlineData("translate(10, 20)", 1, 1, 11, 21)]
	[InlineData("translate(-10-20)", 1, 1, -9, -19)]
	[InlineData("scale(2)", 1, 3, 2, 6)]
	[InlineData("scale(2 3)", 1, 1, 2, 3)]
	[InlineData("rotate(90)", 1, 0, 0, 1)]
	[InlineData("rotate(180)", 1, 2, -1, -2)]
	[InlineData("rotate(-90)", 1, 0, 0, -1)]
	[InlineData("rotate(90 10 10)", 20, 10, 10, 20)]
	[InlineData("rotate(90,10,10)", 10, 10, 10, 10)]
	[InlineData("skewX(45)", 0, 10, 10, 10)]
	[InlineData("skewY(45)", 10, 0, 10, 10)]
	[InlineData("matrix(1 2 3 4 5 6)", 1, 1, 9, 12)]
	[InlineData("matrix(1,2,3,4,5,6)", 1, 1, 9, 12)]
	[InlineData("translate(10,0) scale(2)", 1, 0, 12, 0)]
	[InlineData("scale(2) translate(10,0)", 1, 0, 22, 0)]
	[InlineData("translate(10) , scale(2)", 1, 0, 12, 0)]
	[InlineData("translate(10)scale(2)", 1, 0, 12, 0)]
	[InlineData(" translate ( 10 ) ", 0, 0, 10, 0)]
	[InlineData("rotate(0.25turn)", 1, 0, 0, 1)]
	[InlineData("rotate(90deg)", 1, 0, 0, 1)]
	[InlineData("translate(5px 5px)", 0, 0, 5, 5)]
	[InlineData("translate(1e1)", 0, 0, 10, 0)]
	public void TransformsMapPoints(string text, float x, float y, float ex, float ey)
	{
		Matrix3x2? m = SvgGeometryParser.ParseTransform(text);
		Assert.NotNull(m);
		Near(new Vector2(ex, ey), Vector2.Transform(new Vector2(x, y), m!.Value), 1e-4f);
	}

	[Fact]
	public void RightAngleRotationsAreExact()
	{
		Matrix3x2 m = SvgGeometryParser.ParseTransform("rotate(90)")!.Value;
		Assert.Equal(new Matrix3x2(0, 1, -1, 0, 0, 0), m);
	}

	[Theory]
	[InlineData("translate(10")]
	[InlineData("translate 10")]
	[InlineData("foo(1)")]
	[InlineData("Translate(1)")]
	[InlineData("rotate(1,2)")]
	[InlineData("rotate(1 2 3 4)")]
	[InlineData("matrix(1 2 3)")]
	[InlineData("translate(10),")]
	[InlineData("translate(10 20 30)")]
	[InlineData("scale()")]
	[InlineData("skewX(1 2)")]
	[InlineData("translate(1,)")]
	[InlineData("scale(2px)")]
	[InlineData("translate(10%)")]
	[InlineData("translate(1) x")]
	public void InvalidTransformListsGiveNull(string text)
	{
		Assert.Null(SvgGeometryParser.ParseTransform(text));
	}

	[Theory]
	[InlineData("0 0 100 50", 0, 0, 100, 50)]
	[InlineData("0,0,100,50", 0, 0, 100, 50)]
	[InlineData(" -10 -20 , 30 40 ", -10, -20, 30, 40)]
	[InlineData("1.5.5 2 3", 1.5f, 0.5f, 2, 3)]
	public void ParsesViewBox(string text, float x, float y, float w, float h)
	{
		Assert.Equal(new RectangleF(x, y, w, h), SvgGeometryParser.ParseViewBox(text));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("0 0 100")]
	[InlineData("0 0 100 50 5")]
	[InlineData("0 0 -1 10")]
	[InlineData("0 0 10 0")]
	[InlineData("0 0 ten 10")]
	public void InvalidViewBoxGivesNull(string? text)
	{
		Assert.Null(SvgGeometryParser.ParseViewBox(text));
	}

	[Theory]
	[InlineData("none", SvgAlign.None, false)]
	[InlineData("xMinYMin", SvgAlign.XMinYMin, false)]
	[InlineData("xMidYMin", SvgAlign.XMidYMin, false)]
	[InlineData("xMaxYMin", SvgAlign.XMaxYMin, false)]
	[InlineData("xMinYMid", SvgAlign.XMinYMid, false)]
	[InlineData("xMidYMid", SvgAlign.XMidYMid, false)]
	[InlineData("xMaxYMid meet", SvgAlign.XMaxYMid, false)]
	[InlineData("xMinYMax slice", SvgAlign.XMinYMax, true)]
	[InlineData("  xMidYMax   slice ", SvgAlign.XMidYMax, true)]
	[InlineData("defer xMaxYMax slice", SvgAlign.XMaxYMax, true)]
	[InlineData("none slice", SvgAlign.None, true)]
	[InlineData("XMIDYMID", SvgAlign.XMidYMid, false)]
	[InlineData("xMidYMid foo", SvgAlign.XMidYMid, false)]
	[InlineData("xMinYMinslice", SvgAlign.XMidYMid, false)]
	[InlineData("", SvgAlign.XMidYMid, false)]
	[InlineData(null, SvgAlign.XMidYMid, false)]
	public void ParsesPreserveAspectRatio(string? text, object align, bool slice)
	{
		Assert.Equal(new SvgPreserveAspectRatio((SvgAlign)align, slice), SvgGeometryParser.ParsePreserveAspectRatio(text));
	}

	[Theory]

	// viewBox 100×50 into 200×200: meet scales by 2 (100 px spare height), slice by 4 (200 px overflow in x).
	[InlineData(SvgAlign.XMinYMin, false, 2, 2, 0, 0)]
	[InlineData(SvgAlign.XMidYMin, false, 2, 2, 0, 0)]
	[InlineData(SvgAlign.XMaxYMin, false, 2, 2, 0, 0)]
	[InlineData(SvgAlign.XMinYMid, false, 2, 2, 0, 50)]
	[InlineData(SvgAlign.XMidYMid, false, 2, 2, 0, 50)]
	[InlineData(SvgAlign.XMaxYMid, false, 2, 2, 0, 50)]
	[InlineData(SvgAlign.XMinYMax, false, 2, 2, 0, 100)]
	[InlineData(SvgAlign.XMidYMax, false, 2, 2, 0, 100)]
	[InlineData(SvgAlign.XMaxYMax, false, 2, 2, 0, 100)]
	[InlineData(SvgAlign.XMinYMin, true, 4, 4, 0, 0)]
	[InlineData(SvgAlign.XMidYMin, true, 4, 4, -100, 0)]
	[InlineData(SvgAlign.XMaxYMin, true, 4, 4, -200, 0)]
	[InlineData(SvgAlign.XMinYMid, true, 4, 4, 0, 0)]
	[InlineData(SvgAlign.XMidYMid, true, 4, 4, -100, 0)]
	[InlineData(SvgAlign.XMaxYMid, true, 4, 4, -200, 0)]
	[InlineData(SvgAlign.XMinYMax, true, 4, 4, 0, 0)]
	[InlineData(SvgAlign.XMidYMax, true, 4, 4, -100, 0)]
	[InlineData(SvgAlign.XMaxYMax, true, 4, 4, -200, 0)]
	[InlineData(SvgAlign.None, false, 2, 4, 0, 0)]
	[InlineData(SvgAlign.None, true, 2, 4, 0, 0)]
	public void ViewBoxTransformForEveryAlignment(object align, bool slice, float sx, float sy, float tx, float ty)
	{
		Matrix3x2 m = new SvgPreserveAspectRatio((SvgAlign)align, slice).GetTransform(new RectangleF(0, 0, 100, 50), new RectangleF(0, 0, 200, 200));
		Assert.Equal(new Matrix3x2(sx, 0, 0, sy, tx, ty), m);
	}

	[Theory]

	// Tall viewBox 50×100 into 200×100: meet scales by 1 (150 px spare width), slice by 4.
	[InlineData(SvgAlign.XMinYMid, false, 1, 0, 0)]
	[InlineData(SvgAlign.XMidYMid, false, 1, 75, 0)]
	[InlineData(SvgAlign.XMaxYMid, false, 1, 150, 0)]
	[InlineData(SvgAlign.XMidYMin, true, 4, 0, 0)]
	[InlineData(SvgAlign.XMidYMid, true, 4, 0, -150)]
	[InlineData(SvgAlign.XMidYMax, true, 4, 0, -300)]
	public void ViewBoxTransformForTallViewBox(object align, bool slice, float s, float tx, float ty)
	{
		Matrix3x2 m = new SvgPreserveAspectRatio((SvgAlign)align, slice).GetTransform(new RectangleF(0, 0, 50, 100), new RectangleF(0, 0, 200, 100));
		Assert.Equal(new Matrix3x2(s, 0, 0, s, tx, ty), m);
	}

	[Fact]
	public void ViewBoxOriginAndViewportOffset()
	{
		// viewBox (10, 20, 100, 100) into viewport at (5, 5) sized 200×200: (10, 20) maps to (5, 5).
		Matrix3x2 m = SvgPreserveAspectRatio.Default.GetTransform(new RectangleF(10, 20, 100, 100), new RectangleF(5, 5, 200, 200));
		Near(new Vector2(5, 5), Vector2.Transform(new Vector2(10, 20), m));
		Near(new Vector2(205, 205), Vector2.Transform(new Vector2(110, 120), m));

		Assert.Equal(Matrix3x2.Identity, SvgPreserveAspectRatio.Default.GetTransform(new RectangleF(0, 0, 0, 10), new RectangleF(0, 0, 10, 10)));
	}
}
