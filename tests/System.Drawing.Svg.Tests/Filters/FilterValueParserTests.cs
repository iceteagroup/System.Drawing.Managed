// Copyright (c) Ice Tea Group LLC.

using System.Numerics;
using System.Drawing.Svg.Filters;
using System.Drawing.Svg.Styling;
using Xunit;

namespace System.Drawing.Svg.Tests.Filters;

public class FilterValueParserTests
{
	[Theory]
	[InlineData("1", 1f)]
	[InlineData(" -2.5 ", -2.5f)]
	[InlineData("+.5", 0.5f)]
	[InlineData("1e2", 100f)]
	[InlineData("1E-1", 0.1f)]
	[InlineData("3.", 3f)]
	public void ParsesNumbers(string text, float expected)
	{
		Assert.True(FilterValueParser.TryParseNumber(text, out float value));
		Assert.Equal(expected, value, 5);
	}

	[Theory]
	[InlineData("")]
	[InlineData("abc")]
	[InlineData("1 2")]
	[InlineData("1px")]
	[InlineData(".")]
	[InlineData("--1")]
	[InlineData(null)]
	public void RejectsInvalidNumbers(string? text)
	{
		Assert.False(FilterValueParser.TryParseNumber(text, out _));
	}

	[Fact]
	public void ParsesNumberLists()
	{
		Assert.Equal(new[] { 1f, 2f, 3f, -4f, 0.5f }, FilterValueParser.ParseNumberList("1 2,3 , -4 .5"));
		Assert.Empty(FilterValueParser.ParseNumberList("  ")!);
		Assert.Null(FilterValueParser.ParseNumberList("1,,2"));
		Assert.Null(FilterValueParser.ParseNumberList("1,"));
		Assert.Null(FilterValueParser.ParseNumberList("1 x"));
	}

	[Fact]
	public void ParsesNumberOptionalNumber()
	{
		Assert.True(FilterValueParser.TryParseNumberOptionalNumber("3", out float a, out float b));
		Assert.Equal((3f, 3f), (a, b));
		Assert.True(FilterValueParser.TryParseNumberOptionalNumber("3, 4", out a, out b));
		Assert.Equal((3f, 4f), (a, b));
		Assert.False(FilterValueParser.TryParseNumberOptionalNumber("1 2 3", out _, out _));
		Assert.False(FilterValueParser.TryParseNumberOptionalNumber("", out _, out _));
	}

	[Fact]
	public void ParsesLengths()
	{
		Assert.True(FilterValueParser.TryParseLength("10%", out SvgLength l));
		Assert.Equal(new SvgLength(10f, SvgLengthUnit.Percent), l);
		Assert.True(FilterValueParser.TryParseLength("1em", out l));
		Assert.Equal(new SvgLength(1f, SvgLengthUnit.Em), l);
		Assert.True(FilterValueParser.TryParseLength("2e1px", out l));
		Assert.Equal(new SvgLength(20f, SvgLengthUnit.Px), l);
		Assert.True(FilterValueParser.TryParseLength("-5", out l));
		Assert.Equal(new SvgLength(-5f), l);
		Assert.False(FilterValueParser.TryParseLength("5 px", out _));
		Assert.False(FilterValueParser.TryParseLength("5foo", out _));
	}

	[Fact]
	public void ResolvesLengths()
	{
		var context = new SvgLengthContext(200f, 100f, 10f, 16f);
		Assert.Equal(50f, FilterValueParser.Resolve(new SvgLength(25f, SvgLengthUnit.Percent), context, SvgLengthAxis.Horizontal), 4);
		Assert.Equal(25f, FilterValueParser.Resolve(new SvgLength(25f, SvgLengthUnit.Percent), context, SvgLengthAxis.Vertical), 4);
		Assert.Equal(20f, FilterValueParser.Resolve(new SvgLength(2f, SvgLengthUnit.Em), context, SvgLengthAxis.Horizontal), 4);
		Assert.Equal(96f, FilterValueParser.Resolve(new SvgLength(1f, SvgLengthUnit.In), context, SvgLengthAxis.Horizontal), 4);
		Assert.Equal(4f, FilterValueParser.Resolve(new SvgLength(3f, SvgLengthUnit.Pt), context, SvgLengthAxis.Horizontal), 4);
	}
}
