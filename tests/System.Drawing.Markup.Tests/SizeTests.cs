// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Text;
using System.Text.Json;
using Xunit;

namespace System.Drawing.Markup.Tests;

/// <summary>Compares the sizes of snippets with those Chromium measures (<c>Cases/make-sizes.js</c>).</summary>
public class SizeTests
{
	private static readonly Dictionary<string, JsonElement> Snippets = JsonDocument.Parse(File.ReadAllText(Path.Combine(MarkupCase.Directory, "sizes.json")))
		.RootElement.EnumerateArray().ToDictionary(e => e.GetProperty("name").GetString()!);

	public static TheoryData<string> Names() => new(Snippets.Keys);

	[Theory]
	[MemberData(nameof(Names))]
	public void Snippet_HasTheSizeOfChromium(string name)
	{
		JsonElement snippet = Snippets[name];
		using var font = new Font("Liberation Sans", snippet.TryGetProperty("size", out JsonElement size) ? size.GetSingle() : 14F, GraphicsUnit.Pixel);
		var style = new MarkupStyle
		{
			MonospaceFontFamily = MarkupCase.Style.MonospaceFontFamily,
			ImageResolver = snippet.TryGetProperty("noImage", out _) ? null : MarkupCase.Style.ImageResolver,
		};
		MarkupDocument document = MarkupDocument.FromHtml(snippet.GetProperty("html").GetString()!, font, style);
		bool isNatural = snippet.TryGetProperty("width", out JsonElement value) && value.ValueKind == JsonValueKind.String;
		float width = value.ValueKind == JsonValueKind.Number ? value.GetSingle() : 300F;
		SizeF Measure() => isNatural ? document.LayoutMaxContent() : document.Layout(width);
		SizeF actual = Measure();
		JsonElement expected = snippet.GetProperty("chromium");
		Assert.InRange(actual.Width, expected[0].GetSingle() - 1F, expected[0].GetSingle() + 1F);
		Assert.InRange(actual.Height, expected[1].GetSingle() - 1F, expected[1].GetSingle() + 1F);

		// What a layout keeps from another width does not change it.
		document.Layout(width / 2F);
		Assert.Equal(actual, Measure());
	}

	[Fact]
	public void Code_HasTheFontOfTheBrowserByDefault()
	{
		FontFamily expected = FontFamily.GenericMonospace;
		foreach (string name in BrowserFonts.Monospace)
		{
			if (FontRegistry.ResolveInstalled(name) is not null)
			{
				expected = new FontFamily(name);
				break;
			}
		}

		const string Html = "<pre><code>one\ntwo</code></pre>";
		foreach (float size in new[] { 13F, 14F, 16F, 20F })
		{
			using var font = new Font("Liberation Sans", size, GraphicsUnit.Pixel);
			Assert.Equal(
				MarkupDocument.FromHtml(Html, font, new MarkupStyle { MonospaceFontFamily = expected }).Layout(300F),
				MarkupDocument.FromHtml(Html, font).Layout(300F));
		}
	}

	[Fact]
	public void PreferredFamilies_AreReadFromFontconfig()
	{
		string directory = Directory.CreateTempSubdirectory().FullName;
		try
		{
			string path = Path.Combine(directory, "fonts.conf");
			File.WriteAllText(path, $"<?xml version=\"1.0\"?><!DOCTYPE fontconfig SYSTEM \"fonts.dtd\"><fontconfig><dir>/x</dir>\n<include>{directory}/conf.d</include></fontconfig>");
			Directory.CreateDirectory(Path.Combine(directory, "conf.d"));
			File.WriteAllText(
				Path.Combine(directory, "conf.d", "10-a.conf"),
				"<fontconfig><alias><family>serif</family><prefer><family>S</family></prefer></alias><alias><family>monospace</family><prefer><family>A</family><family>B</family></prefer></alias></fontconfig>");
			File.WriteAllText(
				Path.Combine(directory, "conf.d", "20-b.conf"),
				"<fontconfig><alias><family>C</family><default><family>monospace</family></default></alias><alias><family>monospace</family><prefer><family>C</family></prefer></alias></fontconfig>");
			Assert.Equal(["A", "B", "C"], FontDirectories.GetPreferredFamilies(path, "monospace"));
			Assert.Equal(["/x"], FontDirectories.ParseFontConfig(path));
			Assert.Empty(FontDirectories.GetPreferredFamilies(Path.Combine(directory, "missing.conf"), "monospace"));
		}
		finally
		{
			Directory.Delete(directory, true);
		}
	}

	[Fact]
	public void TextOfAnotherFont_MakesTheLineAsHighAsInPlainText()
	{
		foreach (string text in new[] { "a \u65E5\u672C b", "\u2713 ok", "a \u2192 b" })
		{
			float expected = Math.Max(CssTextMeasurer.Measure(text, MarkupCase.Font).Height, CssTextMeasurer.Measure("x", MarkupCase.Font).Height);
			Assert.InRange(MarkupDocument.FromHtml(text, MarkupCase.Font).Layout(300F).Height, expected, expected + 1F);
		}
	}
}
