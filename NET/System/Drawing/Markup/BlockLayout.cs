// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Markup;

/// <summary>
/// Lays out the boxes: blocks one below the other with collapsing margins (CSS 2.1, 8.3.1 and 10), lines of text, and
/// tables. What was laid out at the same width is kept.
/// </summary>
internal static class BlockLayout
{
	/// <summary>Lays a box out: sets its size and the places of the boxes inside.</summary>
	/// <param name="box">The box.</param>
	/// <param name="width">Its width, with the borders.</param>
	/// <param name="containing">The width of the box around it, inside its padding: what percentages refer to.</param>
	public static void Layout(Box box, float width, float containing)
	{
		if (box.LaidOut == (width, containing, box.GivenHeight))
		{
			box.Width = width;
			box.Height = box.NaturalHeight;
			return;
		}

		BoxStyle style = box.Style;
		if (box.Paragraph is { } paragraph)
		{
			box.Height = LineLayout.Layout(paragraph, style, width);
		}
		else
		{
			box.MarginTop = style.Margin.Top.Resolve(containing);
			box.MarginBottom = style.Margin.Bottom.Resolve(containing);
			if (box.IsReplaced)
			{
				Layout(box.Children[0], width, containing);
				box.Height = box.Children[0].Height;
			}
			else if (style.Display == BoxDisplay.Table)
			{
				TableLayout.Layout(box, width, containing);
			}
			else if (style.IsFlex)
			{
				FlexLayout.Layout(box, width, containing);
			}
			else
			{
				LayoutBlock(box, width, containing);
			}

			box.Height = box.GivenHeight ?? box.Height;
		}

		box.Width = width;
		box.NaturalHeight = box.Height;
		box.LaidOut = (width, containing, box.GivenHeight);
		if (box.GivenHeight is null)
		{
			box.OwnHeight = (width, containing, box.Height);
		}
	}

	/// <summary>Returns the height a box has at a width when it is not given one.</summary>
	/// <param name="box">The box.</param>
	/// <param name="width">Its width, with the borders.</param>
	/// <param name="containing">The width of the box around it.</param>
	/// <returns>The height, with the borders.</returns>
	public static float GetOwnHeight(Box box, float width, float containing)
	{
		if (box.OwnHeight is { } known && known.Width == width && known.Containing == containing)
		{
			return known.Height;
		}

		box.GivenHeight = null;
		Layout(box, width, containing);
		return box.Height;
	}

	/// <summary>Returns the width of a box in a line of text: that of its content, up to the width of the line.</summary>
	/// <param name="box">The box.</param>
	/// <param name="available">The width of the line without the margins of the box; 0 for the narrowest width, infinity for the widest.</param>
	/// <param name="containing">The width of the line.</param>
	/// <returns>The width, with the borders.</returns>
	public static float GetFitWidth(Box box, float available, float containing)
	{
		(float min, float max) = GetContentWidths(box);
		float fit = Math.Max(min, Math.Min(max, available));
		return MathCompat.IsFinite(containing) && containing > 0F ? GetWidth(box, fit, containing) : fit;
	}

	/// <summary>Returns the width of a block in a space.</summary>
	/// <param name="box">The box.</param>
	/// <param name="available">The space, without its margins.</param>
	/// <param name="containing">The width of the box around it.</param>
	/// <returns>The width, with the borders.</returns>
	public static float GetWidth(Box box, float available, float containing)
	{
		if (box.Paragraph is not null || box.IsReplaced)
		{
			return Math.Max(0F, available);
		}

		BoxStyle style = box.Style;
		if (style.Display == BoxDisplay.Table)
		{
			return TableLayout.GetWidth(box, available, containing);
		}

		float width = style.Width.IsAuto ? available : AddEdges(box, style.Width.Resolve(containing), containing);
		if (!style.MaxWidth.IsAuto)
		{
			width = Math.Min(width, AddEdges(box, style.MaxWidth.Resolve(containing), containing));
		}

		if (!style.MinWidth.IsAuto)
		{
			width = Math.Max(width, AddEdges(box, style.MinWidth.Resolve(containing), containing));
		}

		return Math.Max(width, box.Edge(BoxSide.Left, containing) + box.Edge(BoxSide.Right, containing));
	}

	/// <summary>Returns the narrowest and widest widths the content of a box can use, with its borders.</summary>
	/// <param name="box">The box.</param>
	/// <returns>The widths.</returns>
	public static (float Min, float Max) GetContentWidths(Box box)
	{
		if (box.ContentWidths is { } known)
		{
			return known;
		}

		float min = 0F, max = 0F;
		BoxStyle style = box.Style;
		if (box.Paragraph is { } paragraph)
		{
			max = LineLayout.Measure(paragraph, style, float.PositiveInfinity);
			min = LineLayout.Measure(paragraph, style, 0F);
		}
		else if (style.Display == BoxDisplay.Table && !box.IsReplaced)
		{
			(min, max) = TableLayout.GetContentWidths(box);
		}
		else
		{
			(min, max) = GetInnerWidths(box);
			if (!box.IsReplaced)
			{
				if (style.Width.Unit == BoxLengthUnit.Pixel && style.Display != BoxDisplay.TableCell)
				{
					min = max = AddEdges(box, style.Width.Value, 0F);
				}

				if (style.MaxWidth.Unit == BoxLengthUnit.Pixel)
				{
					float limit = AddEdges(box, style.MaxWidth.Value, 0F);
					min = Math.Min(min, limit);
					max = Math.Min(max, limit);
				}

				if (style.MinWidth.Unit == BoxLengthUnit.Pixel)
				{
					float limit = AddEdges(box, style.MinWidth.Value, 0F);
					min = Math.Max(min, limit);
					max = Math.Max(max, limit);
				}
			}
		}

		box.ContentWidths = (min, Math.Max(min, max));
		return box.ContentWidths.Value;
	}

	/// <summary>
	/// Returns the narrowest and widest widths the content of a box that is not a table needs, with the borders, whatever
	/// the width of its style is.
	/// </summary>
	/// <param name="box">The box.</param>
	/// <returns>The widths.</returns>
	public static (float Min, float Max) GetInnerWidths(Box box)
	{
		float min = 0F, max = 0F;
		if (box.Style.IsFlex && !box.IsReplaced)
		{
			(min, max) = FlexLayout.GetContentWidths(box);
		}
		else
		{
			foreach (Box child in box.Children)
			{
				(float childMin, float childMax) = GetContentWidths(child);
				float margins = child.Paragraph is null ? child.Style.Margin.Left.Resolve(0F) + child.Style.Margin.Right.Resolve(0F) : 0F;
				min = Math.Max(min, childMin + margins);
				max = Math.Max(max, childMax + margins);
			}
		}

		float edges = box.IsReplaced ? 0F : box.Edge(BoxSide.Left, 0F) + box.Edge(BoxSide.Right, 0F);
		return (min + edges, max + edges);
	}

	/// <summary>Returns a width of the style with the borders and padding, which <c>box-sizing</c> can have in it.</summary>
	/// <param name="box">The box.</param>
	/// <param name="width">The width.</param>
	/// <param name="containing">The width of the box around.</param>
	/// <returns>The width with the borders.</returns>
	public static float AddEdges(Box box, float width, float containing)
	{
		float edges = box.Edge(BoxSide.Left, containing) + box.Edge(BoxSide.Right, containing);
		return box.Style.BorderBox ? Math.Max(width, edges) : width + edges;
	}

	/// <summary>Returns the height of a box whose content has a height.</summary>
	/// <param name="box">The box.</param>
	/// <param name="height">The height of the content, with the borders.</param>
	/// <param name="containing">The width of the box around.</param>
	/// <returns>The height: that of the style when it is more, or when the box has an exact height.</returns>
	public static float GetHeight(Box box, float height, float containing)
	{
		BoxStyle style = box.Style;
		float edges = style.BorderBox ? 0F : box.Edge(BoxSide.Top, containing) + box.Edge(BoxSide.Bottom, containing);
		if (style.Height.Unit == BoxLengthUnit.Pixel)
		{
			height = box.HasExactHeight
				? Math.Max(style.Height.Value + edges, box.Edge(BoxSide.Top, containing) + box.Edge(BoxSide.Bottom, containing))
				: Math.Max(height, style.Height.Value + edges);
		}

		return style.MinHeight.Unit == BoxLengthUnit.Pixel ? Math.Max(height, style.MinHeight.Value + edges) : height;
	}

	private static void LayoutBlock(Box box, float width, float containing)
	{
		BoxStyle style = box.Style;
		float topEdge = box.Edge(BoxSide.Top, containing), bottomEdge = box.Edge(BoxSide.Bottom, containing);
		float leftEdge = box.Edge(BoxSide.Left, containing);
		float inner = Math.Max(0F, width - leftEdge - box.Edge(BoxSide.Right, containing));
		float y = topEdge;
		float margin = 0F;

		// Without a border or padding between them, the margins of the first and last children go through the box.
		bool atTop = topEdge == 0F && !box.KeepsMargins;
		bool isEmpty = true;
		foreach (Box child in box.Children)
		{
			BoxStyle own = child.Style;
			bool isLines = child.Paragraph is not null;
			float marginLeft = isLines ? 0F : own.Margin.Left.Resolve(inner);
			float marginRight = isLines ? 0F : own.Margin.Right.Resolve(inner);
			float childWidth = GetWidth(child, inner - marginLeft - marginRight, inner);
			Layout(child, childWidth, inner);
			child.X = leftEdge + GetLeft(child, style.RightToLeft, inner - childWidth, marginLeft, marginRight);
			if (child.IsEmpty)
			{
				margin = Collapse(margin, Collapse(child.MarginTop, child.MarginBottom));
				child.Y = atTop ? y : y + margin;
				continue;
			}

			margin = Collapse(margin, child.MarginTop);
			if (atTop)
			{
				box.MarginTop = Collapse(box.MarginTop, margin);
			}
			else
			{
				y += margin;
			}

			child.Y = y;
			y += child.Height;
			margin = child.MarginBottom;
			atTop = false;
			isEmpty = false;
		}

		if (box.Marker is not null && isEmpty)
		{
			// An empty item is as high as its marker.
			y += style.GetLineHeight();
			isEmpty = false;
			atTop = false;
		}

		bool hasHeight = style.Height is { Unit: BoxLengthUnit.Pixel, Value: > 0 } || style.MinHeight is { Unit: BoxLengthUnit.Pixel, Value: > 0 };
		if (isEmpty && atTop && bottomEdge == 0F && !hasHeight)
		{
			box.MarginTop = Collapse(box.MarginTop, margin);
			box.IsEmpty = true;
			box.Height = 0F;
			return;
		}

		box.IsEmpty = false;
		if (bottomEdge == 0F && !box.KeepsMargins && !hasHeight)
		{
			box.MarginBottom = Collapse(box.MarginBottom, margin);
		}
		else
		{
			y += margin;
		}

		box.Height = GetHeight(box, Math.Max(0F, y) + bottomEdge, containing);
	}

	// Where a box goes in the space it leaves.
	private static float GetLeft(Box box, bool rightToLeft, float space, float marginLeft, float marginRight)
	{
		if (box.Paragraph is not null || box.IsReplaced)
		{
			return marginLeft;
		}

		bool autoLeft = box.Style.Margin.Left.IsAuto, autoRight = box.Style.Margin.Right.IsAuto;
		float rest = space - marginLeft - marginRight;
		if (rest > 0 && (autoLeft || autoRight))
		{
			return autoLeft && autoRight ? rest / 2F : autoLeft ? rest : marginLeft;
		}

		return rightToLeft ? space - marginRight : marginLeft;
	}

	private static float Collapse(float first, float second)
		=> first >= 0 && second >= 0 ? Math.Max(first, second) : first < 0 && second < 0 ? Math.Min(first, second) : first + second;
}
