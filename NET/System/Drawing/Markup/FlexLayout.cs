// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Markup;

/// <summary>
/// Lays out flex containers (CSS Flexible Box Layout, 9): the main axis is the one the items follow each other on, the
/// cross axis the other one. Sizes of items are with their borders, and "outer" ones with their margins too.
/// </summary>
internal static class FlexLayout
{
	// Sizes are sums of rounded floats.
	private const float Tolerance = 0.01F;

	/// <summary>Returns the narrowest and widest widths of the items, without the borders of the container.</summary>
	/// <param name="box">The container.</param>
	/// <returns>The widths.</returns>
	public static (float Min, float Max) GetContentWidths(Box box)
	{
		BoxStyle style = box.Style;
		bool isRow = IsRow(style);
		float gaps = isRow ? style.ColumnGap.Resolve(0F) * Math.Max(0, box.Children.Count - 1) : 0F;
		float sumMin = gaps, sumMax = gaps, widestMin = 0F, widestMax = 0F;
		foreach (Box child in box.Children)
		{
			BoxStyle own = child.Style;
			(float min, float max) = BlockLayout.GetContentWidths(child);
			if (isRow && own.FlexBasis is { Unit: BoxLengthUnit.Pixel } basis)
			{
				// An item that cannot grow or shrink stays at its basis.
				float size = BlockLayout.AddEdges(child, basis.Value, 0F);
				if (own.FlexGrow == 0F)
				{
					(min, max) = (Math.Min(min, size), Math.Min(max, size));
				}

				if (own.FlexShrink == 0F)
				{
					(min, max) = (Math.Max(min, size), Math.Max(max, size));
				}
			}

			float margins = own.Margin.Left.Resolve(0F) + own.Margin.Right.Resolve(0F);
			sumMin += min + margins;
			sumMax += max + margins;
			widestMin = Math.Max(widestMin, min + margins);
			widestMax = Math.Max(widestMax, max + margins);
		}

		return isRow ? (style.FlexWrap == FlexWrap.NoWrap ? sumMin : widestMin, sumMax) : (widestMin, widestMax);
	}

	/// <summary>Lays a container out: sets its height, and the sizes and places of its items.</summary>
	/// <param name="box">The container.</param>
	/// <param name="width">Its width, with the borders.</param>
	/// <param name="containing">The width of the box around it.</param>
	public static void Layout(Box box, float width, float containing)
	{
		BoxStyle style = box.Style;
		float left = box.Edge(BoxSide.Left, containing), top = box.Edge(BoxSide.Top, containing);
		float edges = top + box.Edge(BoxSide.Bottom, containing);
		float inner = Math.Max(0F, width - left - box.Edge(BoxSide.Right, containing));
		float? height = box.GivenHeight is { } given ? Math.Max(0F, given - edges)
			: style.Height.Unit == BoxLengthUnit.Pixel ? Math.Max(0F, BlockLayout.GetHeight(box, 0F, containing) - edges) : null;
		float least = height ?? Math.Max(0F, BlockLayout.GetHeight(box, 0F, containing) - edges);
		box.IsEmpty = false;

		var axes = new Axes(style, inner);
		List<Item> items = CreateItems(box, axes, height);
		float? main = axes.IsRow ? inner : height;
		float mainGap = (axes.IsRow ? style.ColumnGap : style.RowGap).Resolve(axes.IsRow ? inner : height ?? 0F);
		float crossGap = (axes.IsRow ? style.RowGap : style.ColumnGap).Resolve(axes.IsRow ? height ?? 0F : inner);
		List<FlexLine> lines = Break(items, style.FlexWrap == FlexWrap.NoWrap ? null : main, mainGap);

		// A column without a height is as high as its items, but not less than its least height.
		float mainSize = main ?? 0F;
		if (main is null)
		{
			foreach (FlexLine line in lines)
			{
				mainSize = Math.Max(mainSize, line.GetHypotheticalSize(mainGap));
			}

			mainSize = Math.Max(mainSize, least);
		}

		foreach (FlexLine line in lines)
		{
			Flex(line, mainSize - (mainGap * (line.Items.Count - 1)));
			MeasureCross(line, axes);
		}

		// The lines share the cross size of the container.
		float? cross = axes.IsRow ? height : inner;
		if (lines.Count == 1 && style.FlexWrap == FlexWrap.NoWrap)
		{
			lines[0].Cross = cross ?? Math.Max(lines[0].Cross, least);
		}

		float crossSum = crossGap * Math.Max(0, lines.Count - 1);
		foreach (FlexLine line in lines)
		{
			crossSum += line.Cross;
		}

		float crossSize = cross ?? Math.Max(crossSum, least);
		(float crossStart, float crossSpace) = PlaceLines(lines, style.AlignContent, crossSize - crossSum);
		foreach (FlexLine line in lines)
		{
			line.Start = axes.IsCrossReversed ? crossSize - crossStart - line.Cross : crossStart;
			crossStart += line.Cross + crossGap + crossSpace;
			PlaceItems(line, axes, style, mainSize, mainGap);
			foreach (Item item in line.Items)
			{
				item.Box.X = left + (axes.IsRow ? item.MainStart : item.CrossStart);
				item.Box.Y = top + (axes.IsRow ? item.CrossStart : item.MainStart);
			}
		}

		box.Height = edges + (height ?? Math.Max(least, axes.IsRow ? crossSize : mainSize));
	}

	private static bool IsRow(BoxStyle style) => style.FlexDirection is FlexDirection.Row or FlexDirection.RowReverse;

	private static List<Item> CreateItems(Box box, Axes axes, float? height)
	{
		var items = new List<Item>(box.Children.Count);
		bool isOrdered = true;
		foreach (Box child in box.Children)
		{
			child.KeepsMargins = true;
			child.HasExactHeight = true;
			isOrdered &= items.Count == 0 || items[items.Count - 1].Box.Style.Order <= child.Style.Order;
			items.Add(CreateItem(child, axes, box.Style, height));
		}

		return isOrdered ? items : items.OrderBy(static item => item.Box.Style.Order).ToList();
	}

	private static Item CreateItem(Box box, Axes axes, BoxStyle container, float? height)
	{
		BoxStyle style = box.Style;
		float inner = axes.Width;
		FlexAlign align = style.AlignSelf != FlexAlign.Normal ? style.AlignSelf : container.AlignItems;
		var item = new Item(box, align == FlexAlign.Normal ? FlexAlign.Stretch : align)
		{
			MainBefore = style.Margin[axes.MainStart].Resolve(inner),
			MainAfter = style.Margin[axes.MainEnd].Resolve(inner),
			CrossBefore = style.Margin[axes.CrossStart].Resolve(inner),
			CrossAfter = style.Margin[axes.CrossEnd].Resolve(inner),
			IsAutoBefore = style.Margin[axes.MainStart].IsAuto,
			IsAutoAfter = style.Margin[axes.MainEnd].IsAuto,
			IsAutoCrossBefore = style.Margin[axes.CrossStart].IsAuto,
			IsAutoCrossAfter = style.Margin[axes.CrossEnd].IsAuto,

			// Objects, and images that are not there, keep their size.
			Grow = box.IsReplaced && GetImage(box) is null ? 0F : style.FlexGrow,
			Shrink = style.FlexShrink,
		};
		if (GetImage(box) is { } image)
		{
			image.GivenWidth = null;
		}

		if (axes.IsRow)
		{
			SetRowSizes(item, inner);
		}
		else
		{
			SetColumnSizes(item, inner, height);
		}

		item.Max = Math.Max(item.Min, item.Max);
		item.Main = MathCompat.Clamp(item.Base, item.Min, item.Max);
		return item;
	}

	private static void SetRowSizes(Item item, float inner)
	{
		Box box = item.Box;
		BoxStyle style = box.Style;
		(float min, float max) = BlockLayout.GetContentWidths(box);
		float WithEdges(BoxLength length) => BlockLayout.AddEdges(box, length.Resolve(inner), inner);

		item.Edges = box.Edge(BoxSide.Left, inner) + box.Edge(BoxSide.Right, inner);
		item.Max = style.MaxWidth.IsAuto ? float.PositiveInfinity : WithEdges(style.MaxWidth);
		bool isTable = style.Display == BoxDisplay.Table;
		if (!style.MinWidth.IsAuto && !isTable)
		{
			item.Min = Math.Max(item.Edges, WithEdges(style.MinWidth));
		}
		else if (isTable)
		{
			item.Min = min;
		}
		else if (style.ClipsOverflow)
		{
			item.Min = item.Edges;
		}
		else
		{
			// An item is not narrower than its longest word, unless its own width is less.
			float content = box.IsReplaced ? min : BlockLayout.GetInnerWidths(box).Min;
			item.Min = Math.Min(style.Width.IsAuto ? content : Math.Min(content, WithEdges(style.Width)), item.Max);
		}

		item.Base = style.FlexBasis is not { } basis ? (box.IsReplaced || isTable ? max : BlockLayout.GetInnerWidths(box).Max)
			: !basis.IsAuto ? Math.Max(item.Edges, WithEdges(basis))
			: style.Width.IsAuto ? max
			: WithEdges(style.Width);
	}

	private static void SetColumnSizes(Item item, float inner, float? height)
	{
		Box box = item.Box;
		BoxStyle style = box.Style;
		float available = Math.Max(0F, inner - item.CrossBefore - item.CrossAfter);
		bool stretches = item.Align == FlexAlign.Stretch && !item.IsAutoCrossBefore && !item.IsAutoCrossAfter;
		item.Cross = box.IsReplaced ? GetReplacedWidth(box, available, inner, stretches)
			: stretches && style.Width.IsAuto && style.Display != BoxDisplay.Table ? BlockLayout.GetWidth(box, available, inner)
			: BlockLayout.GetFitWidth(box, available, inner);
		float own = GetOwnHeight(box, item.Cross, inner);
		item.Edges = box.Edge(BoxSide.Top, inner) + box.Edge(BoxSide.Bottom, inner);
		float WithEdges(float value) => style.BorderBox ? Math.Max(value, item.Edges) : value + item.Edges;

		item.Max = float.PositiveInfinity;
		item.Min = style.MinHeight.Unit == BoxLengthUnit.Pixel ? WithEdges(style.MinHeight.Value) : style.ClipsOverflow ? item.Edges : own;
		item.Base = style.FlexBasis switch
		{
			{ Unit: BoxLengthUnit.Pixel } basis => WithEdges(basis.Value),
			{ Unit: BoxLengthUnit.Percent } basis when height is { } definite => WithEdges(basis.Resolve(definite)),
			_ => own,
		};
	}

	// The width of an image or an object in a column.
	private static float GetReplacedWidth(Box box, float available, float inner, bool stretches)
	{
		BoxStyle style = box.Style;
		if (GetImage(box) is null)
		{
			return Math.Min(available, BlockLayout.GetContentWidths(box).Max);
		}

		float width = !style.Width.IsAuto ? BlockLayout.AddEdges(box, style.Width.Resolve(inner), inner) : stretches ? available : BlockLayout.GetContentWidths(box).Max;
		if (!style.MaxWidth.IsAuto)
		{
			width = Math.Min(width, BlockLayout.AddEdges(box, style.MaxWidth.Resolve(inner), inner));
		}

		return style.MinWidth.IsAuto ? width : Math.Max(width, BlockLayout.AddEdges(box, style.MinWidth.Resolve(inner), inner));
	}

	// The image a box is, or null.
	private static InlineContent? GetImage(Box box)
		=> box.IsReplaced && box.Children[0].Paragraph!.Items[0].Content is { Image: not null } content ? content : null;

	private static float GetOwnHeight(Box box, float width, float containing)
	{
		SetImageWidth(box, width);
		return BlockLayout.GetOwnHeight(box, width, containing);
	}

	// The height of an image follows its width.
	private static void SetImageWidth(Box box, float width)
	{
		if (GetImage(box) is { } image)
		{
			image.GivenWidth = width;
		}
	}

	private static List<FlexLine> Break(List<Item> items, float? size, float gap)
	{
		var lines = new List<FlexLine>();
		var line = new FlexLine();
		float used = 0F;
		foreach (Item item in items)
		{
			float outer = item.Main + item.MainMargins;
			if (size is { } limit && line.Items.Count > 0 && used + gap + outer > limit + Tolerance)
			{
				lines.Add(line);
				line = new FlexLine();
			}

			used = line.Items.Count == 0 ? outer : used + gap + outer;
			line.Items.Add(item);
		}

		if (line.Items.Count > 0)
		{
			lines.Add(line);
		}

		return lines;
	}

	// Makes the items of a line longer or shorter to fill it (9.7).
	private static void Flex(FlexLine line, float available)
	{
		float sum = 0F;
		foreach (Item item in line.Items)
		{
			sum += item.Main + item.MainMargins;
		}

		bool grows = sum < available;
		foreach (Item item in line.Items)
		{
			float factor = grows ? item.Grow : item.Shrink;
			item.IsFrozen = factor == 0F || (grows ? item.Base > item.Main : item.Base < item.Main);
		}

		float? initial = null;
		while (true)
		{
			float free = available, factors = 0F, scaled = 0F;
			int left = 0;
			foreach (Item item in line.Items)
			{
				free -= item.MainMargins + (item.IsFrozen ? item.Main : item.Base);
				if (!item.IsFrozen)
				{
					left++;
					factors += grows ? item.Grow : item.Shrink;
					scaled += item.Shrink * Math.Max(0F, item.Base - item.Edges);
				}
			}

			if (left == 0)
			{
				return;
			}

			// Factors that sum to less than 1 only take that share of the space.
			initial ??= free;
			if (factors < 1F && Math.Abs(initial.Value * factors) < Math.Abs(free))
			{
				free = initial.Value * factors;
			}

			float violation = 0F;
			foreach (Item item in line.Items)
			{
				if (!item.IsFrozen)
				{
					float share = grows ? item.Grow / factors : scaled > 0F ? item.Shrink * Math.Max(0F, item.Base - item.Edges) / scaled : 0F;
					item.Target = item.Base + (free * share);
					item.Main = MathCompat.Clamp(item.Target, item.Min, item.Max);
					violation += item.Main - item.Target;
				}
			}

			foreach (Item item in line.Items)
			{
				item.IsFrozen |= violation == 0F || (violation > 0F ? item.Main > item.Target : item.Main < item.Target);
			}
		}
	}

	private static void MeasureCross(FlexLine line, Axes axes)
	{
		float above = 0F, below = 0F;
		foreach (Item item in line.Items)
		{
			if (axes.IsRow)
			{
				item.Cross = GetOwnHeight(item.Box, item.Main, axes.Width);
				if (item.IsOnBaseline)
				{
					// The baseline is that of the layout at this height.
					LayoutAt(item.Box, item.Main, axes.Width, null);
					item.Ascent = item.CrossBefore + (item.Box.GetBaseline(false) ?? item.Cross);
					above = Math.Max(above, item.Ascent);
					below = Math.Max(below, item.Cross + item.CrossMargins - item.Ascent);
				}
			}

			line.Cross = Math.Max(line.Cross, item.Cross + item.CrossMargins);
		}

		line.Ascent = above;
		line.Cross = Math.Max(line.Cross, above + below);
	}

	private static (float Start, float Space) PlaceLines(List<FlexLine> lines, FlexAlign align, float free)
	{
		if (lines.Count == 0)
		{
			return (0F, 0F);
		}

		if (align is FlexAlign.Normal or FlexAlign.Stretch)
		{
			foreach (FlexLine line in lines)
			{
				line.Cross += Math.Max(0F, free) / lines.Count;
			}

			return (0F, 0F);
		}

		return Distribute(align, free, lines.Count);
	}

	// The space before the first of some items, and what goes between them.
	private static (float Start, float Space) Distribute(FlexAlign align, float free, int count) => align switch
	{
		FlexAlign.End or FlexAlign.FlexEnd => (free, 0F),
		FlexAlign.Center => (free / 2F, 0F),
		FlexAlign.SpaceBetween when free > 0F && count > 1 => (0F, free / (count - 1)),
		FlexAlign.SpaceAround when free > 0F => (free / count / 2F, free / count),
		FlexAlign.SpaceEvenly when free > 0F => (free / (count + 1), free / (count + 1)),
		_ => (0F, 0F),
	};

	private static void PlaceItems(FlexLine line, Axes axes, BoxStyle style, float mainSize, float gap)
	{
		float free = mainSize - (gap * (line.Items.Count - 1));
		int autos = 0;
		foreach (Item item in line.Items)
		{
			free -= item.Main + item.MainMargins;
			autos += (item.IsAutoBefore ? 1 : 0) + (item.IsAutoAfter ? 1 : 0);
		}

		// Automatic margins take the space first.
		float margin = autos > 0 ? Math.Max(0F, free) / autos : 0F;
		(float position, float space) = autos > 0 && free > 0F ? (0F, 0F) : Distribute(GetJustify(style, axes), free, line.Items.Count);
		foreach (Item item in line.Items)
		{
			position += item.MainBefore + (item.IsAutoBefore ? margin : 0F);
			item.MainStart = axes.IsMainReversed ? mainSize - position - item.Main : position;
			position += item.Main + item.MainAfter + (item.IsAutoAfter ? margin : 0F) + gap + space;
			PlaceAcross(item, line, axes);
		}
	}

	// "start" and "end" do not follow a reversed direction, as "flex-start" and "flex-end" do.
	private static FlexAlign GetJustify(BoxStyle style, Axes axes)
	{
		bool isReversed = style.FlexDirection is FlexDirection.RowReverse or FlexDirection.ColumnReverse;
		return style.JustifyContent switch
		{
			FlexAlign.Start when isReversed => FlexAlign.FlexEnd,
			FlexAlign.End when isReversed => FlexAlign.FlexStart,
			_ => style.JustifyContent,
		};
	}

	private static void PlaceAcross(Item item, FlexLine line, Axes axes)
	{
		Box box = item.Box;
		BoxStyle style = box.Style;
		bool hasAuto = item.IsAutoCrossBefore || item.IsAutoCrossAfter;
		if (axes.IsRow)
		{
			// A table keeps the height of its rows.
			bool stretches = item.Align == FlexAlign.Stretch && !hasAuto && style.Height.Unit != BoxLengthUnit.Pixel && !box.IsReplaced && style.Display != BoxDisplay.Table;
			float height = stretches ? Math.Max(line.Cross - item.CrossMargins, GetLeastHeight(box, axes.Width)) : item.Cross;
			LayoutAt(box, item.Main, axes.Width, height == item.Cross ? null : height);
			item.Cross = height;
		}
		else
		{
			LayoutAt(box, item.Cross, axes.Width, Math.Abs(item.Main - GetOwnHeight(box, item.Cross, axes.Width)) < Tolerance ? null : item.Main);
		}

		float free = line.Cross - item.Cross - item.CrossMargins;
		float start = hasAuto ? (item.IsAutoCrossBefore ? Math.Max(0F, free) / (item.IsAutoCrossAfter ? 2F : 1F) : 0F) : item.Align switch
		{
			FlexAlign.Center => free / 2F,
			FlexAlign.FlexEnd => free,
			FlexAlign.End => axes.IsCrossReversed ? 0F : free,
			FlexAlign.Start => axes.IsCrossReversed ? free : 0F,
			FlexAlign.Baseline when axes.IsRow => axes.IsCrossReversed ? free - (line.Ascent - item.Ascent) : line.Ascent - item.Ascent,
			_ => 0F,
		};
		start += axes.IsCrossReversed ? item.CrossAfter : item.CrossBefore;
		item.CrossStart = line.Start + (axes.IsCrossReversed ? line.Cross - start - item.Cross : start);
	}

	private static float GetLeastHeight(Box box, float containing)
	{
		float edges = box.Edge(BoxSide.Top, containing) + box.Edge(BoxSide.Bottom, containing);
		return box.Style.MinHeight.Unit == BoxLengthUnit.Pixel ? Math.Max(edges, box.Style.MinHeight.Value + (box.Style.BorderBox ? 0F : edges)) : edges;
	}

	private static void LayoutAt(Box box, float width, float containing, float? height)
	{
		SetImageWidth(box, width);
		box.GivenHeight = height;
		BlockLayout.Layout(box, width, containing);
	}

	/// <summary>Which way the items of a container go.</summary>
	private sealed class Axes
	{
		public Axes(BoxStyle style, float width)
		{
			this.Width = width;
			this.IsRow = IsRow(style);

			// Lines of text go from right to left in some containers: so do rows, and the lines of columns.
			this.IsMainReversed = style.FlexDirection is FlexDirection.RowReverse or FlexDirection.ColumnReverse != (this.IsRow && style.RightToLeft);
			this.IsCrossReversed = style.FlexWrap == FlexWrap.WrapReverse != (!this.IsRow && style.RightToLeft);
			(BoxSide first, BoxSide last) = this.IsRow ? (BoxSide.Left, BoxSide.Right) : (BoxSide.Top, BoxSide.Bottom);
			(this.MainStart, this.MainEnd) = this.IsMainReversed ? (last, first) : (first, last);
			(this.CrossStart, this.CrossEnd) = this.IsRow ? (BoxSide.Top, BoxSide.Bottom) : (BoxSide.Left, BoxSide.Right);
		}

		/// <summary>Gets the width of the container, inside its borders.</summary>
		public float Width { get; }

		public bool IsRow { get; }

		public bool IsMainReversed { get; }

		public bool IsCrossReversed { get; }

		public BoxSide MainStart { get; }

		public BoxSide MainEnd { get; }

		/// <summary>Gets the top or left side, also where the cross axis is reversed.</summary>
		public BoxSide CrossStart { get; }

		public BoxSide CrossEnd { get; }
	}

	private sealed class FlexLine
	{
		public List<Item> Items { get; } = new();

		public float Cross { get; set; }

		public float Start { get; set; }

		public float Ascent { get; set; }

		public float GetHypotheticalSize(float gap)
		{
			float size = gap * (this.Items.Count - 1);
			foreach (Item item in this.Items)
			{
				size += item.Main + item.MainMargins;
			}

			return size;
		}
	}

	private sealed class Item
	{
		public Item(Box box, FlexAlign align)
		{
			this.Box = box;
			this.Align = align;
		}

		public Box Box { get; }

		public FlexAlign Align { get; }

		public bool IsOnBaseline => this.Align == FlexAlign.Baseline && !this.IsAutoCrossBefore && !this.IsAutoCrossAfter;

		public float MainBefore { get; init; }

		public float MainAfter { get; init; }

		public float CrossBefore { get; init; }

		public float CrossAfter { get; init; }

		public bool IsAutoBefore { get; init; }

		public bool IsAutoAfter { get; init; }

		public bool IsAutoCrossBefore { get; init; }

		public bool IsAutoCrossAfter { get; init; }

		public float MainMargins => this.MainBefore + this.MainAfter;

		public float CrossMargins => this.CrossBefore + this.CrossAfter;

		public float Grow { get; init; }

		public float Shrink { get; init; }

		/// <summary>Gets or sets the border and padding on the main axis.</summary>
		public float Edges { get; set; }

		public float Base { get; set; }

		public float Min { get; set; }

		public float Max { get; set; }

		public float Target { get; set; }

		public bool IsFrozen { get; set; }

		public float Main { get; set; }

		public float Cross { get; set; }

		public float Ascent { get; set; }

		public float MainStart { get; set; }

		public float CrossStart { get; set; }
	}
}
