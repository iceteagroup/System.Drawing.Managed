// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Markup;

/// <summary>A part of a line of Markdown.</summary>
internal abstract class MarkdownInline;

/// <summary>Text.</summary>
internal sealed class MarkdownText(string text) : MarkdownInline
{
	/// <summary>Gets the text.</summary>
	public string Text { get; } = text;
}

/// <summary>Code in a line.</summary>
internal sealed class MarkdownCodeSpan(string text) : MarkdownInline
{
	/// <summary>Gets the code.</summary>
	public string Text { get; } = text;
}

/// <summary>A line break.</summary>
internal sealed class MarkdownBreak(bool hard) : MarkdownInline
{
	/// <summary>Gets a value indicating whether the break is hard (two spaces or a backslash before it).</summary>
	public bool Hard { get; } = hard;
}

/// <summary>The emphasis of a <see cref="MarkdownSpan"/>.</summary>
internal enum MarkdownEmphasis
{
	/// <summary><c>*text*</c>.</summary>
	Italic,

	/// <summary><c>**text**</c>.</summary>
	Bold,

	/// <summary><c>~~text~~</c>.</summary>
	Strikethrough,
}

/// <summary>Italic, bold or struck through content.</summary>
internal sealed class MarkdownSpan(MarkdownEmphasis emphasis, IReadOnlyList<MarkdownInline> inlines) : MarkdownInline
{
	/// <summary>Gets the emphasis.</summary>
	public MarkdownEmphasis Emphasis { get; } = emphasis;

	/// <summary>Gets the content.</summary>
	public IReadOnlyList<MarkdownInline> Inlines { get; } = inlines;
}

/// <summary>An HTML tag that the application shows (<see cref="MarkupStyle.TagHandlers"/>).</summary>
internal sealed class MarkdownTag(string name, IReadOnlyList<KeyValuePair<string, string>> attributes, string start, string end, IReadOnlyList<MarkdownInline> inlines) : MarkdownInline
{
	/// <summary>Gets the name, in lowercase.</summary>
	public string Name { get; } = name;

	/// <summary>Gets the attributes.</summary>
	public IReadOnlyList<KeyValuePair<string, string>> Attributes { get; } = attributes;

	/// <summary>Gets the source of the start tag.</summary>
	public string Start { get; } = start;

	/// <summary>Gets the source of the end tag, empty when there is none.</summary>
	public string End { get; } = end;

	/// <summary>Gets the content.</summary>
	public IReadOnlyList<MarkdownInline> Inlines { get; } = inlines;
}

/// <summary>A link, or an image (its content is the alternative text).</summary>
internal sealed class MarkdownLink(string url, string? title, bool isImage, IReadOnlyList<MarkdownInline> inlines) : MarkdownInline
{
	/// <summary>Gets the address.</summary>
	public string Url { get; } = url;

	/// <summary>Gets the title, or null.</summary>
	public string? Title { get; } = title;

	/// <summary>Gets a value indicating whether this is an image.</summary>
	public bool IsImage { get; } = isImage;

	/// <summary>Gets the content.</summary>
	public IReadOnlyList<MarkdownInline> Inlines { get; } = inlines;
}
