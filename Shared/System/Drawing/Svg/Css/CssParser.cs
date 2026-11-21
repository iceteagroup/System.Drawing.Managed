// Copyright (c) Ice Tea Group LLC.

using System.Text;

namespace System.Drawing.Svg.Css;

/// <summary>
/// The CSS parser, written from CSS Syntax Module Level 3, §5 (rules, at-rules, declarations, simple blocks)
/// with its error recovery. Works on the token list of <see cref="CssTokenizer"/> by index ranges.
/// </summary>
internal sealed class CssParser
{
	private readonly List<CssToken> tokens;
	private readonly CssStyleSheet sheet = new();
	private bool importsAllowed = true;

	private CssParser(List<CssToken> tokens)
	{
		this.tokens = tokens;
	}

	/// <summary>
	/// Parses a style sheet.
	/// </summary>
	/// <param name="text">The CSS text.</param>
	/// <returns>The style sheet; never null.</returns>
	public static CssStyleSheet ParseStyleSheet(string? text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return new CssStyleSheet();
		}

		List<CssToken> tokens = CssTokenizer.Tokenize(text!);
		var parser = new CssParser(tokens);
		parser.ParseRuleList(0, tokens.Count - 1, topLevel: true);
		return parser.sheet;
	}

	/// <summary>
	/// Parses a declaration list, as found in a <c>style</c> attribute.
	/// </summary>
	/// <param name="text">The declarations.</param>
	/// <returns>The valid declarations in source order.</returns>
	public static List<CssDeclaration> ParseDeclarationList(string? text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return new List<CssDeclaration>();
		}

		List<CssToken> tokens = CssTokenizer.Tokenize(text!);
		return ParseDeclarations(tokens, 0, tokens.Count - 1);
	}

	/// <summary>
	/// Returns the index after the component value that starts at <paramref name="index"/>: a whole simple block
	/// or function (with nested blocks, matched by their mirror token), or a single token.
	/// </summary>
	internal static int SkipComponentValue(List<CssToken> tokens, int index, int end) => SkipComponentValue(tokens, index, end, out _);

	/// <summary>
	/// Like <see cref="SkipComponentValue(List{CssToken}, int, int)"/>; <paramref name="contentEnd"/> receives the index
	/// of the closing token of a block (or <paramref name="end"/> when the block is not closed before the end).
	/// </summary>
	internal static int SkipComponentValue(List<CssToken> tokens, int index, int end, out int contentEnd)
	{
		contentEnd = end;
		CssTokenType? closer = CloserOf(tokens[index].Type);
		if (closer == null)
		{
			return index + 1;
		}

		// Iterative to stay safe on hostile nesting depth.
		var expected = new List<CssTokenType> { closer.Value };
		index++;
		while (index < end)
		{
			CssTokenType type = tokens[index].Type;
			index++;
			if (type == expected[expected.Count - 1])
			{
				expected.RemoveAt(expected.Count - 1);
				if (expected.Count == 0)
				{
					contentEnd = index - 1;
					return index;
				}
			}
			else if (CloserOf(type) is { } nested)
			{
				expected.Add(nested);
			}
		}

		return end;
	}

	/// <summary>Parses the declarations in the token range [start, end).</summary>
	internal static List<CssDeclaration> ParseDeclarations(List<CssToken> tokens, int start, int end)
	{
		var result = new List<CssDeclaration>();
		int i = start;
		while (i < end)
		{
			CssToken token = tokens[i];
			switch (token.Type)
			{
				case CssTokenType.Whitespace:
				case CssTokenType.Semicolon:
					i++;
					break;
				case CssTokenType.AtKeyword:
					// An at-rule in a declaration list is skipped (with its block, or up to ";").
					i++;
					while (i < end && tokens[i].Type != CssTokenType.Semicolon)
					{
						bool isBlock = tokens[i].Type == CssTokenType.LeftBrace;
						i = SkipComponentValue(tokens, i, end);
						if (isBlock)
						{
							break;
						}
					}

					break;
				case CssTokenType.Ident:
					int declarationEnd = i;
					while (declarationEnd < end && tokens[declarationEnd].Type != CssTokenType.Semicolon)
					{
						declarationEnd = SkipComponentValue(tokens, declarationEnd, end);
					}

					if (ConsumeDeclaration(tokens, i, declarationEnd) is { } declaration)
					{
						result.Add(declaration);
					}

					i = declarationEnd;
					break;
				default:
					// Parse error: skip to the next ";".
					while (i < end && tokens[i].Type != CssTokenType.Semicolon)
					{
						i = SkipComponentValue(tokens, i, end);
					}

					break;
			}
		}

		return result;
	}

	/// <summary>Serializes the tokens in [start, end) to CSS text (see <see cref="CssDeclaration.Value"/>).</summary>
	internal static string Serialize(List<CssToken> tokens, int start, int end)
	{
		var builder = new StringBuilder();
		for (int i = start; i < end; i++)
		{
			AppendToken(builder, tokens[i]);
		}

		return builder.ToString();
	}

	/// <summary>Returns the index of the first non-whitespace token at or after <paramref name="index"/>, or <paramref name="end"/>.</summary>
	internal static int SkipWhitespace(List<CssToken> tokens, int index, int end)
	{
		while (index < end && tokens[index].Type == CssTokenType.Whitespace)
		{
			index++;
		}

		return index;
	}

	/// <summary>Returns the end of the range [start, end) with trailing whitespace removed.</summary>
	internal static int TrimEnd(List<CssToken> tokens, int start, int end)
	{
		while (end > start && tokens[end - 1].Type == CssTokenType.Whitespace)
		{
			end--;
		}

		return end;
	}

	/// <summary>
	/// Returns the URL of a <c>url(...)</c> token or <c>url("...")</c> function starting at <paramref name="index"/>,
	/// or of a string token when <paramref name="allowString"/>; null otherwise.
	/// </summary>
	internal static string? GetUrl(List<CssToken> tokens, int index, int end, bool allowString, out int next)
	{
		next = index + 1;
		CssToken token = tokens[index];
		if (token.Type == CssTokenType.Url || (allowString && token.Type == CssTokenType.String))
		{
			return token.Value;
		}

		if (token.Type == CssTokenType.Function && string.Equals(token.Value, "url", StringComparison.OrdinalIgnoreCase))
		{
			next = SkipComponentValue(tokens, index, end);
			int i = SkipWhitespace(tokens, index + 1, end);
			if (i < end && tokens[i].Type == CssTokenType.String)
			{
				return tokens[i].Value;
			}
		}

		return null;
	}

	private static CssTokenType? CloserOf(CssTokenType type) => type switch
	{
		CssTokenType.LeftBrace => CssTokenType.RightBrace,
		CssTokenType.LeftBracket => CssTokenType.RightBracket,
		CssTokenType.LeftParen => CssTokenType.RightParen,
		CssTokenType.Function => CssTokenType.RightParen,
		_ => null,
	};

	private static CssDeclaration? ConsumeDeclaration(List<CssToken> tokens, int start, int end)
	{
		string name = tokens[start].Value;
		int i = SkipWhitespace(tokens, start + 1, end);
		if (i >= end || tokens[i].Type != CssTokenType.Colon)
		{
			return null;
		}

		int valueStart = SkipWhitespace(tokens, i + 1, end);
		int valueEnd = TrimEnd(tokens, valueStart, end);
		bool important = false;
		if (valueEnd > valueStart && tokens[valueEnd - 1].IsIdent("important"))
		{
			int bang = TrimEnd(tokens, valueStart, valueEnd - 1);
			if (bang > valueStart && tokens[bang - 1].IsDelim('!'))
			{
				important = true;
				valueEnd = TrimEnd(tokens, valueStart, bang - 1);
			}
		}

		if (valueEnd <= valueStart)
		{
			return null;
		}

		for (int k = valueStart; k < valueEnd;)
		{
			switch (tokens[k].Type)
			{
				case CssTokenType.BadString:
				case CssTokenType.BadUrl:
				case CssTokenType.RightParen:
				case CssTokenType.RightBracket:
				case CssTokenType.RightBrace:
					// Bad tokens and unmatched closing tokens can never be valid in a property value.
					return null;
			}

			int next = SkipComponentValue(tokens, k, valueEnd, out int contentEnd);
			if (next - k > 1)
			{
				// A block or function: check its content, which may not contain bad tokens either.
				for (int n = k + 1; n < contentEnd; n++)
				{
					if (tokens[n].Type == CssTokenType.BadString || tokens[n].Type == CssTokenType.BadUrl)
					{
						return null;
					}
				}
			}

			k = next;
		}

		if (!name.StartsWith("--", StringComparison.Ordinal))
		{
			name = ToAsciiLower(name);
		}

		return new CssDeclaration(name, Serialize(tokens, valueStart, valueEnd), important);
	}

	private static string ToAsciiLower(string text)
	{
		foreach (char c in text)
		{
			if (c >= 'A' && c <= 'Z')
			{
				var chars = text.ToCharArray();
				for (int i = 0; i < chars.Length; i++)
				{
					if (chars[i] >= 'A' && chars[i] <= 'Z')
					{
						chars[i] = (char)(chars[i] | 0x20);
					}
				}

				return new string(chars);
			}
		}

		return text;
	}

	private static void AppendToken(StringBuilder builder, CssToken token)
	{
		switch (token.Type)
		{
			case CssTokenType.Ident:
				AppendIdent(builder, token.Value);
				break;
			case CssTokenType.Function:
				AppendIdent(builder, token.Value);
				builder.Append('(');
				break;
			case CssTokenType.AtKeyword:
				builder.Append('@');
				AppendIdent(builder, token.Value);
				break;
			case CssTokenType.Hash:
				builder.Append('#');
				AppendIdent(builder, token.Value, allowLeadingDigit: true);
				break;
			case CssTokenType.String:
				AppendString(builder, token.Value);
				break;
			case CssTokenType.Url:
				if (IsSafeUnquotedUrl(token.Value))
				{
					builder.Append("url(").Append(token.Value).Append(')');
				}
				else
				{
					builder.Append("url(");
					AppendString(builder, token.Value);
					builder.Append(')');
				}

				break;
			case CssTokenType.Number:
				builder.Append(token.NumberText);
				break;
			case CssTokenType.Percentage:
				builder.Append(token.NumberText).Append('%');
				break;
			case CssTokenType.Dimension:
				builder.Append(token.NumberText);
				AppendIdent(builder, token.Value, allowLeadingDigit: true);
				break;
			case CssTokenType.EndOfFile:
			case CssTokenType.BadString:
			case CssTokenType.BadUrl:
				break;
			default:
				builder.Append(token.Value);
				break;
		}
	}

	private static bool IsSafeUnquotedUrl(string url)
	{
		foreach (char c in url)
		{
			if (c <= ' ' || c == '"' || c == '\'' || c == '(' || c == ')' || c == '\\' || c == '\u007F')
			{
				return false;
			}
		}

		return true;
	}

	private static void AppendString(StringBuilder builder, string value)
	{
		builder.Append('"');
		foreach (char c in value)
		{
			if (c == '"' || c == '\\')
			{
				builder.Append('\\').Append(c);
			}
			else if (c < ' ' || c == '\u007F')
			{
				builder.Append('\\').Append(((int)c).ToString("x", Globalization.CultureInfo.InvariantCulture)).Append(' ');
			}
			else
			{
				builder.Append(c);
			}
		}

		builder.Append('"');
	}

	private static void AppendIdent(StringBuilder builder, string value, bool allowLeadingDigit = false)
	{
		for (int i = 0; i < value.Length; i++)
		{
			char c = value[i];
			bool plain = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_' || c == '-' || c >= 0x80
				|| (c >= '0' && c <= '9' && (i > 0 || allowLeadingDigit) && !(i == 1 && value[0] == '-' && !allowLeadingDigit));
			if (plain)
			{
				builder.Append(c);
			}
			else if (c < ' ' || c == '\u007F' || (c >= '0' && c <= '9'))
			{
				builder.Append('\\').Append(((int)c).ToString("x", Globalization.CultureInfo.InvariantCulture)).Append(' ');
			}
			else
			{
				builder.Append('\\').Append(c);
			}
		}
	}

	private void ParseRuleList(int start, int end, bool topLevel)
	{
		int i = start;
		while (i < end)
		{
			CssToken token = this.tokens[i];
			switch (token.Type)
			{
				case CssTokenType.Whitespace:
					i++;
					break;
				case CssTokenType.Cdo:
				case CssTokenType.Cdc:
					if (topLevel)
					{
						i++;
					}
					else
					{
						i = this.ConsumeQualifiedRule(i, end);
					}

					break;
				case CssTokenType.AtKeyword:
					i = this.ConsumeAtRule(i, end);
					break;
				default:
					i = this.ConsumeQualifiedRule(i, end);
					break;
			}
		}
	}

	private int ConsumeAtRule(int start, int end)
	{
		string name = this.tokens[start].Value;
		int preludeStart = start + 1;
		int i = preludeStart;
		int preludeEnd = end;
		int blockStart = -1, blockEnd = -1;
		while (i < end)
		{
			CssTokenType type = this.tokens[i].Type;
			if (type == CssTokenType.Semicolon)
			{
				preludeEnd = i;
				i++;
				break;
			}

			if (type == CssTokenType.LeftBrace)
			{
				preludeEnd = i;
				blockStart = i + 1;
				i = SkipComponentValue(this.tokens, i, end, out blockEnd);
				break;
			}

			i = SkipComponentValue(this.tokens, i, end);
		}

		if (string.Equals(name, "charset", StringComparison.OrdinalIgnoreCase))
		{
			return i;
		}

		if (string.Equals(name, "import", StringComparison.OrdinalIgnoreCase))
		{
			if (this.importsAllowed && blockStart < 0)
			{
				int p = SkipWhitespace(this.tokens, preludeStart, preludeEnd);
				if (p < preludeEnd && GetUrl(this.tokens, p, preludeEnd, allowString: true, out int next) is { } url)
				{
					int mediaStart = SkipWhitespace(this.tokens, next, preludeEnd);
					int mediaEnd = TrimEnd(this.tokens, mediaStart, preludeEnd);
					this.sheet.Imports.Add(new CssImport(url, Serialize(this.tokens, mediaStart, mediaEnd)));
				}
			}

			return i;
		}

		this.importsAllowed = false;
		if (blockStart < 0)
		{
			return i;
		}

		if (string.Equals(name, "media", StringComparison.OrdinalIgnoreCase))
		{
			if (CssMedia.Matches(this.tokens, preludeStart, preludeEnd))
			{
				this.ParseRuleList(blockStart, blockEnd, topLevel: false);
			}
		}
		else if (string.Equals(name, "font-face", StringComparison.OrdinalIgnoreCase))
		{
			this.sheet.FontFaces.Add(ParseDeclarations(this.tokens, blockStart, blockEnd));
		}

		return i;
	}

	private int ConsumeQualifiedRule(int start, int end)
	{
		this.importsAllowed = false;
		int i = start;
		while (i < end)
		{
			if (this.tokens[i].Type == CssTokenType.LeftBrace)
			{
				int after = SkipComponentValue(this.tokens, i, end, out int blockEnd);
				CssSelectorList? selectors = CssSelectorParser.Parse(this.tokens, start, i);
				if (selectors != null)
				{
					this.sheet.Rules.Add(new CssStyleRule(selectors, ParseDeclarations(this.tokens, i + 1, blockEnd)));
				}

				return after;
			}

			i = SkipComponentValue(this.tokens, i, end);
		}

		// EOF before the block: the rule is dropped.
		return end;
	}
}
