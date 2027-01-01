// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg;
using System.Drawing.Svg.Dom;
using System.Globalization;

namespace System.Drawing.Markup;

/// <summary>
/// The element tree of a document: Markdown and HTML both end in one tree, which the styles are matched against. The
/// elements are those of the SVG document model, so that SDM's CSS selectors (<c>System.Drawing.Svg.Css</c>) match them
/// as they are; they belong to no namespace.
/// </summary>
internal static class MarkupTree
{
	/// <summary>The attribute that says whether a task item is checked.</summary>
	public const string CheckedAttribute = "data-checked";

	/// <summary>The attribute that says that a fenced block is not closed yet.</summary>
	public const string OpenAttribute = "data-open";

	private static readonly SvgDocumentModel Model = new(new SvgLoadOptions());

	/// <summary>Creates an element.</summary>
	/// <param name="name">The name, in lowercase.</param>
	/// <param name="parent">The element to add it to, or null.</param>
	/// <returns>The element.</returns>
	public static SvgElement Create(string name, SvgElement? parent = null)
	{
		var element = new SvgElement(name, string.Empty, Model);
		parent?.AppendChild(element);
		return element;
	}

	/// <summary>Adds text to an element.</summary>
	/// <param name="parent">The element.</param>
	/// <param name="text">The text.</param>
	public static void AddText(SvgElement parent, string text)
	{
		if (text.Length > 0)
		{
			parent.AppendChild(new SvgTextNode(text));
		}
	}

	/// <summary>Adds a Markdown block to an element.</summary>
	/// <param name="block">The block.</param>
	/// <param name="parent">The element.</param>
	/// <param name="objectNames">The names of the fenced blocks the application draws, or null.</param>
	/// <param name="tight">Whether a paragraph goes in the parent without an element of its own (the items of a tight list).</param>
	public static void AddBlock(MarkdownBlock block, SvgElement parent, ICollection<string>? objectNames, bool tight = false)
	{
		switch (block)
		{
			case MarkdownHeading heading:
				AddInlines(heading.Inlines, CreateText("h" + heading.Level.ToString(CultureInfo.InvariantCulture), parent));
				break;
			case MarkdownParagraph paragraph:
				AddInlines(paragraph.Inlines, tight ? parent : CreateText("p", parent));
				break;
			case MarkdownQuote quote:
				SvgElement blockquote = CreateText("blockquote", parent);
				foreach (MarkdownBlock inner in quote.Blocks)
				{
					AddBlock(inner, blockquote, objectNames);
				}

				break;
			case MarkdownCode code:
				AddCode(code, parent, objectNames);
				break;
			case MarkdownRule:
				Create("hr", parent);
				break;
			case MarkdownList list:
				AddList(list, parent, objectNames);
				break;
			case MarkdownTable table:
				AddTable(table, parent);
				break;
		}
	}

	// The direction of Markdown's blocks is that of their text (the first letter with a direction), as on GitHub.
	private static SvgElement CreateText(string name, SvgElement parent)
	{
		SvgElement element = Create(name, parent);
		element.SetAttribute("dir", "auto");
		return element;
	}

	private static void AddCode(MarkdownCode code, SvgElement parent, ICollection<string>? objectNames)
	{
		if (code.Name.Length > 0 && objectNames is not null && objectNames.Contains(code.Name))
		{
			SvgElement placeholder = Create("object", parent);
			placeholder.SetAttribute("name", code.Name);
			placeholder.SetAttribute("title", code.Info.Substring(code.Name.Length).Trim());
			placeholder.SetAttribute("style", "display:block");
			if (!code.Closed)
			{
				placeholder.SetAttribute(OpenAttribute, string.Empty);
			}

			AddText(placeholder, code.Text);
			return;
		}

		SvgElement element = Create("code", Create("pre", parent));
		if (code.Name.Length > 0)
		{
			element.SetAttribute("class", "language-" + code.Name);
		}

		AddText(element, code.Text);
	}

	private static void AddList(MarkdownList list, SvgElement parent, ICollection<string>? objectNames)
	{
		SvgElement element = CreateText(list.Ordered ? "ol" : "ul", parent);
		if (list.Ordered)
		{
			element.SetAttribute("start", list.First.ToString(CultureInfo.InvariantCulture));
		}

		foreach (MarkdownListItem item in list.Items)
		{
			SvgElement li = Create("li", element);
			if (item.Checked is { } isChecked)
			{
				li.SetAttribute(CheckedAttribute, isChecked ? "true" : "false");
			}

			foreach (MarkdownBlock inner in item.Blocks)
			{
				AddBlock(inner, li, objectNames, !list.Loose);
			}
		}
	}

	private static void AddTable(MarkdownTable table, SvgElement parent)
	{
		SvgElement element = CreateText("table", parent);
		AddRow(table, table.Header, "th", Create("thead", element));
		if (table.Rows.Count > 0)
		{
			SvgElement body = Create("tbody", element);
			foreach (IReadOnlyList<IReadOnlyList<MarkdownInline>> row in table.Rows)
			{
				AddRow(table, row, "td", body);
			}
		}
	}

	private static void AddRow(MarkdownTable table, IReadOnlyList<IReadOnlyList<MarkdownInline>> cells, string name, SvgElement parent)
	{
		SvgElement row = Create("tr", parent);
		for (int i = 0; i < cells.Count; i++)
		{
			SvgElement cell = Create(name, row);
			cell.SetAttribute("align", table.Alignments[i] switch
			{
				MarkdownAlignment.Left => "left",
				MarkdownAlignment.Right => "right",
				MarkdownAlignment.Center => "center",
				_ => "start",
			});
			AddInlines(cells[i], cell);
		}
	}

	private static void AddInlines(IReadOnlyList<MarkdownInline> inlines, SvgElement parent)
	{
		foreach (MarkdownInline inline in inlines)
		{
			switch (inline)
			{
				case MarkdownText text:
					AddText(parent, text.Text);
					break;
				case MarkdownCodeSpan code:
					AddText(Create("code", parent), code.Text);
					break;
				case MarkdownBreak { Hard: true }:
					Create("br", parent);
					break;
				case MarkdownBreak:
					AddText(parent, " ");
					break;
				case MarkdownSpan span:
					string name = span.Emphasis switch
					{
						MarkdownEmphasis.Bold => "strong",
						MarkdownEmphasis.Strikethrough => "del",
						_ => "em",
					};
					AddInlines(span.Inlines, Create(name, parent));
					break;
				case MarkdownTag tag:
					SvgElement custom = Create(tag.Name, parent);
					custom.SetAttribute(MarkupExtender.StartAttribute, tag.Start);
					custom.SetAttribute(MarkupExtender.EndAttribute, tag.End);
					HtmlReader.SetAttributes(custom, tag.Attributes);
					AddInlines(tag.Inlines, custom);
					break;
				case MarkdownLink link:
					SvgElement element = Create(link.IsImage ? "img" : "a", parent);
					element.SetAttribute(link.IsImage ? "src" : "href", link.Url);
					if (link.Title is not null)
					{
						element.SetAttribute("title", link.Title);
					}

					if (link.IsImage)
					{
						element.SetAttribute("alt", MarkdownInlineParser.PlainText(link.Inlines));
					}
					else
					{
						AddInlines(link.Inlines, element);
					}

					break;
			}
		}
	}
}
