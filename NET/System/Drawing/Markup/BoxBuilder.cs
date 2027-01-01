// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Globalization;

namespace System.Drawing.Markup;

/// <summary>Makes the boxes of an element tree.</summary>
internal sealed class BoxBuilder
{
	private readonly StyleComputer styles;
	private readonly Func<string, Image?>? imageResolver;
	private readonly MarkupExtender extender;
	private readonly Dictionary<SvgElement, (int Index, int Number)> counters = new();

	/// <summary>
	/// Initializes a new instance of the <see cref="BoxBuilder"/> class.
	/// </summary>
	/// <param name="styles">The styles.</param>
	/// <param name="imageResolver">The function that returns the images, or null.</param>
	/// <param name="extender">What the application supplied for the elements.</param>
	public BoxBuilder(StyleComputer styles, Func<string, Image?>? imageResolver, MarkupExtender extender)
	{
		this.extender = extender;
		this.styles = styles;
		this.imageResolver = imageResolver;
	}

	/// <summary>Gets the objects of the boxes built, in order.</summary>
	public List<MarkupObject> Objects { get; } = new();

	/// <summary>Gets the links of the boxes built, in order.</summary>
	public List<MarkupLink> Links { get; } = new();

	/// <summary>Gets the images of the boxes built, in order.</summary>
	public List<InlineContent> Images { get; } = new();

	/// <summary>Gets the objects to use again instead of new ones of the same name, in order.</summary>
	public Queue<MarkupObject> Reusable { get; } = new();

	/// <summary>Makes the boxes of a block.</summary>
	/// <param name="element">The element.</param>
	/// <param name="style">Its style.</param>
	/// <param name="link">The link it is in, or null.</param>
	/// <returns>The box.</returns>
	public Box Build(SvgElement element, BoxStyle style, MarkupLink? link = null)
	{
		var box = new Box(style);
		if (style.Display == BoxDisplay.TableCell)
		{
			box.KeepsMargins = true;
			box.ColumnSpan = ParseSpan(element, "colspan", MarkupLimits.MaxColumns);
			box.RowSpan = ParseSpan(element, "rowspan", ushort.MaxValue);
		}
		else if (style.Display == BoxDisplay.ListItem)
		{
			box.Marker = this.CreateMarker(element, style);
		}

		if (style.IsFlex)
		{
			box.HasExactHeight = true;
			this.AddFlexItems(box, element, style, link);
			return box;
		}

		var flow = new Flow(this, box);
		flow.AddChildren(element, style, link, null);
		flow.EndParagraph();
		return box;
	}

	// Each element in a flex container is an item, and so is the text between two of them.
	private void AddFlexItems(Box box, SvgElement element, BoxStyle style, MarkupLink? link)
	{
		Box? text = null;
		Flow? flow = null;
		foreach (SvgNode node in element.Children)
		{
			if (node is SvgTextNode textNode)
			{
				if (flow is null && string.IsNullOrWhiteSpace(textNode.Text))
				{
					continue;
				}

				AddTo().AddText(textNode.Text, style, link, null);
			}
			else if (node is SvgElement { LocalName: "br" or "wbr" } lineBreak)
			{
				AddTo().AddElement(lineBreak, style, link, null);
			}
			else if (node is SvgElement child && this.styles.Compute(child, style) is { } own && own.Display != BoxDisplay.None)
			{
				EndText();
				var holder = new Box(style);
				new Flow(this, holder).AddFlexItem(child, own.ToFlexItem(), link);
				box.Children.AddRange(holder.Children);
			}
		}

		EndText();

		Flow AddTo()
		{
			if (flow is null)
			{
				BoxStyle own = style.CreateChild();
				own.Display = BoxDisplay.Block;
				own.Font = style.Font;
				own.BaselineShift = 0F;
				text = new Box(own);
				flow = new Flow(this, text);
			}

			return flow;
		}

		void EndText()
		{
			flow?.EndParagraph();
			if (text is { Children.Count: > 0 })
			{
				box.Children.Add(text);
			}

			text = null;
			flow = null;
		}
	}

	/// <summary>Makes the box of a child of the body.</summary>
	/// <param name="element">The element.</param>
	/// <param name="parent">The style of the body.</param>
	/// <returns>The box, without height when the element is not shown.</returns>
	public Box BuildChild(SvgElement element, BoxStyle parent)
	{
		var holder = new Box(parent);
		var flow = new Flow(this, holder);
		flow.AddElement(element, parent, null, null);
		flow.EndParagraph();
		return holder.Children.Count == 1 ? holder.Children[0] : new Box(new BoxStyle { Display = BoxDisplay.Block, Font = parent.Font, Family = parent.Family, FontSize = parent.FontSize });
	}

	private static int ParseSpan(SvgElement element, string name, int max)
		=> int.TryParse(element.GetAttribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int span) ? MathCompat.Clamp(span, 1, max) : 1;

	private static float ParseSize(BoxLength length) => length.Unit == BoxLengthUnit.Pixel ? length.Value : 0F;

	private ListMarker? CreateMarker(SvgElement item, BoxStyle style)
	{
		if (item.GetAttribute(MarkupTree.CheckedAttribute) is { } isChecked)
		{
			return new ListMarker(isChecked == "true" ? ListMarkerKind.Checked : ListMarkerKind.Unchecked, string.Empty);
		}

		switch (style.ListStyle)
		{
			case "none":
				return null;
			case "disc":
				return new ListMarker(ListMarkerKind.Disc, string.Empty);
			case "circle":
				return new ListMarker(ListMarkerKind.Circle, string.Empty);
			case "square":
				return new ListMarker(ListMarkerKind.Square, string.Empty);
			default:
				string number = FormatNumber(this.GetNumber(item), style.ListStyle);
				return new ListMarker(ListMarkerKind.Text, style.RightToLeft ? " ." + number : number + ". ");
		}
	}

	// Items are built in order: the count goes on from the last item of the same list.
	private int GetNumber(SvgElement item)
	{
		if (item.Parent is not { } list)
		{
			return 1;
		}

		if (!this.counters.TryGetValue(list, out (int Index, int Number) last))
		{
			last = (-1, TryParseInteger(list, "start", out int start) ? start - 1 : 0);
		}

		IReadOnlyList<SvgNode> siblings = list.Children;
		for (int i = last.Index + 1; i <= item.IndexInParent; i++)
		{
			if (siblings[i] is SvgElement { LocalName: "li" } element)
			{
				last.Number = TryParseInteger(element, "value", out int value) ? value : unchecked(last.Number + 1);
			}
		}

		last.Index = Math.Max(last.Index, item.IndexInParent);
		this.counters[list] = last;
		return last.Number;
	}

	private static bool TryParseInteger(SvgElement element, string name, out int value)
		=> int.TryParse(element.GetAttribute(name), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);

	private static string FormatNumber(int number, string format) => format switch
	{
		"lower-alpha" or "lower-latin" when number > 0 => FormatLetters(number),
		"upper-alpha" or "upper-latin" when number > 0 => FormatLetters(number).ToUpperInvariant(),
		"lower-roman" when number is > 0 and < 4000 => FormatRoman(number),
		"upper-roman" when number is > 0 and < 4000 => FormatRoman(number).ToUpperInvariant(),
		"decimal-leading-zero" => number.ToString("00", CultureInfo.InvariantCulture),
		_ => number.ToString(CultureInfo.InvariantCulture),
	};

	private static string FormatLetters(int number)
	{
		string result = string.Empty;
		for (; number > 0; number = (number - 1) / 26)
		{
			result = (char)('a' + ((number - 1) % 26)) + result;
		}

		return result;
	}

	private static string FormatRoman(int number)
	{
		string[] symbols = ["m", "cm", "d", "cd", "c", "xc", "l", "xl", "x", "ix", "v", "iv", "i"];
		int[] values = [1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1];
		var result = new global::System.Text.StringBuilder();
		for (int i = 0; i < values.Length; i++)
		{
			for (; number >= values[i]; number -= values[i])
			{
				result.Append(symbols[i]);
			}
		}

		return result.ToString();
	}

	private MarkupObject CreateObject(SvgElement element, string name, BoxStyle style)
	{
		MarkupObject? result = null;
		if (this.Reusable.Count > 0 && string.Equals(this.Reusable.Peek().Name, name, StringComparison.Ordinal))
		{
			result = this.Reusable.Dequeue();
		}

		MarkupTagContent? content = this.extender.GetObject(element);
		result ??= new MarkupObject(name) { Size = content?.Size ?? new SizeF(ParseSize(style.Width), ParseSize(style.Height)), Tag = content?.Tag };
		result.Info = element.GetAttribute("title") ?? string.Empty;
		result.Text = element.GetTextContent();
		result.IsComplete = !element.HasAttribute(MarkupTree.OpenAttribute);
		this.Objects.Add(result);
		return result;
	}

	private InlineContent CreateImage(SvgElement element)
	{
		string source = element.GetAttribute("src") ?? string.Empty;
		var result = new InlineContent
		{
			Source = source,
			AlternativeText = element.GetAttribute("alt") ?? string.Empty,
			Image = source.Length > 0 ? this.imageResolver?.Invoke(source) : null,
		};
		this.Images.Add(result);
		return result;
	}

	/// <summary>Collects the inline content of a block into paragraphs, between the blocks inside it.</summary>
	private sealed class Flow
	{
		private readonly BoxBuilder builder;
		private readonly Box box;
		private readonly global::System.Text.StringBuilder text = new();
		private List<InlineItem> items = new();
		private bool hasContent;

		// Whether a space would be the first of the line, or follow another one.
		private bool afterSpace = true;

		public Flow(BoxBuilder builder, Box box)
		{
			this.builder = builder;
			this.box = box;
		}

		public void AddChildren(SvgElement element, BoxStyle style, MarkupLink? link, InlineDecoration? decoration)
		{
			foreach (SvgNode node in element.Children)
			{
				if (node is SvgTextNode textNode)
				{
					this.AddText(textNode.Text, style, link, decoration);
				}
				else if (node is SvgElement child)
				{
					this.AddElement(child, style, link, decoration);
				}
			}
		}

		public void EndParagraph()
		{
			// The space at the end of the last line.
			for (int i = this.items.Count - 1; i >= 0 && this.items[i].Kind is InlineKind.Text or InlineKind.Close or InlineKind.Open; i--)
			{
				InlineItem item = this.items[i];
				if (item.Kind == InlineKind.Text)
				{
					if (!item.Style.KeepsSpace && item.Length > 0 && this.text[this.text.Length - 1] == ' ')
					{
						item.Length--;
						this.text.Length--;
					}

					if (item.Length > 0)
					{
						break;
					}
				}
			}

			if (this.hasContent)
			{
				this.box.Children.Add(new Box(this.box.Style, new Paragraph(this.text.ToString(), this.items, this.box.Style.RightToLeft)));
			}

			this.items = new List<InlineItem>();
			this.text.Clear();
			this.hasContent = false;
			this.afterSpace = true;
		}

		public void AddElement(SvgElement element, BoxStyle parent, MarkupLink? link, InlineDecoration? decoration)
		{
			BoxStyle style = this.builder.styles.Compute(element, parent);
			if (style.Display == BoxDisplay.None)
			{
				return;
			}

			switch (element.LocalName)
			{
				case "br":
					this.items.Add(new InlineItem(InlineKind.Break, parent, this.text.Length) { Length = 1, Link = link, Decoration = decoration });
					this.text.Append('\n');
					this.afterSpace = true;
					this.hasContent = true;
					return;
				case "wbr":
					this.AddRaw("\u200B", parent, link, decoration);
					return;
				case "img":
					this.AddContent(this.builder.CreateImage(element), style, link, decoration);
					return;
				case "object" when element.GetAttribute("name") is { Length: > 0 } name:
					this.AddContent(new InlineContent { Object = this.builder.CreateObject(element, name, style) }, style, link, decoration);
					return;
			}

			if (!style.IsInline)
			{
				this.EndParagraph();
				this.box.Children.Add(this.builder.Build(element, style));
				return;
			}

			link = this.CreateLink(element) ?? link;
			if (style.IsInlineBox)
			{
				this.AddInlineBox(this.builder.Build(element, style.ToInlineBox(), link), style, parent, link, decoration);
				return;
			}

			// Content without a box of its own still belongs to the link around it.
			bool hasEdges = style.HasDecoration || HasEdge(style, BoxSide.Left) || HasEdge(style, BoxSide.Right);
			if (hasEdges)
			{
				decoration = style.HasDecoration ? new InlineDecoration(style, decoration) : decoration;
				this.items.Add(new InlineItem(InlineKind.Open, style, this.text.Length) { Link = link, Decoration = decoration });
			}

			this.AddChildren(element, style, link, decoration);
			if (hasEdges)
			{
				this.items.Add(new InlineItem(InlineKind.Close, style, this.text.Length) { Link = link, Decoration = decoration });
			}
		}

		public void AddFlexItem(SvgElement element, BoxStyle style, MarkupLink? link)
		{
			switch (element.LocalName)
			{
				case "img":
					this.AddContent(this.builder.CreateImage(element), style, link, null);
					break;
				case "object" when element.GetAttribute("name") is { Length: > 0 } name:
					this.AddContent(new InlineContent { Object = this.builder.CreateObject(element, name, style) }, style, link, null);
					break;
				default:
					this.box.Children.Add(this.builder.Build(element, style, this.CreateLink(element) ?? link));
					break;
			}
		}

		private MarkupLink? CreateLink(SvgElement element)
		{
			if (element.LocalName != "a" || element.GetAttribute("href") is not { } url)
			{
				return null;
			}

			var link = new MarkupLink(url.Trim(), element.GetAttribute("title"));
			this.builder.Links.Add(link);
			return link;
		}

		// The text of the paragraph has that of the box, so that a position in the document is one in both.
		private void AddInlineBox(Box inner, BoxStyle style, BoxStyle parent, MarkupLink? link, InlineDecoration? decoration)
		{
			inner.KeepsMargins = true;
			inner.HasExactHeight = true;
			var paragraphs = new List<Paragraph>();
			inner.AddParagraphs(paragraphs);
			int start = this.text.Length;
			for (int i = 0; i < paragraphs.Count; i++)
			{
				paragraphs[i].Start = this.text.Length - start;
				this.text.Append(paragraphs[i].Text);
				if (i < paragraphs.Count - 1)
				{
					this.text.Append(paragraphs[i].Separator);
				}
			}

			bool hasText = this.text.Length > start;
			if (!hasText)
			{
				this.text.Append('\uFFFC');
			}

			this.items.Add(new InlineItem(InlineKind.Content, style, start)
			{
				Length = this.text.Length - start,
				Link = link,
				Decoration = decoration,
				Content = new InlineContent { Box = inner, HasText = hasText, NoWrap = parent.NoWrap },
			});
			this.afterSpace = false;
			this.hasContent = true;
		}

		private static bool HasEdge(BoxStyle style, BoxSide side) => style.Margin[side].Value != 0 || style.Padding[side].Value != 0;

		private void AddContent(InlineContent content, BoxStyle style, MarkupLink? link, InlineDecoration? decoration)
		{
			bool isBlock = !style.IsInline;
			if (isBlock)
			{
				this.EndParagraph();
			}

			this.items.Add(new InlineItem(InlineKind.Content, style, this.text.Length) { Length = 1, Link = link, Decoration = decoration, Content = content });
			this.text.Append('\uFFFC');
			this.afterSpace = false;
			this.hasContent = true;
			if (!isBlock)
			{
				return;
			}

			var paragraph = new Paragraph(this.text.ToString(), this.items, style.RightToLeft)
			{
				Align = style.Margin.Left.IsAuto ? (style.Margin.Right.IsAuto ? BoxAlign.Center : BoxAlign.Right) : null,
			};
			var outer = new Box(style) { IsReplaced = true };
			outer.Children.Add(new Box(style, paragraph));
			this.box.Children.Add(outer);
			this.hasContent = false;
			this.EndParagraph();
		}

		private void AddRaw(string value, BoxStyle style, MarkupLink? link, InlineDecoration? decoration)
		{
			if (value.Length > 0)
			{
				this.items.Add(new InlineItem(InlineKind.Text, style, this.text.Length) { Length = value.Length, Link = link, Decoration = decoration });
				this.text.Append(value);
				this.hasContent = true;
			}
		}

		public void AddText(string value, BoxStyle style, MarkupLink? link, InlineDecoration? decoration)
		{
			value = style.TextTransform switch
			{
				"uppercase" => value.ToUpper(CultureInfo.CurrentCulture),
				"lowercase" => value.ToLower(CultureInfo.CurrentCulture),
				"capitalize" => Capitalize(value),
				_ => value,
			};
			if (style.KeepsSpace)
			{
				value = this.ExpandTabs(value);
				this.AddRaw(value, style, link, decoration);
				this.afterSpace = value.Length == 0 && this.afterSpace;
				return;
			}

			// White space collapses to one space; pre-line keeps the line breaks.
			var collapsed = new global::System.Text.StringBuilder(value.Length);
			bool keepsBreaks = style.WhiteSpace == BoxWhiteSpace.PreLine;
			foreach (char c in value)
			{
				if (c == '\n' && keepsBreaks)
				{
					if (collapsed.Length > 0 && collapsed[collapsed.Length - 1] == ' ')
					{
						collapsed.Length--;
					}

					collapsed.Append('\n');
					this.afterSpace = true;
				}
				else if (c is ' ' or '\t' or '\n' or '\r' or '\f')
				{
					if (!this.afterSpace)
					{
						collapsed.Append(' ');
						this.afterSpace = true;
					}
				}
				else
				{
					collapsed.Append(c);
					this.afterSpace = false;
				}
			}

			this.AddRaw(collapsed.ToString(), style, link, decoration);
		}

		// Tab stops are every 8 characters of the line.
		private string ExpandTabs(string value)
		{
			value = value.Replace("\r\n", "\n").Replace('\r', '\n');
			if (value.IndexOf('\t') < 0)
			{
				return value;
			}

			var result = new global::System.Text.StringBuilder(value.Length + 32);
			int column = 0;
			for (int i = this.text.Length - 1; i >= 0 && this.text[i] != '\n'; i--)
			{
				column++;
			}

			foreach (char c in value)
			{
				if (c == '\t')
				{
					int spaces = 8 - (column % 8);
					result.Append(' ', spaces);
					column += spaces;
				}
				else
				{
					result.Append(c);
					column = c == '\n' ? 0 : column + 1;
				}
			}

			return result.ToString();
		}

		private static string Capitalize(string value)
		{
			char[] chars = value.ToCharArray();
			for (int i = 0; i < chars.Length; i++)
			{
				if (i == 0 || char.IsWhiteSpace(chars[i - 1]))
				{
					chars[i] = char.ToUpper(chars[i], CultureInfo.CurrentCulture);
				}
			}

			return new string(chars);
		}
	}
}
