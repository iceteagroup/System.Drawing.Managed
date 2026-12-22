// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Layout;
using System.Drawing.Engine.Text.Unicode;

namespace System.Drawing.Markup;

/// <summary>The kinds of <see cref="InlineItem"/>.</summary>
internal enum InlineKind
{
	/// <summary>Text in one style.</summary>
	Text,

	/// <summary>An image, an object or a box.</summary>
	Content,

	/// <summary>A line break.</summary>
	Break,

	/// <summary>The start of an element with a margin, a border or padding.</summary>
	Open,

	/// <summary>The end of such an element.</summary>
	Close,
}

/// <summary>An inline element that draws a background or borders around its text.</summary>
/// <param name="Style">The style.</param>
/// <param name="Parent">The nearest one around it, or null.</param>
internal sealed record InlineDecoration(BoxStyle Style, InlineDecoration? Parent);

/// <summary>A part of a paragraph.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Style">The style.</param>
/// <param name="Start">Where its text starts in that of the paragraph.</param>
internal sealed record InlineItem(InlineKind Kind, BoxStyle Style, int Start)
{
	/// <summary>Gets or sets the length of its text.</summary>
	public int Length { get; set; }

	/// <summary>Gets the end of its text.</summary>
	public int End => this.Start + this.Length;

	/// <summary>Gets the link it is in, or null.</summary>
	public MarkupLink? Link { get; init; }

	/// <summary>Gets the nearest decoration around it, or null.</summary>
	public InlineDecoration? Decoration { get; init; }

	/// <summary>Gets the image or object, or null.</summary>
	public InlineContent? Content { get; init; }
}

/// <summary>An image, an object of the application or a box in a line.</summary>
internal sealed class InlineContent
{
	/// <summary>Gets the object, or null for an image.</summary>
	public MarkupObject? Object { get; init; }

	/// <summary>Gets the source of the image.</summary>
	public string Source { get; init; } = string.Empty;

	/// <summary>Gets the alternative text of the image.</summary>
	public string AlternativeText { get; init; } = string.Empty;

	/// <summary>Gets or sets the image, or null when there is none.</summary>
	public Image? Image { get; set; }

	/// <summary>Gets or sets the width a flex container gives the image, with its borders, or null for its own.</summary>
	public float? GivenWidth { get; set; }

	/// <summary>Gets the box of an element that is laid out as a block in the line (<c>inline-block</c>), or null.</summary>
	public Box? Box { get; init; }

	/// <summary>Gets a value indicating whether the text of the paragraph has that of the box.</summary>
	public bool HasText { get; init; }

	/// <summary>Gets a value indicating whether the line cannot be broken after the box, by the style around it.</summary>
	public bool NoWrap { get; init; }
}

/// <summary>Text with images and objects, broken in lines.</summary>
internal sealed class Paragraph
{
	private LineBreakKind[]? breaks;
	private byte[]? levels;
	private bool levelsKnown;

	/// <summary>
	/// Initializes a new instance of the <see cref="Paragraph"/> class.
	/// </summary>
	/// <param name="text">
	/// The text, with U+FFFC for each image or object, the text of each box and a line feed for each break.
	/// </param>
	/// <param name="items">The parts.</param>
	/// <param name="rightToLeft">The direction.</param>
	public Paragraph(string text, List<InlineItem> items, bool rightToLeft)
	{
		this.Text = text;
		this.Items = items;
		this.RightToLeft = rightToLeft;
	}

	/// <summary>Gets the text.</summary>
	public string Text { get; }

	/// <summary>Gets the parts.</summary>
	public List<InlineItem> Items { get; }

	/// <summary>Gets a value indicating whether the paragraph goes right to left.</summary>
	public bool RightToLeft { get; }

	/// <summary>Gets or sets an alignment other than that of the style.</summary>
	public BoxAlign? Align { get; set; }

	/// <summary>Gets the lines of the last layout.</summary>
	public List<Line> Lines { get; } = new();

	/// <summary>Gets or sets where the text starts in that of the document.</summary>
	public int Start { get; set; }

	/// <summary>Gets or sets the character between this paragraph and the next one in the text of the document.</summary>
	public char Separator { get; set; }

	// The text as the line sees it: a box is one object, whatever is in it.
	private string LineText
	{
		get
		{
			char[]? chars = null;
			foreach (InlineItem item in this.Items)
			{
				if (item.Content is { HasText: true })
				{
					(chars ??= this.Text.ToCharArray()).AsSpan(item.Start, item.Length).Fill('\uFFFC');
				}
			}

			return chars is null ? this.Text : new string(chars);
		}
	}

	/// <summary>Gets where lines can be broken: the opportunity before each character.</summary>
	public LineBreakKind[] Breaks
	{
		get
		{
			if (this.breaks is null)
			{
				this.breaks = new LineBreakKind[this.Text.Length + 1];
				LineBreaker.GetBreakOpportunities(this.LineText.AsSpan(), this.breaks, CssLineBreakTailoring.Instance);
			}

			return this.breaks;
		}
	}

	/// <summary>Gets the bidirectional level of each character, or null when all the text goes left to right.</summary>
	public byte[]? Levels
	{
		get
		{
			if (!this.levelsKnown)
			{
				this.levelsKnown = true;
				string text = this.LineText;
				if (this.RightToLeft || TextDirection.MayBeMixed(text))
				{
					this.levels = BidiText.Create(text.AsSpan(), this.RightToLeft ? BidiParagraphDirection.RightToLeft : BidiParagraphDirection.LeftToRight).Levels.ToArray();
				}
			}

			return this.levels;
		}
	}
}

/// <summary>A line of a paragraph.</summary>
internal sealed class Line
{
	/// <summary>Gets or sets the top edge, in the paragraph.</summary>
	public float Top { get; set; }

	/// <summary>Gets or sets the height.</summary>
	public float Height { get; set; }

	/// <summary>Gets or sets the baseline, in the paragraph.</summary>
	public float Baseline { get; set; }

	/// <summary>Gets the fragments, from left to right.</summary>
	public List<Fragment> Fragments { get; } = new();
}

/// <summary>What a line shows of an <see cref="InlineItem"/>: text of one direction, an image, or the edge of an element.</summary>
internal sealed class Fragment
{
	/// <summary>
	/// Initializes a new instance of the <see cref="Fragment"/> class.
	/// </summary>
	/// <param name="item">The item.</param>
	/// <param name="start">The start of the text, in the paragraph.</param>
	/// <param name="length">The length of the text.</param>
	/// <param name="width">The width.</param>
	public Fragment(InlineItem item, int start, int length, float width)
	{
		this.Item = item;
		this.Start = start;
		this.Length = length;
		this.Width = width;
	}

	/// <summary>Gets the item.</summary>
	public InlineItem Item { get; }

	/// <summary>Gets the start of the text, in the paragraph.</summary>
	public int Start { get; }

	/// <summary>Gets or sets the length of the text.</summary>
	public int Length { get; set; }

	/// <summary>Gets the end of the text, in the paragraph.</summary>
	public int End => this.Start + this.Length;

	/// <summary>Gets or sets the left edge, in the paragraph.</summary>
	public float X { get; set; }

	/// <summary>Gets or sets the width.</summary>
	public float Width { get; set; }

	/// <summary>Gets or sets the top edge of an image or object with its borders, in the paragraph.</summary>
	public float Top { get; set; }

	/// <summary>Gets or sets the height of an image or object with its borders.</summary>
	public float Height { get; set; }

	/// <summary>Gets or sets a value indicating whether the text goes right to left.</summary>
	public bool RightToLeft { get; set; }

	/// <summary>Returns the text of the fragment.</summary>
	/// <param name="paragraph">The paragraph.</param>
	/// <returns>The text.</returns>
	public string GetText(Paragraph paragraph) => paragraph.Text.Substring(this.Start, this.Length);
}
