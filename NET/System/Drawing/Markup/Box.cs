// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Markup;

/// <summary>A box of the layout: an element, or the lines of text of one (<see cref="Paragraph"/>).</summary>
internal sealed class Box
{
	/// <summary>
	/// Initializes a new instance of the <see cref="Box"/> class.
	/// </summary>
	/// <param name="style">The style: that of the element around, for lines of text.</param>
	/// <param name="paragraph">The text, or null.</param>
	public Box(BoxStyle style, Paragraph? paragraph = null)
	{
		this.Style = style;
		this.Paragraph = paragraph;
	}

	/// <summary>Gets the style.</summary>
	public BoxStyle Style { get; }

	/// <summary>Gets the text, or null.</summary>
	public Paragraph? Paragraph { get; }

	/// <summary>Gets the boxes inside.</summary>
	public List<Box> Children { get; } = new();

	/// <summary>Gets or sets the marker of a list item, or null.</summary>
	public ListMarker? Marker { get; set; }

	/// <summary>Gets or sets a value indicating whether the box is an image or an object that is a block: its size is that of the content.</summary>
	public bool IsReplaced { get; set; }

	/// <summary>Gets or sets a value indicating whether the margins of the children stay inside (the document, a table cell).</summary>
	public bool KeepsMargins { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the height of the style is that of the box even when the content is higher:
	/// boxes in a line of text, flex containers and their items.
	/// </summary>
	public bool HasExactHeight { get; set; }

	/// <summary>Gets or sets the height a flex container gives the box, with the borders, or null for its own.</summary>
	public float? GivenHeight { get; set; }

	/// <summary>Gets or sets the columns a table cell takes.</summary>
	public int ColumnSpan { get; set; } = 1;

	/// <summary>Gets or sets the rows a table cell takes.</summary>
	public int RowSpan { get; set; } = 1;

	/// <summary>
	/// Gets or sets the widths of the lines around a cell of a table whose borders collapse, shared with the cells beside
	/// it, or null: they are the borders of the layout.
	/// </summary>
	public BoxSides<float>? SharedBorders { get; set; }

	/// <summary>Gets or sets the grid of a table, or null.</summary>
	public TableGrid? Grid { get; set; }

	/// <summary>Gets or sets the left edge, in the parent.</summary>
	public float X { get; set; }

	/// <summary>Gets or sets the top edge, in the parent.</summary>
	public float Y { get; set; }

	/// <summary>Gets or sets the width, with the borders.</summary>
	public float Width { get; set; }

	/// <summary>Gets or sets the height, with the borders.</summary>
	public float Height { get; set; }

	/// <summary>Gets or sets the height the content takes, which a table cell can exceed.</summary>
	public float NaturalHeight { get; set; }

	/// <summary>Gets or sets how far the content is moved down (<c>vertical-align</c> of a cell).</summary>
	public float ContentOffset { get; set; }

	/// <summary>Gets or sets the margin above, with those of the first children that go through.</summary>
	public float MarginTop { get; set; }

	/// <summary>Gets or sets the margin below, with those of the last children that go through.</summary>
	public float MarginBottom { get; set; }

	/// <summary>Gets or sets a value indicating whether the box has no height and its margins go through it.</summary>
	public bool IsEmpty { get; set; }

	/// <summary>Gets or sets the widths the box was laid out with, or null when it must be again.</summary>
	public (float Width, float Containing, float? GivenHeight)? LaidOut { get; set; }

	/// <summary>Gets or sets the height the box has at a width when it is not given one, or null when not known.</summary>
	public (float Width, float Containing, float Height)? OwnHeight { get; set; }

	/// <summary>Gets or sets the narrowest and widest widths of the content, or null when not known.</summary>
	public (float Min, float Max)? ContentWidths { get; set; }

	/// <summary>Returns the border and padding on a side.</summary>
	/// <param name="side">The side.</param>
	/// <param name="basis">The width of the containing block.</param>
	/// <returns>The width of both.</returns>
	public float Edge(BoxSide side, float basis)
		=> this.SharedBorders is { } shared ? shared[side] + Math.Max(0F, this.Style.Padding[side].Resolve(basis)) : this.Style.Edge(side, basis);

	/// <summary>Forgets the layout of the box and of those inside.</summary>
	public void Invalidate()
	{
		this.LaidOut = null;
		this.OwnHeight = null;
		this.ContentWidths = null;
		foreach (Box child in this.Children)
		{
			child.Invalidate();
		}

		if (this.Paragraph is { } paragraph)
		{
			foreach (InlineItem item in paragraph.Items)
			{
				item.Content?.Box?.Invalidate();
			}
		}
	}

	/// <summary>Finds the paragraphs in the box, in the order of the text, and what separates them.</summary>
	/// <param name="paragraphs">Receives the paragraphs: not those of the boxes in their lines, whose text they have.</param>
	public void AddParagraphs(List<Paragraph> paragraphs)
	{
		if (this.Paragraph is { } paragraph)
		{
			paragraph.Separator = '\n';
			paragraphs.Add(paragraph);
			return;
		}

		foreach (Box child in this.Children)
		{
			int count = paragraphs.Count;
			child.AddParagraphs(paragraphs);
			if (this.Style.Display == BoxDisplay.TableRow && child.Style.Display == BoxDisplay.TableCell && paragraphs.Count > count && child != this.Children[this.Children.Count - 1])
			{
				paragraphs[paragraphs.Count - 1].Separator = '\t';
			}
		}
	}

	/// <summary>Returns the baseline of the first or last line of text of the box, once it is laid out.</summary>
	/// <param name="last">Whether it is that of the last line.</param>
	/// <returns>The distance from the top of the box, or null when it has no text.</returns>
	public float? GetBaseline(bool last)
	{
		if (this.Paragraph is { } paragraph)
		{
			return paragraph.Lines.Count == 0 ? null : paragraph.Lines[last ? paragraph.Lines.Count - 1 : 0].Baseline;
		}

		if (this.IsReplaced)
		{
			return null;
		}

		// The baseline of a table is that of its first row.
		last &= this.Style.Display != BoxDisplay.Table;
		List<Box> children = this.Children;
		for (int i = 0; i < children.Count; i++)
		{
			Box child = children[last ? children.Count - 1 - i : i];
			if (child.GetBaseline(last) is { } baseline)
			{
				return child.Y + this.ContentOffset + baseline;
			}
		}

		return null;
	}
}

/// <summary>What a list item shows at its side.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Text">The text of a <see cref="ListMarkerKind.Text"/>.</param>
internal sealed record ListMarker(ListMarkerKind Kind, string Text);

/// <summary>The kinds of <see cref="ListMarker"/>.</summary>
internal enum ListMarkerKind
{
	Disc,
	Circle,
	Square,
	Text,
	Unchecked,
	Checked,
}
