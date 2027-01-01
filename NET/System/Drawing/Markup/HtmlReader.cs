// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Css;
using System.Drawing.Svg.Dom;
using System.Net;

namespace System.Drawing.Markup;

/// <summary>
/// Reads HTML into a tree: any text gives a tree, with the end tags HTML lets authors leave out. It does not follow the
/// whole parsing algorithm of the HTML standard: misnested formatting elements are closed with their parent.
/// </summary>
internal sealed class HtmlReader
{
	private static readonly HashSet<string> VoidElements = new(StringComparer.Ordinal)
	{
		"area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr",
	};

	// The elements that end an open paragraph.
	private static readonly HashSet<string> BlockElements = new(StringComparer.Ordinal)
	{
		"address", "article", "aside", "blockquote", "center", "details", "div", "dl", "fieldset", "figcaption", "figure", "footer", "form",
		"h1", "h2", "h3", "h4", "h5", "h6", "header", "hr", "main", "nav", "ol", "p", "pre", "section", "table", "ul",
	};

	// The elements whose content is not markup.
	private static readonly HashSet<string> RawElements = new(StringComparer.Ordinal)
	{
		"iframe", "noembed", "noframes", "script", "style", "textarea", "title", "xmp",
	};

	private readonly string html;
	private readonly List<string> styleSheets;
	private readonly ICollection<string>? tagNames;
	private readonly SvgElement root = MarkupTree.Create("body");
	private SvgElement current;
	private int depth;
	private int elements;
	private int at;

	// Whether the last tag read ended with "/>".
	private bool isClosed;

	// Whether the last tag read had its ">".
	private bool hasEnd;

	private HtmlReader(string html, List<string> styleSheets, ICollection<string>? tagNames = null)
	{
		this.tagNames = tagNames;
		this.html = html;
		this.styleSheets = styleSheets;
		this.current = this.root;
	}

	/// <summary>Reads a document or a fragment.</summary>
	/// <param name="html">The HTML.</param>
	/// <param name="styleSheets">Receives the content of the <c>style</c> elements.</param>
	/// <param name="tagNames">The names of the tags of the application, which can be closed as in XML, or null.</param>
	/// <returns>The body.</returns>
	public static SvgElement Read(string html, List<string> styleSheets, ICollection<string>? tagNames = null)
	{
		var reader = new HtmlReader(html, styleSheets, tagNames);
		reader.Read();
		return reader.root;
	}

	/// <summary>Reads the attributes of a start tag in another text.</summary>
	/// <param name="text">The text.</param>
	/// <param name="at">Where the name of the tag ends; receives where the tag does.</param>
	/// <param name="isClosed">Receives whether the tag ends with "/>".</param>
	/// <returns>The attributes, or null when the tag has no end.</returns>
	public static List<KeyValuePair<string, string>>? ReadAttributes(string text, ref int at, out bool isClosed)
	{
		var reader = new HtmlReader(text, []) { at = at };
		List<KeyValuePair<string, string>> attributes = reader.ReadAttributes();
		isClosed = reader.isClosed;
		if (!reader.hasEnd)
		{
			return null;
		}

		at = reader.at;
		return attributes;
	}

	/// <summary>Returns whether an element has no content and no end tag.</summary>
	/// <param name="name">The name, in lowercase.</param>
	/// <returns>Whether it has none.</returns>
	public static bool IsVoid(string name) => VoidElements.Contains(name);

	/// <summary>Sets the attributes of an element that it does not have yet.</summary>
	/// <param name="element">The element.</param>
	/// <param name="attributes">The attributes.</param>
	public static void SetAttributes(SvgElement element, IReadOnlyList<KeyValuePair<string, string>> attributes)
	{
		foreach (KeyValuePair<string, string> attribute in attributes)
		{
			if (!element.HasAttribute(attribute.Key))
			{
				element.SetAttribute(attribute.Key, attribute.Value);
			}
		}
	}

	private void Read()
	{
		while (this.at < this.html.Length)
		{
			int tag = this.html.IndexOf('<', this.at);
			while (tag >= 0 && !this.IsTag(tag))
			{
				tag = this.html.IndexOf('<', tag + 1);
			}

			int end = tag < 0 ? this.html.Length : tag;
			this.AddText(this.html.Substring(this.at, end - this.at));
			this.at = end;
			if (tag >= 0)
			{
				this.ReadTag();
			}
		}
	}

	private bool IsTag(int index) => index + 1 < this.html.Length && (IsLetter(this.html[index + 1]) || this.html[index + 1] is '/' or '!' or '?');

	private static bool IsLetter(char c) => c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z');

	private void AddText(string text)
	{
		if (text.Length > 0)
		{
			MarkupTree.AddText(this.current, WebUtility.HtmlDecode(text));
		}
	}

	private void ReadTag()
	{
		char first = this.html[this.at + 1];
		if (first is '!' or '?')
		{
			bool comment = string.CompareOrdinal(this.html, this.at, "<!--", 0, 4) == 0;
			int close = comment ? this.html.IndexOf("-->", this.at + 4, StringComparison.Ordinal) : this.html.IndexOf('>', this.at);
			this.at = close < 0 ? this.html.Length : close + (comment ? 3 : 1);
			return;
		}

		bool isEnd = first == '/';
		this.at += isEnd ? 2 : 1;
		int start = this.at;
		while (this.at < this.html.Length && !char.IsWhiteSpace(this.html[this.at]) && this.html[this.at] is not ('>' or '/'))
		{
			this.at++;
		}

		string name = this.html.Substring(start, this.at - start).ToLowerInvariant();
		List<KeyValuePair<string, string>> attributes = this.ReadAttributes();
		if (isEnd)
		{
			this.Close(name);
		}
		else
		{
			this.Open(name, attributes);
		}
	}

	private List<KeyValuePair<string, string>> ReadAttributes()
	{
		var attributes = new List<KeyValuePair<string, string>>();
		this.isClosed = false;
		while (this.at < this.html.Length && this.html[this.at] != '>')
		{
			if (char.IsWhiteSpace(this.html[this.at]) || this.html[this.at] == '/')
			{
				this.isClosed |= this.html[this.at] == '/';
				this.at++;
				continue;
			}

			this.isClosed = false;

			// A name can begin with "=" (as in the standard), so that every pass goes on.
			int start = this.at++;
			while (this.at < this.html.Length && !char.IsWhiteSpace(this.html[this.at]) && this.html[this.at] is not ('=' or '>' or '/'))
			{
				this.at++;
			}

			string name = this.html.Substring(start, this.at - start).ToLowerInvariant();
			this.SkipSpace();
			string value = string.Empty;
			if (this.at < this.html.Length && this.html[this.at] == '=')
			{
				this.at++;
				this.SkipSpace();
				value = WebUtility.HtmlDecode(this.ReadValue());
			}

			attributes.Add(new KeyValuePair<string, string>(name, value));
		}

		this.hasEnd = this.at < this.html.Length;
		this.at = Math.Min(this.at + 1, this.html.Length);
		return attributes;
	}

	private string ReadValue()
	{
		if (this.at >= this.html.Length)
		{
			return string.Empty;
		}

		char quote = this.html[this.at];
		int start = this.at;
		if (quote is '"' or '\'')
		{
			int close = this.html.IndexOf(quote, start + 1);
			this.at = close < 0 ? this.html.Length : close + 1;
			return this.html.Substring(start + 1, (close < 0 ? this.html.Length : close) - start - 1);
		}

		while (this.at < this.html.Length && !char.IsWhiteSpace(this.html[this.at]) && this.html[this.at] != '>')
		{
			this.at++;
		}

		return this.html.Substring(start, this.at - start);
	}

	private void SkipSpace()
	{
		while (this.at < this.html.Length && char.IsWhiteSpace(this.html[this.at]))
		{
			this.at++;
		}
	}

	private void Open(string name, List<KeyValuePair<string, string>> attributes)
	{
		if (name is "html" or "body")
		{
			SetAttributes(this.root, attributes);
			return;
		}

		if (name == "head")
		{
			return;
		}

		if (RawElements.Contains(name))
		{
			this.ReadRaw(name, attributes);
			return;
		}

		this.CloseImplied(name);
		bool isVoid = VoidElements.Contains(name) || (this.isClosed && this.tagNames is not null && this.tagNames.Contains(name));
		if (this.elements >= MarkupLimits.MaxElements || (this.depth >= MarkupLimits.MaxDepth && !isVoid))
		{
			return;
		}

		if (name == "tr" && this.current.LocalName == "table")
		{
			// Rows are always in a group, which selectors can name.
			this.current = MarkupTree.Create("tbody", this.current);
			this.depth++;
			this.elements++;
		}

		this.elements++;
		SvgElement element = MarkupTree.Create(name, this.current);
		SetAttributes(element, attributes);
		if (!isVoid)
		{
			this.current = element;
			this.depth++;
			if (name == "pre" && this.at < this.html.Length && this.html[this.at] is '\r' or '\n')
			{
				// The first line break of a preformatted text is not part of it.
				this.at += this.html[this.at] == '\r' && this.at + 1 < this.html.Length && this.html[this.at + 1] == '\n' ? 2 : 1;
			}
		}
	}

	private void ReadRaw(string name, List<KeyValuePair<string, string>> attributes)
	{
		int end = this.html.IndexOf("</" + name, this.at, StringComparison.OrdinalIgnoreCase);
		end = end < 0 ? this.html.Length : end;
		string content = this.html.Substring(this.at, end - this.at);
		int close = this.html.IndexOf('>', end);
		this.at = close < 0 ? this.html.Length : close + 1;
		if (name == "style")
		{
			string? media = null;
			foreach (KeyValuePair<string, string> attribute in attributes)
			{
				media = attribute.Key == "media" ? attribute.Value : media;
			}

			if (CssMedia.Matches(media))
			{
				this.styleSheets.Add(content);
			}
		}
		else if (name == "xmp")
		{
			MarkupTree.AddText(MarkupTree.Create("pre", this.current), content);
		}
	}

	// The end tags HTML lets authors leave out.
	private void CloseImplied(string name)
	{
		if (BlockElements.Contains(name) && this.IsOpen("p"))
		{
			this.Close("p");
		}

		switch (name)
		{
			case "li":
				if (this.IsOpen("li", "ul", "ol", "menu"))
				{
					this.Close("li");
				}

				break;
			case "dt" or "dd":
				foreach (string open in new[] { "dt", "dd" })
				{
					if (this.IsOpen(open, "dl"))
					{
						this.Close(open);
					}
				}

				break;
			case "td" or "th":
				this.CloseCell();
				break;
			case "tr":
				this.CloseCell();
				this.CloseIfOpen("tr");
				break;
			case "thead" or "tbody" or "tfoot":
				this.CloseCell();
				this.CloseIfOpen("tr");
				this.CloseIfOpen("thead");
				this.CloseIfOpen("tbody");
				this.CloseIfOpen("tfoot");
				break;
		}
	}

	private void CloseCell()
	{
		this.CloseIfOpen("td");
		this.CloseIfOpen("th");
		this.CloseIfOpen("caption");
	}

	private void CloseIfOpen(string name)
	{
		if (this.IsOpen(name, "table"))
		{
			this.Close(name);
		}
	}

	// Whether an element is open, inside the nearest of the scopes (a table's cells always are one).
	private bool IsOpen(string name, params string?[] scopes)
	{
		for (SvgElement? e = this.current; e is not null && e != this.root; e = e.Parent)
		{
			if (e.LocalName == name)
			{
				return true;
			}

			if (Array.IndexOf(scopes, e.LocalName) >= 0 || (e.LocalName is "td" or "th" && name is "p" or "li" or "dt" or "dd"))
			{
				return false;
			}
		}

		return false;
	}

	private void Close(string name)
	{
		bool tablePart = name is "table" or "thead" or "tbody" or "tfoot" or "tr" or "td" or "th" or "caption";
		int levels = 0;
		for (SvgElement? e = this.current; e is not null && e != this.root; e = e.Parent)
		{
			levels++;
			if (e.LocalName == name)
			{
				this.current = e.Parent!;
				this.depth -= levels;
				return;
			}

			// An end tag does not close what is around the cell it is in.
			if (e.LocalName == "table" || (!tablePart && e.LocalName is "td" or "th"))
			{
				return;
			}
		}
	}
}
