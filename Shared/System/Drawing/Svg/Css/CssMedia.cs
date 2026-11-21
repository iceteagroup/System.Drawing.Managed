// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Css;

/// <summary>
/// Evaluates media query lists (<c>@media</c>, <c>@import</c>, <c>&lt;style media&gt;</c>, <c>xml-stylesheet media</c>)
/// for a static screen rendering.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>An empty list matches. A list matches when any of its comma-separated queries matches.</item>
/// <item>Media types <c>all</c> and <c>screen</c> match; every other type (<c>print</c>, <c>speech</c>, …) does not.</item>
/// <item>Media features (<c>(min-width: 100px)</c>, …) are not evaluated and count as matching.</item>
/// <item><c>not</c> negates a query; <c>only</c> is ignored. A query that cannot be parsed does not match.</item>
/// </list>
/// </remarks>
internal static class CssMedia
{
	/// <summary>Evaluates a media query list given as text.</summary>
	/// <param name="media">The media query list; null or empty matches.</param>
	/// <returns>True when the list matches.</returns>
	public static bool Matches(string? media)
	{
		if (string.IsNullOrWhiteSpace(media))
		{
			return true;
		}

		List<CssToken> tokens = CssTokenizer.Tokenize(media!);
		return Matches(tokens, 0, tokens.Count - 1);
	}

	/// <summary>Evaluates the media query list in the token range [start, end).</summary>
	public static bool Matches(List<CssToken> tokens, int start, int end)
	{
		start = CssParser.SkipWhitespace(tokens, start, end);
		if (start >= end)
		{
			return true;
		}

		int queryStart = start;
		int i = start;
		while (i <= end)
		{
			if (i == end || tokens[i].Type == CssTokenType.Comma)
			{
				if (MatchesQuery(tokens, queryStart, i))
				{
					return true;
				}

				queryStart = i + 1;
				i++;
				continue;
			}

			i = CssParser.SkipComponentValue(tokens, i, end);
		}

		return false;
	}

	private static bool MatchesQuery(List<CssToken> tokens, int start, int end)
	{
		int i = CssParser.SkipWhitespace(tokens, start, end);
		if (i >= end)
		{
			// An empty query in a list ("screen, , print") is invalid.
			return false;
		}

		bool negate = false;
		if (tokens[i].IsIdent("not"))
		{
			negate = true;
			i = CssParser.SkipWhitespace(tokens, i + 1, end);
		}
		else if (tokens[i].IsIdent("only"))
		{
			i = CssParser.SkipWhitespace(tokens, i + 1, end);
		}

		if (i >= end)
		{
			return false;
		}

		bool result;
		CssToken first = tokens[i];
		if (first.Type == CssTokenType.LeftParen)
		{
			// A media condition without a type: features are assumed to match.
			if (!IsCondition(tokens, i, end))
			{
				return false;
			}

			result = true;
		}
		else if (first.Type == CssTokenType.Ident)
		{
			result = first.IsIdent("all") || first.IsIdent("screen");
			i = CssParser.SkipWhitespace(tokens, i + 1, end);
			if (i < end)
			{
				if (!tokens[i].IsIdent("and"))
				{
					return false;
				}

				if (!IsCondition(tokens, CssParser.SkipWhitespace(tokens, i + 1, end), end))
				{
					return false;
				}
			}
		}
		else
		{
			return false;
		}

		return negate ? !result : result;
	}

	/// <summary>Checks the shape of a media condition: parenthesized blocks joined by and/or/not.</summary>
	private static bool IsCondition(List<CssToken> tokens, int i, int end)
	{
		bool expectBlock = true;
		bool any = false;
		while (i < end)
		{
			CssToken token = tokens[i];
			if (token.Type == CssTokenType.Whitespace)
			{
				i++;
				continue;
			}

			if (expectBlock)
			{
				if (token.IsIdent("not"))
				{
					i++;
					continue;
				}

				if (token.Type != CssTokenType.LeftParen && token.Type != CssTokenType.Function)
				{
					return false;
				}

				i = CssParser.SkipComponentValue(tokens, i, end);
				expectBlock = false;
				any = true;
			}
			else
			{
				if (!token.IsIdent("and") && !token.IsIdent("or"))
				{
					return false;
				}

				i++;
				expectBlock = true;
			}
		}

		return any && !expectBlock;
	}
}
