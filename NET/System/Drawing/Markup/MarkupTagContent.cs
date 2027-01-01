// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Markup;

/// <summary>
/// What a document shows for a <see cref="MarkupTag"/>: text, which it lays out, draws and selects as the rest, or room
/// for something the application shows itself. This is an extension of System.Drawing.Managed.
/// </summary>
public sealed class MarkupTagContent
{
	private MarkupTagContent(MarkupTagContentKind kind, string value, string? style)
	{
		this.Kind = kind;
		this.Value = value;
		this.Style = style;
	}

	/// <summary>Gets the kind.</summary>
	internal MarkupTagContentKind Kind { get; }

	/// <summary>Gets the text or the HTML.</summary>
	internal string Value { get; }

	/// <summary>Gets the declarations for the element, or null.</summary>
	internal string? Style { get; }

	/// <summary>Gets the first size of the object.</summary>
	internal SizeF Size { get; private init; }

	/// <summary>Gets the data of the object.</summary>
	internal object? Tag { get; private init; }

	/// <summary>Gets a value indicating whether the object is a block.</summary>
	internal bool IsBlock { get; private init; }

	/// <summary>Keeps what is between the tags, with its formatting, in a style.</summary>
	/// <param name="style">CSS declarations, such as <c>color: teal; font-weight: bold</c>, or <see langword="null"/>.</param>
	/// <returns>The content.</returns>
	public static MarkupTagContent FromContent(string? style = null) => new(MarkupTagContentKind.Content, string.Empty, style);

	/// <summary>Shows a text, which is not markup, instead of what is between the tags.</summary>
	/// <param name="text">The text.</param>
	/// <param name="style">CSS declarations, such as <c>color: teal; font-weight: bold</c>, or <see langword="null"/>.</param>
	/// <returns>The content.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	public static MarkupTagContent FromText(string text, string? style = null)
	{
		Arguments.ThrowIfNull(text);
		return new MarkupTagContent(MarkupTagContentKind.Text, text, style);
	}

	/// <summary>Shows HTML instead of what is between the tags.</summary>
	/// <param name="html">
	/// The HTML. Its <c>style</c> elements are left out, and its tags are not given to the handlers. Text and attributes of
	/// the document that go in it must be encoded (<see cref="Net.WebUtility.HtmlEncode(string)"/>).
	/// </param>
	/// <returns>The content.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="html"/> is <see langword="null"/>.</exception>
	public static MarkupTagContent FromHtml(string html)
	{
		Arguments.ThrowIfNull(html);
		return new MarkupTagContent(MarkupTagContentKind.Html, html, null);
	}

	/// <summary>
	/// Leaves room for something the application shows itself, which is then in <see cref="MarkupDocument.Objects"/> with
	/// the name and the text of the tag.
	/// </summary>
	/// <param name="size">
	/// The first <see cref="MarkupObject.Size"/>, in the units of <see cref="MarkupDocument.Layout"/>. With a width of 0 the
	/// object is as wide as the text around it.
	/// </param>
	/// <param name="tag">The first <see cref="MarkupObject.Tag"/>.</param>
	/// <param name="isBlock">Whether the object is between the lines instead of in one.</param>
	/// <returns>The content.</returns>
	/// <remarks>
	/// An object that was already there when the document changes stays the same, with the size and the data it has.
	/// </remarks>
	public static MarkupTagContent FromObject(SizeF size, object? tag = null, bool isBlock = false)
		=> new(MarkupTagContentKind.Object, string.Empty, null) { Size = size, Tag = tag, IsBlock = isBlock };
}

/// <summary>The kinds of <see cref="MarkupTagContent"/>.</summary>
internal enum MarkupTagContentKind
{
	Content,
	Text,
	Html,
	Object,
}
