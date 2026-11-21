// Copyright (c) Ice Tea Group LLC.

using System.Globalization;

namespace System.Drawing.Svg.Css;

/// <summary>
/// Parses selectors (Selectors Level 3, plus the Level 4 :is(), :where(), :not(list) and :nth-child(An+B of S))
/// from a token range. An invalid selector list returns null, so that the whole rule is dropped, as the spec
/// requires. :is() and :where() take a forgiving list (invalid items are ignored).
/// </summary>
internal sealed class CssSelectorParser
{
	private static readonly HashSet<string> NeverMatchingPseudoClasses = new(StringComparer.OrdinalIgnoreCase)
	{
		"hover", "active", "focus", "focus-within", "focus-visible", "visited", "target", "target-within",
		"checked", "indeterminate", "enabled", "disabled", "default", "valid", "invalid", "in-range",
		"out-of-range", "required", "optional", "read-only", "read-write", "placeholder-shown", "current",
		"past", "future", "playing", "paused", "fullscreen", "autofill", "user-valid", "user-invalid",
		"modal", "popover-open", "local-link", "blank", "drop", "picture-in-picture", "seeking", "buffering",
		"stalled", "muted", "volume-locked", "open", "closed",
	};

	private static readonly HashSet<string> LegacyPseudoElements = new(StringComparer.OrdinalIgnoreCase)
	{
		"before", "after", "first-line", "first-letter",
	};

	private static readonly CssToken EndToken = new(CssTokenType.EndOfFile, string.Empty);

	private readonly List<CssToken> tokens;
	private readonly int end;
	private int position;

	private CssSelectorParser(List<CssToken> tokens, int start, int end)
	{
		this.tokens = tokens;
		this.position = start;
		this.end = end;
	}

	/// <summary>Parses a selector list from text; null when invalid.</summary>
	public static CssSelectorList? Parse(string text)
	{
		List<CssToken> tokens = CssTokenizer.Tokenize(text ?? string.Empty);
		return Parse(tokens, 0, tokens.Count - 1);
	}

	/// <summary>Parses the selector list in the token range [start, end); null when invalid.</summary>
	public static CssSelectorList? Parse(List<CssToken> tokens, int start, int end)
	{
		var selectors = new List<CssComplexSelector>();
		foreach ((int itemStart, int itemEnd) in SplitList(tokens, start, end))
		{
			CssComplexSelector? selector = new CssSelectorParser(tokens, itemStart, itemEnd).ParseComplex();
			if (selector == null)
			{
				return null;
			}

			selectors.Add(selector);
		}

		return selectors.Count == 0 ? null : new CssSelectorList(selectors.ToArray());
	}

	/// <summary>Parses a forgiving selector list: invalid items are dropped; the result may be empty.</summary>
	private static CssSelectorList ParseForgiving(List<CssToken> tokens, int start, int end)
	{
		var selectors = new List<CssComplexSelector>();
		foreach ((int itemStart, int itemEnd) in SplitList(tokens, start, end))
		{
			if (new CssSelectorParser(tokens, itemStart, itemEnd).ParseComplex() is { } selector)
			{
				selectors.Add(selector);
			}
		}

		return new CssSelectorList(selectors.ToArray());
	}

	/// <summary>Splits [start, end) at top-level commas.</summary>
	private static List<(int Start, int End)> SplitList(List<CssToken> tokens, int start, int end)
	{
		var items = new List<(int, int)>();
		int itemStart = start;
		int i = start;
		while (i < end)
		{
			if (tokens[i].Type == CssTokenType.Comma)
			{
				items.Add((itemStart, i));
				itemStart = ++i;
				continue;
			}

			i = CssParser.SkipComponentValue(tokens, i, end);
		}

		items.Add((itemStart, end));
		return items;
	}

	/// <summary>
	/// Parses An+B (CSS Syntax 3, §6) from [start, end). Returns false when invalid.
	/// </summary>
	internal static bool TryParseAnPlusB(List<CssToken> tokens, int start, int end, out int a, out int b)
	{
		a = 0;
		b = 0;

		// Rebuild the text without whitespace and parse it; whitespace is only allowed around the sign of B.
		var text = new global::System.Text.StringBuilder();
		for (int i = start; i < end; i++)
		{
			CssToken token = tokens[i];
			switch (token.Type)
			{
				case CssTokenType.Whitespace:
					break;
				case CssTokenType.Ident:
					text.Append(token.Value);
					break;
				case CssTokenType.Number:
					text.Append(token.NumberText);
					break;
				case CssTokenType.Dimension:
					text.Append(token.NumberText).Append(token.Value);
					break;
				case CssTokenType.Delim when token.Value == "+" || token.Value == "-":
					text.Append(token.Value);
					break;
				default:
					return false;
			}
		}

		string s = text.ToString().ToLowerInvariant();
		if (s == "odd")
		{
			a = 2;
			b = 1;
			return true;
		}

		if (s == "even")
		{
			a = 2;
			return true;
		}

		int n = s.IndexOf('n');
		if (n < 0)
		{
			return TryParseInteger(s, requireSign: false, out b);
		}

		string aText = s.Substring(0, n);
		string bText = s.Substring(n + 1);
		if (aText.Length == 0 || aText == "+")
		{
			a = 1;
		}
		else if (aText == "-")
		{
			a = -1;
		}
		else if (!TryParseInteger(aText, requireSign: false, out a))
		{
			return false;
		}

		return bText.Length == 0 || TryParseInteger(bText, requireSign: true, out b);

		static bool TryParseInteger(string value, bool requireSign, out int result)
		{
			result = 0;
			if (value.Length == 0 || (requireSign && value[0] != '+' && value[0] != '-'))
			{
				return false;
			}

			int digits = value[0] == '+' || value[0] == '-' ? 1 : 0;
			if (digits == value.Length)
			{
				return false;
			}

			for (int i = digits; i < value.Length; i++)
			{
				if (value[i] < '0' || value[i] > '9')
				{
					return false;
				}
			}

			if (!long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long parsed))
			{
				parsed = value[0] == '-' ? int.MinValue : int.MaxValue;
			}

			result = (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, parsed));
			return true;
		}
	}

	private CssToken Current => this.position < this.end ? this.tokens[this.position] : EndToken;

	private bool AtEnd => this.position >= this.end;

	private CssToken PeekAt(int offset) => this.position + offset < this.end ? this.tokens[this.position + offset] : EndToken;

	private bool SkipWhitespace()
	{
		bool any = false;
		while (!this.AtEnd && this.tokens[this.position].Type == CssTokenType.Whitespace)
		{
			this.position++;
			any = true;
		}

		return any;
	}

	private CssComplexSelector? ParseComplex()
	{
		var compounds = new List<CssCompoundSelector>();
		var combinators = new List<CssCombinator>();
		this.SkipWhitespace();
		if (this.AtEnd)
		{
			return null;
		}

		while (true)
		{
			CssCompoundSelector? compound = this.ParseCompound();
			if (compound == null)
			{
				return null;
			}

			compounds.Add(compound);
			bool whitespace = this.SkipWhitespace();
			if (this.AtEnd)
			{
				break;
			}

			CssToken token = this.Current;
			CssCombinator combinator;
			if (token.IsDelim('>'))
			{
				combinator = CssCombinator.Child;
			}
			else if (token.IsDelim('+'))
			{
				combinator = CssCombinator.NextSibling;
			}
			else if (token.IsDelim('~'))
			{
				combinator = CssCombinator.SubsequentSibling;
			}
			else if (whitespace)
			{
				combinators.Add(CssCombinator.Descendant);
				continue;
			}
			else
			{
				return null;
			}

			this.position++;
			this.SkipWhitespace();
			if (this.AtEnd)
			{
				return null;
			}

			combinators.Add(combinator);
		}

		compounds.Reverse();
		combinators.Reverse();
		return new CssComplexSelector(compounds.ToArray(), combinators.ToArray());
	}

	private CssCompoundSelector? ParseCompound()
	{
		string? typeName = null;
		bool any = false;
		bool never = false;
		int pseudoElements = 0;
		var conditions = new List<CssSimpleSelector>();

		// Type or universal selector, with an optional namespace prefix that is ignored.
		CssToken token = this.Current;
		if (token.Type == CssTokenType.Ident || token.IsDelim('*') || token.IsDelim('|'))
		{
			CssToken name;
			if (token.IsDelim('|'))
			{
				name = this.PeekAt(1);
				if (name.Type != CssTokenType.Ident && !name.IsDelim('*'))
				{
					return null;
				}

				this.position += 2;
			}
			else if (this.PeekAt(1).IsDelim('|') && (this.PeekAt(2).Type == CssTokenType.Ident || this.PeekAt(2).IsDelim('*')))
			{
				name = this.PeekAt(2);
				this.position += 3;
			}
			else
			{
				name = token;
				this.position++;
			}

			typeName = name.Type == CssTokenType.Ident ? name.Value : null;
			any = true;
		}

		while (!this.AtEnd)
		{
			token = this.Current;
			if (token.Type == CssTokenType.Hash)
			{
				if (!token.Flag)
				{
					return null;
				}

				conditions.Add(new CssIdSelector(token.Value));
				this.position++;
			}
			else if (token.IsDelim('.'))
			{
				CssToken name = this.PeekAt(1);
				if (name.Type != CssTokenType.Ident)
				{
					return null;
				}

				conditions.Add(new CssClassSelector(name.Value));
				this.position += 2;
			}
			else if (token.Type == CssTokenType.LeftBracket)
			{
				int close = CssParser.SkipComponentValue(this.tokens, this.position, this.end, out int contentEnd);
				if (contentEnd >= this.end)
				{
					return null;
				}

				CssAttributeSelector? attribute = ParseAttribute(this.tokens, this.position + 1, contentEnd);
				if (attribute == null)
				{
					return null;
				}

				conditions.Add(attribute);
				this.position = close;
			}
			else if (token.Type == CssTokenType.Colon)
			{
				CssToken next = this.PeekAt(1);
				if (next.Type == CssTokenType.Colon)
				{
					// A pseudo-element: valid, but never matches an element.
					CssToken name = this.PeekAt(2);
					if (name.Type == CssTokenType.Ident)
					{
						this.position += 3;
					}
					else if (name.Type == CssTokenType.Function)
					{
						this.position = CssParser.SkipComponentValue(this.tokens, this.position + 2, this.end);
					}
					else
					{
						return null;
					}

					never = true;
					pseudoElements++;
				}
				else if (next.Type == CssTokenType.Ident)
				{
					this.position += 2;
					if (LegacyPseudoElements.Contains(next.Value))
					{
						never = true;
						pseudoElements++;
						continue;
					}

					CssSimpleSelector? pseudo = ParsePseudoClass(next.Value);
					if (pseudo == null)
					{
						return null;
					}

					conditions.Add(pseudo);
				}
				else if (next.Type == CssTokenType.Function)
				{
					int functionStart = this.position + 1;
					int close = CssParser.SkipComponentValue(this.tokens, functionStart, this.end, out int contentEnd);
					if (contentEnd >= this.end)
					{
						return null;
					}

					CssSimpleSelector? pseudo = this.ParseFunctionalPseudoClass(next.Value, functionStart + 1, contentEnd);
					if (pseudo == null)
					{
						return null;
					}

					conditions.Add(pseudo);
					this.position = close;
				}
				else
				{
					return null;
				}
			}
			else
			{
				break;
			}

			any = true;
		}

		if (!any)
		{
			return null;
		}

		return new CssCompoundSelector(typeName, conditions.ToArray(), never, pseudoElements);
	}

	private static CssSimpleSelector? ParsePseudoClass(string name)
	{
		switch (name.ToLowerInvariant())
		{
			case "root":
			case "scope":
				return new CssPseudoClassSelector(CssPseudoClass.Root);
			case "empty":
				return new CssPseudoClassSelector(CssPseudoClass.Empty);
			case "first-child":
				return new CssPseudoClassSelector(CssPseudoClass.FirstChild);
			case "last-child":
				return new CssPseudoClassSelector(CssPseudoClass.LastChild);
			case "only-child":
				return new CssPseudoClassSelector(CssPseudoClass.OnlyChild);
			case "first-of-type":
				return new CssPseudoClassSelector(CssPseudoClass.FirstOfType);
			case "last-of-type":
				return new CssPseudoClassSelector(CssPseudoClass.LastOfType);
			case "only-of-type":
				return new CssPseudoClassSelector(CssPseudoClass.OnlyOfType);
			case "link":
			case "any-link":
				return new CssPseudoClassSelector(CssPseudoClass.Link);
			default:
				return NeverMatchingPseudoClasses.Contains(name) ? new CssPseudoClassSelector(CssPseudoClass.Never) : null;
		}
	}

	private static CssAttributeSelector? ParseAttribute(List<CssToken> tokens, int start, int end)
	{
		int i = CssParser.SkipWhitespace(tokens, start, end);
		if (i >= end)
		{
			return null;
		}

		// [name], [ns|name], [*|name], [|name]
		bool anyNamespace = false;
		string name;
		CssToken first = tokens[i];
		CssToken At(int k) => k < end ? tokens[k] : EndToken;
		if (first.IsDelim('|') && At(i + 1).Type == CssTokenType.Ident)
		{
			name = At(i + 1).Value;
			i += 2;
		}
		else if ((first.Type == CssTokenType.Ident || first.IsDelim('*')) && At(i + 1).IsDelim('|') && At(i + 2).Type == CssTokenType.Ident)
		{
			anyNamespace = true;
			name = At(i + 2).Value;
			i += 3;
		}
		else if (first.Type == CssTokenType.Ident)
		{
			name = first.Value;
			i++;
		}
		else
		{
			return null;
		}

		i = CssParser.SkipWhitespace(tokens, i, end);
		if (i >= end)
		{
			return new CssAttributeSelector(name, anyNamespace, CssAttributeOperator.Exists, string.Empty, false);
		}

		CssAttributeOperator op;
		CssToken token = tokens[i];
		if (token.IsDelim('='))
		{
			op = CssAttributeOperator.Equals;
			i++;
		}
		else if (token.Type == CssTokenType.Delim && At(i + 1).IsDelim('='))
		{
			switch (token.Value)
			{
				case "~":
					op = CssAttributeOperator.Includes;
					break;
				case "|":
					op = CssAttributeOperator.DashMatch;
					break;
				case "^":
					op = CssAttributeOperator.Prefix;
					break;
				case "$":
					op = CssAttributeOperator.Suffix;
					break;
				case "*":
					op = CssAttributeOperator.Substring;
					break;
				default:
					return null;
			}

			i += 2;
		}
		else
		{
			return null;
		}

		i = CssParser.SkipWhitespace(tokens, i, end);
		if (i >= end || (tokens[i].Type != CssTokenType.Ident && tokens[i].Type != CssTokenType.String))
		{
			return null;
		}

		string value = tokens[i].Value;
		i = CssParser.SkipWhitespace(tokens, i + 1, end);
		bool ignoreCase = false;
		if (i < end)
		{
			if (tokens[i].IsIdent("i"))
			{
				ignoreCase = true;
			}
			else if (!tokens[i].IsIdent("s"))
			{
				return null;
			}

			i = CssParser.SkipWhitespace(tokens, i + 1, end);
		}

		return i == end ? new CssAttributeSelector(name, anyNamespace, op, value, ignoreCase) : null;
	}

	private CssSimpleSelector? ParseFunctionalPseudoClass(string name, int start, int end)
	{
		switch (name.ToLowerInvariant())
		{
			case "not":
				CssSelectorList? negated = Parse(this.tokens, start, end);
				return negated == null ? null : new CssLogicalSelector(negated, negate: true, zeroSpecificity: false);
			case "is":
			case "matches":
			case "any":
			case "-webkit-any":
				return new CssLogicalSelector(ParseForgiving(this.tokens, start, end), negate: false, zeroSpecificity: false);
			case "where":
				return new CssLogicalSelector(ParseForgiving(this.tokens, start, end), negate: false, zeroSpecificity: true);
			case "nth-child":
				return this.ParseNth(CssNthKind.Child, start, end, allowOf: true);
			case "nth-last-child":
				return this.ParseNth(CssNthKind.LastChild, start, end, allowOf: true);
			case "nth-of-type":
				return this.ParseNth(CssNthKind.OfType, start, end, allowOf: false);
			case "nth-last-of-type":
				return this.ParseNth(CssNthKind.LastOfType, start, end, allowOf: false);
			case "lang":
				var ranges = new List<string>();
				foreach ((int itemStart, int itemEnd) in SplitList(this.tokens, start, end))
				{
					int i = CssParser.SkipWhitespace(this.tokens, itemStart, itemEnd);
					int last = CssParser.TrimEnd(this.tokens, i, itemEnd);
					if (last != i + 1 || (this.tokens[i].Type != CssTokenType.Ident && this.tokens[i].Type != CssTokenType.String))
					{
						return null;
					}

					ranges.Add(this.tokens[i].Value);
				}

				return new CssLangSelector(ranges.ToArray());
			default:
				return null;
		}
	}

	private CssNthSelector? ParseNth(CssNthKind kind, int start, int end, bool allowOf)
	{
		int anbEnd = end;
		CssSelectorList? of = null;
		if (allowOf)
		{
			for (int i = start; i < end; i++)
			{
				if (this.tokens[i].IsIdent("of") && i > start && this.tokens[i - 1].Type == CssTokenType.Whitespace)
				{
					anbEnd = i;
					of = Parse(this.tokens, i + 1, end);
					if (of == null)
					{
						return null;
					}

					break;
				}
			}
		}

		return TryParseAnPlusB(this.tokens, start, anbEnd, out int a, out int b) ? new CssNthSelector(kind, a, b, of) : null;
	}
}
