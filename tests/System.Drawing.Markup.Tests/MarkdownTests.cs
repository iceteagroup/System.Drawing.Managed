// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using Xunit;

namespace System.Drawing.Markup.Tests;

/// <summary>What Markdown becomes, as the elements the layout gets.</summary>
public class MarkdownTests
{
	[Theory]
	[InlineData("a *b* **c** ***d*** ~~e~~", "<p>a <em>b</em> <strong>c</strong> <em><strong>d</strong></em> <del>e</del></p>")]
	[InlineData("snake_case_name 2 * 3 * 4", "<p>snake_case_name 2 * 3 * 4</p>")]
	[InlineData("**not closed", "<p>**not closed</p>")]
	[InlineData("\\*a\\* &amp; &copy;", "<p>*a* &amp; &#169;</p>")]
	[InlineData("`` a`b `` `*c*`", "<p><code>a`b</code> <code>*c*</code></p>")]
	[InlineData("a  \nb\\\nc\nd", "<p>a<br>b<br>c d</p>")]
	[InlineData("[a *b*](https://x.com/a_b \"t\")", "<p><a href=\"https://x.com/a_b\" title=\"t\">a <em>b</em></a></p>")]
	[InlineData("[a][r] [r]\n\n[r]: /u", "<p>[a][r] [r]</p><p>[r]: /u</p>")]
	[InlineData("<https://x.com> https://y.com/a_b_c.", "<p><a href=\"https://x.com\">https://x.com</a> <a href=\"https://y.com/a_b_c\">https://y.com/a_b_c</a>.</p>")]
	[InlineData("# A #\n\nB\n===\n\nC\n---", "<h1>A</h1><h1>B</h1><h2>C</h2>")]
	[InlineData("a\n\n---\n\nb", "<p>a</p><hr><p>b</p>")]
	[InlineData("> a\nb\n\n> c", "<blockquote><p>a b</p></blockquote><blockquote><p>c</p></blockquote>")]
	[InlineData("- a\n- b\n  - c", "<ul><li>a</li><li>b<ul><li>c</li></ul></li></ul>")]
	[InlineData("- a\n\n- b", "<ul><li><p>a</p></li><li><p>b</p></li></ul>")]
	[InlineData("3. a\n4. b", "<ol start=\"3\"><li>a</li><li>b</li></ol>")]
	public void Text_BecomesElements(string text, string expected) => Assert.Equal(expected, ToElements(text).Replace(" dir=\"auto\"", string.Empty).Replace("\n", " "));

	[Theory]
	[InlineData("<script>alert(1)</script>")]
	[InlineData("a <b onclick=x>b</b> c")]
	public void Html_IsShownAsText(string text)
	{
		using Font font = new("Liberation Sans", 14, GraphicsUnit.Pixel);
		Assert.Equal(text, MarkupDocument.FromMarkdown(text, font).GetText().Trim());
	}

	[Fact]
	public void Table_HasHeaderAndAlignment()
	{
		string html = ToElements("| a | b |\n|---|--:|\n| 1 | 2 \\| 3 |\n| 4 |");
		Assert.Contains("<th", html);
		Assert.Contains("align=\"right\"", html);
		Assert.Contains("2 | 3", html);
		Assert.Equal(4, html.Split("<td").Length - 1);
	}

	[Fact]
	public void Code_KeepsItsText()
	{
		string html = ToElements("```cs\nif (a < b)\n\n\treturn;\n```\n\n    x\n     y");
		Assert.Contains("if (a &lt; b)\n\n\treturn;", html);
		Assert.Contains("x\n y", html);
	}

	[Fact]
	public void Tasks_AreChecked()
	{
		string html = ToElements("- [x] a\n- [ ] b");
		Assert.Contains("data-checked=\"true\"", html);
		Assert.Contains("data-checked=\"false\"", html);
	}

	private static string ToElements(string text)
	{
		SvgElement body = MarkupTree.Create("body");
		foreach (MarkdownBlock block in MarkdownParser.Parse(text))
		{
			MarkupTree.AddBlock(block, body, null);
		}

		return MarkupCase.Write(body);
	}
}
