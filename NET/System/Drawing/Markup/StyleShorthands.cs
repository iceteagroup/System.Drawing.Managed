// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Css;
using System.Drawing.Svg.Styling;

namespace System.Drawing.Markup;

/// <summary>Expands the shorthand properties of HTML documents.</summary>
internal static class StyleShorthands
{
	private static readonly string[] SideNames = ["top", "right", "bottom", "left"];

	/// <summary>Expands the declarations of a rule.</summary>
	/// <param name="declarations">The declarations.</param>
	/// <returns>The longhands, in order.</returns>
	public static StyleBlock Expand(IReadOnlyList<CssDeclaration> declarations)
	{
		var normal = new List<CssDeclaration>(declarations.Count);
		var important = new List<CssDeclaration>();
		foreach (CssDeclaration declaration in declarations)
		{
			Expand(declaration, declaration.Important ? important : normal);
		}

		return new StyleBlock(normal.ToArray(), important.ToArray());
	}

	/// <summary>Splits a value at the white space that is not in parentheses or quotes.</summary>
	/// <param name="value">The value.</param>
	/// <param name="separator">Another character to split at, or a space.</param>
	/// <returns>The parts.</returns>
	public static List<string> Split(string value, char separator = ' ')
	{
		var parts = new List<string>();
		int depth = 0, start = 0;
		char quote = '\0';
		for (int i = 0; i <= value.Length; i++)
		{
			char c = i < value.Length ? value[i] : ' ';
			if (i < value.Length && (quote != '\0' || c is '"' or '\''))
			{
				quote = quote == '\0' ? c : quote == c ? '\0' : quote;
				continue;
			}

			depth += c == '(' ? 1 : c == ')' ? -1 : 0;
			bool isSeparator = separator == ' ' ? char.IsWhiteSpace(c) : c == separator;
			if (i == value.Length || (depth <= 0 && isSeparator))
			{
				string part = value.Substring(start, i - start).Trim();
				if (part.Length > 0)
				{
					parts.Add(part);
				}

				start = i + 1;
			}
		}

		return parts;
	}

	private static void Expand(CssDeclaration declaration, List<CssDeclaration> output)
	{
		string name = declaration.Name;
		string value = declaration.Value;
		switch (name)
		{
			case "margin" or "padding":
				ExpandSides(value, output, name + "-", string.Empty);
				break;
			case "border-width" or "border-style" or "border-color":
				ExpandSides(value, output, "border-", name.Substring("border".Length));
				break;
			case "border":
				foreach (string side in SideNames)
				{
					ExpandBorder("border-" + side, value, output);
				}

				break;
			case "border-top" or "border-right" or "border-bottom" or "border-left" or "border-inline-start" or "border-inline-end":
				ExpandBorder(name, value, output);
				break;
			case "margin-inline" or "padding-inline":
				ExpandPair(value, output, name + "-start", name + "-end");
				break;
			case "margin-block" or "padding-block":
				string prefix = name.Substring(0, name.Length - "block".Length);
				ExpandPair(value, output, prefix + "top", prefix + "bottom");
				break;
			case "background":
				// Only the color: images are not supported.
				string color = "transparent";
				foreach (string part in Split(value))
				{
					color = SvgValueParser.TryParseColor(part, out _) || IsKeyword(part, "currentcolor") || IsCssWide(part) || part.StartsWith("-sdm-", StringComparison.Ordinal) ? part : color;
				}

				output.Add(new CssDeclaration("background-color", color, false));
				break;
			case "text-decoration":
				output.Add(new CssDeclaration("text-decoration-line", value, false));
				break;
			case "list-style":
				foreach (string part in Split(value))
				{
					if (!IsKeyword(part, "inside") && !IsKeyword(part, "outside") && part.IndexOf('(') < 0)
					{
						output.Add(new CssDeclaration("list-style-type", part, false));
					}
				}

				break;
			case "font":
				ExpandFont(declaration, output);
				break;
			case "gap":
				ExpandPair(value, output, "row-gap", "column-gap");
				break;
			case "overflow":
				ExpandPair(value, output, "overflow-x", "overflow-y");
				break;
			case "flex-flow":
				ExpandFlexFlow(value, output);
				break;
			case "flex":
				ExpandFlex(value, output);
				break;
			default:
				output.Add(declaration);
				break;
		}
	}

	/// <summary>Returns whether a value is a keyword, in any case.</summary>
	/// <param name="value">The value.</param>
	/// <param name="keyword">The keyword.</param>
	/// <returns>True when it is.</returns>
	public static bool IsKeyword(string value, string keyword) => string.Equals(value, keyword, StringComparison.OrdinalIgnoreCase);

	private static bool IsCssWide(string value) => IsKeyword(value, "inherit") || IsKeyword(value, "initial") || IsKeyword(value, "unset");

	// One to four values: top, right, bottom, left.
	private static void ExpandSides(string value, List<CssDeclaration> output, string prefix, string suffix)
	{
		List<string> parts = Split(value);
		if (parts.Count is 0 or > 4)
		{
			return;
		}

		for (int i = 0; i < 4; i++)
		{
			string part = parts[i < parts.Count ? i : i == 3 && parts.Count > 1 ? 1 : 0];
			output.Add(new CssDeclaration(prefix + SideNames[i] + suffix, part, false));
		}
	}

	private static void ExpandPair(string value, List<CssDeclaration> output, string first, string second)
	{
		List<string> parts = Split(value);
		if (parts.Count is 1 or 2)
		{
			output.Add(new CssDeclaration(first, parts[0], false));
			output.Add(new CssDeclaration(second, parts[parts.Count - 1], false));
		}
	}

	private static void ExpandBorder(string name, string value, List<CssDeclaration> output)
	{
		string width = "medium", style = "none", color = "currentcolor";
		foreach (string part in Split(value))
		{
			if (IsCssWide(part))
			{
				width = style = color = part;
			}
			else if (part[0] is (>= '0' and <= '9') or '.' || IsKeyword(part, "thin") || IsKeyword(part, "medium") || IsKeyword(part, "thick"))
			{
				width = part;
			}
			else if (IsBorderStyle(part))
			{
				style = part;
			}
			else
			{
				color = part;
			}
		}

		output.Add(new CssDeclaration(name + "-width", width, false));
		output.Add(new CssDeclaration(name + "-style", style, false));
		output.Add(new CssDeclaration(name + "-color", color, false));
	}

	private static void ExpandFlexFlow(string value, List<CssDeclaration> output)
	{
		string direction = "row", wrap = "nowrap";
		foreach (string part in Split(value))
		{
			if (IsCssWide(part))
			{
				direction = wrap = part;
			}
			else if (part.EndsWith("wrap", StringComparison.OrdinalIgnoreCase) || IsKeyword(part, "wrap-reverse"))
			{
				wrap = part;
			}
			else
			{
				direction = part;
			}
		}

		output.Add(new CssDeclaration("flex-direction", direction, false));
		output.Add(new CssDeclaration("flex-wrap", wrap, false));
	}

	// The factors to grow and to shrink, and the size before that: those not given are not the initial values.
	private static void ExpandFlex(string value, List<CssDeclaration> output)
	{
		List<string> parts = Split(value);
		string? grow = null, shrink = null, basis = null;
		if (parts.Count == 1 && IsCssWide(parts[0]))
		{
			grow = shrink = basis = parts[0];
		}
		else if (parts.Count == 1 && IsKeyword(parts[0], "none"))
		{
			(grow, shrink, basis) = ("0", "0", "auto");
		}
		else if (parts.Count is > 0 and <= 3)
		{
			foreach (string part in parts)
			{
				bool isNumber = SvgValueParser.TryParseNumber(part, out _);
				if (isNumber && grow is null)
				{
					grow = part;
				}
				else if (isNumber && shrink is null)
				{
					shrink = part;
				}
				else if (basis is null)
				{
					basis = part;
				}
				else
				{
					return;
				}
			}
		}
		else
		{
			return;
		}

		output.Add(new CssDeclaration("flex-grow", grow ?? "1", false));
		output.Add(new CssDeclaration("flex-shrink", shrink ?? "1", false));
		output.Add(new CssDeclaration("flex-basis", basis ?? "0%", false));
	}

	private static bool IsBorderStyle(string value) => value.ToLowerInvariant() is "none" or "hidden" or "solid" or "dashed" or "dotted"
		or "double" or "groove" or "ridge" or "inset" or "outset";

	private static void ExpandFont(CssDeclaration declaration, List<CssDeclaration> output)
	{
		int count = output.Count;
		CssShorthands.Expand(declaration, output);
		if (output.Count == count)
		{
			return;
		}

		// The line height, which SVG does not have, follows the size after a slash.
		string height = "normal";
		int slash = declaration.Value.IndexOf('/');
		if (slash >= 0 && Split(declaration.Value.Substring(slash + 1)) is { Count: > 0 } rest)
		{
			height = rest[0];
		}

		output.Add(new CssDeclaration("line-height", height, false));
	}
}
