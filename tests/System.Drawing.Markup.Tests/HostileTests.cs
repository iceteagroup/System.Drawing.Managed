// Copyright (c) Ice Tea Group LLC.

using Xunit;

namespace System.Drawing.Markup.Tests;

/// <summary>Texts made to take long or to break the parser: the time is not in proportion to more than their length.</summary>
public class HostileTests
{
	public static TheoryData<string, bool> Texts() => new()
	{
		{ Repeat("[a](", 20_000), false },
		{ Repeat("[", 50_000) + Repeat("]", 50_000), false },
		{ Repeat("![[]()", 20_000), false },
		{ Repeat("*a **a ", 15_000), false },
		{ Repeat("*a_ ", 20_000), false },
		{ Repeat("<", 80_000), false },
		{ Repeat("`a``", 20_000), false },
		{ string.Concat(Enumerable.Range(1, 400).Select(i => "e" + new string('`', i))), false },
		{ Repeat("> ", 20_000) + "a", false },
		{ Repeat("- ", 20_000) + "a", false },
		{ string.Concat(Enumerable.Range(0, 500).Select(i => new string(' ', i * 2) + "- a\n")), false },
		{ Repeat("| a ", 5_000) + "|\n" + Repeat("|---", 5_000) + "|\n" + Repeat("| a ", 5_000), false },
		{ Repeat("a", 50_000), false },
		{ Repeat("[a]: /b\n", 10_000) + Repeat("[a] ", 5_000), false },
		{ Repeat("~~~~a~", 20_000), false },
		{ Repeat("&#x;", 20_000), false },
		{ Repeat("<div>", 50_000) + "a", true },
		{ Repeat("<b><p>", 20_000), true },
		{ Repeat("<table><tr><td>", 2_000) + "a", true },
		{ "<table><tr><td colspan=1000000000 rowspan=1000000000>a</td></tr><tr><td>b</td></tr></table>", true },
		{ Repeat("<div style='display:flex'>", 5_000) + "a", true },
		{ Repeat("<div style='display:flex;flex-direction:column;height:50px'><i style='display:flex;flex:1'>b</i>", 5_000) + "a", true },
		{ Repeat("<div style='display:inline-flex;flex-wrap:wrap'>a <span style='display:inline-block'>b", 5_000) + "a", true },
		{ "<div style='display:flex;flex-wrap:wrap;gap:1e30px'>" + Repeat("<p style='flex:1e30 1e30 1e30px;margin:-1e9px'>a</p>", 5_000) + "</div>", true },
		{ "<table>" + Repeat("<tr><td rowspan=60000 colspan=900>a</td></tr>", 300) + "</table>", true },
		{ Repeat("<!--", 30_000), true },
		{ "<p " + Repeat("a=\"", 30_000), true },
		{ "<div style='width:1e30px;padding:9e9px;font-size:1e20px;margin:-1e9px;border:1e9px solid'>a</div>", true },
		{ "<div style='" + Repeat("width:calc(", 5_000) + "'>a</div>", true },
		{ "<style>" + Repeat("a{", 20_000) + "</style>a", true },
		{ "<style>" + Repeat("div > ", 5_000) + "p { color: red }</style>" + Repeat("<div>", 50) + "<p>a", true },
		{ "\0\uD800\uFFFF<p\0>\uDC00</p>&#0;&#xD800;&#x110000;", true },
	};

	[Theory]
	[MemberData(nameof(Texts))]
	public async Task Text_IsShownInTime(string text, bool isHtml)
	{
		Task work = Task.Run(() =>
		{
			using Font font = new("Liberation Sans", 14, GraphicsUnit.Pixel);
			MarkupDocument document = isHtml ? MarkupDocument.FromHtml(text, font) : MarkupDocument.FromMarkdown(text, font);
			SizeF size = document.Layout(300);
			Assert.False(float.IsNaN(size.Height) || float.IsInfinity(size.Height));
			using var bitmap = new Bitmap(300, 200);
			using Graphics g = Graphics.FromImage(bitmap);
			document.Draw(g, PointF.Empty);
			document.GetPositionAt(new PointF(10, 10));
			document.GetText();
		});
		await work.WaitAsync(TimeSpan.FromSeconds(20));
	}

	[Theory]
	[InlineData(0F)]
	[InlineData(0.01F)]
	[InlineData(1e9F)]
	public void AnyWidth_IsLaidOut(float width)
	{
		foreach (MarkupCase item in MarkupCase.All())
		{
			SizeF size = item.Create().Layout(width);
			Assert.False(float.IsNaN(size.Height) || float.IsInfinity(size.Height));
		}
	}

	private static string Repeat(string text, int count) => string.Concat(Enumerable.Repeat(text, count));
}
