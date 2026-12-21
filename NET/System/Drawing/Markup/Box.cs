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
	public (float Width, float Containing)? LaidOut { get; set; }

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
		this.ContentWidths = null;
		foreach (Box child in this.Children)
		{
			child.Invalidate();
		}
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
