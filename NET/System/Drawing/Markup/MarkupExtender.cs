// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Globalization;
using System.Text;

namespace System.Drawing.Markup;

/// <summary>
/// Puts what the application supplies in the element tree, before the styles and the boxes are made: the content of its
/// tags (<see cref="MarkupStyle.TagHandlers"/>) and the colors of code (<see cref="MarkupStyle.CodeHighlighter"/>).
/// </summary>
internal sealed class MarkupExtender
{
	/// <summary>The attribute with the source of the start tag of an HTML tag in Markdown.</summary>
	public const string StartAttribute = "data-sdm-start";

	/// <summary>The attribute with the source of the end tag of an HTML tag in Markdown.</summary>
	public const string EndAttribute = "data-sdm-end";

	// The elements that are not shown, or whose children are not: another one has the content of their handler.
	private static readonly HashSet<string> Replaced = new(StringComparer.Ordinal)
	{
		"audio", "br", "canvas", "col", "colgroup", "datalist", "embed", "img", "input", "link", "map", "meta", "noscript", "object",
		"param", "select", "source", "svg", "template", "track", "video", "wbr",
	};

	private readonly IDictionary<string, Func<MarkupTag, MarkupTagContent?>> handlers;
	private readonly Func<string, string, IEnumerable<MarkupHighlight>?>? highlighter;
	private readonly bool isMarkdown;
	private readonly Dictionary<SvgElement, MarkupTagContent> objects = new();

	/// <summary>
	/// Initializes a new instance of the <see cref="MarkupExtender"/> class.
	/// </summary>
	/// <param name="style">The style of the document.</param>
	/// <param name="isMarkdown">Whether the document is Markdown.</param>
	public MarkupExtender(MarkupStyle style, bool isMarkdown)
	{
		this.handlers = style.TagHandlers;
		this.highlighter = style.CodeHighlighter;
		this.isMarkdown = isMarkdown;
	}

	/// <summary>Extends the elements inside an element.</summary>
	/// <param name="parent">The element.</param>
	public void Apply(SvgElement parent)
	{
		if (this.handlers.Count > 0 || this.highlighter is not null)
		{
			this.Apply(parent, this.handlers.Count > 0);
		}
	}

	/// <summary>Returns what a handler gave for an <c>object</c> element, or null.</summary>
	/// <param name="element">The element.</param>
	/// <returns>The content.</returns>
	public MarkupTagContent? GetObject(SvgElement element) => this.objects.TryGetValue(element, out MarkupTagContent? content) ? content : null;

	private void Apply(SvgElement parent, bool useHandlers)
	{
		if (this.highlighter is not null && parent is { LocalName: "code", Parent.LocalName: "pre" })
		{
			this.Highlight(parent);
		}

		List<SvgNode>? changed = null;
		IReadOnlyList<SvgNode> children = parent.Children;
		for (int i = 0; i < children.Count; i++)
		{
			SvgNode node = children[i];
			if (node is SvgElement element)
			{
				if (useHandlers && (!this.isMarkdown || element.HasAttribute(StartAttribute))
					&& this.handlers.TryGetValue(element.LocalName, out Func<MarkupTag, MarkupTagContent?>? handler))
				{
					changed ??= children.Take(i).ToList();
					this.Handle(element, handler, changed);
					continue;
				}

				this.Apply(element, useHandlers);
			}

			changed?.Add(node);
		}

		if (changed is not null)
		{
			parent.SetChildren(changed);
		}
	}

	private void Handle(SvgElement element, Func<MarkupTag, MarkupTagContent?> handler, List<SvgNode> result)
	{
		var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		foreach (KeyValuePair<string, string> attribute in element.Attributes)
		{
			if (!this.isMarkdown || attribute.Key is not (StartAttribute or EndAttribute))
			{
				attributes[attribute.Key] = attribute.Value;
			}
		}

		var tag = new MarkupTag(element.LocalName, attributes, element.GetTextContent());
		MarkupTagContent? content = handler(tag);
		if (content is null)
		{
			// As without the handler: in Markdown the tags are text.
			this.Apply(element, useHandlers: true);
			if (this.isMarkdown)
			{
				AddText(element.GetAttribute(StartAttribute));
				result.AddRange(element.Children);
				AddText(element.GetAttribute(EndAttribute));
			}
			else
			{
				result.Add(element);
			}

			return;
		}

		if (content.Kind == MarkupTagContentKind.Object)
		{
			result.Add(this.CreateObject(tag, content));
			return;
		}

		bool keeps = content.Kind == MarkupTagContentKind.Content;
		SvgElement shown = MarkupTree.Create(!keeps && Replaced.Contains(tag.Name) ? "span" : tag.Name);
		string? style = content.Style;
		foreach (KeyValuePair<string, string> attribute in attributes)
		{
			if (attribute.Key != "style")
			{
				shown.SetAttribute(attribute.Key, attribute.Value);
			}
			else if (!this.isMarkdown)
			{
				// The look of a Markdown text is that of the application, not of the text.
				style = attribute.Value + ";" + style;
			}
		}

		if (!string.IsNullOrEmpty(style))
		{
			shown.SetAttribute("style", style!);
		}

		switch (content.Kind)
		{
			case MarkupTagContentKind.Text:
				MarkupTree.AddText(shown, content.Value);
				break;
			case MarkupTagContentKind.Html:
				shown.SetChildren(HtmlReader.Read(content.Value, []).Children);
				this.Apply(shown, useHandlers: false);
				break;
			default:
				this.Apply(element, useHandlers: true);
				shown.SetChildren(element.Children);
				break;
		}

		result.Add(shown);

		void AddText(string? text)
		{
			if (!string.IsNullOrEmpty(text))
			{
				result.Add(new SvgTextNode(text!));
			}
		}
	}

	private SvgElement CreateObject(MarkupTag tag, MarkupTagContent content)
	{
		SvgElement element = MarkupTree.Create("object");
		element.SetAttribute("name", tag.Name);
		element.SetAttribute("style", content.IsBlock ? "display:block" : "display:inline;margin:0");
		if (tag.Attributes.TryGetValue("title", out string? title))
		{
			element.SetAttribute("title", title);
		}

		MarkupTree.AddText(element, tag.Text);
		this.objects.Add(element, content);
		return element;
	}

	// Code that has elements already, as the output of a highlighter on a page, stays as it is.
	private void Highlight(SvgElement element)
	{
		if (element.Children.Count == 0 || element.Children.Any(static n => n is not SvgTextNode))
		{
			return;
		}

		string code = element.GetTextContent().Replace("\r\n", "\n").Replace('\r', '\n');
		if (this.highlighter!(GetLanguage(element), code) is not { } parts)
		{
			return;
		}

		var nodes = new List<SvgNode>();
		int at = 0;
		foreach (MarkupHighlight part in parts.OrderBy(static p => p.Start))
		{
			int start = Snap(code, Math.Max(at, (long)part.Start)), end = Snap(code, (long)part.Start + part.Length);
			if (end <= start)
			{
				continue;
			}

			AddText(start);
			SvgElement span = MarkupTree.Create("span");
			span.SetAttribute("style", GetStyle(part));
			MarkupTree.AddText(span, code.Substring(start, end - start));
			nodes.Add(span);
			at = end;
		}

		AddText(code.Length);
		element.SetChildren(nodes);

		void AddText(int end)
		{
			if (end > at)
			{
				nodes.Add(new SvgTextNode(code.Substring(at, end - at)));
			}
		}
	}

	// A position in the code, which is not inside a character.
	private static int Snap(string code, long position)
	{
		int index = (int)Math.Max(0, Math.Min(code.Length, position));
		return index > 0 && index < code.Length && char.IsSurrogatePair(code[index - 1], code[index]) ? index + 1 : index;
	}

	private static string GetLanguage(SvgElement code)
	{
		foreach (string name in (code.GetAttribute("class") ?? string.Empty).Split(' ', '\t', '\r', '\n', '\f'))
		{
			foreach (string prefix in new[] { "language-", "lang-" })
			{
				if (name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
				{
					return name.Substring(prefix.Length);
				}
			}
		}

		return string.Empty;
	}

	private static string GetStyle(MarkupHighlight part)
	{
		var style = new StringBuilder();
		if (!part.ForeColor.IsEmpty)
		{
			style.Append("color:").Append(ToCss(part.ForeColor)).Append(';');
		}

		if (!part.BackColor.IsEmpty)
		{
			style.Append("background-color:").Append(ToCss(part.BackColor)).Append(';');
		}

		if ((part.FontStyle & FontStyle.Bold) != 0)
		{
			style.Append("font-weight:bold;");
		}

		if ((part.FontStyle & FontStyle.Italic) != 0)
		{
			style.Append("font-style:italic;");
		}

		if ((part.FontStyle & (FontStyle.Underline | FontStyle.Strikeout)) != 0)
		{
			style.Append("text-decoration:")
				.Append((part.FontStyle & FontStyle.Underline) != 0 ? "underline " : string.Empty)
				.Append((part.FontStyle & FontStyle.Strikeout) != 0 ? "line-through" : string.Empty);
		}

		return style.ToString();
	}

	private static string ToCss(Color color)
		=> string.Format(CultureInfo.InvariantCulture, "#{0:x2}{1:x2}{2:x2}{3:x2}", color.R, color.G, color.B, color.A);
}
