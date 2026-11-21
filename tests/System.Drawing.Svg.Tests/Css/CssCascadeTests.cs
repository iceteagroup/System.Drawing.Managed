// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Css;
using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Tests.Dom;
using Xunit;

namespace System.Drawing.Svg.Tests.Css;

public class CssCascadeTests
{
	[Fact]
	public void AuthorRuleBeatsPresentationAttribute()
	{
		// Even the universal selector (specificity 0) wins over a presentation attribute.
		Assert.Equal("blue", Fill("* { fill: blue }", "fill='red'"));
	}

	[Fact]
	public void PresentationAttributeBeatsUserAgentAndUserNormal()
	{
		Assert.Equal("red", Fill(string.Empty, "fill='red'", userSheet: "rect { fill: green }"));
	}

	[Fact]
	public void InlineBeatsRules()
	{
		Assert.Equal("green", Fill("#r { fill: blue }", "id='r' fill='red' style='fill: green'"));
	}

	[Fact]
	public void AuthorImportantBeatsInlineNormal()
	{
		Assert.Equal("blue", Fill("rect { fill: blue !important }", "style='fill: green'"));
	}

	[Fact]
	public void InlineImportantBeatsAuthorImportant()
	{
		Assert.Equal("green", Fill("#r { fill: blue !important }", "id='r' style='fill: green !important'"));
	}

	[Fact]
	public void UserImportantBeatsInlineImportant()
	{
		Assert.Equal("yellow", Fill("#r { fill: blue !important }", "id='r' style='fill: green !important'", userSheet: "rect { fill: yellow !important }"));
	}

	[Fact]
	public void UserNormalLosesToAuthorNormal()
	{
		Assert.Equal("blue", Fill("rect { fill: blue }", string.Empty, userSheet: "#r { fill: yellow }"));
	}

	[Fact]
	public void ImportantInPresentationAttributeHasNoEffect()
	{
		// Presentation attributes are not CSS declarations: the value is passed through as written and
		// any author rule still wins.
		Assert.Equal("blue", Fill("rect { fill: blue }", "fill='red !important'"));
	}

	[Fact]
	public void SpecificityThenSourceOrder()
	{
		Assert.Equal("blue", Fill("#r { fill: blue } rect.c { fill: red }", "id='r' class='c'"));
		Assert.Equal("red", Fill(".c { fill: blue } rect.c { fill: red }", "class='c'"));
		Assert.Equal("blue", Fill("rect.c { fill: red } svg .c { fill: blue }", "class='c'"));
		Assert.Equal("red", Fill("rect.c { fill: blue } rect.c { fill: red }", "class='c'"));
		Assert.Equal("red", Fill("rect { fill: blue; fill: red }", string.Empty));
		Assert.Equal("blue", Fill("rect { fill: blue !important; fill: red }", string.Empty));
		Assert.Equal("red", Fill(":where(#r) { fill: blue } rect { fill: red }", "id='r'"));
		Assert.Equal("blue", Fill(":is(#r) { fill: blue } rect.c { fill: red }", "id='r' class='c'"));
	}

	[Fact]
	public void LaterStyleSheetsWinTies()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse(
			"<svg xmlns='http://www.w3.org/2000/svg'><style>rect{fill:blue}</style><rect id='r'/><style>rect{fill:red}</style></svg>");
		CssCascade.Apply(model);
		Assert.Equal("red", model.Get("r").Specified["fill"]);
	}

	[Fact]
	public void UserAgentSheetApplies()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse(
			"<svg xmlns='http://www.w3.org/2000/svg' id='root'><defs id='d'/><svg id='inner'/><g id='g'/><symbol id='s' style='display:inline'/></svg>");
		CssCascade.Apply(model);
		Assert.Equal("none", model.Get("d").Specified["display"]);
		Assert.Equal("hidden", model.Get("inner").Specified["overflow"]);
		Assert.False(model.Get("root").Specified.ContainsKey("overflow"));
		Assert.Empty(model.Get("g").Specified);
		Assert.Equal("inline", model.Get("s").Specified["display"]);
	}

	[Fact]
	public void PresentationAttributesOnlyFromSvgElements()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse(
			"<svg xmlns='http://www.w3.org/2000/svg'><x:foo xmlns:x='urn:other' id='f' fill='red' style='stroke: blue'/><rect id='r' fill='red'/></svg>");
		CssCascade.Apply(model);
		Assert.False(model.Get("f").Specified.ContainsKey("fill"));
		Assert.Equal("blue", model.Get("f").Specified["stroke"]);
		Assert.Equal("red", model.Get("r").Specified["fill"]);
	}

	[Fact]
	public void AnimationElementsHaveNoPresentationAttributes()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse(
			"<svg xmlns='http://www.w3.org/2000/svg'><rect id='r'><animate id='an' attributeName='x' fill='freeze'/><set id='s' fill='remove' style='opacity: 0.5'/></rect></svg>");
		CssCascade.Apply(model);
		Assert.False(model.Get("an").Specified.ContainsKey("fill"));
		Assert.False(model.Get("s").Specified.ContainsKey("fill"));
		Assert.Equal("0.5", model.Get("s").Specified["opacity"]);
	}

	[Fact]
	public void OnlyKnownPropertiesAreKept()
	{
		SvgDocumentModel model = Apply("rect { fill: red; background: blue; x: 5; d: path('M0 0') }", "width='10' foo='bar' transform='scale(2)' white-space='pre' style='color: red; margin: 0'");
		SvgElement rect = model.Get("r");
		Assert.Equal(new[] { "color", "fill" }, rect.Specified.Keys.OrderBy(k => k, StringComparer.Ordinal));
	}

	[Fact]
	public void NonPresentationPropertiesComeFromCssOnly()
	{
		// white-space is in the property table but is not a presentation attribute.
		SvgDocumentModel model = Apply("rect { white-space: pre }", "white-space='nowrap'");
		Assert.Equal("pre", model.Get("r").Specified["white-space"]);
	}

	[Fact]
	public void PresentationAttributeValuesAreTrimmed()
	{
		Assert.Equal("red", Fill(string.Empty, "fill='  red  '"));
		Assert.False(Apply(string.Empty, "fill='   '").Get("r").Specified.ContainsKey("fill"));
	}

	[Fact]
	public void CssWideKeywordsAreKeptAsWritten()
	{
		SvgDocumentModel model = Apply("rect { fill: inherit; stroke: initial }", "style='opacity: unset'");
		Assert.Equal("inherit", model.Get("r").Specified["fill"]);
		Assert.Equal("initial", model.Get("r").Specified["stroke"]);
		Assert.Equal("unset", model.Get("r").Specified["opacity"]);
	}

	[Fact]
	public void MarkerShorthand()
	{
		SvgDocumentModel model = Apply("rect { marker: url(#m) } ", "marker-end='none'");
		SvgAttributeMap specified = model.Get("r").Specified;
		Assert.Equal("url(#m)", specified["marker-start"]);
		Assert.Equal("url(#m)", specified["marker-mid"]);
		Assert.Equal("url(#m)", specified["marker-end"]);
		Assert.False(specified.ContainsKey("marker"));
	}

	[Theory]
	[InlineData("12px serif", "normal", "normal", "normal", "normal", "12px", "serif")]
	[InlineData("italic bold 12px/30px Georgia, serif", "italic", "normal", "bold", "normal", "12px", "Georgia, serif")]
	[InlineData("normal small-caps 120%/120% fantasy", "normal", "small-caps", "normal", "normal", "120%", "fantasy")]
	[InlineData("condensed oblique 700 large \"Times New Roman\"", "oblique", "normal", "700", "condensed", "large", "\"Times New Roman\"")]
	[InlineData("10 Arial", "normal", "normal", "normal", "normal", "10", "Arial")]
	[InlineData("inherit", "inherit", "inherit", "inherit", "inherit", "inherit", "inherit")]
	public void FontShorthand(string font, string style, string variant, string weight, string stretch, string size, string family)
	{
		SvgAttributeMap s = Apply("rect { font: " + font + " }", string.Empty).Get("r").Specified;
		Assert.Equal(style, s["font-style"]);
		Assert.Equal(variant, s["font-variant"]);
		Assert.Equal(weight, s["font-weight"]);
		Assert.Equal(stretch, s["font-stretch"]);
		Assert.Equal(size, s["font-size"]);
		Assert.Equal(family, s["font-family"]);
	}

	[Theory]
	[InlineData("serif")]
	[InlineData("bold")]
	[InlineData("12px")]
	[InlineData("12px/")]
	[InlineData("caption")]
	[InlineData("normal normal normal normal normal 12px serif")]
	public void InvalidFontShorthandIsIgnored(string font)
	{
		SvgAttributeMap s = Apply("rect { font: " + font + " }", "font-size='5'").Get("r").Specified;
		Assert.Equal("5", s["font-size"]);
		Assert.False(s.ContainsKey("font-family"));
	}

	[Fact]
	public void FontShorthandResetsLonghandsInSourceOrder()
	{
		SvgAttributeMap s = Apply("rect { font-weight: bold; font: 12px serif } rect { font-family: Arial }", string.Empty).Get("r").Specified;
		Assert.Equal("normal", s["font-weight"]);
		Assert.Equal("Arial", s["font-family"]);
	}

	[Fact]
	public void MediaAndStyleTypeAreHonoured()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse("""
			<svg xmlns='http://www.w3.org/2000/svg'>
			  <style>@media print { rect { fill: blue } } @media screen { rect { stroke: blue } }</style>
			  <style type='text/foo'>rect { opacity: 0.5 }</style>
			  <style media='print'>rect { color: red }</style>
			  <style type='text/css; charset=utf-8' media='screen, print'>rect { stroke-width: 3 }</style>
			  <rect id='r'/>
			</svg>
			""");
		CssCascade.Apply(model);
		SvgAttributeMap s = model.Get("r").Specified;
		Assert.False(s.ContainsKey("fill"));
		Assert.Equal("blue", s["stroke"]);
		Assert.False(s.ContainsKey("opacity"));
		Assert.False(s.ContainsKey("color"));
		Assert.Equal("3", s["stroke-width"]);
	}

	[Fact]
	public void CdataStyleAndComments()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse(
			"<svg xmlns='http://www.w3.org/2000/svg'><style><![CDATA[ rect > x, rect { fill: red } /* } */ ]]></style><rect id='r'/></svg>");
		CssCascade.Apply(model);
		Assert.Equal("red", model.Get("r").Specified["fill"]);
	}

	[Fact]
	public void UseShadowContentIsNotMatched()
	{
		// The cascade sees the document tree only: "use rect" never matches the referenced rect.
		SvgDocumentModel model = SvgTestDocuments.Parse(
			"<svg xmlns='http://www.w3.org/2000/svg'><style>use rect { fill: red }</style><defs><rect id='r'/></defs><use href='#r'/></svg>");
		CssCascade.Apply(model);
		Assert.False(model.Get("r").Specified.ContainsKey("fill"));
	}

	[Fact]
	public void ClassAndIdIndexing()
	{
		SvgDocumentModel model = Apply(".x { fill: red } .y.x { stroke: blue } #r.y { opacity: 0.5 } #other { color: red }", "class='y  x x'");
		SvgAttributeMap s = model.Get("r").Specified;
		Assert.Equal("red", s["fill"]);
		Assert.Equal("blue", s["stroke"]);
		Assert.Equal("0.5", s["opacity"]);
		Assert.False(s.ContainsKey("color"));
	}

	[Theory]
	[InlineData("#g1 rect")]
	[InlineData("#g1 > rect")]
	[InlineData(".main rect")]
	[InlineData(".main .a")]
	[InlineData("svg g.layer.main > :nth-child(2n)")]
	[InlineData("#g2 g")]
	[InlineData("g #g3")]
	[InlineData("#g1 ~ g > *")]
	[InlineData(".main + g text")]
	[InlineData("#nothere rect")]
	[InlineData(".a ~ rect")]
	[InlineData("svg > *")]
	[InlineData("a > rect, #g1 > circle")]
	[InlineData(":is(#g1, #g2) > :first-child")]
	[InlineData("#g2 :not(text)")]
	public void IndexedCascadeAgreesWithBruteForceMatching(string selector)
	{
		const string Svg = """
			<svg xmlns="http://www.w3.org/2000/svg" id="root">
			  <style>SELECTOR { fill: red }</style>
			  <g id="g1" class="layer main"><rect id="r1" class="a b"/><rect id="r2" class="b"/><circle id="c1" class="a"/><rect id="r3"/></g>
			  <g id="g2"><text id="t1">x</text><g id="g3"><rect id="r5" class="a"/></g></g>
			  <a id="a1"><rect id="r4"/></a>
			</svg>
			""";
		SvgDocumentModel model = SvgTestDocuments.Parse(Svg.Replace("SELECTOR", selector));
		CssCascade.Apply(model);
		CssSelectorList list = CssSelectorParser.Parse(selector)!;
		foreach (SvgElement element in SvgTestDocuments.Descendants(model.Root!))
		{
			Assert.True(list.Matches(element) == element.Specified.ContainsKey("fill"), selector + " on " + element);
		}
	}

	[Fact]
	public void ApplyToSingleElementUsesItsAncestors()
	{
		SvgDocumentModel model = SvgTestDocuments.Parse("<svg xmlns='http://www.w3.org/2000/svg'><g id='g' class='k'><rect id='r'/></g></svg>");
		SvgElement rect = model.Get("r");
		CssCascade.ApplyTo(rect, ["#g rect { fill: red } .k > rect { stroke: blue } .x rect { opacity: 0 }"]);
		Assert.Equal("red", rect.Specified["fill"]);
		Assert.Equal("blue", rect.Specified["stroke"]);
		Assert.False(rect.Specified.ContainsKey("opacity"));
	}

	[Fact]
	public void NoRootIsHarmless()
	{
		var model = new SvgDocumentModel(new SvgLoadOptions());
		CssCascade.Apply(model);
	}

	[Fact]
	public void HundredThousandElementsAreFast()
	{
		var css = new global::System.Text.StringBuilder();
		for (int i = 0; i < 200; i++)
		{
			css.Append(".c").Append(i).Append(" { fill: red } #id").Append(i).Append(" > rect { stroke: blue } g.c").Append(i).Append(" rect:nth-child(2n) { opacity: .5 }\n");
		}

		css.Append("rect { stroke-width: 2 } * { color: red } g > rect:first-child { fill: green }");
		var svg = new global::System.Text.StringBuilder("<svg xmlns='http://www.w3.org/2000/svg'><style>").Append(css).Append("</style>");
		for (int g = 0; g < 1000; g++)
		{
			svg.Append("<g id='id").Append(g).Append("' class='c").Append(g % 200).Append("'>");
			for (int r = 0; r < 100; r++)
			{
				svg.Append("<rect class='c").Append(r).Append("' fill='blue'/>");
			}

			svg.Append("</g>");
		}

		svg.Append("</svg>");
		SvgDocumentModel model = SvgTestDocuments.Parse(svg.ToString());
		var watch = Diagnostics.Stopwatch.StartNew();
		CssCascade.Apply(model);
		watch.Stop();
		SvgElement first = model.Get("id0").ChildElements.First();
		Assert.Equal("green", first.Specified["fill"]);
		Assert.True(watch.ElapsedMilliseconds < 5000, "cascade took " + watch.ElapsedMilliseconds + " ms");
	}

	[Fact]
	public void EndToEndRuleBeatsPresentationAttribute()
	{
		SvgDocument doc = SvgDocument.Parse("<svg xmlns='http://www.w3.org/2000/svg'><style>.c { fill: #00ff00 }</style><rect id='r' class='c' fill='red'/></svg>");
		Assert.Equal(Color.FromArgb(0, 255, 0).ToArgb(), doc.Model.Get("r").Style.Fill.Color.ToArgb());
	}

	[Fact]
	public void EndToEndInlineAndImportant()
	{
		SvgDocument doc = SvgDocument.Parse("""
			<svg xmlns='http://www.w3.org/2000/svg'>
			  <style>#a { fill: blue } #b { fill: blue !important } #c { fill: blue !important }</style>
			  <rect id='a' fill='red' style='fill: lime'/>
			  <rect id='b' style='fill: lime'/>
			  <rect id='c' style='fill: lime !important'/>
			  <g fill='lime'><rect id='d'/></g>
			  <g style='fill: lime'><rect id='e' fill='inherit'/></g>
			</svg>
			""");
		int lime = Color.FromArgb(0, 255, 0).ToArgb();
		int blue = Color.FromArgb(0, 0, 255).ToArgb();
		Assert.Equal(lime, doc.Model.Get("a").Style.Fill.Color.ToArgb());
		Assert.Equal(blue, doc.Model.Get("b").Style.Fill.Color.ToArgb());
		Assert.Equal(lime, doc.Model.Get("c").Style.Fill.Color.ToArgb());
		Assert.Equal(lime, doc.Model.Get("d").Style.Fill.Color.ToArgb());
		Assert.Equal(lime, doc.Model.Get("e").Style.Fill.Color.ToArgb());
	}

	[Fact]
	public void EndToEndUserStyleSheet()
	{
		SvgDocument doc = SvgDocument.Parse(
			"<svg xmlns='http://www.w3.org/2000/svg'><rect id='r' style='fill: red !important'/></svg>",
			new SvgLoadOptions { UserStyleSheet = "rect { fill: #0000ff !important }" });
		Assert.Equal(Color.FromArgb(0, 0, 255).ToArgb(), doc.Model.Get("r").Style.Fill.Color.ToArgb());
	}

	[Fact]
	public void EndToEndFontShorthand()
	{
		SvgDocument doc = SvgDocument.Parse("<svg xmlns='http://www.w3.org/2000/svg'><style>text { font: bold 20px serif }</style><text id='t'>x</text></svg>");
		Assert.Equal(20f, doc.Model.Get("t").Style.FontSize, 3);
	}

	private static string? Fill(string css, string attributes, string? userSheet = null)
	{
		SvgDocumentModel model = Apply(css, attributes, userSheet);
		return model.Get("r").Specified.TryGetValue("fill", out string? value) ? value : null;
	}

	private static SvgDocumentModel Apply(string css, string attributes, string? userSheet = null)
	{
		if (!attributes.Contains("id="))
		{
			attributes = "id='r' " + attributes;
		}

		SvgDocumentModel model = SvgTestDocuments.Parse(
			"<svg xmlns='http://www.w3.org/2000/svg'><style><![CDATA[" + css + "]]></style><rect " + attributes + "/></svg>",
			new SvgLoadOptions { UserStyleSheet = userSheet });
		CssCascade.Apply(model);
		return model;
	}
}
