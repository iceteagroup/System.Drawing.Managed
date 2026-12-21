// Copyright (c) Ice Tea Group LLC.

using Xunit;

namespace System.Drawing.Markup.Tests;

/// <summary>Reading HTML that is not well formed, as browsers do, and styling it.</summary>
public class HtmlTests
{
	[Theory]
	[InlineData("<p>a<p>b", "<p>a</p><p>b</p>")]
	[InlineData("<ul><li>a<li>b</ul>c", "<ul><li>a</li><li>b</li></ul>c")]
	[InlineData("<table><tr><td>a<td>b<tr><td>c</table>", "<table><tbody><tr><td>a</td><td>b</td></tr><tr><td>c</td></tr></tbody></table>")]
	[InlineData("a<br/>b<IMG SRC=x>", "a<br>b<img src=\"x\">")]
	[InlineData("a &lt; b &amp;amp; &#65;&#x42; &unknown;", "a &lt; b &amp;amp; AB &amp;unknown;")]
	[InlineData("a<!-- <b>x</b> -->b", "ab")]
	[InlineData("a < b", "a &lt; b")]
	[InlineData("</div>a</p>", "a")]
	public void Html_BecomesElements(string html, string expected)
		=> Assert.Equal(expected, MarkupCase.Write(HtmlReader.Read(html, [])));

	[Fact]
	public void ScriptsAndHidden_AreNotShown()
		=> Assert.Equal("shown", Create("<title>t</title><script>if (a < b) x()</script><style>p{}</style><p hidden>h</p><p style='display:none'>n</p><p>shown</p>").GetText().Trim());

	[Fact]
	public void Rules_FollowTheCascade()
	{
		// The size of the text tells which rule won.
		float Height(string html) => Create(html).Layout(500).Height;
		const string Style = "<style>* { margin: 0; line-height: 1 } p { font-size: 10px } .a { font-size: 20px } #b { font-size: 30px } p { font-size: 11px } i > p { font-size: 40px }</style>";
		Assert.Equal(11F, Height(Style + "<p>x</p>"));
		Assert.Equal(20F, Height(Style + "<p class='c a'>x</p>"));
		Assert.Equal(30F, Height(Style + "<p class=a id=b>x</p>"));
		Assert.Equal(50F, Height(Style + "<p class=a id=b style='font-size:50px'>x</p>"));
	}

	[Fact]
	public void StyleSheetOfTheStyle_Applies()
	{
		using Font font = new("Liberation Sans", 14, GraphicsUnit.Pixel);
		var style = new MarkupStyle { StyleSheet = "p { margin: 0; line-height: 40px }" };
		Assert.Equal(40F, MarkupDocument.FromHtml("<p>a", font, style).Layout(100).Height);
		Assert.Equal(40F, MarkupDocument.FromMarkdown("a", font, style).Layout(100).Height);
	}

	private static MarkupDocument Create(string html)
	{
		using Font font = new("Liberation Sans", 14, GraphicsUnit.Pixel);
		return MarkupDocument.FromHtml(html, font);
	}
}
