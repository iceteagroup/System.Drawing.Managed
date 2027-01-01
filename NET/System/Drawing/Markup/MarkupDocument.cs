// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Engine.Text.Unicode;
using System.Drawing.Svg.Dom;
using System.Drawing.Text;
using System.Text;

namespace System.Drawing.Markup;

/// <summary>
/// A formatted document made from Markdown or HTML, which lays itself out in a width and draws itself, with selection,
/// links, images and room for controls. This is an extension of System.Drawing.Managed.
/// </summary>
/// <remarks>
/// <para>
/// Create it with <see cref="FromMarkdown"/> or <see cref="FromHtml"/>, call <see cref="Layout"/> with the width it has,
/// and <see cref="Draw"/> to show it. To draw a text once, <see cref="Graphics.DrawMarkdown"/> and
/// <see cref="Graphics.DrawHtml"/> do the same in one call.
/// </para>
/// <para>
/// Lengths are CSS pixels times the <see cref="Scale"/>, and points are from the top left corner of the document. The
/// text of the document (<see cref="GetText()"/>) is what it shows, without the markup: positions in it do not depend on
/// the width, and stay valid when text is added.
/// </para>
/// <para>
/// Any text can be given: what is not understood is shown as text or left out, and nothing is run or loaded.
/// An instance must not be used by several threads at once.
/// </para>
/// </remarks>
public sealed class MarkupDocument
{
	private readonly bool isMarkdown;
	private readonly List<string> styleSheets = new();
	private readonly List<PlacedLine> lines = new();
	private readonly List<Paragraph> paragraphs = new();
	private readonly List<Block> blocks = new();
	private readonly List<MarkupObject> objects = new();
	private readonly List<MarkupLink> links = new();
	private Font font;
	private MarkupStyle style;
	private StyleComputer styles = null!;
	private Box root = null!;

	// The source, and what Markdown was parsed to.
	private string source = string.Empty;
	private List<MarkdownBlock> markdown = new();
	private SvgElement body = null!;
	private float scale = 1F;
	private float layoutWidth = float.NaN;
	private SizeF size;

	private MarkupDocument(bool isMarkdown, Font font, MarkupStyle? style)
	{
		Arguments.ThrowIfNull(font);
		this.isMarkdown = isMarkdown;
		this.font = font;
		this.style = style ?? new MarkupStyle();
	}

	/// <summary>Gets or sets the units per CSS pixel: 1 by default, 1.5 on a screen at 150 % whose units are pixels.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is not a positive number.</exception>
	public float Scale
	{
		get => this.scale;
		set
		{
			if (!(value > 0F) || !MathCompat.IsFinite(value))
			{
				throw new ArgumentOutOfRangeException(nameof(value));
			}

			if (this.scale != value)
			{
				this.scale = value;
				this.layoutWidth = float.NaN;
			}
		}
	}

	/// <summary>
	/// Gets the size of the last layout. It is wider than the width asked for when something cannot be made narrower (a
	/// table, a long line of preformatted text, an image).
	/// </summary>
	public SizeF Size => new(this.size.Width * this.scale, this.size.Height * this.scale);

	/// <summary>Gets the links, in the order of the text.</summary>
	public IReadOnlyList<MarkupLink> Links => this.links;

	/// <summary>Gets the objects the application shows, in the order of the text.</summary>
	public IReadOnlyList<MarkupObject> Objects => this.objects;

	/// <summary>Gets the length of the text.</summary>
	public int TextLength
	{
		get
		{
			this.EnsurePositions();
			return this.paragraphs.Count == 0 ? 0 : this.paragraphs[this.paragraphs.Count - 1].Start + this.paragraphs[this.paragraphs.Count - 1].Text.Length;
		}
	}

	/// <summary>Gets the start of the selection.</summary>
	public int SelectionStart { get; private set; }

	/// <summary>Gets the length of the selection, 0 when nothing is selected.</summary>
	public int SelectionLength { get; private set; }

	/// <summary>Creates a document from Markdown.</summary>
	/// <param name="text">
	/// The text: CommonMark, with the tables, task lists, strikethrough and bare links of GitHub. HTML in it is shown as
	/// text, except the tags of <see cref="MarkupStyle.TagHandlers"/>.
	/// </param>
	/// <param name="font">The font of the text; its size is that of <c>1em</c>.</param>
	/// <param name="style">The look, or <see langword="null"/> for the default one.</param>
	/// <returns>The document.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="font"/> is <see langword="null"/>.</exception>
	public static MarkupDocument FromMarkdown(string text, Font font, MarkupStyle? style = null)
	{
		Arguments.ThrowIfNull(text);
		var document = new MarkupDocument(true, font, style);
		document.source = text;
		document.Build();
		return document;
	}

	/// <summary>Creates a document from HTML.</summary>
	/// <param name="html">
	/// A page or a part of one, with its <c>style</c> elements. Scripts, forms, floats, positioning and grid are not
	/// supported.
	/// </param>
	/// <param name="font">The font of the text without a font of its own; its size is that of <c>1rem</c>.</param>
	/// <param name="style">The look, or <see langword="null"/> for the default one.</param>
	/// <returns>The document.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="html"/> or <paramref name="font"/> is <see langword="null"/>.</exception>
	public static MarkupDocument FromHtml(string html, Font font, MarkupStyle? style = null)
	{
		Arguments.ThrowIfNull(html);
		var document = new MarkupDocument(false, font, style);
		document.source = html;
		document.Build();
		return document;
	}

	/// <summary>
	/// Adds text at the end of a Markdown document, for a text that arrives in parts: only the blocks that can change are
	/// made again. Call <see cref="Layout"/> after it.
	/// </summary>
	/// <param name="text">The text to add.</param>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The document is HTML.</exception>
	public void Append(string text)
	{
		Arguments.ThrowIfNull(text);
		if (!this.isMarkdown)
		{
			throw new InvalidOperationException("Text can only be added to a Markdown document.");
		}

		if (text.Length > 0)
		{
			string next = this.source + text;
			this.markdown = MarkdownParser.Continue(this.markdown, this.source, next, this.style.TagNames);
			this.source = next;
			this.BuildBlocks();
		}
	}

	/// <summary>
	/// Changes the look, as when the theme of the application changes. The objects and the selection stay. Call
	/// <see cref="Layout"/> after it.
	/// </summary>
	/// <param name="font">The font.</param>
	/// <param name="style">The look, or <see langword="null"/> for the default one.</param>
	/// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
	public void Restyle(Font font, MarkupStyle? style = null)
	{
		Arguments.ThrowIfNull(font);
		this.font = font;
		this.style = style ?? new MarkupStyle();
		this.Build();
	}

	/// <summary>
	/// Sets an image that was not there when the document was created (see <see cref="MarkupStyle.ImageResolver"/>). Call
	/// <see cref="Layout"/> after it.
	/// </summary>
	/// <param name="source">The source, as the resolver received it.</param>
	/// <param name="image">The image, which is not disposed, or <see langword="null"/> to show the alternative text.</param>
	/// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
	public void SetImage(string source, Image? image)
	{
		Arguments.ThrowIfNull(source);
		foreach (Block block in this.blocks)
		{
			bool changed = false;
			foreach (InlineContent content in block.Images)
			{
				if (content.Source == source)
				{
					content.Image = image;
					changed = true;
				}
			}

			if (changed)
			{
				this.Invalidate(block);
			}
		}
	}

	/// <summary>Lays the document out. What did not change since the last layout at the same width is kept.</summary>
	/// <param name="width">The width.</param>
	/// <returns>The size: see <see cref="Size"/>.</returns>
	/// <remarks>
	/// A width of 0 gives the narrowest layout: what can wrap does, such as the items of a flex container that wraps, even
	/// where <c>white-space</c> keeps the text on one line. <see cref="LayoutMaxContent"/> gives the natural size.
	/// </remarks>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is negative or not a number.</exception>
	public SizeF Layout(float width)
	{
		if (!(width >= 0F))
		{
			throw new ArgumentOutOfRangeException(nameof(width));
		}

		this.UpdateObjects();
		this.LayoutIn(Math.Min(width / this.scale, MarkupLimits.MaxLength));
		return this.Size;
	}

	/// <summary>
	/// Lays the document out in the width its content has when nothing needs to wrap: its natural size, that of
	/// <c>width: max-content</c> in a browser.
	/// </summary>
	/// <returns>
	/// The size: see <see cref="Size"/>. <see cref="Draw"/> then shows this layout; call <see cref="Layout"/> for one in
	/// another width.
	/// </returns>
	public SizeF LayoutMaxContent()
	{
		this.UpdateObjects();
		BoxStyle own = this.root.Style;
		float width = BlockLayout.GetContentWidths(this.root).Max + own.Margin.Left.Resolve(0F) + own.Margin.Right.Resolve(0F);

		// Up to a whole unit of the layout of browsers, so that the rounding of the sums does not wrap the last word.
		this.LayoutIn(MathCompat.Clamp(MathF.Ceiling(width * 64F) / 64F, 0F, MarkupLimits.MaxLength));
		return this.Size;
	}

	/// <summary>Draws the document, with the selection. It is laid out first in its own width if it was not.</summary>
	/// <param name="graphics">The graphics. What is outside its clip is skipped.</param>
	/// <param name="location">Where the top left corner goes.</param>
	/// <exception cref="ArgumentNullException"><paramref name="graphics"/> is <see langword="null"/>.</exception>
	public void Draw(Graphics graphics, PointF location)
	{
		Arguments.ThrowIfNull(graphics);
		this.EnsureLayout();
		GraphicsState state = graphics.Save();
		TextLayoutMode? mode = graphics.TextLayoutModeOverride;
		CssTextOptions? options = graphics.CssTextOptionsSnapshot;
		try
		{
			graphics.TranslateTransform(location.X, location.Y);
			if (this.scale != 1F)
			{
				graphics.ScaleTransform(this.scale, this.scale);
			}

			using var painter = new MarkupPainter(graphics)
			{
				SelectionStart = this.SelectionStart,
				SelectionEnd = this.SelectionStart + this.SelectionLength,
				SelectionColor = this.style.SelectionColor,
			};
			painter.Draw(this.root, 0F, 0F);
		}
		finally
		{
			graphics.TextLayoutModeOverride = mode;
			graphics.CssTextOptionsSnapshot = options;
			graphics.Restore(state);
		}
	}

	/// <summary>Returns the text the document shows, with a line feed between blocks and a tab between the cells of a row.</summary>
	/// <returns>The text.</returns>
	public string GetText() => this.GetText(0, this.TextLength);

	/// <summary>Returns a part of the text, such as the selection.</summary>
	/// <param name="start">The start.</param>
	/// <param name="length">The length.</param>
	/// <returns>The text. Images have their alternative text.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The range is not in the text.</exception>
	public string GetText(int start, int length)
	{
		this.CheckRange(start, length);
		var result = new StringBuilder(length);
		int end = start + length;
		for (int i = this.FindParagraph(start); i < this.paragraphs.Count && this.paragraphs[i].Start < end; i++)
		{
			Paragraph paragraph = this.paragraphs[i];
			foreach (InlineItem item in paragraph.Items)
			{
				int from = Math.Max(start - paragraph.Start, item.Start), to = Math.Min(end - paragraph.Start, item.End);
				if (from < to)
				{
					result.Append(item.Content is { HasText: false } content ? content.AlternativeText : paragraph.Text.Substring(from, to - from));
				}
			}

			int separator = paragraph.Start + paragraph.Text.Length;
			if (separator >= start && separator < end)
			{
				result.Append(paragraph.Separator);
			}
		}

		return result.ToString();
	}

	/// <summary>Returns the position in the text nearest to a point, as for the end of a selection made with the mouse.</summary>
	/// <param name="point">The point, in the document.</param>
	/// <returns>The position, between two characters.</returns>
	public int GetPositionAt(PointF point)
	{
		this.EnsureLayout();
		point = new PointF(point.X / this.scale, point.Y / this.scale);
		if (this.FindLine(point) is not { } placed)
		{
			return 0;
		}

		Fragment? nearest = null;
		float distance = float.PositiveInfinity;
		float x = point.X - placed.X;
		foreach (Fragment fragment in placed.Line.Fragments)
		{
			float away = Math.Max(0F, Math.Max(fragment.X - x, x - fragment.X - fragment.Width));
			if (fragment.Length > 0 && away < distance)
			{
				nearest = fragment;
				distance = away;
			}
		}

		if (nearest is null)
		{
			return placed.Paragraph.Start + placed.Start;
		}

		x = nearest.RightToLeft ? nearest.X + nearest.Width - x : x - nearest.X;
		return placed.Paragraph.Start + nearest.Start + GetOffset(placed.Paragraph, nearest, x);
	}

	/// <summary>Returns the word at a position, as for a double click.</summary>
	/// <param name="position">The position.</param>
	/// <param name="start">Receives the start of the word.</param>
	/// <param name="length">Receives its length.</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is not in the text.</exception>
	public void GetWordAt(int position, out int start, out int length)
	{
		this.CheckRange(position, 0);
		start = position;
		length = 0;
		int index = this.FindParagraph(position);
		if (index >= this.paragraphs.Count)
		{
			return;
		}

		Paragraph paragraph = this.paragraphs[index];
		int offset = Math.Min(position - paragraph.Start, paragraph.Text.Length - 1);
		int from = 0;
		while (from <= offset)
		{
			int to = TextSegmenter.NextWordBoundary(paragraph.Text.AsSpan(), from);
			if (to > offset)
			{
				start = paragraph.Start + from;
				length = to - from;
				return;
			}

			from = to;
		}
	}

	/// <summary>Returns the rectangles that show a part of the text: one for each line, or more where its style changes.</summary>
	/// <param name="start">The start.</param>
	/// <param name="length">The length.</param>
	/// <returns>The rectangles, as high as the lines.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The range is not in the text.</exception>
	public RectangleF[] GetTextBounds(int start, int length)
	{
		this.CheckRange(start, length);
		this.EnsureLayout();
		var result = new List<RectangleF>();
		foreach (PlacedLine placed in this.lines)
		{
			int from = start - placed.Paragraph.Start, to = from + length;
			if (to <= 0 || from >= placed.Paragraph.Text.Length)
			{
				continue;
			}

			RectangleF? last = null;
			foreach (Fragment fragment in placed.Line.Fragments)
			{
				if (MarkupPainter.GetRange(placed.Paragraph, fragment, from, to) is not { } range)
				{
					continue;
				}

				var bounds = new RectangleF(placed.X + range.X, placed.Y + placed.Line.Top, range.Width, placed.Line.Height);
				if (last is { } before && Math.Abs(before.Right - bounds.Left) < 0.01F)
				{
					result.RemoveAt(result.Count - 1);
					bounds = RectangleF.Union(before, bounds);
				}

				last = bounds;
				result.Add(bounds);
			}
		}

		for (int i = 0; i < result.Count; i++)
		{
			result[i] = this.ToUnits(result[i]);
		}

		return result.ToArray();
	}

	/// <summary>Selects a part of the text, which <see cref="Draw"/> shows with <see cref="MarkupStyle.SelectionColor"/>.</summary>
	/// <param name="start">The start.</param>
	/// <param name="length">The length; 0 to select nothing.</param>
	/// <exception cref="ArgumentOutOfRangeException">The range is not in the text.</exception>
	public void Select(int start, int length)
	{
		this.CheckRange(start, length);
		this.SelectionStart = start;
		this.SelectionLength = length;
	}

	/// <summary>Returns the link at a point.</summary>
	/// <param name="point">The point, in the document.</param>
	/// <returns>The link, or <see langword="null"/>.</returns>
	public MarkupLink? GetLinkAt(PointF point)
	{
		this.EnsureLayout();
		float x = point.X / this.scale, y = point.Y / this.scale;
		foreach (PlacedLine placed in this.lines)
		{
			float lineX = x - placed.X, lineY = y - placed.Y;
			foreach (Fragment fragment in placed.Line.Fragments)
			{
				if (fragment.Item.Link is null || lineX < fragment.X || lineX >= fragment.X + fragment.Width)
				{
					continue;
				}

				// An image can be higher or lower than the line.
				bool isContent = fragment.Item.Kind == InlineKind.Content;
				float top = isContent ? fragment.Top : placed.Line.Top, height = isContent ? fragment.Height : placed.Line.Height;
				if (lineY >= top && lineY < top + height)
				{
					return fragment.Item.Link;
				}
			}
		}

		return null;
	}

	// The characters before a distance in a fragment, to the nearest end of a character.
	private static int GetOffset(Paragraph paragraph, Fragment fragment, float distance)
	{
		if (fragment.Item.Kind != InlineKind.Text)
		{
			return distance < fragment.Width / 2F ? 0 : fragment.Length;
		}

		string text = fragment.GetText(paragraph);
		MarkupFont font = fragment.Item.Style.Font;

		// Find the character by halves: widths grow with the length.
		int low = 0, high = text.Length;
		while (high - low > 1)
		{
			int middle = (low + high) / 2;
			if (font.Measure(text.Substring(0, middle)) <= distance)
			{
				low = middle;
			}
			else
			{
				high = middle;
			}
		}

		// Whole characters, as they are seen.
		int start = 0;
		while (start < text.Length)
		{
			int next = TextSegmenter.NextGraphemeClusterBoundary(text.AsSpan(), start);
			if (next > low)
			{
				float before = font.Measure(text.Substring(0, start)), after = font.Measure(text.Substring(0, next));
				return distance < (before + after) / 2F ? start : next;
			}

			start = next;
		}

		return text.Length;
	}

	private void Build()
	{
		// The source is read again: the tags of the application can be others, and what it gave for them is in the elements.
		if (!this.isMarkdown)
		{
			this.styleSheets.Clear();
			this.body = HtmlReader.Read(this.source, this.styleSheets, this.style.TagNames);
		}

		this.styles = new StyleComputer(this.font, this.style, this.isMarkdown, this.styleSheets);
		if (this.isMarkdown)
		{
			this.markdown = MarkdownParser.Parse(this.source, this.style.TagNames);
			var old = new List<Block>(this.blocks);
			this.blocks.Clear();
			this.BuildBlocks(old);
			return;
		}

		var extender = new MarkupExtender(this.style, isMarkdown: false);
		extender.Apply(this.body);
		BoxStyle bodyStyle = this.styles.Compute(this.body, this.styles.Initial);
		var builder = new BoxBuilder(this.styles, this.style.ImageResolver, extender);
		foreach (MarkupObject target in this.objects)
		{
			builder.Reusable.Enqueue(target);
		}

		this.root = builder.Build(this.body, bodyStyle);
		this.root.KeepsMargins = true;
		this.blocks.Clear();
		this.blocks.Add(new Block(null, this.body, this.root, builder));
		this.BlocksChanged();
	}

	// Makes the boxes of the Markdown blocks that are new; the others keep theirs, with their layout.
	private void BuildBlocks(List<Block>? replaced = null)
	{
		int kept = 0;
		while (kept < this.blocks.Count && kept < this.markdown.Count && ReferenceEquals(this.blocks[kept].Source, this.markdown[kept]))
		{
			kept++;
		}

		if (replaced is null)
		{
			replaced = this.blocks.GetRange(kept, this.blocks.Count - kept);
			this.blocks.RemoveRange(kept, this.blocks.Count - kept);
		}

		// Selectors see the blocks as children of the body.
		SvgElement parent = MarkupTree.Create("body");
		foreach (Block block in this.blocks)
		{
			parent.AppendChild(block.Element);
		}

		var extender = new MarkupExtender(this.style, isMarkdown: true);
		for (int i = kept; i < this.markdown.Count; i++)
		{
			MarkupTree.AddBlock(this.markdown[i], parent, this.style.ObjectNames);
			extender.Apply((SvgElement)parent.Children[i]);
		}

		this.styles.TreeChanged();
		BoxStyle bodyStyle = this.root is { } known && kept > 0 ? known.Style : this.styles.Compute(parent, this.styles.Initial);
		var reusable = new Queue<MarkupObject>();
		foreach (Block block in replaced)
		{
			foreach (MarkupObject target in block.Objects)
			{
				reusable.Enqueue(target);
			}
		}

		this.root = new Box(bodyStyle) { KeepsMargins = true };
		foreach (Block block in this.blocks)
		{
			this.root.Children.Add(block.Box);
		}

		for (int i = kept; i < this.markdown.Count; i++)
		{
			var element = (SvgElement)parent.Children[i];
			var builder = new BoxBuilder(this.styles, this.style.ImageResolver, extender);
			while (reusable.Count > 0)
			{
				builder.Reusable.Enqueue(reusable.Dequeue());
			}

			Box box = builder.BuildChild(element, bodyStyle);
			reusable = builder.Reusable;
			this.blocks.Add(new Block(this.markdown[i], element, box, builder));
			this.root.Children.Add(box);
		}

		this.BlocksChanged();
	}

	private void BlocksChanged()
	{
		this.layoutWidth = float.NaN;
		this.paragraphs.Clear();
		this.objects.Clear();
		this.links.Clear();
		foreach (Block block in this.blocks)
		{
			this.objects.AddRange(block.Objects);
			this.links.AddRange(block.Links);
		}

		int length = this.TextLength;
		this.SelectionStart = Math.Min(this.SelectionStart, length);
		this.SelectionLength = Math.Min(this.SelectionLength, length - this.SelectionStart);
	}

	private void Invalidate(Block block)
	{
		block.Box.Invalidate();
		this.root.LaidOut = null;
		this.root.ContentWidths = null;
		this.layoutWidth = float.NaN;
	}

	// Takes the sizes the application gave its objects since the last layout.
	private void UpdateObjects()
	{
		foreach (Block block in this.blocks)
		{
			foreach (MarkupObject target in block.Objects)
			{
				if (target.Changed || target.LayoutScale != this.scale)
				{
					target.Changed = false;
					target.LayoutScale = this.scale;
					target.LayoutSize = new SizeF(target.Size.Width / this.scale, target.Size.Height / this.scale);
					this.Invalidate(block);
				}
			}
		}
	}

	private void LayoutIn(float width)
	{
		if (this.layoutWidth != width)
		{
			this.layoutWidth = width;
			BoxStyle own = this.root.Style;
			float left = own.Margin.Left.Resolve(width), top = own.Margin.Top.Resolve(width);
			BlockLayout.Layout(this.root, BlockLayout.GetWidth(this.root, width - left - own.Margin.Right.Resolve(width), width), width);
			this.root.X = own.Margin.Left.IsAuto && own.Margin.Right.IsAuto ? Math.Max(0F, (width - this.root.Width) / 2F) : left;
			this.root.Y = top;
			this.lines.Clear();
			this.size = new SizeF(width, Math.Max(0F, this.root.Y + this.root.Height + own.Margin.Bottom.Resolve(width)));
			this.Place(this.root, 0F, 0F);
		}
	}

	private void EnsureLayout()
	{
		if (float.IsNaN(this.layoutWidth))
		{
			this.Layout(this.size.Width > 0F ? this.size.Width * this.scale : BlockLayout.GetContentWidths(this.root).Max * this.scale);
		}
	}

	// Sets the positions of the paragraphs and of the links in the text.
	private void EnsurePositions()
	{
		if (this.paragraphs.Count > 0)
		{
			return;
		}

		this.root.AddParagraphs(this.paragraphs);
		int position = 0;
		foreach (Paragraph paragraph in this.paragraphs)
		{
			SetPosition(paragraph, position);
			position += paragraph.Text.Length + 1;
		}

		foreach (MarkupLink link in this.links)
		{
			link.IsPlaced = false;
		}
	}

	private static void SetPosition(Paragraph paragraph, int position)
	{
		paragraph.Start = position;
		foreach (InlineItem item in paragraph.Items)
		{
			int start = position + item.Start;
			if (item.Link is { } link && item.Length > 0)
			{
				link.Length = Math.Max(link.IsPlaced ? link.Start + link.Length : 0, position + item.End);
				link.Start = link.IsPlaced ? link.Start : start;
				link.Length -= link.Start;
				link.IsPlaced = true;
			}

			if (item.Content is { HasText: true, Box: { } box })
			{
				// The text of the boxes in a line is a part of that of the paragraph.
				var inner = new List<Paragraph>();
				box.AddParagraphs(inner);
				foreach (Paragraph child in inner)
				{
					SetPosition(child, start);
					start += child.Text.Length + 1;
				}
			}
		}
	}

	// Finds where the lines and the objects are in the document, and how far it goes.
	private void Place(Box box, float x, float y)
	{
		x += box.X;
		y += box.Y;
		if (box.Paragraph is not { } paragraph)
		{
			this.size.Width = Math.Max(this.size.Width, x + box.Width);
			float width = this.size.Width;
			foreach (Box child in MarkupPainter.GetShown(box))
			{
				this.Place(child, x, y + box.ContentOffset);
			}

			this.size.Width = box.Style.ClipsOverflow && box.HasExactHeight ? width : this.size.Width;
			return;
		}

		foreach (Line line in paragraph.Lines)
		{
			// The lines of the boxes in this one go before it: they are found first at a point that is in both.
			foreach (Fragment fragment in line.Fragments)
			{
				if (fragment.Item.Content?.Box is { } inner)
				{
					this.Place(inner, x, y);
				}
			}

			this.lines.Add(new PlacedLine(paragraph, line, x, y));
			foreach (Fragment fragment in line.Fragments)
			{
				this.size.Width = Math.Max(this.size.Width, x + fragment.X + fragment.Width);
				if (fragment.Item.Content?.Object is { } target)
				{
					BoxStyle own = fragment.Item.Style;
					float left = own.Edge(BoxSide.Left, 0F), top = own.Edge(BoxSide.Top, 0F);
					bool isInline = own.IsInline;
					float marginLeft = isInline ? own.Margin.Left.Resolve(0F) : 0F, marginRight = isInline ? own.Margin.Right.Resolve(0F) : 0F;
					target.Bounds = this.ToUnits(new RectangleF(
						x + fragment.X + marginLeft + left,
						y + fragment.Top + top,
						Math.Max(0F, fragment.Width - marginLeft - marginRight - left - own.Edge(BoxSide.Right, 0F)),
						Math.Max(0F, fragment.Height - top - own.Edge(BoxSide.Bottom, 0F))));
				}
			}
		}
	}

	private RectangleF ToUnits(RectangleF bounds) => new(bounds.X * this.scale, bounds.Y * this.scale, bounds.Width * this.scale, bounds.Height * this.scale);

	private void CheckRange(int start, int length)
	{
		int total = this.TextLength;
		if (start < 0 || start > total)
		{
			throw new ArgumentOutOfRangeException(nameof(start));
		}

		if (length < 0 || length > total - start)
		{
			throw new ArgumentOutOfRangeException(nameof(length));
		}
	}

	// The index of the paragraph a position is in.
	private int FindParagraph(int position)
	{
		int low = 0, high = this.paragraphs.Count;
		while (low < high)
		{
			int middle = (low + high) / 2;
			if (this.paragraphs[middle].Start + this.paragraphs[middle].Text.Length < position)
			{
				low = middle + 1;
			}
			else
			{
				high = middle;
			}
		}

		return low;
	}

	private PlacedLine? FindLine(PointF point)
	{
		PlacedLine? nearest = null;
		float distance = float.PositiveInfinity;
		foreach (PlacedLine placed in this.lines)
		{
			float top = placed.Y + placed.Line.Top;
			float away = Math.Max(0F, Math.Max(top - point.Y, point.Y - top - placed.Line.Height));

			// Cells of a row are side by side: among lines at the same height, the nearest one.
			float left = float.PositiveInfinity, right = float.NegativeInfinity;
			foreach (Fragment fragment in placed.Line.Fragments)
			{
				left = Math.Min(left, placed.X + fragment.X);
				right = Math.Max(right, placed.X + fragment.X + fragment.Width);
			}

			float aside = left > right ? Math.Abs(placed.X - point.X) : Math.Max(0F, Math.Max(left - point.X, point.X - right));
			float total = (away * 10_000F) + Math.Min(aside, 9_999F);
			if (total < distance)
			{
				nearest = placed;
				distance = total;
			}
		}

		return nearest;
	}

	/// <summary>A line and where its paragraph is in the document.</summary>
	private sealed record PlacedLine(Paragraph Paragraph, Line Line, float X, float Y)
	{
		/// <summary>Gets the start of the line in its paragraph, when it shows nothing.</summary>
		public int Start
		{
			get
			{
				int start = 0;
				foreach (Line line in this.Paragraph.Lines)
				{
					if (ReferenceEquals(line, this.Line))
					{
						break;
					}

					foreach (Fragment fragment in line.Fragments)
					{
						start = Math.Max(start, fragment.End);
					}

					// The break that ended it.
					start = Math.Min(start + 1, this.Paragraph.Text.Length);
				}

				return start;
			}
		}
	}

	/// <summary>A block of the document with its boxes, which text added at the end does not change.</summary>
	private sealed class Block
	{
		public Block(MarkdownBlock? source, SvgElement element, Box box, BoxBuilder builder)
		{
			this.Source = source;
			this.Element = element;
			this.Box = box;
			this.Objects = builder.Objects;
			this.Links = builder.Links;
			this.Images = builder.Images;
		}

		public MarkdownBlock? Source { get; }

		public SvgElement Element { get; }

		public Box Box { get; }

		public List<MarkupObject> Objects { get; }

		public List<MarkupLink> Links { get; }

		public List<InlineContent> Images { get; }
	}
}
