// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Css;
using System.Drawing.Svg.Dom;
using System.Globalization;

namespace System.Drawing.Markup;

/// <summary>The attributes of HTML that set the look of an element (its presentational hints), as declarations.</summary>
internal static class StyleHints
{
	private static readonly string[] FontSizes = ["x-small", "small", "medium", "large", "x-large", "xx-large", "xxx-large"];

	/// <summary>Returns the declarations of the attributes of an element.</summary>
	/// <param name="element">The element.</param>
	/// <param name="rightToLeft">The direction of its parent.</param>
	/// <returns>The declarations, or null when there are none.</returns>
	public static List<CssDeclaration>? Get(SvgElement element, bool rightToLeft)
	{
		List<CssDeclaration>? result = null;
		void Add(string name, string value) => (result ??= new()).Add(new CssDeclaration(name, value, false));

		string name = element.LocalName;
		bool isCell = name is "td" or "th";
		if (isCell)
		{
			AddCell(element, Add);
		}

		if (element.Attributes.Count == 0)
		{
			return result;
		}

		if (element.GetAttribute("dir") is { } direction)
		{
			AddDirection(element, direction.Trim().ToLowerInvariant(), rightToLeft, Add);
		}

		if (element.HasAttribute("hidden"))
		{
			Add("display", "none");
		}

		if (name is "table" or "td" or "th" or "img" or "object" or "hr")
		{
			AddLength(element, "width", "width", Add);
			AddLength(element, "height", "height", Add);
		}

		if (name is "table" or "tr" or "td" or "th" or "thead" or "tbody" or "tfoot" or "body" && element.GetAttribute("bgcolor") is { } back)
		{
			Add("background-color", ToColor(back));
		}

		if (element.GetAttribute("align") is { } align)
		{
			align = align.Trim().ToLowerInvariant();
			if (name is "table" or "hr")
			{
				if (align == "center")
				{
					Add("margin-left", "auto");
					Add("margin-right", "auto");
				}
			}
			else if (name is not "img")
			{
				Add("text-align", align == "middle" ? "center" : align);
			}
		}

		if (element.GetAttribute("valign") is { } vertical && (isCell || name is "tr" or "thead" or "tbody" or "tfoot"))
		{
			Add("vertical-align", vertical);
		}

		switch (name)
		{
			case "body":
				if (element.GetAttribute("text") is { } text)
				{
					Add("color", ToColor(text));
				}

				break;
			case "td" or "th" when element.HasAttribute("nowrap"):
				Add("white-space", "nowrap");
				break;
			case "table":
				if (element.GetAttribute("cellspacing") is { } spacing && TryParse(spacing, out int space))
				{
					Add("border-spacing", ToPixels(space));
				}

				if (GetBorder(element) is > 0 and var border)
				{
					AddBorder(border, Add);
				}

				break;
			case "font":
				AddFont(element, Add);
				break;
			case "ol" or "ul" or "li" when element.GetAttribute("type") is { } type:
				Add("list-style-type", type switch
				{
					"1" => "decimal",
					"a" => "lower-alpha",
					"A" => "upper-alpha",
					"i" => "lower-roman",
					"I" => "upper-roman",
					_ => type,
				});
				break;
		}

		return result;
	}

	/// <summary>Returns the direction of the first letter of an element that has one, or null.</summary>
	/// <param name="node">The element.</param>
	/// <returns>True for right to left.</returns>
	public static bool? GetTextDirection(SvgNode node)
	{
		if (node is SvgTextNode text)
		{
			return TextDirection.Find(text.Text);
		}

		if (node is SvgElement element)
		{
			foreach (SvgNode child in element.Children)
			{
				if (GetTextDirection(child) is { } direction)
				{
					return direction;
				}
			}
		}

		return null;
	}

	private static void AddDirection(SvgElement element, string value, bool parent, Action<string, string> add)
	{
		bool? rightToLeft = value == "auto" ? GetTextDirection(element) : value == "rtl" ? true : value == "ltr" ? false : null;
		if (rightToLeft is { } direction && direction != parent)
		{
			add("direction", direction ? "rtl" : "ltr");
		}
	}

	// The attributes of a table that go to its cells.
	private static void AddCell(SvgElement cell, Action<string, string> add)
	{
		SvgElement? table = cell.Parent;
		for (int i = 0; i < 3 && table is not null && table.LocalName != "table"; i++)
		{
			table = table.Parent;
		}

		if (table is not { LocalName: "table" })
		{
			return;
		}

		if (table.GetAttribute("cellpadding") is { } padding && TryParse(padding, out int pixels))
		{
			foreach (string side in new[] { "top", "right", "bottom", "left" })
			{
				add("padding-" + side, ToPixels(pixels));
			}
		}

		if (GetBorder(table) > 0)
		{
			AddBorder(1, add);
		}
	}

	private static int GetBorder(SvgElement table) => table.GetAttribute("border") is not { } border ? 0
		: TryParse(border, out int width) ? width : 1;

	private static void AddBorder(int width, Action<string, string> add)
	{
		foreach (string side in new[] { "top", "right", "bottom", "left" })
		{
			add("border-" + side + "-width", ToPixels(width));
			add("border-" + side + "-style", "solid");
			add("border-" + side + "-color", "gray");
		}
	}

	private static void AddFont(SvgElement element, Action<string, string> add)
	{
		if (element.GetAttribute("color") is { } color)
		{
			add("color", ToColor(color));
		}

		if (element.GetAttribute("face") is { } face)
		{
			add("font-family", face);
		}

		if (element.GetAttribute("size")?.Trim() is { Length: > 0 } size && int.TryParse(size, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number))
		{
			number = size[0] is '+' or '-' ? 3 + MathCompat.Clamp(number, -10, 10) : number;
			add("font-size", FontSizes[MathCompat.Clamp(number, 1, 7) - 1]);
		}
	}

	private static void AddLength(SvgElement element, string attribute, string property, Action<string, string> add)
	{
		if (element.GetAttribute(attribute)?.Trim() is not { Length: > 0 } value)
		{
			return;
		}

		int end = 0;
		while (end < value.Length && value[end] is (>= '0' and <= '9') or '.')
		{
			end++;
		}

		if (end > 0)
		{
			add(property, value.Substring(0, end) + (end < value.Length && value[end] == '%' ? "%" : "px"));
		}
	}

	// Colors without the number sign, as old pages have them.
	private static string ToColor(string value)
	{
		value = value.Trim();
		if (value.Length != 6)
		{
			return value;
		}

		foreach (char c in value)
		{
			if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f') or (>= 'A' and <= 'F')))
			{
				return value;
			}
		}

		return "#" + value;
	}

	private static bool TryParse(string value, out int number) => int.TryParse(value, NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out number);

	private static string ToPixels(int value) => value.ToString(CultureInfo.InvariantCulture) + "px";
}
