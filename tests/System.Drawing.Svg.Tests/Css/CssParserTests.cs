// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Css;
using Xunit;

namespace System.Drawing.Svg.Tests.Css;

public class CssParserTests
{
	[Fact]
	public void ParsesStyleRules()
	{
		CssStyleSheet sheet = CssParser.ParseStyleSheet("rect, .a { fill: red; stroke: blue } circle{fill:green}");
		Assert.Equal(2, sheet.Rules.Count);
		Assert.Equal(2, sheet.Rules[0].Selectors.Selectors.Length);
		Assert.Equal(new[] { "fill:red", "stroke:blue" }, Decls(sheet.Rules[0]));
		Assert.Equal(new[] { "fill:green" }, Decls(sheet.Rules[1]));
	}

	[Fact]
	public void SkipsUnknownAtRulesWithBalancedBraces()
	{
		CssStyleSheet sheet = CssParser.ParseStyleSheet(
			"@font-feature-values Foo { @swash { fancy: 1; } } @page :first { margin: 1in; } @namespace svg url(http://www.w3.org/2000/svg); @unknown x(;) ; rect { fill: red }");
		Assert.Single(sheet.Rules);
		Assert.Equal(new[] { "fill:red" }, Decls(sheet.Rules[0]));
	}

	[Fact]
	public void CollectsImportsOnlyBeforeOtherRules()
	{
		CssStyleSheet sheet = CssParser.ParseStyleSheet(
			"@charset \"utf-8\"; @import url(a.css); @import 'b.css' print; @import url(\"c.css\") screen and (color); rect{} @import url(late.css);");
		Assert.Equal(new[] { "a.css", "b.css", "c.css" }, sheet.Imports.Select(i => i.Url));
		Assert.Equal(string.Empty, sheet.Imports[0].Media);
		Assert.Equal("print", sheet.Imports[1].Media);
		Assert.Equal("screen and (color)", sheet.Imports[2].Media);
	}

	[Theory]
	[InlineData("all", true)]
	[InlineData("screen", true)]
	[InlineData("SCREEN", true)]
	[InlineData("print", false)]
	[InlineData("speech", false)]
	[InlineData("print, screen", true)]
	[InlineData("not print", true)]
	[InlineData("not screen", false)]
	[InlineData("only screen and (min-width: 100px)", true)]
	[InlineData("(min-width: 100px)", true)]
	[InlineData("(min-width: 100px) and (orientation: landscape)", true)]
	[InlineData("print and (color)", false)]
	[InlineData("screen and", false)]
	[InlineData("screen garbage", false)]
	[InlineData("", true)]
	public void MediaQueries(string media, bool matches)
	{
		Assert.Equal(matches, CssMedia.Matches(media));
		CssStyleSheet sheet = CssParser.ParseStyleSheet("@media " + media + " { rect { fill: red } }");
		Assert.Equal(matches ? 1 : 0, sheet.Rules.Count);
	}

	[Fact]
	public void NestedMediaRulesKeepSourceOrder()
	{
		CssStyleSheet sheet = CssParser.ParseStyleSheet("a{} @media screen { b{} @media print { c{} } d{} } e{}");
		Assert.Equal(new[] { "a", "b", "d", "e" }, sheet.Rules.Select(r => r.Selectors.Selectors[0].Subject.TypeName));
	}

	[Fact]
	public void FontFaceIsCollected()
	{
		CssStyleSheet sheet = CssParser.ParseStyleSheet("@font-face { font-family: X; src: url(x.woff) }");
		Assert.Single(sheet.FontFaces);
		Assert.Contains(sheet.FontFaces[0], d => d.Name == "src" && d.Value == "url(x.woff)");
	}

	[Fact]
	public void CdoCdcAreIgnoredAtTopLevel()
	{
		CssStyleSheet sheet = CssParser.ParseStyleSheet("<!-- rect { fill: red } -->");
		Assert.Single(sheet.Rules);
	}

	[Fact]
	public void InvalidSelectorDropsOnlyThatRule()
	{
		CssStyleSheet sheet = CssParser.ParseStyleSheet("rect, ..bad { fill: red } circle { fill: blue }");
		Assert.Single(sheet.Rules);
		Assert.Equal("circle", sheet.Rules[0].Selectors.Selectors[0].Subject.TypeName);
	}

	[Fact]
	public void UnclosedRuleAtEofIsKept()
	{
		CssStyleSheet sheet = CssParser.ParseStyleSheet("@media screen { rect { fill: red }");
		Assert.Single(sheet.Rules);
		Assert.Equal(new[] { "fill:red" }, Decls(sheet.Rules[0]));
	}

	[Fact]
	public void RuleWithoutBlockAtEofIsDropped()
	{
		Assert.Empty(CssParser.ParseStyleSheet("rect").Rules);
	}

	[Fact]
	public void DeclarationErrorRecovery()
	{
		List<CssDeclaration> declarations = CssParser.ParseDeclarationList(
			"fill: red; ; stroke blue; 12: x; opacity: f(a; b); stroke-width: 2; @foo { x: y } color: green; fill-opacity:");
		Assert.Equal(new[] { "fill:red", "opacity:f(a; b)", "stroke-width:2", "color:green" }, declarations.Select(d => d.Name + ":" + d.Value));
	}

	[Theory]
	[InlineData("fill: red !important", "red", true)]
	[InlineData("fill: red ! IMPORTANT ", "red", true)]
	[InlineData("fill: red!important", "red", true)]
	[InlineData("fill: red /* c */ !important /* d */", "red", true)]
	[InlineData("fill: red important", "red important", false)]
	[InlineData("fill: !important", null, false)]
	public void Important(string css, string? value, bool important)
	{
		List<CssDeclaration> declarations = CssParser.ParseDeclarationList(css);
		if (value == null)
		{
			Assert.Empty(declarations);
			return;
		}

		CssDeclaration declaration = Assert.Single(declarations);
		Assert.Equal(value, declaration.Value);
		Assert.Equal(important, declaration.Important);
	}

	[Theory]
	[InlineData("FILL: Red", "fill", "Red")]
	[InlineData("fill:   url( #a )  ", "fill", "url(#a)")]
	[InlineData("fill: url('#a') red", "fill", "url(\"#a\") red")]
	[InlineData("font-family: \"Times New Roman\" ,  serif", "font-family", "\"Times New Roman\" , serif")]
	[InlineData("fill: /*x*/ #F00 /*y*/", "fill", "#F00")]
	[InlineData("stroke-width: +.5E1px", "stroke-width", "+.5E1px")]
	[InlineData("fill: \\72 ed", "fill", "red")]
	[InlineData("stroke-dasharray: 1,2 3", "stroke-dasharray", "1,2 3")]
	[InlineData("fill: rgb( 1 , 2 , 3 )", "fill", "rgb( 1 , 2 , 3 )")]
	[InlineData("--Custom: X", "--Custom", "X")]
	public void ValueSerialization(string css, string name, string value)
	{
		CssDeclaration declaration = Assert.Single(CssParser.ParseDeclarationList(css));
		Assert.Equal(name, declaration.Name);
		Assert.Equal(value, declaration.Value);
	}

	[Theory]
	[InlineData("fill: 'a\nb'")]
	[InlineData("fill: url(a b)")]
	[InlineData("fill: red)")]
	public void BadTokensInvalidateTheDeclaration(string css)
	{
		Assert.DoesNotContain(CssParser.ParseDeclarationList(css), d => d.Name == "fill");
	}

	[Fact]
	public void BadStringRecoversAtNextDeclaration()
	{
		List<CssDeclaration> declarations = CssParser.ParseDeclarationList("font-family: 'a\n; fill: red");
		Assert.Equal(new[] { "fill:red" }, declarations.Select(d => d.Name + ":" + d.Value));
	}

	[Fact]
	public void DeeplyNestedBlocksDoNotOverflow()
	{
		string css = "rect { fill: " + new string('(', 200_000) + " } circle { fill: red }";
		CssStyleSheet sheet = CssParser.ParseStyleSheet(css);
		Assert.NotNull(sheet);
	}

	[Fact]
	public void EmptyAndNullInput()
	{
		Assert.Empty(CssParser.ParseStyleSheet(null).Rules);
		Assert.Empty(CssParser.ParseStyleSheet(string.Empty).Rules);
		Assert.Empty(CssParser.ParseDeclarationList(null));
	}

	private static string[] Decls(CssStyleRule rule) => rule.Declarations.Select(d => d.Name + ":" + d.Value).ToArray();
}
