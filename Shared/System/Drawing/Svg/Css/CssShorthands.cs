// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Css;

/// <summary>
/// Expands the shorthands the renderer understands (<c>font</c>, <c>marker</c>) into longhands, and keeps only the
/// properties of <see cref="SvgProperties"/>.
/// </summary>
internal static class CssShorthands
{
	private static readonly HashSet<string> CssWideKeywords = new(StringComparer.OrdinalIgnoreCase) { "inherit", "initial", "unset" };

	private static readonly HashSet<string> FontSizeKeywords = new(StringComparer.OrdinalIgnoreCase)
	{
		"xx-small", "x-small", "small", "medium", "large", "x-large", "xx-large", "xxx-large", "larger", "smaller",
	};

	private static readonly HashSet<string> FontStretchKeywords = new(StringComparer.OrdinalIgnoreCase)
	{
		"ultra-condensed", "extra-condensed", "condensed", "semi-condensed", "semi-expanded", "expanded", "extra-expanded", "ultra-expanded",
	};

	private static readonly HashSet<string> SystemFonts = new(StringComparer.OrdinalIgnoreCase)
	{
		"caption", "icon", "menu", "message-box", "small-caption", "status-bar",
	};

	/// <summary>
	/// Appends the longhand declarations for <paramref name="declaration"/> to <paramref name="output"/>:
	/// the declaration itself when it is a known property, its expansion when it is a shorthand, nothing otherwise
	/// (unknown property or invalid shorthand value).
	/// </summary>
	public static void Expand(CssDeclaration declaration, List<CssDeclaration> output)
	{
		switch (declaration.Name)
		{
			case "marker":
				foreach (string name in new[] { "marker-start", "marker-mid", "marker-end" })
				{
					output.Add(new CssDeclaration(name, declaration.Value, declaration.Important));
				}

				return;
			case "font":
				ExpandFont(declaration, output);
				return;
			default:
				if (SvgProperties.Get(declaration.Name) != null)
				{
					output.Add(declaration);
				}

				return;
		}
	}

	/// <summary>Expands and filters a whole declaration list.</summary>
	public static CssDeclaration[] ExpandAll(IReadOnlyList<CssDeclaration> declarations)
	{
		var output = new List<CssDeclaration>(declarations.Count);
		foreach (CssDeclaration declaration in declarations)
		{
			Expand(declaration, output);
		}

		return output.ToArray();
	}

	/// <summary>
	/// CSS Fonts 3 §3.7: <c>[ &lt;font-style&gt; || &lt;font-variant-css21&gt; || &lt;font-weight&gt; || &lt;font-stretch&gt; ]?
	/// &lt;font-size&gt; [ / &lt;line-height&gt; ]? &lt;font-family&gt;</c>. Unspecified sub-properties are reset to their initial values.
	/// </summary>
	private static void ExpandFont(CssDeclaration declaration, List<CssDeclaration> output)
	{
		string value = declaration.Value;
		bool important = declaration.Important;
		if (CssWideKeywords.Contains(value))
		{
			Emit(value, value, value, value, value, value, value);
			return;
		}

		List<CssToken> tokens = CssTokenizer.Tokenize(value);
		int end = tokens.Count - 1;
		string? style = null, variant = null, weight = null, stretch = null, size = null;
		int normals = 0;
		int i = CssParser.SkipWhitespace(tokens, 0, end);
		if (i < end && i + 1 == CssParser.TrimEnd(tokens, i, end) && tokens[i].Type == CssTokenType.Ident && SystemFonts.Contains(tokens[i].Value))
		{
			// System fonts are not available to a static renderer; the declaration is ignored.
			return;
		}

		while (i < end && size == null)
		{
			CssToken token = tokens[i];
			int next = CssParser.SkipWhitespace(tokens, i + 1, end);
			if (token.Type == CssTokenType.Ident)
			{
				string word = token.Value.ToLowerInvariant();
				if (word == "normal")
				{
					normals++;
				}
				else if (style == null && (word == "italic" || word == "oblique"))
				{
					style = word;
				}
				else if (variant == null && word == "small-caps")
				{
					variant = word;
				}
				else if (weight == null && (word == "bold" || word == "bolder" || word == "lighter"))
				{
					weight = word;
				}
				else if (stretch == null && FontStretchKeywords.Contains(word))
				{
					stretch = word;
				}
				else if (FontSizeKeywords.Contains(word))
				{
					size = word;
				}
				else
				{
					// The family started without a size: invalid.
					return;
				}
			}
			else if (token.Type == CssTokenType.Number && weight == null && token.Number >= 1 && token.Number <= 1000 && next < end && IsSizeToken(tokens[next]))
			{
				weight = token.NumberText;
			}
			else if (token.Type == CssTokenType.Dimension || token.Type == CssTokenType.Percentage || token.Type == CssTokenType.Number)
			{
				size = CssParser.Serialize(tokens, i, i + 1);
			}
			else
			{
				return;
			}

			i = next;
		}

		if (size == null || normals + Count(style, variant, weight, stretch) > 4)
		{
			return;
		}

		if (i < end && tokens[i].IsDelim('/'))
		{
			// The line-height is not used by SVG.
			i = CssParser.SkipWhitespace(tokens, i + 1, end);
			if (i >= end)
			{
				return;
			}

			i = CssParser.SkipWhitespace(tokens, i + 1, end);
		}

		int familyEnd = CssParser.TrimEnd(tokens, i, end);
		if (familyEnd <= i)
		{
			return;
		}

		string family = CssParser.Serialize(tokens, i, familyEnd);
		Emit(style ?? "normal", variant ?? "normal", weight ?? "normal", stretch ?? "normal", size, family, "none");

		void Emit(string fontStyle, string fontVariant, string fontWeight, string fontStretch, string fontSize, string fontFamily, string sizeAdjust)
		{
			output.Add(new CssDeclaration("font-style", fontStyle, important));
			output.Add(new CssDeclaration("font-variant", fontVariant, important));
			output.Add(new CssDeclaration("font-weight", fontWeight, important));
			output.Add(new CssDeclaration("font-stretch", fontStretch, important));
			output.Add(new CssDeclaration("font-size", fontSize, important));
			output.Add(new CssDeclaration("font-family", fontFamily, important));
			output.Add(new CssDeclaration("font-size-adjust", sizeAdjust, important));
		}

		static int Count(params string?[] values)
		{
			int count = 0;
			foreach (string? v in values)
			{
				if (v != null)
				{
					count++;
				}
			}

			return count;
		}

		static bool IsSizeToken(CssToken token)
			=> token.Type == CssTokenType.Dimension || token.Type == CssTokenType.Percentage || token.Type == CssTokenType.Number
				|| (token.Type == CssTokenType.Ident && FontSizeKeywords.Contains(token.Value));
	}
}
