// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Styling;

namespace System.Drawing.Svg.Filters;

/// <summary>
/// Attribute value parsing for the filter elements: a thin layer over <see cref="SvgValueParser"/>
/// that adds &lt;number-optional-number&gt; and float arrays.
/// </summary>
internal static class FilterValueParser
{
	/// <summary>Parses a whole string as one number (surrounding whitespace allowed).</summary>
	public static bool TryParseNumber(string? text, out float value) => SvgValueParser.TryParseNumber(text, out value);

	/// <summary>
	/// Parses a list of numbers separated by whitespace and/or one comma. Returns null when the text is not a valid list.
	/// An empty or whitespace-only text (or null) gives an empty list.
	/// </summary>
	public static float[]? ParseNumberList(string? text)
	{
		if (text is null)
		{
			return Array.Empty<float>();
		}

		IReadOnlyList<float>? list = SvgValueParser.ParseNumberList(text);
		if (list is null)
		{
			return null;
		}

		var values = new float[list.Count];
		for (int i = 0; i < values.Length; i++)
		{
			values[i] = list[i];
		}

		return values;
	}

	/// <summary>
	/// Parses a &lt;number-optional-number&gt;: one or two numbers. When the second is missing it equals the first.
	/// </summary>
	public static bool TryParseNumberOptionalNumber(string? text, out float first, out float second)
	{
		first = second = 0f;
		IReadOnlyList<float>? list = text is null ? null : SvgValueParser.ParseNumberList(text);
		if (list is null || list.Count < 1 || list.Count > 2)
		{
			return false;
		}

		first = list[0];
		second = list.Count == 2 ? list[1] : list[0];
		return true;
	}

	/// <summary>Parses a length: a number with an optional unit or %.</summary>
	public static bool TryParseLength(string? text, out SvgLength length) => SvgValueParser.TryParseLength(text, out length);

	/// <summary>Converts a length to user units (percentages against the viewport of <paramref name="context"/>).</summary>
	public static float Resolve(SvgLength length, in SvgLengthContext context, SvgLengthAxis axis) => SvgValueParser.ResolveLength(length, context, axis);

	/// <summary>Trims SVG whitespace (space, tab, CR, LF, FF) from both ends.</summary>
	public static string TrimSvg(string text) => text.Trim(' ', '\t', '\r', '\n', '\f');
}
