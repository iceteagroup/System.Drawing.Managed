// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Svg.Dom;
using Xunit;

namespace System.Drawing.Markup.Tests;

/// <summary>What the application adds to a document: colors of code, and tags of its own.</summary>
public class ExtensionTests : IDisposable
{
	private const string Code = "var x = 1;\n\nreturn \"a long text that has to wrap\";";

	private readonly Font font = new("Liberation Sans", 14, GraphicsUnit.Pixel);

	public void Dispose() => this.font.Dispose();

	[Theory]
	[InlineData("```cs title\nvar x;\r\nx\n```", true, "cs", "var x;\nx")]
	[InlineData("    var x;", true, "", "var x;")]
	[InlineData("- a\n\n  ```js\n  b\n  ```", true, "js", "b")]
	[InlineData("<pre><code class='big language-c#'>a &lt; b\r\nc</code></pre>", false, "c#", "a < b\nc")]
	[InlineData("<pre><code class='lang-js'>a</code></pre>", false, "js", "a")]
	[InlineData("<pre><code>a</code></pre>", false, "", "a")]
	public void Highlighter_GetsTheLanguageAndTheCode(string text, bool isMarkdown, string language, string code)
	{
		var calls = new List<(string, string)>();
		var style = new MarkupStyle
		{
			CodeHighlighter = (l, c) =>
			{
				calls.Add((l, c));
				return null;
			},
		};
		string shown = this.Create(text, isMarkdown, style).GetText();
		Assert.Equal((language, code), Assert.Single(calls));
		Assert.Equal(this.Create(text, isMarkdown, new MarkupStyle()).GetText(), shown);
	}

	[Theory]
	[InlineData("`a` b", true)]
	[InlineData("```chart\n1\n```", true)]
	[InlineData("<p><code>a</code></p><pre>b</pre><pre><code><b>c</b></code></pre>", false)]
	public void Highlighter_IsOnlyForCodeBlocks(string text, bool isMarkdown)
		=> this.Create(text, isMarkdown, new MarkupStyle { ObjectNames = { "chart" }, CodeHighlighter = (_, _) => throw new InvalidOperationException() });

	[Theory]
	[InlineData(400)]
	[InlineData(120)]
	public void Highlighter_ChangesOnlyTheLook(int width)
	{
		string text = "a\n\n```cs\n" + Code + "\n```\n\nb";
		MarkupDocument plain = this.Create(text, true, new MarkupStyle());
		MarkupDocument colored = this.Create(text, true, new MarkupStyle { CodeHighlighter = (_, _) => [new(0, 3, Color.Red), new(13, 5, Color.Blue, FontStyle.Underline, Color.Yellow)] });
		Assert.Equal(plain.Layout(width), colored.Layout(width));
		Assert.Equal(plain.GetText(), colored.GetText());
		int start = plain.GetText().IndexOf("var", StringComparison.Ordinal);
		Assert.Equal(plain.GetTextBounds(start, Code.Length).Length, colored.GetTextBounds(start, Code.Length).Length);

		using Bitmap a = Draw(plain, width), b = Draw(colored, width);
		Assert.DoesNotContain(Color.Red.ToArgb(), Pixels(a));
		Assert.Contains(Pixels(b), p => Color.FromArgb(p) is { R: > 200, G: < 120, B: < 120 });
		Assert.Contains(Color.Yellow.ToArgb(), Pixels(b));
	}

	[Theory]
	[InlineData("0,1;1,2", "[a][bc]def")]
	[InlineData("3,2;0,1", "[a]bc[de]f")]
	[InlineData("0,3;2,3", "[abc][de]f")]
	[InlineData("-2,3;5,100;50,1;3,0;4,-1", "[a]bcde[f]")]
	[InlineData("1,2147483647", "a[bcdef]")]
	[InlineData("", "abcdef")]
	public void Highlights_OfAnyKind_KeepTheCode(string parts, string expected)
	{
		var style = new MarkupStyle
		{
			CodeHighlighter = (_, _) => parts.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split(',')).Select(p => new MarkupHighlight(int.Parse(p[0]), int.Parse(p[1]), Color.Red)),
		};
		string html = Extend("```\nabcdef\n```", true, style);
		Assert.Equal($"<pre><code>{expected.Replace("[", "<span style=\"color:#ff0000ff;\">").Replace("]", "</span>")}</code></pre>", html);
	}

	[Fact]
	public void Highlights_DoNotCutACharacter()
		=> Assert.DoesNotContain("&#xFFFD;", Extend("```\na😀b\n```", true, new MarkupStyle { CodeHighlighter = (_, _) => [new(0, 2, Color.Red), new(2, 2, Color.Blue)] }).Replace("\uFFFD", "&#xFFFD;"));

	[Theory]
	[InlineData("a <x id=\"5\" B='c &amp; d' e>f **g** h</x> i", "x|id=5,b=c & d,e=|f g h")]
	[InlineData("a <X/> b", "x||")]
	[InlineData("a <x id='/' /> b", "x|id=/|")]
	[InlineData("<x>a <x>b</x> c</x>", "x||a b c;x||b")]
	public void Handler_GetsTheTag(string text, string expected)
	{
		foreach (bool isMarkdown in new[] { true, false })
		{
			var calls = new List<string>();
			var style = new MarkupStyle
			{
				TagHandlers =
				{
					["x"] = tag =>
					{
						calls.Add($"{tag.Name}|{string.Join(",", tag.Attributes.Select(a => a.Key + "=" + a.Value))}|{tag.Text}");
						return MarkupTagContent.FromContent();
					},
				},
			};
			this.Create(isMarkdown ? text : text.Replace("**g**", "<b>g</b>"), isMarkdown, style);
			Assert.Equal(expected, string.Join(";", calls));
		}
	}

	[Theory]
	[InlineData("a <x>b</x> <y>c</y>", "a <x>[b]</x> <y>c</y>")]
	[InlineData("a <x>b", "a <x>b")]
	[InlineData("a b</x> c", "a b</x> c")]
	[InlineData("a <x b", "a <x b")]
	[InlineData("<x>a <x>b</x>", "<x>a <x>[b]</x>")]
	[InlineData("<x>a <z>b</x> c</z>", "<x>[a <z>b]</x> c</z>")]
	[InlineData("`<x>a</x>` \\<x>b</x>", "<x>a</x> <x>b</x>")]
	[InlineData("*a <x>b* c</x>", "*a <x>[b* c]</x>")]
	[InlineData("<x>[a</x>](b)", "<x>[[a]</x>](b)")]
	[InlineData("<x>a\n\nb</x>", "<x>a\nb</x>")]
	[InlineData("<xy>a</xy> <https://x.com>", "<xy>a</xy> https://x.com")]
	public void Markdown_ReadsOnlyWholeTagsOfTheApplication(string text, string expected)
	{
		// The brackets are the handler's; the tags around them are put back to see where it was.
		var style = new MarkupStyle
		{
			TagHandlers =
			{
				["x"] = tag => MarkupTagContent.FromText("<x>[" + tag.Text + "]</x>"),
				["z"] = _ => MarkupTagContent.FromText("never: it is not closed inside x"),
			},
		};
		Assert.Equal(expected, this.Create(text, true, style).GetText());
	}

	[Fact]
	public void Markdown_HasTagsWhereverTextIs()
	{
		var style = new MarkupStyle { TagHandlers = { ["x"] = tag => MarkupTagContent.FromText("!" + tag.Text) } };
		Assert.Equal("!a\n!b\n!c\n!d\te\n!f g", this.Create("# <x>a</x>\n\n> <x>b</x>\n\n- <x>c</x>\n\n| <x>d</x> | e |\n|---|---|\n\n**<x>f</x>** g", true, style).GetText());
	}

	[Theory]
	[InlineData("a <x id=\"1\">b *c*</x> d")]
	[InlineData("<x/>")]
	[InlineData("<x>a <x>b</x></x>")]
	public void Null_LeavesTheTagAsItWas(string text)
	{
		var none = new MarkupStyle { TagHandlers = { ["x"] = _ => null } };
		Assert.Equal(this.Create(text, true, new MarkupStyle()).GetText(), this.Create(text, true, none).GetText());
		string html = text.Replace("/>", "></x>");
		Assert.Equal(Extend(html, false, new MarkupStyle()), Extend(html, false, none));
	}

	[Fact]
	public void Content_BecomesElements()
	{
		var style = new MarkupStyle
		{
			TagHandlers =
			{
				["keep"] = _ => MarkupTagContent.FromContent("color:red"),
				["text"] = _ => MarkupTagContent.FromText("<b>", "color:red"),
				["swap"] = _ => MarkupTagContent.FromHtml("<style>p{}</style><i>n</i><keep>m</keep>"),
				["video"] = _ => MarkupTagContent.FromText("v"),
			},
		};
		Assert.Equal("<keep class=\"c\" style=\"color:red\">a <b>b</b></keep>", Extend("<keep class=c>a <b>b</b></keep>", false, style));
		Assert.Equal("<keep style=\"top:0;color:red\">a</keep>", Extend("<keep style='top:0'>a</keep>", false, style));
		Assert.Equal("<p dir=\"auto\"><keep class=\"c\" style=\"color:red\">a <strong>b</strong></keep></p>", Extend("<keep class=c style='top:0'>a **b**</keep>", true, style));
		Assert.Equal("<text style=\"color:red\">&lt;b&gt;</text>", Extend("<text>a</text>", false, style));
		Assert.Equal("<span>v</span>", Extend("<video>a</video>", false, style));
		Assert.Equal("<p><swap><i>n</i><keep>m</keep></swap></p>", Extend("<swap>a</swap>", true, style).Replace(" dir=\"auto\"", string.Empty));
	}

	[Fact]
	public void StyleSheet_AppliesToTheTags()
	{
		var style = new MarkupStyle { StyleSheet = "x[big] { display: block; line-height: 90px }", TagHandlers = { ["x"] = _ => MarkupTagContent.FromContent() } };
		Assert.InRange(this.Create("<x big>a</x>", true, style).Layout(200).Height, 90F, 110F);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Object_LeavesRoom(bool isMarkdown)
	{
		var data = new object();
		var style = new MarkupStyle { TagHandlers = { ["spark"] = tag => MarkupTagContent.FromObject(new SizeF(60, 30), data, tag.Attributes.ContainsKey("block")) } };
		MarkupDocument document = this.Create("a <spark title='t'>1,2</spark> b", isMarkdown, style);
		document.Layout(300);
		MarkupObject item = Assert.Single(document.Objects);
		Assert.Equal(("spark", "t", "1,2", true), (item.Name, item.Info, item.Text, item.IsComplete));
		Assert.Same(data, item.Tag);
		Assert.Equal(new SizeF(60, 30), item.Bounds.Size);

		// The object has a position in the text, which GetText leaves out.
		RectangleF a = document.GetTextBounds(0, 1).Single(), b = document.GetTextBounds(document.TextLength - 1, 1).Single();
		Assert.InRange(item.Bounds.X, a.Right, a.Right + 10F);
		Assert.InRange(b.X, item.Bounds.Right, item.Bounds.Right + 10F);

		document = this.Create("a <spark block/> b", isMarkdown, style);
		document.Layout(300);
		item = Assert.Single(document.Objects);
		Assert.Equal("a\n\nb", document.GetText());
		Assert.Equal(0F, item.Bounds.X);
		Assert.True(document.GetTextBounds(document.TextLength - 1, 1).Single().Y >= item.Bounds.Bottom);
	}

	[Theory]
	[InlineData(1)]
	[InlineData(9)]
	public void Append_IsTheSameAsAllAtOnce(int step)
	{
		const string Text = "a <x id='1'>b</x>\n\n<o/> c\n\n```cs\nvar a;\nvar b;\n```\n\n- <x>d</x>\n- e <o/>\n\nf";
		MarkupStyle Style() => new()
		{
			CodeHighlighter = (_, code) => code.Length < 3 ? null : [new(0, 3, Color.Blue)],
			TagHandlers = { ["x"] = tag => MarkupTagContent.FromText("@" + tag.Text, "color:red"), ["o"] = _ => MarkupTagContent.FromObject(new SizeF(20, 20)) },
		};
		MarkupDocument grown = this.Create(string.Empty, true, Style()), whole = this.Create(Text, true, Style());
		MarkupObject? first = null;
		for (int i = 0; i < Text.Length; i += step)
		{
			grown.Append(Text.Substring(i, Math.Min(step, Text.Length - i)));
			grown.Layout(200);
			first ??= grown.Objects.FirstOrDefault();
			if (first is not null)
			{
				Assert.Same(first, grown.Objects[0]);
				first.Size = new SizeF(40, 20);
			}
		}

		whole.Objects[0].Size = new SizeF(40, 20);
		Assert.Equal(whole.Layout(200), grown.Layout(200));
		Assert.Equal(whole.GetText(), grown.GetText());
		Assert.Equal(whole.Objects.Select(o => o.Bounds), grown.Objects.Select(o => o.Bounds));
		using Bitmap a = Draw(whole, 200), b = Draw(grown, 200);
		Assert.Equal(Pixels(a), Pixels(b));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Restyle_UsesTheNewFunctions(bool isMarkdown)
	{
		const string Text = "a <x>b</x>";
		MarkupDocument document = this.Create(Text, isMarkdown, new MarkupStyle());
		string plain = document.GetText();
		document.Restyle(this.font, new MarkupStyle { TagHandlers = { ["X"] = _ => MarkupTagContent.FromText("1") } });
		Assert.Equal("a 1", document.GetText());
		document.Restyle(this.font, new MarkupStyle { TagHandlers = { ["x"] = tag => MarkupTagContent.FromText(tag.Text + "2") } });
		Assert.Equal("a b2", document.GetText());
		document.Restyle(this.font);
		Assert.Equal(plain, document.GetText());
	}

	public static TheoryData<string> HostileTexts() => new()
	{
		Repeat("<x>", 30_000),
		Repeat("<x>", 20_000) + Repeat("</x>", 20_000),
		Repeat("<x>", 20_000) + Repeat("</y>", 20_000),
		Repeat("<x><y></x>", 10_000),
		Repeat("<x ", 30_000),
		Repeat("<x a=\"", 20_000),
		Repeat("<x a='\"", 20_000),
		Repeat("<x>[", 20_000) + Repeat("</x>](a)", 10_000),
		Repeat("*<x>", 20_000) + Repeat("*</x>", 10_000),
		Repeat("<x/>", 20_000),
	};

	[Theory]
	[MemberData(nameof(HostileTexts))]
	public void HostileTags_TakeTimeInProportion(string text)
	{
		var style = new MarkupStyle { TagHandlers = { ["x"] = _ => MarkupTagContent.FromContent(), ["y"] = _ => null } };
		foreach (bool isMarkdown in new[] { true, false })
		{
			var watch = Stopwatch.StartNew();
			this.Create(text, isMarkdown, style).Layout(300);
			Assert.InRange(watch.Elapsed.TotalSeconds, 0, 10);
		}
	}

	private static string Repeat(string text, int count) => string.Concat(Enumerable.Repeat(text, count));

	private static string Extend(string text, bool isMarkdown, MarkupStyle style)
	{
		SvgElement body = MarkupTree.Create("body");
		if (isMarkdown)
		{
			foreach (MarkdownBlock block in MarkdownParser.Parse(text, style.TagNames))
			{
				MarkupTree.AddBlock(block, body, style.ObjectNames);
			}
		}
		else
		{
			body = HtmlReader.Read(text, [], style.TagNames);
		}

		new MarkupExtender(style, isMarkdown).Apply(body);
		return MarkupCase.Write(body);
	}

	private static Bitmap Draw(MarkupDocument document, int width)
	{
		var bitmap = new Bitmap(width, Math.Max(1, (int)document.Layout(width).Height));
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.White);
		document.Draw(g, PointF.Empty);
		return bitmap;
	}

	private static int[] Pixels(Bitmap bitmap)
		=> Enumerable.Range(0, bitmap.Width * bitmap.Height).Select(i => bitmap.GetPixel(i % bitmap.Width, i / bitmap.Width).ToArgb()).ToArray();

	private MarkupDocument Create(string text, bool isMarkdown, MarkupStyle style)
		=> isMarkdown ? MarkupDocument.FromMarkdown(text, this.font, style) : MarkupDocument.FromHtml(text, this.font, style);
}
