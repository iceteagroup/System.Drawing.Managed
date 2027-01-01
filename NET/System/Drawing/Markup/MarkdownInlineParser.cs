// Copyright (c) Ice Tea Group LLC.

using System.Globalization;
using System.Net;
using System.Text;

namespace System.Drawing.Markup;

/// <summary>Parses the content of a block: CommonMark's delimiter algorithm for emphasis and links.</summary>
internal sealed class MarkdownInlineParser
{
	private const string Punctuation = "!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~";
	private const int MaxDepth = 32;

	// The tags without an end that are looked at in a block: each can take the time of the whole text.
	private const int MaxUnendedTags = 32;

	// What has been read: finished inlines, and runs of * _ ~~ and brackets that may still open something.
	private sealed class Node
	{
#pragma warning disable SA1401 // Fields: private to the parser.
		public MarkdownInline? Inline;
		public char Mark;
		public int Count;
		public int Length;
		public bool CanOpen;
		public bool CanClose;
		public bool Active = true;
		public int After;
		public int Depth;
		public MarkdownTag? Tag;
#pragma warning restore SA1401
	}

	private readonly string text;
	private readonly List<Node> nodes = new();
	private readonly List<int> brackets = new();
	private readonly StringBuilder pending = new();
	private readonly HashSet<int> unclosedTicks = new();
	private readonly ICollection<string>? tagNames;

	// The start tags without their end yet, and how many there are of each name.
	private readonly List<int> tags = new();
	private readonly Dictionary<string, int> openTags = new(StringComparer.Ordinal);
	private int unendedTags;
	private int at;

	private MarkdownInlineParser(string text, ICollection<string>? tagNames)
	{
		this.tagNames = tagNames;
		this.text = text;
	}

	/// <summary>Parses the content of a block.</summary>
	/// <param name="text">The text.</param>
	/// <param name="tagNames">The names of the HTML tags that are read, or null.</param>
	/// <returns>The content.</returns>
	public static IReadOnlyList<MarkdownInline> Parse(string text, ICollection<string>? tagNames = null)
		=> string.IsNullOrEmpty(text) ? [] : new MarkdownInlineParser(text, tagNames).Run();

	/// <summary>The text without its formatting.</summary>
	public static string PlainText(IEnumerable<MarkdownInline> inlines)
	{
		var text = new StringBuilder();
		void Add(IEnumerable<MarkdownInline> list)
		{
			foreach (MarkdownInline inline in list)
			{
				switch (inline)
				{
					case MarkdownText t: text.Append(t.Text); break;
					case MarkdownCodeSpan c: text.Append(c.Text); break;
					case MarkdownBreak: text.Append(' '); break;
					case MarkdownSpan s: Add(s.Inlines); break;
					case MarkdownLink l: Add(l.Inlines); break;
					case MarkdownTag g: Add(g.Inlines); break;
				}
			}
		}

		Add(inlines);
		return text.ToString();
	}

	private IReadOnlyList<MarkdownInline> Run()
	{
		while (this.at < this.text.Length)
		{
			char c = this.text[this.at];
			bool read = c switch
			{
				'\\' => this.Escape(),
				'`' => this.CodeSpan(),
				'*' or '_' or '~' => this.Delimiter(c),
				'[' => this.OpenBracket(image: false),
				'!' when this.Peek(1) == '[' => this.OpenBracket(image: true),
				']' => this.CloseBracket(),
				'<' => this.Tag() || this.AngleLink(),
				'&' => this.Entity(),
				'\n' => this.LineBreak(),
				'h' or 'H' or 'w' or 'W' => this.BareLink(),
				_ => false,
			};
			if (!read)
			{
				this.pending.Append(c);
				this.at++;
			}
		}

		return this.Finish(0);
	}

	private char Peek(int offset) => this.at + offset < this.text.Length ? this.text[this.at + offset] : '\0';

	private void Flush()
	{
		if (this.pending.Length > 0)
		{
			this.nodes.Add(new Node { Inline = new MarkdownText(this.pending.ToString()) });
			this.pending.Clear();
		}
	}

	private void Add(MarkdownInline inline, int depth = 0)
	{
		this.Flush();
		this.nodes.Add(new Node { Inline = inline, Depth = depth });
	}

	private bool Escape()
	{
		char next = this.Peek(1);
		if (next == '\n')
		{
			this.Add(new MarkdownBreak(hard: true));
			this.at += 2;
			return true;
		}

		if (next == '\0' || Punctuation.IndexOf(next) < 0)
		{
			return false;
		}

		this.pending.Append(next);
		this.at += 2;
		return true;
	}

	private bool CodeSpan()
	{
		int length = this.RunLength(this.at);

		// A run without its closing run is text; looking again for each of them would take quadratic time.
		int close = this.unclosedTicks.Contains(length) ? -1 : this.at + length;
		while (close >= 0)
		{
			close = this.text.IndexOf('`', close);
			if (close < 0)
			{
				break;
			}

			int found = this.RunLength(close);
			if (found == length)
			{
				break;
			}

			close += found;
		}

		if (close < 0)
		{
			this.unclosedTicks.Add(length);
			this.pending.Append('`', length);
			this.at += length;
			return true;
		}

		string code = this.text[(this.at + length)..close].Replace('\n', ' ');
		if (code.Length > 2 && code[0] == ' ' && code[^1] == ' ' && !string.IsNullOrWhiteSpace(code))
		{
			code = code[1..^1];
		}

		this.Add(new MarkdownCodeSpan(code));
		this.at = close + length;
		return true;
	}

	private int RunLength(int start)
	{
		int end = start;
		while (end < this.text.Length && this.text[end] == this.text[start])
		{
			end++;
		}

		return end - start;
	}

	private bool LineBreak()
	{
		int spaces = 0;
		while (this.pending.Length > 0 && this.pending[^1] == ' ')
		{
			this.pending.Length--;
			spaces++;
		}

		this.Add(new MarkdownBreak(hard: spaces >= 2));
		this.at++;
		return true;
	}

	private bool Entity()
	{
		int end = this.text.IndexOf(';', this.at, Math.Min(this.text.Length - this.at, 34));
		if (end < 0)
		{
			return false;
		}

		string entity = this.text[this.at..(end + 1)];
		string decoded = WebUtility.HtmlDecode(entity);
		if (decoded == entity)
		{
			return false;
		}

		this.pending.Append(decoded);
		this.at = end + 1;
		return true;
	}

	private bool Delimiter(char mark)
	{
		int count = this.RunLength(this.at);
		if (mark == '~' && count != 2)
		{
			this.pending.Append('~', count);
			this.at += count;
			return true;
		}

		int after = this.at + count;
		int before = this.at > 1 && char.IsLowSurrogate(this.text[this.at - 1]) ? this.at - 2 : this.at - 1;
		bool spaceBefore = before < 0 || char.IsWhiteSpace(this.text[before]), spaceAfter = after >= this.text.Length || char.IsWhiteSpace(this.text[after]);
		bool markBefore = !spaceBefore && this.IsPunctuation(before), markAfter = !spaceAfter && this.IsPunctuation(after);
		bool left = !spaceAfter && (!markAfter || spaceBefore || markBefore);
		bool right = !spaceBefore && (!markBefore || spaceAfter || markAfter);
		this.Flush();
		this.nodes.Add(new Node
		{
			Mark = mark,
			Count = count,
			Length = count,
			CanOpen = left && (mark != '_' || !right || markBefore),
			CanClose = right && (mark != '_' || !left || markAfter),
		});
		this.at += count;
		return true;
	}

	private bool IsPunctuation(int index) => CharUnicodeInfo.GetUnicodeCategory(this.text, index) is UnicodeCategory.ConnectorPunctuation
		or UnicodeCategory.DashPunctuation or UnicodeCategory.OpenPunctuation or UnicodeCategory.ClosePunctuation or UnicodeCategory.InitialQuotePunctuation
		or UnicodeCategory.FinalQuotePunctuation or UnicodeCategory.OtherPunctuation or UnicodeCategory.MathSymbol or UnicodeCategory.CurrencySymbol
		or UnicodeCategory.ModifierSymbol or UnicodeCategory.OtherSymbol;

	// Pairs the runs from a node on into emphasis and takes the nodes out: what is left is text.
	private List<MarkdownInline> Finish(int from) => this.Finish(from, out _);

	private List<MarkdownInline> Finish(int from, out int depth)
	{
		this.Flush();
		List<Node> nodes = this.nodes.GetRange(from, this.nodes.Count - from);
		this.nodes.RemoveRange(from, this.nodes.Count - from);

		// A stack of what was read: a closing run takes the content back to its opening run out of it. For each kind of
		// closing run, the bottom below which no opening run was found is kept, so that no pair is looked for twice.
		var stack = new List<Node>();
		var bottoms = new Dictionary<(char, bool, int), int>();
		foreach (Node node in nodes)
		{
			if (node.CanClose)
			{
				var key = (node.Mark, node.CanOpen, node.Length % 3);
				while (node.Count > 0)
				{
					int bottom = Math.Min(bottoms.TryGetValue(key, out int found) ? found : 0, stack.Count), open = stack.Count - 1;
					while (open >= bottom && !Pairs(stack[open], node))
					{
						open--;
					}

					if (open < bottom)
					{
						bottoms[key] = stack.Count;
						break;
					}

					Node opener = stack[open];
					List<MarkdownInline> content = ToInlines(stack.GetRange(open + 1, stack.Count - open - 1), out int inner);
					stack.RemoveRange(open + 1, stack.Count - open - 1);
					int used = node.Mark == '~' || (opener.Count >= 2 && node.Count >= 2) ? 2 : 1;
					opener.Count -= used;
					node.Count -= used;
					if (opener.Count == 0)
					{
						stack.RemoveAt(open);
					}

					if (inner >= MaxDepth)
					{
						content = [new MarkdownText(PlainText(content))];
						inner = 0;
					}

					MarkdownEmphasis emphasis = node.Mark == '~' ? MarkdownEmphasis.Strikethrough : used == 2 ? MarkdownEmphasis.Bold : MarkdownEmphasis.Italic;
					stack.Add(new Node { Inline = new MarkdownSpan(emphasis, content), Depth = inner + 1 });
				}
			}

			if (node.Mark == '\0' || node.Count > 0)
			{
				stack.Add(node);
			}
		}

		return ToInlines(stack, out depth);
	}

	private static bool Pairs(Node open, Node close) => open.Mark == close.Mark && open.CanOpen && open.Count > 0 && open.Mark is '*' or '_' or '~' && open.Mark == close.Mark
		&& (close.Mark == '~' || !(open.CanClose || close.CanOpen) || (open.Length + close.Length) % 3 != 0 || (open.Length % 3 == 0 && close.Length % 3 == 0));

	private static List<MarkdownInline> ToInlines(List<Node> nodes, out int depth)
	{
		var result = new List<MarkdownInline>();
		var text = new StringBuilder();
		depth = 0;
		foreach (Node node in nodes)
		{
			depth = Math.Max(depth, node.Depth);
			switch (node.Inline)
			{
				case null when node.Mark == '!':
					text.Append("![");
					break;
				case null when node.Tag is not null:
					text.Append(node.Tag.Start);
					break;
				case null:
					text.Append(node.Mark, node.Count);
					break;
				case MarkdownText t:
					text.Append(t.Text);
					break;
				default:
					if (text.Length > 0)
					{
						result.Add(new MarkdownText(text.ToString()));
						text.Clear();
					}

					result.Add(node.Inline);
					break;
			}
		}

		if (text.Length > 0)
		{
			result.Add(new MarkdownText(text.ToString()));
		}

		return result;
	}

	private bool OpenBracket(bool image)
	{
		this.Flush();
		this.at += image ? 2 : 1;
		this.brackets.Add(this.nodes.Count);
		this.nodes.Add(new Node { Mark = image ? '!' : '[', Count = 1, After = this.at });
		return true;
	}

	private bool CloseBracket()
	{
		if (this.brackets.Count == 0)
		{
			return false;
		}

		int open = this.brackets[^1];
		this.brackets.RemoveAt(this.brackets.Count - 1);
		Node bracket = this.nodes[open];
		int end = this.at + 1;
		if (!bracket.Active || !this.Destination(ref end, out string url, out string? title))
		{
			return false;
		}

		while (this.tags.Count > 0 && this.tags[^1] > open)
		{
			this.PopTag();
		}

		List<MarkdownInline> content = this.Finish(open + 1, out int depth);
		this.nodes.RemoveAt(open);
		bool image = bracket.Mark == '!';
		if (image || depth >= MaxDepth)
		{
			content = [new MarkdownText(PlainText(content))];
			depth = 0;
		}

		this.Add(new MarkdownLink(url, title, image, content), depth + 1);
		if (!image)
		{
			// Links do not contain links.
			foreach (int outer in this.brackets)
			{
				if (this.nodes[outer].Mark == '[')
				{
					this.nodes[outer].Active = false;
				}
			}
		}

		this.at = end;
		return true;
	}

	// (destination "title")
	private bool Destination(ref int end, out string url, out string? title)
	{
		url = string.Empty;
		title = null;
		if (end >= this.text.Length || this.text[end] != '(')
		{
			return false;
		}

		int i = this.SkipSpace(end + 1), start = i;
		if (i < this.text.Length && this.text[i] == '<')
		{
			int close = this.text.IndexOfAny(['>', '\n', '<'], i + 1);
			if (close < 0 || this.text[close] != '>')
			{
				return false;
			}

			url = this.text[(i + 1)..close];
			i = close + 1;
		}
		else
		{
			int depth = 0;
			for (; i < this.text.Length && !char.IsWhiteSpace(this.text[i]); i++)
			{
				if (this.text[i] == '\\' && i + 1 < this.text.Length)
				{
					i++;
				}
				else if (this.text[i] == '(')
				{
					// CommonMark allows a limit: without one, "[a](" repeated takes quadratic time.
					if (++depth > MaxDepth)
					{
						return false;
					}
				}
				else if (this.text[i] == ')' && depth-- == 0)
				{
					break;
				}
			}

			i = Math.Min(i, this.text.Length);
			url = this.text[start..i];
		}

		int space = this.SkipSpace(i);
		if (space > i && space < this.text.Length && this.text[space] is '"' or '\'')
		{
			int close = this.text.IndexOf(this.text[space], space + 1);
			if (close < 0)
			{
				return false;
			}

			title = Unescape(this.text[(space + 1)..close]);
			space = this.SkipSpace(close + 1);
		}

		if (space >= this.text.Length || this.text[space] != ')')
		{
			return false;
		}

		url = Unescape(url);
		end = space + 1;
		return true;
	}

	private int SkipSpace(int index)
	{
		while (index < this.text.Length && char.IsWhiteSpace(this.text[index]))
		{
			index++;
		}

		return index;
	}

	private static string Unescape(string text)
	{
		if (text.IndexOf('\\') >= 0)
		{
			var result = new StringBuilder(text.Length);
			for (int i = 0; i < text.Length; i++)
			{
				if (text[i] == '\\' && i + 1 < text.Length && Punctuation.IndexOf(text[i + 1]) >= 0)
				{
					i++;
				}

				result.Append(text[i]);
			}

			text = result.ToString();
		}

		return WebUtility.HtmlDecode(text);
	}

	private static bool IsScheme(string text, int length)
	{
		for (int i = 0; i < length; i++)
		{
			if (text[i] is not ((>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '+' or '.' or '-'))
			{
				return false;
			}
		}

		return true;
	}

	// <name attribute="value">, <name /> and </name>, for the names of the application.
	private bool Tag()
	{
		if (this.tagNames is null)
		{
			return false;
		}

		bool isEnd = this.Peek(1) == '/';
		int start = this.at + (isEnd ? 2 : 1), end = start;
		while (end < this.text.Length && !char.IsWhiteSpace(this.text[end]) && this.text[end] is not ('/' or '>' or '<'))
		{
			end++;
		}

		string name = this.text[start..end].ToLowerInvariant();
		return name.Length > 0 && this.tagNames.Contains(name) && (isEnd ? this.EndTag(name, end) : this.StartTag(name, end));
	}

	private bool StartTag(string name, int end)
	{
		if (this.unendedTags >= MaxUnendedTags)
		{
			return false;
		}

		if (HtmlReader.ReadAttributes(this.text, ref end, out bool isClosed) is not { } attributes)
		{
			this.unendedTags++;
			return false;
		}

		var tag = new MarkdownTag(name, attributes, this.text[this.at..end], string.Empty, []);
		if (isClosed || HtmlReader.IsVoid(name))
		{
			this.Add(tag, 1);
		}
		else
		{
			this.Flush();
			this.openTags[name] = (this.openTags.TryGetValue(name, out int count) ? count : 0) + 1;
			this.tags.Add(this.nodes.Count);
			this.nodes.Add(new Node { Mark = '<', Count = 1, Tag = tag });
		}

		this.at = end;
		return true;
	}

	private bool EndTag(string name, int end)
	{
		end = this.SkipSpace(end);
		if (end >= this.text.Length || this.text[end] != '>' || !this.openTags.TryGetValue(name, out int count) || count == 0)
		{
			return false;
		}

		// The tags opened after it have no end: they are text, and so are the brackets.
		int open;
		MarkdownTag tag;
		do
		{
			open = this.PopTag();
			tag = this.nodes[open].Tag!;
		}
		while (tag.Name != name);

		while (this.brackets.Count > 0 && this.brackets[^1] > open)
		{
			this.brackets.RemoveAt(this.brackets.Count - 1);
		}

		List<MarkdownInline> content = this.Finish(open + 1, out int depth);
		this.nodes.RemoveAt(open);
		if (depth >= MaxDepth)
		{
			content = [new MarkdownText(PlainText(content))];
			depth = 0;
		}

		this.Add(new MarkdownTag(name, tag.Attributes, tag.Start, this.text[this.at..(end + 1)], content), depth + 1);
		this.at = end + 1;
		return true;
	}

	private int PopTag()
	{
		int open = this.tags[^1];
		this.tags.RemoveAt(this.tags.Count - 1);
		this.openTags[this.nodes[open].Tag!.Name]--;
		return open;
	}

	// <https://example.com>, <name@example.com>
	private bool AngleLink()
	{
		int end = this.text.IndexOfAny(['>', ' ', '\n', '<'], this.at + 1);
		if (end < 0 || this.text[end] != '>')
		{
			return false;
		}

		string target = this.text[(this.at + 1)..end];
		int colon = target.IndexOf(':');
		string? url = colon > 1 && IsScheme(target, colon) ? target
			: target.IndexOf('@') is > 0 and var name && name < target.Length - 1 && target.IndexOf('/') < 0 ? "mailto:" + target : null;
		if (url is null)
		{
			return false;
		}

		this.Add(new MarkdownLink(url, null, false, [new MarkdownText(target)]), 1);
		this.at = end + 1;
		return true;
	}

	// https://example.com and www.example.com in the text.
	private bool BareLink()
	{
		ReadOnlySpan<char> rest = this.text.AsSpan(this.at);
		bool www = rest.StartsWith("www.", StringComparison.OrdinalIgnoreCase);
		if (!www && !rest.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !rest.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}

		if ((this.at > 0 && char.IsLetterOrDigit(this.text[this.at - 1])) || this.brackets.Exists(b => this.nodes[b].Active && this.nodes[b].Mark == '['))
		{
			return false;
		}

		int end = this.at;
		while (end < this.text.Length && !char.IsWhiteSpace(this.text[end]) && this.text[end] is not ('<' or '`' or '"'))
		{
			end++;
		}

		// Punctuation at the end belongs to the sentence, and so does a parenthesis opened before the link.
		int unopened = 0;
		for (int i = this.at; i < end; i++)
		{
			unopened += this.text[i] == ')' ? 1 : this.text[i] == '(' ? -1 : 0;
		}

		while (end > this.at && (this.text[end - 1] is '.' or ',' or ':' or ';' or '!' or '?' or '\'' or '*' or '_' or '~' or ']' || (this.text[end - 1] == ')' && unopened > 0)))
		{
			unopened -= this.text[--end] == ')' ? 1 : 0;
		}

		string shown = this.text[this.at..end];
		if (shown.Length <= (www ? 4 : shown.IndexOf('/') + 2))
		{
			return false;
		}

		this.Add(new MarkdownLink(www ? "https://" + shown : shown, null, false, [new MarkdownText(shown)]), 1);
		this.at = end;
		return true;
	}
}
