// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Styling;
using Xunit;

namespace System.Drawing.Svg.Tests.Styling;

public class ColorParserTests
{
	private static void AssertColor(string text, int a, int r, int g, int b, int tolerance = 0)
	{
		Assert.True(SvgValueParser.TryParseColor(text, out Color color), $"'{text}' should parse");
		Assert.True(
			Math.Abs(color.A - a) <= tolerance && Math.Abs(color.R - r) <= tolerance && Math.Abs(color.G - g) <= tolerance && Math.Abs(color.B - b) <= tolerance,
			$"'{text}': expected ({a},{r},{g},{b}), got ({color.A},{color.R},{color.G},{color.B})");
	}

	[Theory]
	[InlineData("#f00", 255, 255, 0, 0)]
	[InlineData("#F0A", 255, 255, 0, 170)]
	[InlineData("#f008", 136, 255, 0, 0)]
	[InlineData("#ff8000", 255, 255, 128, 0)]
	[InlineData("#FF800080", 128, 255, 128, 0)]
	[InlineData("  #00ff00  ", 255, 0, 255, 0)]
	public void ParsesHex(string text, int a, int r, int g, int b) => AssertColor(text, a, r, g, b);

	[Theory]
	[InlineData("#")]
	[InlineData("#f")]
	[InlineData("#ff")]
	[InlineData("#fffff")]
	[InlineData("#fffffff")]
	[InlineData("#fffffffff")]
	[InlineData("#ggg")]
	[InlineData("#fffg")]
	[InlineData("# fff")]
	public void RejectsInvalidHex(string text) => Assert.False(SvgValueParser.TryParseColor(text, out _));

	[Theory]
	[InlineData("red", 255, 0, 0)]
	[InlineData("RED", 255, 0, 0)]
	[InlineData("ReBeCcApUrPlE", 102, 51, 153)]
	[InlineData("rebeccapurple", 102, 51, 153)]
	[InlineData("grey", 128, 128, 128)]
	[InlineData("gray", 128, 128, 128)]
	[InlineData("darkslategrey", 47, 79, 79)]
	[InlineData("lightgoldenrodyellow", 250, 250, 210)]
	[InlineData("aliceblue", 240, 248, 255)]
	[InlineData("yellowgreen", 154, 205, 50)]
	[InlineData("green", 0, 128, 0)]
	[InlineData("lime", 0, 255, 0)]
	public void ParsesNamedColors(string text, int r, int g, int b) => AssertColor(text, 255, r, g, b);

	[Fact]
	public void NamedTableHas148Entries()
	{
		Assert.Equal(148, SvgNamedColors.Count);
		foreach (string name in SvgNamedColors.Names)
		{
			Assert.True(SvgValueParser.TryParseColor(name.ToUpperInvariant(), out Color color));
			Assert.Equal(255, color.A);
		}
	}

	[Fact]
	public void TransparentIsTransparentBlack() => AssertColor("transparent", 0, 0, 0, 0);

	[Theory]
	[InlineData("Canvas", 255, 255, 255)]
	[InlineData("CanvasText", 0, 0, 0)]
	[InlineData("ButtonFace", 240, 240, 240)]
	[InlineData("buttonface", 240, 240, 240)]
	[InlineData("LinkText", 0, 0, 238)]
	[InlineData("GrayText", 109, 109, 109)]
	public void ParsesSystemColors(string text, int r, int g, int b) => AssertColor(text, 255, r, g, b);

	[Theory]
	[InlineData("Window", "Canvas")]
	[InlineData("Background", "Canvas")]
	[InlineData("AppWorkspace", "Canvas")]
	[InlineData("WindowText", "CanvasText")]
	[InlineData("MenuText", "CanvasText")]
	[InlineData("ButtonHighlight", "ButtonFace")]
	[InlineData("ThreeDFace", "ButtonFace")]
	[InlineData("ThreeDDarkShadow", "ButtonBorder")]
	[InlineData("WindowFrame", "ButtonBorder")]
	[InlineData("InactiveCaptionText", "GrayText")]
	[InlineData("INFOBACKGROUND", "Canvas")]
	public void MapsDeprecatedSystemColors(string deprecated, string replacement)
	{
		Assert.True(SvgValueParser.TryParseColor(deprecated, out Color a), $"'{deprecated}' should parse");
		Assert.True(SvgValueParser.TryParseColor(replacement, out Color b));
		Assert.Equal(b.ToArgb(), a.ToArgb());
	}

	[Theory]
	[InlineData("currentColor")]
	[InlineData("currentcolor")]
	[InlineData("notacolor")]
	[InlineData("red blue")]
	[InlineData("")]
	[InlineData(null)]
	public void RejectsNonColors(string? text) => Assert.False(SvgValueParser.TryParseColor(text, out _));

	[Theory]
	[InlineData("rgb(255,0,0)", 255, 255, 0, 0)]
	[InlineData("rgb( 255 , 128 , 0 )", 255, 255, 128, 0)]
	[InlineData("RGB(1,2,3)", 255, 1, 2, 3)]
	[InlineData("rgb(100%,50%,0%)", 255, 255, 128, 0)]
	[InlineData("rgb(300,-20,0)", 255, 255, 0, 0)]
	[InlineData("rgb(150%,-5%,0%)", 255, 255, 0, 0)]
	[InlineData("rgb(255,0,0,0.5)", 128, 255, 0, 0)]
	[InlineData("rgba(255,0,0,0.5)", 128, 255, 0, 0)]
	[InlineData("rgba(255,0,0,50%)", 128, 255, 0, 0)]
	[InlineData("rgba(255,0,0)", 255, 255, 0, 0)]
	[InlineData("rgba(255,0,0,2)", 255, 255, 0, 0)]
	[InlineData("rgba(255,0,0,-1)", 0, 255, 0, 0)]
	[InlineData("rgb(255 0 0)", 255, 255, 0, 0)]
	[InlineData("rgb(255 0 0 / 0.25)", 64, 255, 0, 0)]
	[InlineData("rgb(255 0 0/25%)", 64, 255, 0, 0)]
	[InlineData("rgb(100% 0 50%)", 255, 255, 0, 128)]
	[InlineData("rgb(none 255 none)", 255, 0, 255, 0)]
	[InlineData("rgb(255 0 0 / none)", 0, 255, 0, 0)]
	[InlineData("rgb(127.6, 0.4, 0)", 255, 128, 0, 0)]
	[InlineData("rgb(1e2, 0, 0)", 255, 100, 0, 0)]
	public void ParsesRgb(string text, int a, int r, int g, int b) => AssertColor(text, a, r, g, b);

	[Theory]
	[InlineData("rgb(255,0)")]
	[InlineData("rgb(255,0,0,0,0)")]
	[InlineData("rgb(255,0%,0)")]
	[InlineData("rgb(255,0 0)")]
	[InlineData("rgb(255 0,0)")]
	[InlineData("rgb(255,0,0 / 1)")]
	[InlineData("rgb(none,0,0)")]
	[InlineData("rgb(255 0 0 0)")]
	[InlineData("rgb(255 0 / 0 0)")]
	[InlineData("rgb(255,0,0,)")]
	[InlineData("rgb(255,0,0")]
	[InlineData("rgb (255,0,0)")]
	[InlineData("rgb(10deg 0 0)")]
	[InlineData("rgb(255 0 0) x")]
	[InlineData("rgb(red)")]
	[InlineData("foo(1 2 3)")]
	public void RejectsInvalidRgb(string text) => Assert.False(SvgValueParser.TryParseColor(text, out _));

	[Theory]
	[InlineData("hsl(0,100%,50%)", 255, 255, 0, 0)]
	[InlineData("hsl(120,100%,50%)", 255, 0, 255, 0)]
	[InlineData("hsl(240, 100%, 50%)", 255, 0, 0, 255)]
	[InlineData("hsl(360,100%,50%)", 255, 255, 0, 0)]
	[InlineData("hsl(-120,100%,50%)", 255, 0, 0, 255)]
	[InlineData("hsl(0,0%,50%)", 255, 128, 128, 128)]
	[InlineData("hsl(0,100%,100%)", 255, 255, 255, 255)]
	[InlineData("hsl(0,100%,25%)", 255, 128, 0, 0)]
	[InlineData("hsla(120,100%,50%,0.5)", 128, 0, 255, 0)]
	[InlineData("hsl(120deg 100% 50%)", 255, 0, 255, 0)]
	[InlineData("hsl(0.5turn 100% 50%)", 255, 0, 255, 255)]
	[InlineData("hsl(3.14159265rad 100% 50%)", 255, 0, 255, 255)]
	[InlineData("hsl(200grad 100% 50%)", 255, 0, 255, 255)]
	[InlineData("hsl(120 100 50)", 255, 0, 255, 0)]
	[InlineData("hsl(120 100% 50% / 50%)", 128, 0, 255, 0)]
	[InlineData("hsl(none 0% 100%)", 255, 255, 255, 255)]
	[InlineData("hsl(0,150%,50%)", 255, 255, 0, 0)]
	public void ParsesHsl(string text, int a, int r, int g, int b) => AssertColor(text, a, r, g, b, tolerance: 1);

	[Theory]
	[InlineData("hsl(120,100,50)")]
	[InlineData("hsl(120%,100%,50%)")]
	[InlineData("hsl(120,100%)")]
	[InlineData("hsl(120 100% 50%deg)")]
	public void RejectsInvalidHsl(string text) => Assert.False(SvgValueParser.TryParseColor(text, out _));

	[Theory]
	[InlineData("hwb(0 0% 0%)", 255, 255, 0, 0)]
	[InlineData("hwb(120 0% 50%)", 255, 0, 128, 0)]
	[InlineData("hwb(0 100% 0%)", 255, 255, 255, 255)]
	[InlineData("hwb(0 60% 60%)", 255, 128, 128, 128)]
	[InlineData("hwb(240 20% 20% / 0.5)", 128, 51, 51, 204)]
	public void ParsesHwb(string text, int a, int r, int g, int b) => AssertColor(text, a, r, g, b, tolerance: 1);

	[Fact]
	public void RejectsLegacyHwb() => Assert.False(SvgValueParser.TryParseColor("hwb(0, 0%, 0%)", out _));

	[Theory]
	[InlineData("lab(54.29 80.82 69.91)", 255, 255, 0, 0)]
	[InlineData("lab(100 0 0)", 255, 255, 255, 255)]
	[InlineData("lab(0% 0 0)", 255, 0, 0, 0)]
	[InlineData("lab(50% 0 0 / 0.5)", 128, 119, 119, 119)]
	[InlineData("lch(54.29 106.84 40.85)", 255, 255, 0, 0)]
	[InlineData("oklab(0.628 0.2249 0.1258)", 255, 255, 0, 0)]
	[InlineData("oklab(100% 0 0)", 255, 255, 255, 255)]
	[InlineData("oklch(0.628 0.2577 29.23)", 255, 255, 0, 0)]
	[InlineData("oklch(0.5 0 none)", 255, 99, 99, 99)]
	public void ParsesLabFamily(string text, int a, int r, int g, int b) => AssertColor(text, a, r, g, b, tolerance: 2);

	[Theory]
	[InlineData("color(srgb 1 0 0)", 255, 255, 0, 0)]
	[InlineData("color(srgb 100% 50% 0% / 0.5)", 128, 255, 128, 0)]
	[InlineData("color(srgb-linear 1 0.2140 0)", 255, 255, 128, 0)]
	[InlineData("color(display-p3 1 1 1)", 255, 255, 255, 255)]
	[InlineData("color(display-p3 0 0 0)", 255, 0, 0, 0)]
	[InlineData("color(display-p3 1 0 0)", 255, 255, 0, 0)]
	[InlineData("color(xyz 0.9505 1 1.089)", 255, 255, 255, 255)]
	[InlineData("color(xyz-d50 0.9642 1 0.8251)", 255, 255, 255, 255)]
	[InlineData("color(a98-rgb 1 1 1)", 255, 255, 255, 255)]
	[InlineData("color(prophoto-rgb 1 1 1)", 255, 255, 255, 255)]
	[InlineData("color(rec2020 1 1 1)", 255, 255, 255, 255)]
	public void ParsesColorFunction(string text, int a, int r, int g, int b) => AssertColor(text, a, r, g, b, tolerance: 2);

	[Theory]
	[InlineData("color(foo 1 0 0)")]
	[InlineData("color(srgb 1, 0, 0)")]
	[InlineData("color(1 0 0)")]
	[InlineData("lab(50, 0, 0)")]
	[InlineData("lch(50 0 0deg 0)")]
	public void RejectsInvalidModernColors(string text) => Assert.False(SvgValueParser.TryParseColor(text, out _));
}
