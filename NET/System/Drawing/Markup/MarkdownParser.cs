// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace System.Drawing.Markup;

/// <summary>
/// Parses Markdown: CommonMark's blocks and inlines, with GitHub's tables, task lists, strikethrough and bare links.
/// Raw HTML is text, except the tags the application names, and link reference definitions are not supported.
/// </summary>
internal static class MarkdownParser
{
	// Quotes and lists nested deeper than this are text: a hostile text must not overflow the stack.
	private const int MaxDepth = 24;

	private readonly record struct Line(string Text, int Start)
	{
		public bool IsBlank => string.IsNullOrWhiteSpace(this.Text);
	}

	/// <summary>Parses a text.</summary>
	/// <param name="text">The text.</param>
	/// <param name="tags">The names of the HTML tags that are read, or null.</param>
	/// <returns>The blocks.</returns>
	public static List<MarkdownBlock> Parse(string? text, ICollection<string>? tags = null) => Parse(text ?? string.Empty, 0, tags);

	/// <summary>
	/// Parses <paramref name="text"/> knowing the blocks of the text it continues: the blocks before the last one cannot
	/// change when text is added at the end, so they are kept (the same objects) and only the rest is parsed.
	/// </summary>
	public static List<MarkdownBlock> Continue(IReadOnlyList<MarkdownBlock> blocks, string previous, string text, ICollection<string>? tags = null)
	{
		if (blocks.Count < 2 || !text.StartsWith(previous, StringComparison.Ordinal))
		{
			return Parse(text, tags);
		}

		var result = new List<MarkdownBlock>(blocks.Take(blocks.Count - 1));
		result.AddRange(Parse(text, blocks[^1].Start, tags));
		return result;
	}

	private static List<MarkdownBlock> Parse(string text, int from, ICollection<string>? tags) => ParseBlocks(SplitLines(text, from), 0, tags);

	private static List<Line> SplitLines(string text, int from)
	{
		var lines = new List<Line>();
		while (from < text.Length)
		{
			int end = text.AsSpan(from).IndexOfAny('\r', '\n');
			if (end < 0)
			{
				lines.Add(new Line(text[from..], from));
				break;
			}

			end += from;
			lines.Add(new Line(text[from..end], from));
			from = end + (text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? 2 : 1);
		}

		return lines;
	}

	private static List<MarkdownBlock> ParseBlocks(List<Line> lines, int depth, ICollection<string>? tags)
	{
		var blocks = new List<MarkdownBlock>();
		int i = 0;
		while (i < lines.Count)
		{
			if (lines[i].IsBlank)
			{
				i++;
				continue;
			}

			int start = lines[i].Start;
			MarkdownBlock block = ParseBlock(lines, ref i, depth, tags);
			block.Start = start;
			blocks.Add(block);
		}

		return blocks;
	}

	private static MarkdownBlock ParseBlock(List<Line> lines, ref int i, int depth, ICollection<string>? tags)
	{
		string line = lines[i].Text;
		if (Indent(line) >= 4)
		{
			return ParseIndentedCode(lines, ref i);
		}

		if (Fence(line, out char fence, out int length, out string info))
		{
			return ParseFencedCode(lines, ref i, fence, length, info);
		}

		if (Heading(line, out int level, out string title))
		{
			i++;
			return new MarkdownHeading(level, MarkdownInlineParser.Parse(title, tags));
		}

		if (IsRule(line))
		{
			i++;
			return new MarkdownRule();
		}

		if (depth < MaxDepth)
		{
			if (IsQuote(line))
			{
				return ParseQuote(lines, ref i, depth, tags);
			}

			if (Marker(line, out ListMarker marker))
			{
				return ParseList(lines, ref i, marker, depth, tags);
			}
		}

		if (IsTable(lines, i, out List<MarkdownAlignment>? alignments))
		{
			return ParseTable(lines, ref i, alignments, depth, tags);
		}

		return ParseParagraph(lines, ref i, depth, tags);
	}

	private static MarkdownBlock ParseParagraph(List<Line> lines, ref int i, int depth, ICollection<string>? tags)
	{
		var text = new StringBuilder(lines[i++].Text.TrimStart());
		while (i < lines.Count && !lines[i].IsBlank)
		{
			string line = lines[i].Text;
			if (Indent(line) < 4 && Underline(line) is int level and > 0)
			{
				i++;
				return new MarkdownHeading(level, MarkdownInlineParser.Parse(text.ToString().TrimEnd(), tags));
			}

			if (Interrupts(line, depth) || IsTable(lines, i, out _))
			{
				break;
			}

			text.Append('\n').Append(line.TrimStart());
			i++;
		}

		return new MarkdownParagraph(MarkdownInlineParser.Parse(text.ToString().TrimEnd(), tags));
	}

	// Whether a line ends the paragraph before it.
	private static bool Interrupts(string line, int depth) => Indent(line) < 4
		&& (Fence(line, out _, out _, out _) || Heading(line, out _, out _) || IsRule(line)
			|| (depth < MaxDepth && (IsQuote(line) || (Marker(line, out ListMarker marker) && !marker.Empty && (!marker.Ordered || marker.Number == 1)))));

	// The level of a heading's underline: 1 for ===, 2 for ---. A single character is not one: a list or a rule may be
	// starting there while the text arrives.
	private static int Underline(string line)
	{
		string s = line.Trim();
		return s.Length < 2 ? 0 : s.AsSpan().IndexOfAnyExcept('=') < 0 ? 1 : s.AsSpan().IndexOfAnyExcept('-') < 0 ? 2 : 0;
	}

	private static bool Heading(string line, out int level, out string title)
	{
		ReadOnlySpan<char> s = line.AsSpan().Trim();
		level = 0;
		title = string.Empty;
		while (level < s.Length && s[level] == '#')
		{
			level++;
		}

		if (level is 0 or > 6 || (level < s.Length && s[level] is not (' ' or '\t')))
		{
			return false;
		}

		s = s[level..].Trim();
		ReadOnlySpan<char> closed = s.TrimEnd('#');
		title = (closed.Length == 0 || closed[^1] is ' ' or '\t' ? closed.TrimEnd() : s).ToString();
		return true;
	}

	private static bool IsRule(string line)
	{
		char mark = '\0';
		int count = 0;
		foreach (char c in line)
		{
			if (c is ' ' or '\t')
			{
				continue;
			}

			if (c is not ('-' or '*' or '_') || (mark != '\0' && c != mark))
			{
				return false;
			}

			mark = c;
			count++;
		}

		return count >= 3;
	}

	private static bool Fence(string line, out char fence, out int length, out string info)
	{
		ReadOnlySpan<char> s = line.AsSpan().TrimStart();
		fence = s.Length > 0 ? s[0] : '\0';
		length = 0;
		info = string.Empty;
		if (fence is not ('`' or '~'))
		{
			return false;
		}

		while (length < s.Length && s[length] == fence)
		{
			length++;
		}

		if (length < 3 || (fence == '`' && s[length..].IndexOf('`') >= 0))
		{
			return false;
		}

		info = s[length..].Trim().ToString();
		return true;
	}

	private static MarkdownCode ParseFencedCode(List<Line> lines, ref int i, char fence, int length, string info)
	{
		int indent = Indent(lines[i++].Text);
		var text = new StringBuilder();
		bool closed = false, first = true;
		while (i < lines.Count && !closed)
		{
			string line = lines[i++].Text;
			if (Indent(line) < 4 && Fence(line, out char end, out int count, out string rest) && end == fence && count >= length && rest.Length == 0)
			{
				closed = true;
				continue;
			}

			if (!first)
			{
				text.Append('\n');
			}

			first = false;
			text.Append(Unindent(line, indent));
		}

		return new MarkdownCode(info, text.ToString(), closed);
	}

	private static MarkdownCode ParseIndentedCode(List<Line> lines, ref int i)
	{
		int first = i, end = i;
		while (i < lines.Count && (lines[i].IsBlank || Indent(lines[i].Text) >= 4))
		{
			if (!lines[i++].IsBlank)
			{
				end = i;
			}
		}

		i = end;
		return new MarkdownCode(string.Empty, string.Join("\n", lines.Skip(first).Take(end - first).Select(l => Unindent(l.Text, 4))), closed: true);
	}

	private readonly record struct ListMarker(char Kind, int Number, int Indent, int Content, bool Empty)
	{
		public bool Ordered => this.Kind is '.' or ')';
	}

	private static bool IsQuote(string line) => Indent(line) < 4 && line.TrimStart().StartsWith(">", StringComparison.Ordinal);

	private static MarkdownQuote ParseQuote(List<Line> lines, ref int i, int depth, ICollection<string>? tags)
	{
		var inner = new List<Line>();
		bool lazy = false;
		while (i < lines.Count)
		{
			string line = lines[i].Text;
			if (IsQuote(line))
			{
				int at = line.IndexOf('>') + 1;
				string rest = line[at..];
				rest = rest.Length > 0 && rest[0] == ' ' ? rest.Substring(1) : rest;
				inner.Add(new Line(rest, 0));

				// Text goes on without ">" only after a paragraph's line.
				lazy = !string.IsNullOrWhiteSpace(rest) && !Fence(rest, out _, out _, out _) && !Heading(rest, out _, out _) && !IsRule(rest) && Indent(rest) < 4;
			}
			else if (lazy && !lines[i].IsBlank && !Interrupts(line, depth))
			{
				inner.Add(lines[i]);
			}
			else
			{
				break;
			}

			i++;
		}

		return new MarkdownQuote(ParseBlocks(inner, depth + 1, tags));
	}

	private static bool Marker(string line, out ListMarker marker)
	{
		marker = default;
		int indent = Indent(line);
		if (indent >= 4)
		{
			return false;
		}

		ReadOnlySpan<char> s = line.AsSpan().TrimStart();
		int width;
		char kind;
		int number = 0;
		if (s.Length > 0 && s[0] is '-' or '*' or '+')
		{
			kind = s[0];
			width = 1;
		}
		else
		{
			int digits = 0;
			while (digits < s.Length && s[digits] is >= '0' and <= '9')
			{
				digits++;
			}

			if (digits is 0 or > 9 || digits == s.Length || s[digits] is not ('.' or ')'))
			{
				return false;
			}

			number = int.Parse(s[..digits].ToString(), CultureInfo.InvariantCulture);
			kind = s[digits];
			width = digits + 1;
		}

		ReadOnlySpan<char> rest = s[width..];
		if (rest.Length > 0 && rest[0] is not (' ' or '\t'))
		{
			return false;
		}

		bool empty = rest.IsWhiteSpace();
		int spaces = empty ? 1 : Indent(rest);
		marker = new ListMarker(kind, number, indent, indent + width + (spaces > 4 ? 1 : spaces), empty);
		return true;
	}

	private static MarkdownList ParseList(List<Line> lines, ref int i, ListMarker first, int depth, ICollection<string>? tags)
	{
		var items = new List<MarkdownListItem>();
		bool loose = false, blank = false;
		while (i < lines.Count && Marker(lines[i].Text, out ListMarker marker) && marker.Kind == first.Kind && !IsRule(lines[i].Text))
		{
			loose |= blank;
			var inner = new List<Line> { new(marker.Empty ? string.Empty : Unindent(MaskMarker(lines[i].Text, marker), marker.Content), 0) };
			i++;
			blank = false;
			bool lazy = !marker.Empty, blankInside = false;
			while (i < lines.Count)
			{
				string line = lines[i].Text;
				if (lines[i].IsBlank)
				{
					// An item that begins with a blank line has at most that one.
					if (marker.Empty && inner.Count == 1)
					{
						break;
					}

					blank = true;
					lazy = false;
					inner.Add(new Line(string.Empty, 0));
				}
				else if (Indent(line) >= marker.Content)
				{
					blankInside |= blank;
					blank = false;
					lazy = true;
					inner.Add(new Line(Unindent(line, marker.Content), 0));
				}
				else if (lazy && !Interrupts(line, depth) && !Marker(line, out _))
				{
					inner.Add(new Line(line.TrimStart(), 0));
				}
				else
				{
					break;
				}

				i++;
			}

			bool? isChecked = null;
			string text = inner[0].Text;
			if (text.Length >= 4 && text[0] == '[' && text[2] == ']' && text[3] == ' ' && text[1] is ' ' or 'x' or 'X')
			{
				isChecked = text[1] != ' ';
				inner[0] = new Line(text[4..], 0);
			}

			List<MarkdownBlock> blocks = ParseBlocks(inner, depth + 1, tags);
			loose |= blankInside && blocks.Count > 1 && blocks.Skip(1).Any(b => b is not MarkdownList);
			items.Add(new MarkdownListItem(isChecked, blocks));
			while (i < lines.Count && lines[i].IsBlank)
			{
				blank = true;
				i++;
			}
		}

		return new MarkdownList(first.Ordered, first.Number, loose, items);
	}

	// The first line of an item with its marker replaced by spaces, so that it is indented like the item's other lines.
	private static string MaskMarker(string line, ListMarker marker)
	{
		int at = 0;
		while (line[at] is ' ' or '\t')
		{
			at++;
		}

		int end = at;
		while (end < line.Length && line[end] is not (' ' or '\t'))
		{
			end++;
		}

		return new string(' ', marker.Indent + end - at) + line.Substring(end);
	}

	private static bool IsTable(List<Line> lines, int i, [NotNullWhen(true)] out List<MarkdownAlignment>? alignments)
	{
		alignments = null;
		if (i + 1 >= lines.Count || lines[i].Text.IndexOf('|') < 0 || Indent(lines[i].Text) >= 4)
		{
			return false;
		}

		string delimiters = lines[i + 1].Text;
		if (delimiters.IndexOf('-') < 0 || delimiters.Any(static c => c is not ('|' or '-' or ':' or ' ' or '\t')))
		{
			return false;
		}

		var found = new List<MarkdownAlignment>();
		foreach (string cell in Cells(delimiters))
		{
			string dashes = cell.Trim(':');
			if (dashes.Length == 0 || dashes.AsSpan().IndexOfAnyExcept('-') >= 0)
			{
				return false;
			}

			bool left = cell[0] == ':', right = cell[^1] == ':';
			found.Add(left && right ? MarkdownAlignment.Center : right ? MarkdownAlignment.Right : left ? MarkdownAlignment.Left : MarkdownAlignment.None);
		}

		alignments = found;
		return Cells(lines[i].Text).Count == found.Count;
	}

	private static MarkdownTable ParseTable(List<Line> lines, ref int i, List<MarkdownAlignment> alignments, int depth, ICollection<string>? tags)
	{
		IReadOnlyList<IReadOnlyList<MarkdownInline>> Row(string line)
		{
			List<string> cells = Cells(line);
			return Enumerable.Range(0, alignments.Count)
				.Select(c => (IReadOnlyList<MarkdownInline>)(c < cells.Count ? MarkdownInlineParser.Parse(cells[c], tags) : []))
				.ToArray();
		}

		IReadOnlyList<IReadOnlyList<MarkdownInline>> header = Row(lines[i].Text);
		i += 2;
		var rows = new List<IReadOnlyList<IReadOnlyList<MarkdownInline>>>();
		while (i < lines.Count && !lines[i].IsBlank && !Interrupts(lines[i].Text, depth))
		{
			rows.Add(Row(lines[i++].Text));
		}

		return new MarkdownTable(alignments, header, rows);
	}

	// The cells of a row: split at the bars that are not escaped, without the outer bars.
	private static List<string> Cells(string line)
	{
		ReadOnlySpan<char> s = line.AsSpan().Trim();
		s = s.Length > 0 && s[0] == '|' ? s[1..] : s;
		var cells = new List<string>();
		var cell = new StringBuilder();
		for (int i = 0; i < s.Length; i++)
		{
			if (s[i] == '\\' && i + 1 < s.Length && s[i + 1] == '|')
			{
				cell.Append('|');
				i++;
			}
			else if (s[i] == '|')
			{
				cells.Add(cell.ToString().Trim());
				cell.Clear();
				if (i == s.Length - 1)
				{
					return cells;
				}
			}
			else
			{
				cell.Append(s[i]);
			}
		}

		cells.Add(cell.ToString().Trim());
		return cells;
	}

	// The columns before the first character (a tab goes to the next multiple of four).
	private static int Indent(ReadOnlySpan<char> line)
	{
		int columns = 0;
		foreach (char c in line)
		{
			if (c == ' ')
			{
				columns++;
			}
			else if (c == '\t')
			{
				columns += 4 - (columns % 4);
			}
			else
			{
				break;
			}
		}

		return columns;
	}

	// Removes up to so many columns of indentation.
	private static string Unindent(string line, int columns)
	{
		int at = 0, column = 0;
		while (at < line.Length && column < columns)
		{
			if (line[at] == ' ')
			{
				column++;
			}
			else if (line[at] == '\t')
			{
				column += 4 - (column % 4);
			}
			else
			{
				break;
			}

			at++;
		}

		return column > columns ? new string(' ', column - columns) + line.Substring(at) : line[at..];
	}
}
