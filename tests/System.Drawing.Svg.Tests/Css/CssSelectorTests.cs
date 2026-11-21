// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Css;
using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Tests.Dom;
using Xunit;

namespace System.Drawing.Svg.Tests.Css;

public class CssSelectorTests
{
	private const string Document = """
		<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" id="root" xml:lang="en-US">
		  <g id="g1" class="layer main">
		    <rect id="r1" class="a b" data-x="hello world" lang="fr"/>
		    <rect id="r2" class="b" data-x="Hello"/>
		    <circle id="c1" class="a"/>
		    <rect id="r3" data-x="hello-there"/>
		    <path id="p1"/>
		  </g>
		  <g id="g2">
		    <text id="t1">x</text>
		    <use id="u1" xlink:href="#r1"/>
		    <g id="g3"></g>
		    <g id="g4">  </g>
		  </g>
		  <a id="a1" href="http://example.com"><rect id="r4"/></a>
		  <linearGradient id="LG"/>
		</svg>
		""";

	private static readonly SvgDocumentModel Model = SvgTestDocuments.Parse(Document);

	[Theory]
	[InlineData("rect", "r1 r2 r3 r4")]
	[InlineData("RECT", "")]
	[InlineData("linearGradient", "LG")]
	[InlineData("lineargradient", "")]
	[InlineData("*", "root g1 r1 r2 c1 r3 p1 g2 t1 u1 g3 g4 a1 r4 LG")]
	[InlineData("svg|rect", "r1 r2 r3 r4")]
	[InlineData("*|rect", "r1 r2 r3 r4")]
	[InlineData("|rect", "r1 r2 r3 r4")]
	[InlineData("#r1", "r1")]
	[InlineData("#R1", "")]
	[InlineData(".a", "r1 c1")]
	[InlineData(".A", "")]
	[InlineData(".a.b", "r1")]
	[InlineData("rect.b", "r1 r2")]
	[InlineData(".layer.main", "g1")]
	public void TypeIdClass(string selector, string expected) => AssertMatches(selector, expected);

	[Theory]
	[InlineData("[data-x]", "r1 r2 r3")]
	[InlineData("[DATA-X]", "")]
	[InlineData("[data-x=Hello]", "r2")]
	[InlineData("[data-x=hello i]", "r2")]
	[InlineData("[data-x='hello' s]", "")]
	[InlineData("[data-x~=world]", "r1")]
	[InlineData("[data-x~=hello]", "r1")]
	[InlineData("[data-x~='']", "")]
	[InlineData("[data-x|=hello]", "r3")]
	[InlineData("[data-x^=hel]", "r1 r3")]
	[InlineData("[data-x^=HEL i]", "r1 r2 r3")]
	[InlineData("[data-x^='']", "")]
	[InlineData("[data-x$=ld]", "r1")]
	[InlineData("[data-x*='o w']", "r1")]
	[InlineData("[ data-x = \"Hello\" ]", "r2")]
	[InlineData("[xlink|href]", "u1 a1")]
	[InlineData("[*|href]", "u1 a1")]
	[InlineData("[href]", "a1")]
	[InlineData("[xlink|href='#r1']", "u1")]
	[InlineData("[id=g1] > rect", "r1 r2 r3")]
	public void Attributes(string selector, string expected) => AssertMatches(selector, expected);

	[Theory]
	[InlineData("g rect", "r1 r2 r3")]
	[InlineData("svg rect", "r1 r2 r3 r4")]
	[InlineData("svg > rect", "")]
	[InlineData("a > rect", "r4")]
	[InlineData("svg>g>rect", "r1 r2 r3")]
	[InlineData("rect + rect", "r2")]
	[InlineData("rect+circle", "c1")]
	[InlineData("rect ~ rect", "r2 r3")]
	[InlineData("circle ~ *", "r3 p1")]
	[InlineData("#g1 ~ g rect", "")]
	[InlineData("#g1 ~ a rect", "r4")]
	[InlineData("svg g > .b + circle", "c1")]
	[InlineData("svg g > .a + circle", "")]
	[InlineData("svg   g\n\trect.b", "r1 r2")]
	public void Combinators(string selector, string expected) => AssertMatches(selector, expected);

	[Theory]
	[InlineData(":root", "root")]
	[InlineData("svg:not(:root)", "")]
	[InlineData("#g1 > :first-child", "r1")]
	[InlineData("#g1 > :last-child", "p1")]
	[InlineData(":only-child", "root r4")]
	[InlineData(":root:first-child:last-child", "root")]
	[InlineData("#g1 > :nth-child(2)", "r2")]
	[InlineData("#g1 > :nth-child(odd)", "r1 c1 p1")]
	[InlineData("#g1 > :nth-child(even)", "r2 r3")]
	[InlineData("#g1 > :nth-child(2n+1)", "r1 c1 p1")]
	[InlineData("#g1 > :nth-child( 2n + 1 )", "r1 c1 p1")]
	[InlineData("#g1 > :nth-child(-n+2)", "r1 r2")]
	[InlineData("#g1 > :nth-child(n+4)", "r3 p1")]
	[InlineData("#g1 > :nth-child(0n+3)", "c1")]
	[InlineData("#g1 > :nth-child(-2n-1)", "")]
	[InlineData("#g1 > :nth-last-child(1)", "p1")]
	[InlineData("#g1 > :nth-last-child(-n+2)", "r3 p1")]
	[InlineData("#g1 > :nth-child(2 of rect)", "r2")]
	[InlineData("#g1 > :nth-child(3 of rect)", "r3")]
	[InlineData("#g1 > :nth-child(odd of .a, .b)", "r1 c1")]
	[InlineData("#g1 > :nth-last-child(1 of rect)", "r3")]
	[InlineData("rect:first-of-type", "r1 r4")]
	[InlineData("rect:last-of-type", "r3 r4")]
	[InlineData(":only-of-type", "root c1 p1 t1 u1 a1 r4 LG")]
	[InlineData("rect:nth-of-type(2)", "r2")]
	[InlineData("rect:nth-last-of-type(2)", "r2")]
	[InlineData("g:empty", "g3 g4")]
	[InlineData("text:empty", "")]
	[InlineData("rect:empty", "r1 r2 r3 r4")]
	[InlineData("a:link", "a1")]
	[InlineData(":any-link", "a1")]
	public void StructuralPseudoClasses(string selector, string expected) => AssertMatches(selector, expected);

	[Theory]
	[InlineData("rect:not(.a)", "r2 r3 r4")]
	[InlineData("rect:not(.a, .b)", "r3 r4")]
	[InlineData("rect:not(g > *)", "r4")]
	[InlineData(":is(circle, path)", "c1 p1")]
	[InlineData(":where(circle, path)", "c1 p1")]
	[InlineData(":is(circle, ..bad, path)", "c1 p1")]
	[InlineData(":is(..bad)", "")]
	[InlineData(":matches(#r1)", "r1")]
	[InlineData(":not(:not(#r2))", "r2")]
	[InlineData("#g1 :is(rect + rect)", "r2")]
	[InlineData("rect:lang(fr)", "r1")]
	[InlineData("rect:lang(en)", "r2 r3 r4")]
	public void LogicalPseudoClasses(string selector, string expected) => AssertMatches(selector, expected);

	[Theory]
	[InlineData("rect:hover")]
	[InlineData("rect:active")]
	[InlineData("rect:focus")]
	[InlineData("a:visited")]
	[InlineData(":target")]
	[InlineData("rect::before")]
	[InlineData("rect:before")]
	[InlineData("rect::first-line")]
	[InlineData("text::selection")]
	[InlineData("rect::part(x)")]
	public void DynamicPseudoClassesAndPseudoElementsNeverMatch(string selector)
	{
		Assert.NotNull(CssSelectorParser.Parse(selector));
		AssertMatches(selector, string.Empty);
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("rect,")]
	[InlineData(",rect")]
	[InlineData("rect >")]
	[InlineData("> rect")]
	[InlineData("rect > > circle")]
	[InlineData("#123")]
	[InlineData(".")]
	[InlineData(".1a")]
	[InlineData("[")]
	[InlineData("[x")]
	[InlineData("[x=]")]
	[InlineData("[x=a b]")]
	[InlineData("[x=a q]")]
	[InlineData("[x!=a]")]
	[InlineData(":unknown")]
	[InlineData(":unknown-fn(x)")]
	[InlineData(":nth-child(foo)")]
	[InlineData(":nth-child(2n+)")]
	[InlineData(":nth-child(n n)")]
	[InlineData(":nth-of-type(1 of rect)")]
	[InlineData(":not()")]
	[InlineData(":not(..bad)")]
	[InlineData("rect{")]
	[InlineData("a|")]
	public void InvalidSelectors(string selector)
	{
		Assert.Null(CssSelectorParser.Parse(selector));
	}

	[Theory]
	[InlineData("*", 0, 0, 0)]
	[InlineData("rect", 0, 0, 1)]
	[InlineData("svg|rect", 0, 0, 1)]
	[InlineData("*|*", 0, 0, 0)]
	[InlineData(".a", 0, 1, 0)]
	[InlineData("#a", 1, 0, 0)]
	[InlineData("[x]", 0, 1, 0)]
	[InlineData(":first-child", 0, 1, 0)]
	[InlineData(":hover", 0, 1, 0)]
	[InlineData("rect::before", 0, 0, 2)]
	[InlineData("rect:before", 0, 0, 2)]
	[InlineData("g > rect + circle ~ path", 0, 0, 4)]
	[InlineData("svg g.a#b[x]:first-child", 1, 3, 2)]
	[InlineData(":not(#a, .b)", 1, 0, 0)]
	[InlineData(":not(.b)", 0, 1, 0)]
	[InlineData(":is(.a, #b, rect)", 1, 0, 0)]
	[InlineData(":is(.a, ..bad)", 0, 1, 0)]
	[InlineData(":where(#a, .b)", 0, 0, 0)]
	[InlineData("rect:where(#a)", 0, 0, 1)]
	[InlineData(":nth-child(2n)", 0, 1, 0)]
	[InlineData(":nth-child(2n of .a, #b)", 1, 1, 0)]
	[InlineData(":nth-of-type(2)", 0, 1, 0)]
	[InlineData(":lang(en)", 0, 1, 0)]
	[InlineData(":root", 0, 1, 0)]
	public void Specificity(string selector, int a, int b, int c)
	{
		CssSelectorList list = CssSelectorParser.Parse(selector)!;
		Assert.NotNull(list);
		Assert.Equal((a, b, c), CssSpecificity.Split(list.Selectors[0].Specificity));
	}

	[Fact]
	public void SpecificityOrdering()
	{
		int Spec(string s) => CssSelectorParser.Parse(s)!.Selectors[0].Specificity;
		Assert.True(Spec("#a") > Spec(".a.b.c.d.e.f.g.h.i.j.k"));
		Assert.True(Spec(".a") > Spec("svg g rect circle path"));
		Assert.True(Spec("rect.a") > Spec(".a"));
	}

	[Theory]
	[InlineData("odd", 2, 1)]
	[InlineData("EVEN", 2, 0)]
	[InlineData("3", 0, 3)]
	[InlineData("-3", 0, -3)]
	[InlineData("n", 1, 0)]
	[InlineData("-n", -1, 0)]
	[InlineData("+n", 1, 0)]
	[InlineData("2n", 2, 0)]
	[InlineData("2n+1", 2, 1)]
	[InlineData("2n-1", 2, -1)]
	[InlineData("-2n- 1", -2, -1)]
	[InlineData("+3n + 4", 3, 4)]
	[InlineData("-n-1", -1, -1)]
	[InlineData("N+1", 1, 1)]
	public void AnPlusB(string text, int a, int b)
	{
		List<CssToken> tokens = CssTokenizer.Tokenize(text);
		Assert.True(CssSelectorParser.TryParseAnPlusB(tokens, 0, tokens.Count - 1, out int pa, out int pb));
		Assert.Equal((a, b), (pa, pb));
	}

	[Fact]
	public void NthPositionMath()
	{
		Assert.True(CssNthSelector.MatchesPosition(2, 1, 5));
		Assert.False(CssNthSelector.MatchesPosition(2, 1, 4));
		Assert.True(CssNthSelector.MatchesPosition(-1, 3, 1));
		Assert.False(CssNthSelector.MatchesPosition(-1, 3, 4));
		Assert.True(CssNthSelector.MatchesPosition(0, 2, 2));
		Assert.False(CssNthSelector.MatchesPosition(2, int.MinValue, 1));
	}

	[Fact]
	public void ManySiblingsAreFast()
	{
		var builder = new global::System.Text.StringBuilder("<svg xmlns='http://www.w3.org/2000/svg'><g id='g'>");
		for (int i = 0; i < 20_000; i++)
		{
			builder.Append("<rect/><circle/>");
		}

		builder.Append("</g></svg>");
		SvgDocumentModel model = SvgTestDocuments.Parse(builder.ToString());
		CssSelectorList selector = CssSelectorParser.Parse("rect:nth-of-type(3n) ~ circle:nth-last-child(2n+1)")!;
		var context = new CssMatchContext();
		var watch = Diagnostics.Stopwatch.StartNew();
		int count = model.Get("g").ChildElements.Count(e => selector.Matches(e, context));
		Assert.True(count > 0);
		Assert.True(watch.ElapsedMilliseconds < 5000, "took " + watch.ElapsedMilliseconds + " ms");
	}

	private static void AssertMatches(string selector, string expected)
	{
		CssSelectorList? list = CssSelectorParser.Parse(selector);
		Assert.NotNull(list);
		var context = new CssMatchContext();
		IEnumerable<SvgElement> all = new[] { Model.Root! }.Concat(SvgTestDocuments.Descendants(Model.Root!));
		string actual = string.Join(" ", all.Where(e => list!.Matches(e, context)).Select(e => e.Id));
		Assert.Equal(expected, actual);
	}
}
