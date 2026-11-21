// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Styling;
using Xunit;

namespace System.Drawing.Svg.Tests.Styling;

public class LengthResolutionTests
{
	private static readonly SvgLengthContext Context = new(ViewportWidth: 400f, ViewportHeight: 300f, FontSize: 20f, RootFontSize: 10f);

	[Theory]
	[InlineData("12", SvgLengthAxis.Horizontal, 12f)]
	[InlineData("12px", SvgLengthAxis.Vertical, 12f)]
	[InlineData("50%", SvgLengthAxis.Horizontal, 200f)]
	[InlineData("50%", SvgLengthAxis.Vertical, 150f)]
	[InlineData("2em", SvgLengthAxis.Other, 40f)]
	[InlineData("2ex", SvgLengthAxis.Other, 20f)]
	[InlineData("2rem", SvgLengthAxis.Other, 20f)]
	[InlineData("1in", SvgLengthAxis.Other, 96f)]
	[InlineData("2.54cm", SvgLengthAxis.Other, 96f)]
	[InlineData("25.4mm", SvgLengthAxis.Other, 96f)]
	[InlineData("72pt", SvgLengthAxis.Other, 96f)]
	[InlineData("6pc", SvgLengthAxis.Other, 96f)]
	[InlineData("1pc", SvgLengthAxis.Other, 16f)]
	[InlineData("10vw", SvgLengthAxis.Vertical, 40f)]
	[InlineData("10vh", SvgLengthAxis.Horizontal, 30f)]
	[InlineData("10vmin", SvgLengthAxis.Other, 30f)]
	[InlineData("10vmax", SvgLengthAxis.Other, 40f)]
	public void ResolvesUnits(string text, object axisValue, float expected)
	{
		var axis = (SvgLengthAxis)axisValue;
		Assert.True(SvgLength.TryParse(text, out SvgLength length));
		Assert.Equal(expected, length.ToUserUnits(Context, axis), 3);
	}

	[Fact]
	public void PercentageOfOtherAxisUsesNormalizedDiagonal()
	{
		float expected = (float)Math.Sqrt(((400.0 * 400.0) + (300.0 * 300.0)) / 2.0);
		Assert.Equal(expected, SvgValueParser.ResolveLength(new SvgLength(100f, SvgLengthUnit.Percent), Context, SvgLengthAxis.Other), 3);
	}

	[Fact]
	public void AbsoluteUnitsFollowDpi()
	{
		var context = Context with { Dpi = 300f };
		Assert.Equal(300f, new SvgLength(1f, SvgLengthUnit.In).ToUserUnits(context, SvgLengthAxis.Other), 3);
		Assert.Equal(300f / 72f, new SvgLength(1f, SvgLengthUnit.Pt).ToUserUnits(context, SvgLengthAxis.Other), 3);
		Assert.Equal(50f, new SvgLength(1f, SvgLengthUnit.Pc).ToUserUnits(context, SvgLengthAxis.Other), 3);
		Assert.Equal(300f / 2.54f, new SvgLength(1f, SvgLengthUnit.Cm).ToUserUnits(context, SvgLengthAxis.Other), 3);
		Assert.Equal(300f / 25.4f, new SvgLength(1f, SvgLengthUnit.Mm).ToUserUnits(context, SvgLengthAxis.Other), 3);
		Assert.Equal(7f, new SvgLength(7f, SvgLengthUnit.Px).ToUserUnits(context, SvgLengthAxis.Other));
	}
}
