// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Markup;

/// <summary>A block of Markdown. The model is immutable once parsed (except <see cref="Start"/>, set by the parser).</summary>
internal abstract class MarkdownBlock
{
	/// <summary>Gets or sets where the block starts in the text (blocks of the document only).</summary>
	public int Start { get; set; }
}

/// <summary>A heading, level 1 to 6.</summary>
internal sealed class MarkdownHeading(int level, IReadOnlyList<MarkdownInline> inlines) : MarkdownBlock
{
	/// <summary>Gets the level, 1 to 6.</summary>
	public int Level { get; } = level;

	/// <summary>Gets the content.</summary>
	public IReadOnlyList<MarkdownInline> Inlines { get; } = inlines;
}

/// <summary>A paragraph.</summary>
internal sealed class MarkdownParagraph(IReadOnlyList<MarkdownInline> inlines) : MarkdownBlock
{
	/// <summary>Gets the content.</summary>
	public IReadOnlyList<MarkdownInline> Inlines { get; } = inlines;
}

/// <summary>A bulleted or numbered list.</summary>
internal sealed class MarkdownList(bool ordered, int first, bool loose, IReadOnlyList<MarkdownListItem> items) : MarkdownBlock
{
	/// <summary>Gets a value indicating whether the items are numbered.</summary>
	public bool Ordered { get; } = ordered;

	/// <summary>Gets the number of the first item.</summary>
	public int First { get; } = first;

	/// <summary>Gets a value indicating whether blank lines separate the items (or their blocks): they get paragraph spacing.</summary>
	public bool Loose { get; } = loose;

	/// <summary>Gets the items.</summary>
	public IReadOnlyList<MarkdownListItem> Items { get; } = items;
}

/// <summary>A list item.</summary>
internal sealed class MarkdownListItem(bool? isChecked, IReadOnlyList<MarkdownBlock> blocks)
{
	/// <summary>Gets whether a task item (<c>- [x]</c>) is checked, or null when the item is not a task.</summary>
	public bool? Checked { get; } = isChecked;

	/// <summary>Gets the content.</summary>
	public IReadOnlyList<MarkdownBlock> Blocks { get; } = blocks;
}

/// <summary>A quote.</summary>
internal sealed class MarkdownQuote(IReadOnlyList<MarkdownBlock> blocks) : MarkdownBlock
{
	/// <summary>Gets the content.</summary>
	public IReadOnlyList<MarkdownBlock> Blocks { get; } = blocks;
}

/// <summary>A code block: fenced (with its info string) or indented.</summary>
internal sealed class MarkdownCode(string info, string text, bool closed) : MarkdownBlock
{
	/// <summary>Gets the info string: what follows the opening fence.</summary>
	public string Info { get; } = info;

	/// <summary>Gets the first word of the info string: the language, or the name of an object of the application.</summary>
	public string Name { get; } = info.Split(' ', '\t')[0];

	/// <summary>Gets the code.</summary>
	public string Text { get; } = text;

	/// <summary>Gets a value indicating whether the closing fence was read (false while the text is still arriving).</summary>
	public bool Closed { get; } = closed;
}

/// <summary>The alignment of a table column.</summary>
internal enum MarkdownAlignment
{
	/// <summary>The start of the line.</summary>
	None,

	/// <summary><c>:--</c>.</summary>
	Left,

	/// <summary><c>--:</c>.</summary>
	Right,

	/// <summary><c>:-:</c>.</summary>
	Center,
}

/// <summary>A table: every row has as many cells as the header.</summary>
internal sealed class MarkdownTable(
	IReadOnlyList<MarkdownAlignment> alignments,
	IReadOnlyList<IReadOnlyList<MarkdownInline>> header,
	IReadOnlyList<IReadOnlyList<IReadOnlyList<MarkdownInline>>> rows) : MarkdownBlock
{
	/// <summary>Gets the alignment of each column.</summary>
	public IReadOnlyList<MarkdownAlignment> Alignments { get; } = alignments;

	/// <summary>Gets the cells of the header.</summary>
	public IReadOnlyList<IReadOnlyList<MarkdownInline>> Header { get; } = header;

	/// <summary>Gets the rows after the header.</summary>
	public IReadOnlyList<IReadOnlyList<IReadOnlyList<MarkdownInline>>> Rows { get; } = rows;
}

/// <summary>A horizontal rule.</summary>
internal sealed class MarkdownRule : MarkdownBlock;
