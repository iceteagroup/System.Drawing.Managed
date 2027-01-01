// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Text;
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

	[Theory]
	[InlineData("font-weight: 900", 900)]
	[InlineData("font-weight: 300", 300)]
	[InlineData("font-weight: 650", 650)]
	[InlineData("font-weight: bold", 700)]
	[InlineData("font-weight: 700", 700)]
	[InlineData("font-weight: 900; font-weight: 400", 400)]
	[InlineData("font-weight: 900; font-weight: 0", 900)]
	[InlineData("font: 900 40px Var", 900)]
	public void FontWeight_IsThatOfTheText(string css, int weight) => AssertWeight($"<p style='{css}'>Hamburg</p>", weight);

	[Theory]
	[InlineData("normal", "bolder", 700)]
	[InlineData("bold", "bolder", 900)]
	[InlineData("200", "bolder", 400)]
	[InlineData("900", "lighter", 700)]
	[InlineData("700", "lighter", 400)]
	[InlineData("400", "lighter", 100)]
	[InlineData("900", "inherit", 900)]
	public void RelativeFontWeight_DependsOnTheParent(string parent, string child, int weight)
		=> AssertWeight($"<div style='font-weight: {parent}'><p style='font-weight: {child}'>Hamburg</p></div>", weight);

	// The font of the document at that weight draws the same. The test font has the weights from 400 to 900.
	private static void AssertWeight(string html, int weight)
	{
		using var fonts = new PrivateFontCollection();
		fonts.AddFontFile(Path.Combine(AppContext.BaseDirectory, "Fonts", "var-r.ttf"));
		FontFamily family = fonts.Families[0];
		html = html.Replace("Var", $"\"{family.Name}\"");
		using Bitmap actual = Draw(html, new Font(family, 40F, GraphicsUnit.Pixel));
		using Bitmap expected = Draw("<p>Hamburg</p>", new Font(family, 40F, GraphicsUnit.Pixel) { Weight = weight });
		using Bitmap other = Draw("<p>Hamburg</p>", new Font(family, 40F, GraphicsUnit.Pixel) { Weight = weight <= 500 ? 900 : 400 });
		Assert.Equal(GetInk(expected), GetInk(actual));
		Assert.NotEqual(GetInk(other), GetInk(actual));

		static Bitmap Draw(string html, Font font)
		{
			MarkupDocument document = MarkupDocument.FromHtml("<style>p { margin: 0 }</style>" + html, font);
			document.Layout(300F);
			var bitmap = new Bitmap(300, 60);
			using Graphics g = Graphics.FromImage(bitmap);
			g.Clear(Color.White);
			g.TextRenderingHint = TextRenderingHint.AntiAlias;
			document.Draw(g, PointF.Empty);
			font.Dispose();
			return bitmap;
		}

		static long GetInk(Bitmap bitmap)
		{
			long ink = 0;
			for (int y = 0; y < bitmap.Height; y++)
			{
				for (int x = 0; x < bitmap.Width; x++)
				{
					ink += 255 - bitmap.GetPixel(x, y).G;
				}
			}

			return ink;
		}
	}

	private static MarkupDocument Create(string html)
	{
		using Font font = new("Liberation Sans", 14, GraphicsUnit.Pixel);
		return MarkupDocument.FromHtml(html, font);
	}
}
