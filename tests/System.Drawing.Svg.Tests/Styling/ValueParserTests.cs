// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Styling;
using System.Globalization;
using Xunit;

namespace System.Drawing.Svg.Tests.Styling;

public class ValueParserTests
{
	[Theory]
	[InlineData("0", 0f)]
	[InlineData("10", 10f)]
	[InlineData("-10", -10f)]
	[InlineData("+1", 1f)]
	[InlineData(".5", 0.5f)]
	[InlineData("-.5", -0.5f)]
	[InlineData("+.5", 0.5f)]
	[InlineData("1.", 1f)]
	[InlineData("1.25", 1.25f)]
	[InlineData("1e-3", 0.001f)]
	[InlineData("1E3", 1000f)]
	[InlineData("1e+3", 1000f)]
	[InlineData("-1.5e3", -1500f)]
	[InlineData(".5e1", 5f)]
	[InlineData("  42 \t\n", 42f)]
	[InlineData("0.1", 0.1f)]
	[InlineData("123456789012345678901234567890", 1.2345679e29f)]
	[InlineData("0.000000000000000000000000000001", 1e-30f)]
	[InlineData("1e-60", 0f)]
	[InlineData("007", 7f)]
	public void ParsesNumbers(string text, float expected)
	{
		Assert.True(SvgValueParser.TryParseNumber(text, out float value));
		Assert.Equal(expected, value, Math.Abs(expected) * 1e-6f);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData(".")]
	[InlineData("+")]
	[InlineData("-")]
	[InlineData("e5")]
	[InlineData("1e")]
	[InlineData("1e+")]
	[InlineData("1.5.5")]
	[InlineData("1px")]
	[InlineData("1 2")]
	[InlineData("--1")]
	[InlineData("1,5")]
	[InlineData("NaN")]
	[InlineData("Infinity")]
	[InlineData("1e39")]
	[InlineData("0x10")]
	public void RejectsInvalidNumbers(string? text)
	{
		Assert.False(SvgValueParser.TryParseNumber(text, out _));
	}

	[Fact]
	public void NumberParsingIsCultureInvariant()
	{
		CultureInfo previous = CultureInfo.CurrentCulture;
		try
		{
			CultureInfo.CurrentCulture = new CultureInfo("de-DE");
			Assert.True(SvgValueParser.TryParseNumber("1.5", out float value));
			Assert.Equal(1.5f, value);
			Assert.False(SvgValueParser.TryParseNumber("1,5", out _));
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
		}
	}

	[Theory]
	[InlineData("10", 10f, SvgLengthUnit.Number)]
	[InlineData("10px", 10f, SvgLengthUnit.Px)]
	[InlineData("10PX", 10f, SvgLengthUnit.Px)]
	[InlineData("50%", 50f, SvgLengthUnit.Percent)]
	[InlineData("1.5em", 1.5f, SvgLengthUnit.Em)]
	[InlineData("1.5EM", 1.5f, SvgLengthUnit.Em)]
	[InlineData("2ex", 2f, SvgLengthUnit.Ex)]
	[InlineData("1in", 1f, SvgLengthUnit.In)]
	[InlineData("2cm", 2f, SvgLengthUnit.Cm)]
	[InlineData("3mm", 3f, SvgLengthUnit.Mm)]
	[InlineData("12pt", 12f, SvgLengthUnit.Pt)]
	[InlineData("1pc", 1f, SvgLengthUnit.Pc)]
	[InlineData("2rem", 2f, SvgLengthUnit.Rem)]
	[InlineData("10vw", 10f, SvgLengthUnit.Vw)]
	[InlineData("10vh", 10f, SvgLengthUnit.Vh)]
	[InlineData("10vmin", 10f, SvgLengthUnit.Vmin)]
	[InlineData("10VMAX", 10f, SvgLengthUnit.Vmax)]
	[InlineData("-3e2px", -300f, SvgLengthUnit.Px)]
	[InlineData("1e1em", 10f, SvgLengthUnit.Em)]
	[InlineData("1e-1ex", 0.1f, SvgLengthUnit.Ex)]
	[InlineData(".5%", 0.5f, SvgLengthUnit.Percent)]
	[InlineData(" 4mm ", 4f, SvgLengthUnit.Mm)]
	public void ParsesLengths(string text, float value, object unitValue)
	{
		var unit = (SvgLengthUnit)unitValue;
		Assert.True(SvgValueParser.TryParseLength(text, out SvgLength length));
		Assert.Equal(unit, length.Unit);
		Assert.Equal(value, length.Value, 1e-5f);
		Assert.True(SvgLength.TryParse(text, out SvgLength viaStruct));
		Assert.Equal(length, viaStruct);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("px")]
	[InlineData("10 px")]
	[InlineData("10p")]
	[InlineData("10pxx")]
	[InlineData("10e")]
	[InlineData("10%%")]
	[InlineData("10deg")]
	[InlineData("1e-px")]
	[InlineData("10 %")]
	public void RejectsInvalidLengths(string? text)
	{
		Assert.False(SvgValueParser.TryParseLength(text, out _));
	}

	[Fact]
	public void ParsesLengthLists()
	{
		IReadOnlyList<SvgLength>? list = SvgValueParser.ParseLengthList("5, 10 2%  ,3em\t4");
		Assert.NotNull(list);
		Assert.Equal(
			new[] { new SvgLength(5), new SvgLength(10), new SvgLength(2, SvgLengthUnit.Percent), new SvgLength(3, SvgLengthUnit.Em), new SvgLength(4) },
			list);
		Assert.Empty(SvgValueParser.ParseLengthList("  ")!);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("5,")]
	[InlineData(",5")]
	[InlineData("5,,6")]
	[InlineData("5, ,6")]
	[InlineData("5 x")]
	[InlineData("5px6")]
	public void RejectsInvalidLengthLists(string? text)
	{
		Assert.Null(SvgValueParser.ParseLengthList(text));
	}

	[Fact]
	public void ParsesNumberLists()
	{
		Assert.Equal(new[] { 1f, 2.5f, -3f, 0.5f, 1000f }, SvgValueParser.ParseNumberList(" 1,2.5 -3 , .5 1e3 "));
		Assert.Null(SvgValueParser.ParseNumberList("1 2px"));
		Assert.Null(SvgValueParser.ParseNumberList("1 2,"));
		Assert.Null(SvgValueParser.ParseNumberList("1-"));
		Assert.Null(SvgValueParser.ParseNumberList("1,,2"));
	}

	[Theory]
	[InlineData("1-2", new[] { 1f, -2f })]
	[InlineData(".5.5", new[] { 0.5f, 0.5f })]
	[InlineData("1.5.5-1e2+3", new[] { 1.5f, 0.5f, -100f, 3f })]
	[InlineData("1,-2 -3", new[] { 1f, -2f, -3f })]
	public void ParsesNumberListsWithoutSeparators(string text, float[] expected)
	{
		Assert.Equal(expected, SvgValueParser.ParseNumberList(text));
		Assert.Empty(SvgValueParser.ParseNumberList("")!);
	}

	[Theory]
	[InlineData("url(#a)", "#a")]
	[InlineData("URL(#a)", "#a")]
	[InlineData("url( #a )", "#a")]
	[InlineData("url('file.svg#id')", "file.svg#id")]
	[InlineData("url(\"file.svg#id\")", "file.svg#id")]
	[InlineData("url( \"a b.svg#x\" )", "a b.svg#x")]
	[InlineData("  url(#a)  ", "#a")]
	[InlineData("url(#a\\)b)", "#a)b")]
	[InlineData("url('#a\\'b')", "#a'b")]
	[InlineData("url(data:image/png;base64,AAAA)", "data:image/png;base64,AAAA")]
	public void ParsesUrls(string text, string expected)
	{
		Assert.Equal(expected, SvgValueParser.ParseUrl(text));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("#a")]
	[InlineData("url(#a")]
	[InlineData("url()")]
	[InlineData("url(#a) x")]
	[InlineData("url (#a)")]
	[InlineData("url(#a b)")]
	[InlineData("url('#a)")]
	public void RejectsInvalidUrls(string? text)
	{
		Assert.Null(SvgValueParser.ParseUrl(text));
	}
}
