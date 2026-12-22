// Copyright (c) Ice Tea Group LLC.

using Xunit;

namespace System.Drawing.Markup.Tests;

/// <summary>What a control does with a <see cref="MarkupDocument"/>.</summary>
public class DocumentTests : IDisposable
{
	private const string Sample = "# Title\n\nSome **bold** text with a [link](https://example.com \"tip\") in it.\n\n- one\n- two\n\n| a | b |\n|---|---|\n| 1 | 2 |\n\n```cs\ncode();\n```\n";

	private readonly Font font = new("Liberation Sans", 14, GraphicsUnit.Pixel);

	public void Dispose() => this.font.Dispose();

	[Theory]
	[InlineData(1)]
	[InlineData(7)]
	[InlineData(40)]
	public void Append_IsTheSameAsAllAtOnce(int step)
	{
		string text = Sample + "[late]: /x\n\n" + Sample + "\n1. a\n\n   b\n2. c\n\nsee [late]\n\n> q\n> r";
		MarkupDocument grown = this.Create(string.Empty);
		for (int i = 0; i < text.Length; i += step)
		{
			grown.Append(text.Substring(i, Math.Min(step, text.Length - i)));
			grown.Layout(260);
		}

		MarkupDocument whole = this.Create(text);
		Assert.Equal(whole.Layout(260), grown.Layout(260));
		Assert.Equal(whole.GetText(), grown.GetText());
		Assert.Equal(whole.Links.Select(l => (l.Url, l.Start, l.Length)), grown.Links.Select(l => (l.Url, l.Start, l.Length)));
		using Bitmap a = Draw(whole, 260), b = Draw(grown, 260);
		AssertSame(a, b);
	}

	[Fact]
	public void Append_ToHtml_Throws()
		=> Assert.Throws<InvalidOperationException>(() => MarkupDocument.FromHtml("<p>a", this.font).Append("b"));

	[Fact]
	public void Objects_KeepTheirIdentityAndSize()
	{
		var style = new MarkupStyle { ObjectNames = { "chart" } };
		MarkupDocument document = MarkupDocument.FromMarkdown("a\n\n```chart wide\n1", this.font, style);
		MarkupObject item = Assert.Single(document.Objects);
		Assert.Equal(("chart", "1", false), (item.Name, item.Text.Trim(), item.IsComplete));
		float before = document.Layout(300).Height;
		item.Tag = "control";
		item.Size = new SizeF(200, 100);
		float after = document.Layout(300).Height;
		Assert.InRange(after - before, 1F, 100F);
		Assert.Equal(new SizeF(200, 100), item.Bounds.Size);

		document.Append(",2\n```\n\nb");
		document.Layout(300);
		Assert.Same(item, Assert.Single(document.Objects));
		Assert.Equal(("1,2", true, "control"), (item.Text.Trim(), item.IsComplete, item.Tag));
		Assert.Equal(new SizeF(200, 100), item.Bounds.Size);
	}

	[Fact]
	public void Links_AreFoundAtTheirText()
	{
		MarkupDocument document = this.Create(Sample);
		document.Layout(400);
		MarkupLink link = Assert.Single(document.Links);
		Assert.Equal(("https://example.com", "tip", "link"), (link.Url, link.Title, document.GetText(link.Start, link.Length)));
		RectangleF bounds = Assert.Single(document.GetTextBounds(link.Start, link.Length));
		Assert.Same(link, document.GetLinkAt(new PointF(bounds.X + (bounds.Width / 2F), bounds.Y + (bounds.Height / 2F))));
		Assert.Null(document.GetLinkAt(new PointF(bounds.Right + 3F, bounds.Y + 5F)));
		Assert.Null(document.GetLinkAt(new PointF(-50, -50)));
	}

	[Fact]
	public void Positions_GoBackAndForth()
	{
		MarkupDocument document = this.Create(Sample);
		document.Layout(200);
		string text = document.GetText();
		Assert.Equal(text.Length, document.TextLength);
		for (int i = 0; i < text.Length; i++)
		{
			if (!char.IsWhiteSpace(text[i]) && document.GetTextBounds(i, 1) is [var bounds])
			{
				Assert.Equal(i, document.GetPositionAt(new PointF(bounds.X + (bounds.Width * 0.25F), bounds.Y + (bounds.Height / 2F))));
				Assert.Equal(i + 1, document.GetPositionAt(new PointF(bounds.X + (bounds.Width * 0.75F), bounds.Y + (bounds.Height / 2F))));
			}
		}

		document.GetWordAt(text.IndexOf("bold", StringComparison.Ordinal) + 2, out int start, out int length);
		Assert.Equal("bold", document.GetText(start, length));
		Assert.Equal(0, document.GetPositionAt(new PointF(0, -100)));
	}

	[Fact]
	public void Text_SeparatesCellsAndBlocks()
		=> Assert.Equal("Title\nSome bold text with a link in it.\none\ntwo\na\tb\n1\t2\ncode();", this.Create(Sample).GetText().TrimEnd());

	[Fact]
	public void BoxesInALine_HaveTheirPlaceInTheText()
	{
		MarkupDocument document = MarkupDocument.FromHtml(
			"<div>See <a href='#go' style='display:inline-block;padding:6px'>the <b>link</b></a> or <span style='display:inline-block;width:60px'><p>one</p><p>two</p></span><span style='display:inline-block;width:9px;height:9px'></span> end</div><div style='display:flex'><a href='#f'>first</a><i>second</i></div>",
			this.font);
		document.Layout(300);
		string text = document.GetText();
		Assert.Equal("See the link or one\ntwo end\nfirst\nsecond", text);
		Assert.Equal(["the link", "first"], document.Links.Select(l => document.GetText(l.Start, l.Length)));
		foreach (string word in new[] { "See", "link", "one", "two", "end", "first", "second" })
		{
			int start = text.IndexOf(word, StringComparison.Ordinal);
			start += start > text.IndexOf("two", StringComparison.Ordinal) ? 1 : 0;
			RectangleF bounds = Assert.Single(document.GetTextBounds(start, word.Length));
			Assert.Equal(start, document.GetPositionAt(new PointF(bounds.X + 0.5F, bounds.Y + (bounds.Height / 2F))));
			document.GetWordAt(start + 1, out int from, out int length);
			Assert.Equal(word, document.GetText(from, length));
			MarkupLink? link = document.GetLinkAt(new PointF(bounds.X + 1F, bounds.Y + (bounds.Height / 2F)));
			Assert.Equal(word switch { "link" => "#go", "first" => "#f", _ => null }, link?.Url);
		}
	}

	[Fact]
	public void LayoutMaxContent_ScalesAndFollowsTheObjects()
	{
		MarkupDocument document = MarkupDocument.FromHtml("<p>some words <object name='chart'></object></p>", this.font);
		MarkupObject item = Assert.Single(document.Objects);
		item.Size = new SizeF(100, 40);
		SizeF one = document.LayoutMaxContent();
		Assert.Equal(one, document.Size);
		Assert.Equal(one, document.Layout(one.Width));
		item.Size = new SizeF(150, 40);
		Assert.Equal(one.Width + 50F, document.LayoutMaxContent().Width, 0.02F);

		// At any scale the text stays on its line.
		foreach (float scale in new[] { 1.1F, 1.25F, 1.5F, 3F })
		{
			document.Scale = scale;
			item.Size = new SizeF(100 * scale, 40 * scale);
			SizeF scaled = document.LayoutMaxContent();
			Assert.Equal(one.Width * scale, scaled.Width, 0.1F);
			Assert.Equal(one.Height * scale, scaled.Height, 0.1F);
		}

		Assert.Equal(SizeF.Empty, MarkupDocument.FromHtml(string.Empty, this.font).LayoutMaxContent());
	}

	[Fact]
	public void Select_ShowsAndStaysInTheText()
	{
		MarkupDocument document = this.Create("some words here");
		document.Layout(300);
		using Bitmap plain = Draw(document, 300);
		document.Select(5, 5);
		using Bitmap selected = Draw(document, 300);
		RectangleF bounds = document.GetTextBounds(5, 5).Single();
		Assert.Equal(MarkupStyleSelection.ToArgb(), selected.GetPixel((int)bounds.X + 1, (int)bounds.Y + 1).ToArgb());
		Assert.Equal(Color.White.ToArgb(), plain.GetPixel((int)bounds.X + 1, (int)bounds.Y + 1).ToArgb());
		Assert.Equal((5, 5), (document.SelectionStart, document.SelectionLength));
		Assert.Throws<ArgumentOutOfRangeException>(() => document.Select(10, 5000));
	}

	[Fact]
	public void Scale_ScalesTheLayout()
	{
		MarkupDocument document = this.Create(Sample);
		SizeF one = document.Layout(200);
		document.Scale = 2F;
		SizeF two = document.Layout(400);
		Assert.Equal(one.Height * 2F, two.Height, 2F);
		RectangleF bounds = document.GetTextBounds(0, 5).Single();
		Assert.Equal(0, document.GetPositionAt(new PointF(bounds.X + 1F, bounds.Y + 5F)));
		Assert.InRange(bounds.Height, 40F, 100F);
	}

	[Fact]
	public void SetImage_FillsInAPicture()
	{
		MarkupDocument document = this.Create("![alt](a.png)");
		float before = document.Layout(300).Height;
		using var image = new Bitmap(50, 80);
		document.SetImage("a.png", image);
		Assert.InRange(document.Layout(300).Height, before + 40F, before + 80F);
		document.SetImage("a.png", null);
		Assert.Equal(before, document.Layout(300).Height);
	}

	[Fact]
	public void Restyle_KeepsTheText()
	{
		MarkupDocument document = this.Create(Sample);
		float before = document.Layout(400).Height;
		string text = document.GetText();
		using var large = new Font("Liberation Sans", 28, GraphicsUnit.Pixel);
		document.Restyle(large);
		Assert.True(document.Layout(400).Height > before * 1.5F);
		Assert.Equal(text, document.GetText());
	}

	[Fact]
	public void Draw_LeavesTheGraphicsAsItWas()
	{
		using var bitmap = new Bitmap(200, 200);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TranslateTransform(3, 4);
		(object, object, object, object, float[]) State() => (g.SmoothingMode, g.PixelOffsetMode, g.StrictPixelOffset, g.TextLayoutMode, g.Transform.Elements);
		var before = State();
		g.DrawMarkdown(Sample, this.font, new RectangleF(0, 0, 200, 200));
		var after = State();
		Assert.Equal((before.Item1, before.Item2, before.Item3, before.Item4), (after.Item1, after.Item2, after.Item3, after.Item4));
		Assert.Equal(before.Item5, after.Item5);
	}

	[Fact]
	public void OneCallMethods_MeasureInTheUnitOfThePage()
	{
		using var bitmap = new Bitmap(400, 400);
		using Graphics g = Graphics.FromImage(bitmap);
		using var points = new Font("Liberation Sans", 12);
		SizeF pixels = g.MeasureMarkdown(Sample, points, 300);
		g.PageUnit = GraphicsUnit.Inch;
		SizeF inches = g.MeasureMarkdown(Sample, points, 300F / g.DpiX);
		Assert.Equal(pixels.Height / g.DpiY, inches.Height, 0.01F);
		Assert.Equal(SizeF.Empty.Height, g.MeasureHtml(null, points, 3F).Height);
		g.DrawHtml(null, points, new RectangleF(0, 0, 1, 1));
	}

	[Fact]
	public void DrawMarkdown_StaysInTheBounds()
	{
		using var bitmap = new Bitmap(200, 200);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.White);
		g.DrawMarkdown(string.Concat(Enumerable.Repeat(Sample, 5)), this.font, new RectangleF(20, 20, 100, 50));
		for (int i = 0; i < 200; i++)
		{
			Assert.Equal(Color.White.ToArgb(), bitmap.GetPixel(i, 75).ToArgb());
			Assert.Equal(Color.White.ToArgb(), bitmap.GetPixel(i, 15).ToArgb());
		}
	}

	[Fact]
	public void InvalidArguments_Throw()
	{
		Assert.Throws<ArgumentNullException>(() => MarkupDocument.FromMarkdown(null!, this.font));
		Assert.Throws<ArgumentNullException>(() => MarkupDocument.FromHtml("a", null!));
		Assert.Throws<ArgumentNullException>(() => this.Create("a").Draw(null!, default));
	}

	private static Color MarkupStyleSelection => new MarkupStyle().SelectionColor;

	private static Bitmap Draw(MarkupDocument document, int width)
	{
		var bitmap = new Bitmap(width, Math.Max(1, (int)document.Size.Height));
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.White);
		document.Draw(g, PointF.Empty);
		return bitmap;
	}

	private static void AssertSame(Bitmap a, Bitmap b)
	{
		Assert.Equal(a.Size, b.Size);
		for (int y = 0; y < a.Height; y++)
		{
			for (int x = 0; x < a.Width; x++)
			{
				if (a.GetPixel(x, y) != b.GetPixel(x, y))
				{
					Assert.Fail($"Pixel {x}, {y} is not the same.");
				}
			}
		}
	}

	private MarkupDocument Create(string text) => MarkupDocument.FromMarkdown(text, this.font);
}
