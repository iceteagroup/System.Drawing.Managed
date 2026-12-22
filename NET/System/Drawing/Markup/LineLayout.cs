// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Layout;
using System.Drawing.Engine.Text.Unicode;

namespace System.Drawing.Markup;

/// <summary>Breaks a paragraph into lines, as browsers do.</summary>
internal sealed class LineLayout
{
	// Widths are sums of rounded floats.
	private const float Tolerance = 0.01F;

	private readonly Paragraph paragraph;
	private readonly BoxStyle style;
	private readonly float width;
	private readonly bool measureOnly;
	private readonly List<Fragment> line = new();
	private readonly List<Fragment> word = new();
	private float lineWidth;
	private float wordWidth;

	// The part of the word's width that is spaces at its end: they can go past the end of the line.
	private float trailing;
	private bool wordEnds;
	private float top;
	private float widest;

	private LineLayout(Paragraph paragraph, BoxStyle style, float width, bool measureOnly)
	{
		this.paragraph = paragraph;
		this.style = style;
		this.width = width;
		this.measureOnly = measureOnly;
	}

	/// <summary>Lays a paragraph out: sets its lines.</summary>
	/// <param name="paragraph">The paragraph.</param>
	/// <param name="style">The style of its block.</param>
	/// <param name="width">The width.</param>
	/// <returns>The height.</returns>
	public static float Layout(Paragraph paragraph, BoxStyle style, float width)
	{
		paragraph.Lines.Clear();
		var layout = new LineLayout(paragraph, style, width, false);
		layout.Run();
		return layout.top;
	}

	/// <summary>Returns the widest line of a paragraph at a width, without setting its lines.</summary>
	/// <param name="paragraph">The paragraph.</param>
	/// <param name="style">The style of its block.</param>
	/// <param name="width">The width: 0 for the narrowest content, infinity for the widest.</param>
	/// <returns>The width of the widest line.</returns>
	public static float Measure(Paragraph paragraph, BoxStyle style, float width)
	{
		var layout = new LineLayout(paragraph, style, width, true);
		layout.Run();
		return layout.widest;
	}

	/// <summary>Returns the size of an image, an object or a box, without its borders and margins.</summary>
	/// <param name="item">The item.</param>
	/// <param name="width">The width of the paragraph.</param>
	/// <returns>The size.</returns>
	public static SizeF GetContentSize(InlineItem item, float width)
	{
		BoxStyle style = item.Style;
		InlineContent content = item.Content!;
		float edges = style.Edge(BoxSide.Left, width) + style.Edge(BoxSide.Right, width) + style.Margin.Left.Resolve(width) + style.Margin.Right.Resolve(width);
		bool bounded = MathCompat.IsFinite(width) && width > 0;
		if (content.Box is { } box)
		{
			// The box is laid out only for the lines: to measure them, its width is enough.
			float margins = style.Margin.Left.Resolve(width) + style.Margin.Right.Resolve(width);
			float edge = style.Edge(BoxSide.Left, width) + style.Edge(BoxSide.Right, width);
			return new SizeF(Math.Max(0F, BlockLayout.GetFitWidth(box, width - margins, width) - edge), 0F);
		}

		if (content.Object is { } target)
		{
			float objectWidth = target.LayoutSize.Width > 0 ? target.LayoutSize.Width : style.Width.Unit == BoxLengthUnit.Percent ? style.Width.Resolve(width)
				: bounded ? Math.Max(0F, width - edges) : 0F;
			return new SizeF(objectWidth, Math.Max(0F, target.LayoutSize.Height));
		}

		SizeF natural = content.Image is { } image ? new SizeF(image.Width, image.Height) : SizeF.Empty;
		bool isText = content.Image is null && content.AlternativeText.Length > 0;
		if (isText)
		{
			natural = new SizeF(style.Font.Measure(content.AlternativeText), style.Font.Height);
		}

		float ratio = natural.Height > 0 && natural.Width > 0 && !isText ? natural.Width / natural.Height : 0F;
		bool hasWidth = !style.Width.IsAuto && (style.Width.Unit == BoxLengthUnit.Pixel || bounded);
		bool hasHeight = style.Height.Unit == BoxLengthUnit.Pixel;
		SizeF size = natural;
		if (content.GivenWidth is { } given)
		{
			size.Width = Math.Max(0F, given - style.Edge(BoxSide.Left, width) - style.Edge(BoxSide.Right, width));
			size.Height = hasHeight ? style.Height.Value : ratio > 0 ? size.Width / ratio : natural.Height;
			return size;
		}

		if (hasWidth)
		{
			size.Width = style.Width.Resolve(width);
			size.Height = hasHeight ? style.Height.Value : ratio > 0 ? size.Width / ratio : natural.Height;
		}
		else if (hasHeight)
		{
			size.Height = style.Height.Value;
			size.Width = ratio > 0 ? size.Height * ratio : natural.Width;
		}

		// The alternative text is cut at the end of the line.
		float max = !style.MaxWidth.IsAuto && (style.MaxWidth.Unit == BoxLengthUnit.Pixel || bounded) ? style.MaxWidth.Resolve(width) : isText && bounded ? width : float.PositiveInfinity;
		max = style.MaxWidth.Unit == BoxLengthUnit.Percent || isText ? max - edges : max;
		if (size.Width > max)
		{
			max = Math.Max(0F, max);
			size.Height = ratio > 0 && !hasHeight ? max / ratio : size.Height;
			size.Width = max;
		}

		return size;
	}

	private static float GetOuterWidth(InlineItem item, float width)
	{
		// The margins of a block are around its box.
		BoxStyle style = item.Style;
		float margins = style.IsInline ? style.Margin.Left.Resolve(width) + style.Margin.Right.Resolve(width) : 0F;
		return GetContentSize(item, width).Width + style.Edge(BoxSide.Left, width) + style.Edge(BoxSide.Right, width) + margins;
	}

	private float GetEdgeWidth(InlineItem item)
	{
		BoxSide side = item.Kind == InlineKind.Open != item.Style.RightToLeft ? BoxSide.Left : BoxSide.Right;
		float basis = MathCompat.IsFinite(this.width) ? this.width : 0F;
		return item.Style.Margin[side].Resolve(basis) + item.Style.Edge(side, basis);
	}

	private void Run()
	{
		LineBreakKind[] breaks = this.paragraph.Breaks;
		foreach (InlineItem item in this.paragraph.Items)
		{
			switch (item.Kind)
			{
				case InlineKind.Open:
					this.EndWordIfDue();
					this.AddToWord(new Fragment(item, item.Start, 0, this.GetEdgeWidth(item)));
					break;
				case InlineKind.Close:
					// It stays with the word before it, even where the line can be broken.
					this.AddToWord(new Fragment(item, item.Start, 0, this.GetEdgeWidth(item)), keepsTrailing: true);
					break;
				case InlineKind.Break:
					this.EndWord();
					this.EndLine(item);
					break;
				case InlineKind.Content:
					// Browsers can break a line at the sides of an image or a box whatever the characters there are.
					bool wraps = !(item.Content!.Box is null ? item.Style.NoWrap : item.Content.NoWrap);
					this.wordEnds |= wraps && this.word.Count > 0 && this.word[this.word.Count - 1].Item.Kind != InlineKind.Open;
					this.EndWordIfDue();
					this.AddToWord(new Fragment(item, item.Start, item.Length, GetOuterWidth(item, this.width)));
					this.wordEnds = wraps;
					break;
				default:
					this.AddText(item, breaks);
					break;
			}
		}

		this.EndWord();
		if (this.line.Count > 0)
		{
			this.EndLine(null);
		}
	}

	private void AddText(InlineItem item, LineBreakKind[] breaks)
	{
		string text = this.paragraph.Text;
		int start = item.Start;
		for (int i = item.Start + 1; i <= item.End; i++)
		{
			LineBreakKind kind = breaks[i];
			bool isEnd = i == item.End;
			bool isLineFeed = text[i - 1] == '\n';
			if (!isEnd && !isLineFeed && (kind == LineBreakKind.None || item.Style.NoWrap))
			{
				continue;
			}

			this.EndWordIfDue();
			int end = isLineFeed ? i - 1 : i;
			int trimmed = end;
			while (trimmed > start && text[trimmed - 1] == ' ')
			{
				trimmed--;
			}

			if (end > start)
			{
				float wide = item.Style.Font.Measure(text.Substring(start, end - start));
				this.AddToWord(new Fragment(item, start, end - start, wide));
				this.trailing = trimmed == end ? 0F : wide - item.Style.Font.Measure(text.Substring(start, trimmed - start));
			}

			start = i;
			if (isLineFeed)
			{
				this.EndWord();
				this.EndLine(item);
			}
			else
			{
				this.wordEnds = kind != LineBreakKind.None && !item.Style.NoWrap;
			}
		}
	}

	private void AddToWord(Fragment fragment, bool keepsTrailing = false)
	{
		this.word.Add(fragment);
		this.wordWidth += fragment.Width;
		this.trailing = keepsTrailing ? this.trailing : 0F;
	}

	private void EndWordIfDue()
	{
		if (this.wordEnds)
		{
			this.EndWord();
		}
	}

	private void EndWord()
	{
		this.wordEnds = false;
		if (this.word.Count == 0)
		{
			return;
		}

		// Words measured apart miss the kerning across the spaces between them: before the line is broken, it is measured
		// again as it will be drawn.
		float limit = this.width + Tolerance;
		if (this.line.Count > 0 && this.lineWidth + this.wordWidth - this.trailing > limit && HasContent(this.line) && this.MeasureWithWord() > limit)
		{
			this.EndLine(null);
		}

		if (!this.measureOnly && this.wordWidth - this.trailing > limit && this.lineWidth == 0F && this.style.BreakWords)
		{
			this.SplitWord();
		}

		this.line.AddRange(this.word);
		this.lineWidth += this.wordWidth;
		this.word.Clear();
		this.wordWidth = 0F;
		this.trailing = 0F;
	}

	private static bool HasContent(List<Fragment> fragments)
	{
		foreach (Fragment fragment in fragments)
		{
			if (fragment.Length > 0)
			{
				return true;
			}
		}

		return false;
	}

	// The width of the line with the word: the fragments of an item measured as one text.
	private float MeasureWithWord()
	{
		List<Fragment> merged = Merge(this.line, this.word);
		this.TrimEnd(merged);
		float sum = 0F;
		foreach (Fragment fragment in merged)
		{
			sum += this.GetWidth(fragment);
		}

		return sum;
	}

	private float GetWidth(Fragment fragment) => fragment.Item.Kind == InlineKind.Text ? fragment.Item.Style.Font.Measure(fragment.GetText(this.paragraph)) : fragment.Width;

	private static List<Fragment> Merge(List<Fragment> first, List<Fragment>? second = null)
	{
		var merged = new List<Fragment>();
		foreach (Fragment fragment in first)
		{
			Add(fragment);
		}

		if (second is not null)
		{
			foreach (Fragment fragment in second)
			{
				Add(fragment);
			}
		}

		return merged;

		void Add(Fragment fragment)
		{
			if (fragment.Item.Kind == InlineKind.Text && merged.Count > 0 && merged[merged.Count - 1] is { } last && last.Item == fragment.Item && last.End == fragment.Start)
			{
				last.Length += fragment.Length;
			}
			else
			{
				merged.Add(new Fragment(fragment.Item, fragment.Start, fragment.Length, fragment.Width));
			}
		}
	}

	// Spaces at the end of a line hang: they take no room.
	private void TrimEnd(List<Fragment> fragments)
	{
		for (int i = fragments.Count - 1; i >= 0; i--)
		{
			Fragment fragment = fragments[i];
			if (fragment.Item.Kind is InlineKind.Open or InlineKind.Close)
			{
				continue;
			}

			if (fragment.Item.Kind != InlineKind.Text || fragment.Item.Style.WhiteSpace == BoxWhiteSpace.Pre)
			{
				return;
			}

			while (fragment.Length > 0 && this.paragraph.Text[fragment.End - 1] == ' ')
			{
				fragment.Length--;
			}

			if (fragment.Length > 0)
			{
				return;
			}
		}
	}

	// A word wider than the line is broken between characters.
	private void SplitWord()
	{
		var parts = new List<Fragment>(this.word);
		this.word.Clear();
		this.wordWidth = 0F;
		foreach (Fragment part in parts)
		{
			if (part.Item.Kind != InlineKind.Text)
			{
				this.word.Add(part);
				this.wordWidth += part.Width;
				continue;
			}

			int start = part.Start;
			float used = this.wordWidth;
			float rest = part.Width;
			while (used + rest > this.width + Tolerance)
			{
				int length = this.FitCharacters(part.Item, start, part.End - start, this.width - used, used <= 0F);
				if (length >= part.End - start)
				{
					break;
				}

				if (length > 0)
				{
					this.word.Add(new Fragment(part.Item, start, length, 0F));
				}

				this.line.AddRange(this.word);
				this.word.Clear();
				this.EndLine(null);
				start += length;
				used = 0F;

				// A rest much longer than a line is not measured for each line.
				rest = length > 0 && part.End - start > 4 * length ? float.PositiveInfinity : part.Item.Style.Font.Measure(this.paragraph.Text.Substring(start, part.End - start));
			}

			var last = new Fragment(part.Item, start, part.End - start, float.IsInfinity(rest) ? 0F : rest);
			this.word.Add(last);
			this.wordWidth = used + last.Width;
		}
	}

	// How many characters fit in a width; at least one when the line is empty.
	private int FitCharacters(InlineItem item, int start, int length, float available, bool atLeastOne)
	{
		string text = this.paragraph.Text;
		MarkupFont font = item.Style.Font;
		ReadOnlySpan<char> span = text.AsSpan(start, length);
		int fits = 0;
		int step = 16;
		while (fits < length)
		{
			int next = fits;
			for (int i = 0; i < step && next < length; i++)
			{
				next = TextSegmenter.NextGraphemeClusterBoundary(span, next);
			}

			if ((!atLeastOne || fits > 0 || step > 1) && font.Measure(text.Substring(start, next)) > available + Tolerance)
			{
				if (step == 1)
				{
					break;
				}

				step /= 4;
				continue;
			}

			fits = next;
		}

		return fits;
	}

	private void EndLine(InlineItem? lineBreak)
	{
		List<Fragment> fragments = Merge(this.line);
		this.line.Clear();
		this.lineWidth = 0F;
		this.TrimEnd(fragments);
		float sum = 0F;
		foreach (Fragment fragment in fragments)
		{
			fragment.Width = this.GetWidth(fragment);
			sum += fragment.Width;
		}

		this.widest = Math.Max(this.widest, sum);
		if (this.measureOnly)
		{
			return;
		}

		var result = new Line { Top = this.top };
		result.Fragments.AddRange(this.Order(fragments));
		float x = this.GetAlignment() switch
		{
			BoxAlign.Right => this.width - sum,
			BoxAlign.Center => (this.width - sum) / 2F,
			_ => 0F,
		};
		x = this.paragraph.RightToLeft ? Math.Min(x, this.width - sum) : Math.Max(0F, x);
		foreach (Fragment fragment in result.Fragments)
		{
			fragment.X = x;
			x += fragment.Width;
		}

		this.SetHeights(result, lineBreak);
		this.top += result.Height;
		this.paragraph.Lines.Add(result);
	}

	private BoxAlign GetAlignment()
	{
		BoxAlign align = this.paragraph.Align ?? this.style.Align;
		return align switch
		{
			BoxAlign.Start => this.paragraph.RightToLeft ? BoxAlign.Right : BoxAlign.Left,
			BoxAlign.End => this.paragraph.RightToLeft ? BoxAlign.Left : BoxAlign.Right,
			_ => align,
		};
	}

	// The fragments from left to right: those with text of both directions are split (UAX #9, rule L2).
	private List<Fragment> Order(List<Fragment> fragments)
	{
		if (this.paragraph.Levels is not { } levels)
		{
			return fragments;
		}

		var split = new List<Fragment>();
		var splitLevels = new List<byte>();
		foreach (Fragment fragment in fragments)
		{
			int start = fragment.Start;
			if (fragment.Length == 0)
			{
				// The edge of an element goes with its text.
				int near = fragment.Item.Kind == InlineKind.Close ? start - 1 : start;
				Add(fragment, near >= 0 && near < levels.Length ? levels[near] : (byte)(this.paragraph.RightToLeft ? 1 : 0));
				continue;
			}

			for (int i = start + 1; i <= fragment.End; i++)
			{
				if (i < fragment.End && levels[i] == levels[start])
				{
					continue;
				}

				bool isWhole = start == fragment.Start && i == fragment.End;
				var part = isWhole ? fragment : new Fragment(fragment.Item, start, i - start, 0F);
				if (!isWhole)
				{
					part.Width = this.GetWidth(part);
				}

				Add(part, levels[start]);
				start = i;
			}
		}

		int[] order = new int[split.Count];
		for (int i = 0; i < order.Length; i++)
		{
			order[i] = i;
		}

		BidiText.ReorderByLevels(splitLevels.ToArray(), order);
		var result = new List<Fragment>(split.Count);
		foreach (int index in order)
		{
			result.Add(split[index]);
		}

		return result;

		void Add(Fragment fragment, byte level)
		{
			fragment.RightToLeft = (level & 1) != 0;
			split.Add(fragment);
			splitLevels.Add(level);
		}
	}

	private void SetHeights(Line result, InlineItem? lineBreak)
	{
		// Every line is at least as high as one with text in the style of the block.
		float above = 0F, below = 0F;
		AddText(this.style);
		if (lineBreak is not null)
		{
			AddText(lineBreak.Style);
		}

		float tallest = 0F;
		foreach (Fragment fragment in result.Fragments)
		{
			BoxStyle own = fragment.Item.Style;
			if (fragment.Item.Kind != InlineKind.Content)
			{
				AddText(own);
				if (fragment.Item.Kind == InlineKind.Text && own.LineHeight is null && own.LineHeightFactor is null)
				{
					(float height, float baseline) = own.Font.MeasureLine(fragment.GetText(this.paragraph));
					Add(own, height, baseline);
				}

				continue;
			}

			InlineContent content = fragment.Item.Content!;
			if (content.Box is { } box)
			{
				float left = own.Margin.Left.Resolve(this.width);
				BlockLayout.Layout(box, fragment.Width - left - own.Margin.Right.Resolve(this.width), this.width);
				box.X = fragment.X + left;
				fragment.Height = box.Height;
			}
			else
			{
				fragment.Height = GetContentSize(fragment.Item, this.width).Height + own.Edge(BoxSide.Top, this.width) + own.Edge(BoxSide.Bottom, this.width);
			}

			float marginTop = own.Margin.Top.Resolve(this.width), marginBottom = own.Margin.Bottom.Resolve(this.width);
			if (!own.IsInline)
			{
				marginTop = marginBottom = 0F;
			}

			float outer = fragment.Height + marginTop + marginBottom;
			switch (own.VerticalAlign)
			{
				case BoxVerticalAlign.Baseline:
					float under = GetUnder(content, own, outer, marginTop);
					above = Math.Max(above, outer - under - own.BaselineShift);
					below = Math.Max(below, under + own.BaselineShift);
					fragment.Top = marginTop + under - outer + own.BaselineShift;
					break;
				case BoxVerticalAlign.Middle:
					float center = this.style.Font.XHeight / 2F;
					above = Math.Max(above, (outer / 2F) + center);
					below = Math.Max(below, (outer / 2F) - center);
					fragment.Top = marginTop - (outer / 2F) - center;
					break;
				default:
					tallest = Math.Max(tallest, outer);
					break;
			}
		}

		// A block that is an image or an object is only as high as it.
		if (result.Fragments.Count == 1 && result.Fragments[0].Item is { Kind: InlineKind.Content } only && !only.Style.IsInline)
		{
			above = result.Fragments[0].Height;
			below = 0F;
			result.Fragments[0].Top = -above;
		}

		result.Height = Math.Max(above + below, tallest);
		result.Baseline = this.top + above;
		foreach (Fragment fragment in result.Fragments)
		{
			if (fragment.Item.Kind != InlineKind.Content)
			{
				continue;
			}

			BoxStyle own = fragment.Item.Style;
			fragment.Top = own.VerticalAlign switch
			{
				BoxVerticalAlign.Top => this.top + own.Margin.Top.Resolve(this.width),
				BoxVerticalAlign.Bottom => this.top + result.Height - fragment.Height - own.Margin.Bottom.Resolve(this.width),
				_ => result.Baseline + fragment.Top,
			};
			if (fragment.Item.Content!.Box is { } box)
			{
				box.Y = fragment.Top;
			}
		}

		// How much of an image, an object or a box is below the baseline.
		float GetUnder(InlineContent content, BoxStyle own, float outer, float marginTop)
		{
			if (content.Box is { } box)
			{
				// The last line of the box is on the baseline, unless what goes past the box is cut.
				bool last = own.Display == BoxDisplay.InlineBlock;
				return own.ClipsOverflow && last ? 0F : box.GetBaseline(last) is { } baseline ? outer - marginTop - baseline : 0F;
			}

			// Alternative text sits on the baseline as text does. An image not there yet whose height is known takes the
			// place it will have: nothing moves when it comes.
			return content is { Object: null, Image: null, AlternativeText.Length: > 0 } && own.Height.Unit != BoxLengthUnit.Pixel
				? own.Font.Height - own.Font.Baseline + own.Edge(BoxSide.Bottom, this.width) : 0F;
		}

		void AddText(BoxStyle own)
		{
			float height = own.GetLineHeight();
			Add(own, height, own.Font.GetBaseline(height));
		}

		void Add(BoxStyle own, float height, float baseline)
		{
			above = Math.Max(above, baseline - own.BaselineShift);
			below = Math.Max(below, height - baseline + own.BaselineShift);
		}
	}
}
