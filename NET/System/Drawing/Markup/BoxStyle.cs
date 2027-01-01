// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Markup;

/// <summary>The <c>display</c> values the layout knows.</summary>
internal enum BoxDisplay
{
	Inline,
	InlineBlock,
	Block,
	ListItem,
	Flex,
	InlineFlex,
	Table,
	TableRowGroup,
	TableRow,
	TableCell,
	None,
}

/// <summary>The alignment of the lines of a block (<c>text-align</c>).</summary>
internal enum BoxAlign
{
	Start,
	End,
	Left,
	Right,
	Center,
}

/// <summary>The <c>vertical-align</c> values: of a table cell, and of an image or an object in a line.</summary>
internal enum BoxVerticalAlign
{
	Baseline,
	Top,
	Middle,
	Bottom,
}

/// <summary>The <c>white-space</c> values.</summary>
internal enum BoxWhiteSpace
{
	Normal,
	NoWrap,
	Pre,
	PreWrap,
	PreLine,
}

/// <summary>The direction of a flex container (<c>flex-direction</c>).</summary>
internal enum FlexDirection
{
	Row,
	RowReverse,
	Column,
	ColumnReverse,
}

/// <summary>The <c>flex-wrap</c> values.</summary>
internal enum FlexWrap
{
	NoWrap,
	Wrap,
	WrapReverse,
}

/// <summary>
/// The values of <c>justify-content</c>, <c>align-content</c>, <c>align-items</c> and <c>align-self</c>;
/// <see cref="Normal"/> is also the <c>auto</c> of <c>align-self</c>.
/// </summary>
internal enum FlexAlign
{
	Normal,
	Stretch,
	Start,
	End,
	FlexStart,
	FlexEnd,
	Center,
	Baseline,
	SpaceBetween,
	SpaceAround,
	SpaceEvenly,
}

/// <summary>The style of a border.</summary>
internal enum BoxBorderStyle
{
	None,
	Solid,
	Dashed,
	Dotted,
}

/// <summary>A side of a box; the index of its values.</summary>
internal enum BoxSide
{
	Top,
	Right,
	Bottom,
	Left,
}

/// <summary>A length: CSS pixels, a percentage of the containing block, or auto.</summary>
/// <param name="Value">The number.</param>
/// <param name="Unit">The unit.</param>
internal readonly record struct BoxLength(float Value, BoxLengthUnit Unit)
{
	/// <summary><c>auto</c> (or <c>none</c>, for a maximum).</summary>
	public static readonly BoxLength Auto = new(0F, BoxLengthUnit.Auto);

	/// <summary>Gets a value indicating whether the length is auto.</summary>
	public bool IsAuto => this.Unit == BoxLengthUnit.Auto;

	/// <summary>Returns the length in CSS pixels (0 for auto).</summary>
	/// <param name="basis">What a percentage refers to.</param>
	/// <returns>The length.</returns>
	public float Resolve(float basis) => this.Unit switch
	{
		BoxLengthUnit.Pixel => this.Value,
		BoxLengthUnit.Percent => MathCompat.IsFinite(basis) ? this.Value * basis / 100F : 0F,
		_ => 0F,
	};
}

/// <summary>The unit of a <see cref="BoxLength"/>.</summary>
internal enum BoxLengthUnit
{
	Pixel,
	Percent,
	Auto,
}

/// <summary>Four values of a box, one for each <see cref="BoxSide"/>.</summary>
/// <typeparam name="T">The type of the values.</typeparam>
internal struct BoxSides<T>
{
	public T Top;
	public T Right;
	public T Bottom;
	public T Left;

	public T this[BoxSide side]
	{
		readonly get => side switch
		{
			BoxSide.Top => this.Top,
			BoxSide.Right => this.Right,
			BoxSide.Bottom => this.Bottom,
			_ => this.Left,
		};
		set
		{
			switch (side)
			{
				case BoxSide.Top: this.Top = value; break;
				case BoxSide.Right: this.Right = value; break;
				case BoxSide.Bottom: this.Bottom = value; break;
				default: this.Left = value; break;
			}
		}
	}
}

/// <summary>The computed style of an element. It is not changed once computed, as elements share it.</summary>
internal sealed class BoxStyle
{
#pragma warning disable SA1401 // Fields: a record of values, copied as a whole.
	// The inherited properties.
	public FontFamily Family = null!;
	public float FontSize;
	public bool Bold;

	/// <summary>The weight, from the font of the document or a <c>font-weight</c>, or 0 for that of <see cref="Bold"/>.</summary>
	public int Weight;
	public bool Italic;
	public bool Underline;
	public bool Strikeout;
	public Color Color;
	public Color AccentColor;
	public BoxAlign Align;
	public float? LineHeightFactor;
	public float? LineHeight;
	public float LetterSpacing;
	public BoxWhiteSpace WhiteSpace;
	public bool BreakWords;
	public string ListStyle = "disc";
	public string TextTransform = "none";
	public bool Collapse;
	public float SpacingX;
	public float SpacingY;
	public bool RightToLeft;
	public bool Hidden;

	/// <summary>How far the baseline is below that of the block (<c>sub</c>, <c>sup</c>).</summary>
	public float BaselineShift;

	// The properties of the element only.
	public BoxDisplay Display;
	public BoxVerticalAlign VerticalAlign;
	public Color BackColor;
	public BoxSides<BoxLength> Margin;
	public BoxSides<BoxLength> Padding;
	public BoxSides<float> BorderWidths;
	public BoxSides<Color?> BorderColors;
	public BoxSides<BoxBorderStyle> BorderStyles;
	public float Radius;
	public bool BorderBox;
	public BoxLength Width = BoxLength.Auto;
	public BoxLength MinWidth = BoxLength.Auto;
	public BoxLength MaxWidth = BoxLength.Auto;
	public BoxLength Height = BoxLength.Auto;
	public BoxLength MinHeight = BoxLength.Auto;

	/// <summary>Whether what goes past the box is cut (<c>overflow</c> other than <c>visible</c>).</summary>
	public bool ClipsOverflow;

	// The properties of a flex container, and of what is in one.
	public FlexDirection FlexDirection;
	public FlexWrap FlexWrap;
	public FlexAlign JustifyContent;
	public FlexAlign AlignContent;
	public FlexAlign AlignItems;
	public FlexAlign AlignSelf;
	public BoxLength RowGap;
	public BoxLength ColumnGap;
	public float FlexGrow;
	public float FlexShrink = 1F;

	/// <summary>The <c>flex-basis</c>, or null for <c>content</c>.</summary>
	public BoxLength? FlexBasis = BoxLength.Auto;
	public int Order;

	/// <summary>The styles computed for children, shared by the children that match the same rules.</summary>
	public List<(StyleBlock[] Blocks, BoxStyle Style)>? Shared;
#pragma warning restore SA1401

	/// <summary>Gets or sets the font, set once the style is computed.</summary>
	public MarkupFont Font { get; set; } = null!;

	/// <summary>Gets what makes the font.</summary>
	public MarkupFontKey FontKey => new(
		this.Family,
		this.FontSize,
		(this.Bold ? FontStyle.Bold : 0) | (this.Italic ? FontStyle.Italic : 0) | (this.Underline ? FontStyle.Underline : 0) | (this.Strikeout ? FontStyle.Strikeout : 0),
		this.LetterSpacing,
		this.Weight);

	/// <summary>Gets a value indicating whether white space is kept.</summary>
	public bool KeepsSpace => this.WhiteSpace is BoxWhiteSpace.Pre or BoxWhiteSpace.PreWrap;

	/// <summary>Gets a value indicating whether lines are not wrapped.</summary>
	public bool NoWrap => this.WhiteSpace is BoxWhiteSpace.Pre or BoxWhiteSpace.NoWrap;

	/// <summary>Gets a value indicating whether an inline element with this style draws something itself.</summary>
	public bool HasDecoration => this.BackColor.A != 0 || this.BorderWidth(BoxSide.Top) > 0 || this.BorderWidth(BoxSide.Right) > 0
		|| this.BorderWidth(BoxSide.Bottom) > 0 || this.BorderWidth(BoxSide.Left) > 0;

	/// <summary>Gets a value indicating whether the element goes in a line of text, whole or not.</summary>
	public bool IsInline => this.Display is BoxDisplay.Inline || this.IsInlineBox;

	/// <summary>Gets a value indicating whether the element is a box of its own that goes in a line of text.</summary>
	public bool IsInlineBox => this.Display is BoxDisplay.InlineBlock or BoxDisplay.InlineFlex;

	/// <summary>Gets a value indicating whether the element is a flex container.</summary>
	public bool IsFlex => this.Display is BoxDisplay.Flex or BoxDisplay.InlineFlex;

	/// <summary>Returns the style of the box of an item of a flex container, which is always a block.</summary>
	/// <returns>The style.</returns>
	public BoxStyle ToFlexItem()
	{
		BoxDisplay display = this.Display switch
		{
			BoxDisplay.InlineFlex => BoxDisplay.Flex,
			BoxDisplay.Flex or BoxDisplay.Table or BoxDisplay.ListItem => this.Display,
			_ => BoxDisplay.Block,
		};
		return display == this.Display && this.BaselineShift == 0F ? this : this.Copy(display);
	}

	/// <summary>Returns the style of the content of a box in a line of text, which starts again at its own baseline.</summary>
	/// <returns>The style.</returns>
	public BoxStyle ToInlineBox() => this.BaselineShift == 0F ? this : this.Copy(this.Display);

	private BoxStyle Copy(BoxDisplay display)
	{
		var copy = (BoxStyle)this.MemberwiseClone();
		copy.Display = display;
		copy.BaselineShift = 0F;
		copy.Shared = null;
		return copy;
	}

	/// <summary>Creates the style of a child: the inherited properties, and the initial value of the others.</summary>
	/// <returns>The style.</returns>
	public BoxStyle CreateChild() => new()
	{
		Family = this.Family,
		FontSize = this.FontSize,
		Bold = this.Bold,
		Weight = this.Weight,
		Italic = this.Italic,
		Underline = this.Underline,
		Strikeout = this.Strikeout,
		Color = this.Color,
		AccentColor = this.AccentColor,
		Align = this.Align,
		LineHeightFactor = this.LineHeightFactor,
		LineHeight = this.LineHeight,
		LetterSpacing = this.LetterSpacing,
		WhiteSpace = this.WhiteSpace,
		BreakWords = this.BreakWords,
		ListStyle = this.ListStyle,
		TextTransform = this.TextTransform,
		Collapse = this.Collapse,
		SpacingX = this.SpacingX,
		SpacingY = this.SpacingY,
		RightToLeft = this.RightToLeft,
		Hidden = this.Hidden,
		BaselineShift = this.BaselineShift,
	};

	/// <summary>Returns the width of a border, 0 when it has no style.</summary>
	/// <param name="side">The side.</param>
	/// <returns>The width.</returns>
	public float BorderWidth(BoxSide side) => this.BorderStyles[side] == BoxBorderStyle.None ? 0F : this.BorderWidths[side];

	/// <summary>Returns the border and padding on a side.</summary>
	/// <param name="side">The side.</param>
	/// <param name="basis">The width of the containing block.</param>
	/// <returns>The width of both.</returns>
	public float Edge(BoxSide side, float basis) => this.BorderWidth(side) + Math.Max(0F, this.Padding[side].Resolve(basis));

	/// <summary>Returns the height of a line of text in this style.</summary>
	/// <returns>The height.</returns>
	public float GetLineHeight() => this.LineHeightFactor is { } factor ? factor * this.FontSize : this.LineHeight ?? this.Font.Height;
}
