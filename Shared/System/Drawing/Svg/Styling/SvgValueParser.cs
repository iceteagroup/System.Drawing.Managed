// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Styling;

/// <summary>
/// Parsers for SVG/CSS value syntax shared by every stage. Implemented in workstream B.
/// All parsing is culture invariant and never throws on bad input (returns false / null).
/// </summary>
internal static partial class SvgValueParser
{
	private static readonly double[] PowersOf10 =
	[
		1e0, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11,
		1e12, 1e13, 1e14, 1e15, 1e16, 1e17, 1e18, 1e19, 1e20, 1e21, 1e22,
	];

	/// <summary>Parses a number: optional sign, digits, optional fraction, optional exponent ("-1.5e3", ".5").</summary>
	public static bool TryParseNumber(string? text, out float value)
	{
		value = 0f;
		if (text == null)
		{
			return false;
		}

		int pos = 0, end = text.Length;
		TrimWhiteSpace(text, ref pos, ref end);
		return TryScanNumber(text, ref pos, end, out value) && pos == end;
	}

	/// <summary>Parses a length ("10", "1.5em", "50%").</summary>
	public static bool TryParseLength(string? text, out SvgLength length)
	{
		length = default;
		if (text == null)
		{
			return false;
		}

		int pos = 0, end = text.Length;
		TrimWhiteSpace(text, ref pos, ref end);
		return TryScanLength(text, ref pos, end, out length) && pos == end;
	}

	/// <summary>
	/// Parses a comma and/or whitespace separated list of lengths ("5, 10 2%"). Returns null on any error
	/// (including a leading, trailing or doubled comma), and an empty list for empty or blank text.
	/// </summary>
	public static IReadOnlyList<SvgLength>? ParseLengthList(string? text)
	{
		if (text == null)
		{
			return null;
		}

		var list = new List<SvgLength>();
		int pos = 0, end = text.Length;
		TrimWhiteSpace(text, ref pos, ref end);
		while (pos < end)
		{
			if (!TryScanLength(text, ref pos, end, out SvgLength length) || !TrySkipListSeparator(text, ref pos, end))
			{
				return null;
			}

			list.Add(length);
		}

		return list;
	}

	/// <summary>
	/// Parses a comma and/or whitespace separated list of numbers. As in the SVG number-list grammar, the separator
	/// may be omitted where the next number starts with a sign or a decimal point ("1-2", ".5.5" are two numbers).
	/// Returns null on any error (including a leading, trailing or doubled comma), and an empty list for empty or blank text.
	/// </summary>
	public static IReadOnlyList<float>? ParseNumberList(string? text)
	{
		if (text == null)
		{
			return null;
		}

		var list = new List<float>();
		int pos = 0, end = text.Length;
		TrimWhiteSpace(text, ref pos, ref end);
		while (pos < end)
		{
			if (!TryScanNumber(text, ref pos, end, out float value))
			{
				return null;
			}

			list.Add(value);
			if (pos < end && (text[pos] == '-' || text[pos] == '+' || text[pos] == '.'))
			{
				// The next number starts right here: no separator needed.
				continue;
			}

			if (!TrySkipListSeparator(text, ref pos, end))
			{
				return null;
			}
		}

		return list;
	}

	/// <summary>
	/// Parses a url reference: "url(#id)", "url('file.svg#id')", "url(&quot;...&quot;)". Returns the inner reference or null.
	/// </summary>
	public static string? ParseUrl(string? text)
	{
		if (text == null)
		{
			return null;
		}

		int pos = 0, end = text.Length;
		TrimWhiteSpace(text, ref pos, ref end);
		return TryScanUrl(text, ref pos, end, out string url) && pos == end ? url : null;
	}

	/// <summary>Converts a length to user units. See <see cref="SvgLengthContext"/>.</summary>
	public static float ResolveLength(SvgLength length, in SvgLengthContext context, SvgLengthAxis axis)
	{
		float v = length.Value;
		switch (length.Unit)
		{
			case SvgLengthUnit.Number:
			case SvgLengthUnit.Px:
				return v;
			case SvgLengthUnit.Percent:
				return v / 100f * axis switch
				{
					SvgLengthAxis.Horizontal => context.ViewportWidth,
					SvgLengthAxis.Vertical => context.ViewportHeight,
					_ => NormalizedDiagonal(context.ViewportWidth, context.ViewportHeight),
				};
			case SvgLengthUnit.Em:
				return v * context.FontSize;
			case SvgLengthUnit.Ex:
				return v * context.FontSize * 0.5f;
			case SvgLengthUnit.Rem:
				return v * context.RootFontSize;
			case SvgLengthUnit.In:
				return v * context.Dpi;
			case SvgLengthUnit.Cm:
				return v * context.Dpi / 2.54f;
			case SvgLengthUnit.Mm:
				return v * context.Dpi / 25.4f;
			case SvgLengthUnit.Pt:
				return v * context.Dpi / 72f;
			case SvgLengthUnit.Pc:
				return v * context.Dpi / 6f;
			case SvgLengthUnit.Vw:
				return v * context.ViewportWidth / 100f;
			case SvgLengthUnit.Vh:
				return v * context.ViewportHeight / 100f;
			case SvgLengthUnit.Vmin:
				return v * Math.Min(context.ViewportWidth, context.ViewportHeight) / 100f;
			case SvgLengthUnit.Vmax:
				return v * Math.Max(context.ViewportWidth, context.ViewportHeight) / 100f;
			default:
				return v;
		}
	}

	/// <summary>Returns sqrt((w² + h²) / 2), the reference length of percentages that are neither horizontal nor vertical.</summary>
	internal static float NormalizedDiagonal(float width, float height)
		=> (float)Math.Sqrt((((double)width * width) + ((double)height * height)) / 2.0);

	/// <summary>Returns true for the XML / CSS whitespace characters (space, tab, CR, LF, FF).</summary>
	internal static bool IsWhiteSpace(char c) => c == ' ' || c == '\t' || c == '\n' || c == '\r' || c == '\f';

	/// <summary>Moves <paramref name="start"/> and <paramref name="end"/> inwards past whitespace.</summary>
	internal static void TrimWhiteSpace(string text, ref int start, ref int end)
	{
		while (start < end && IsWhiteSpace(text[start]))
		{
			start++;
		}

		while (end > start && IsWhiteSpace(text[end - 1]))
		{
			end--;
		}
	}

	/// <summary>Skips whitespace; returns true when at least one character was skipped.</summary>
	internal static bool SkipWhiteSpace(string text, ref int pos, int end)
	{
		int start = pos;
		while (pos < end && IsWhiteSpace(text[pos]))
		{
			pos++;
		}

		return pos > start;
	}

	/// <summary>
	/// Scans a number at <paramref name="pos"/> (SVG number grammar: sign, digits, optional fraction, optional
	/// exponent; ".5", "1.", "+1", "1e-3"). An "e" is only part of the number when digits follow, so "1em" scans "1".
	/// On success <paramref name="pos"/> is moved past the number; on failure it is unchanged.
	/// </summary>
	internal static bool TryScanNumber(string text, ref int pos, int end, out float value)
	{
		value = 0f;
		int i = pos;
		bool negative = false;
		if (i < end && (text[i] == '+' || text[i] == '-'))
		{
			negative = text[i] == '-';
			i++;
		}

		long mantissa = 0;
		int exponent = 0;
		bool anyDigits = false;
		while (i < end && IsDigit(text[i]))
		{
			if (mantissa < 100_000_000_000_000L)
			{
				mantissa = (mantissa * 10) + (text[i] - '0');
			}
			else
			{
				exponent++;
			}

			anyDigits = true;
			i++;
		}

		if (i < end && text[i] == '.')
		{
			int j = i + 1;
			bool fraction = false;
			while (j < end && IsDigit(text[j]))
			{
				if (mantissa < 100_000_000_000_000L)
				{
					mantissa = (mantissa * 10) + (text[j] - '0');
					exponent--;
				}

				fraction = true;
				j++;
			}

			if (fraction || anyDigits)
			{
				anyDigits = true;
				i = j;
			}
		}

		if (!anyDigits)
		{
			return false;
		}

		if (i < end && (text[i] == 'e' || text[i] == 'E'))
		{
			int j = i + 1;
			bool negativeExponent = false;
			if (j < end && (text[j] == '+' || text[j] == '-'))
			{
				negativeExponent = text[j] == '-';
				j++;
			}

			if (j < end && IsDigit(text[j]))
			{
				int e = 0;
				while (j < end && IsDigit(text[j]))
				{
					if (e < 100_000)
					{
						e = (e * 10) + (text[j] - '0');
					}

					j++;
				}

				exponent += negativeExponent ? -e : e;
				i = j;
			}
		}

		double result = mantissa;
		if (mantissa != 0)
		{
			if (exponent > 0)
			{
				result *= exponent < PowersOf10.Length ? PowersOf10[exponent] : Math.Pow(10, exponent);
			}
			else if (exponent < 0)
			{
				result /= -exponent < PowersOf10.Length ? PowersOf10[-exponent] : Math.Pow(10, -exponent);
			}
		}

		float f = (float)result;
		if (float.IsInfinity(f) || float.IsNaN(f))
		{
			return false;
		}

		value = negative ? -f : f;
		pos = i;
		return true;
	}

	/// <summary>
	/// Scans a length (number immediately followed by an optional unit or "%"; units are case-insensitive).
	/// On failure <paramref name="pos"/> is unchanged.
	/// </summary>
	internal static bool TryScanLength(string text, ref int pos, int end, out SvgLength length)
	{
		length = default;
		int i = pos;
		if (!TryScanNumber(text, ref i, end, out float value))
		{
			return false;
		}

		if (i < end && text[i] == '%')
		{
			length = new SvgLength(value, SvgLengthUnit.Percent);
			pos = i + 1;
			return true;
		}

		int unitStart = i;
		while (i < end && IsAsciiLetter(text[i]))
		{
			i++;
		}

		if (!TryGetUnit(text, unitStart, i - unitStart, out SvgLengthUnit unit))
		{
			return false;
		}

		length = new SvgLength(value, unit);
		pos = i;
		return true;
	}

	/// <summary>
	/// Scans "url(...)" (case-insensitive name, optional whitespace, quoted or unquoted reference with CSS escapes).
	/// On failure <paramref name="pos"/> is unchanged.
	/// </summary>
	internal static bool TryScanUrl(string text, ref int pos, int end, out string url)
	{
		url = string.Empty;
		int i = pos;
		if (end - i < 4 || string.Compare(text, i, "url(", 0, 4, StringComparison.OrdinalIgnoreCase) != 0)
		{
			return false;
		}

		i += 4;
		SkipWhiteSpace(text, ref i, end);
		if (i >= end)
		{
			return false;
		}

		string value;
		char quote = text[i];
		if (quote == '"' || quote == '\'')
		{
			i++;
			if (!TryScanStringBody(text, ref i, end, quote, out value))
			{
				return false;
			}

			SkipWhiteSpace(text, ref i, end);
			if (i >= end || text[i] != ')')
			{
				return false;
			}
		}
		else
		{
			var builder = new global::System.Text.StringBuilder();
			while (i < end && text[i] != ')' && !IsWhiteSpace(text[i]))
			{
				char c = text[i];
				if (c == '"' || c == '\'' || c == '(')
				{
					return false;
				}

				if (c == '\\' && i + 1 < end)
				{
					i++;
					c = text[i];
				}

				builder.Append(c);
				i++;
			}

			SkipWhiteSpace(text, ref i, end);
			if (i >= end || text[i] != ')')
			{
				return false;
			}

			value = builder.ToString();
		}

		if (value.Length == 0)
		{
			return false;
		}

		url = value;
		pos = i + 1;
		return true;
	}

	/// <summary>
	/// Scans the body of a quoted CSS string (after the opening quote) up to and including the closing quote.
	/// Backslash escapes the next character (hex escapes are decoded). A missing closing quote at the end of the text is accepted.
	/// </summary>
	internal static bool TryScanStringBody(string text, ref int pos, int end, char quote, out string value)
	{
		var builder = new global::System.Text.StringBuilder();
		int i = pos;
		while (i < end)
		{
			char c = text[i];
			if (c == quote)
			{
				value = builder.ToString();
				pos = i + 1;
				return true;
			}

			if (c == '\n' || c == '\r' || c == '\f')
			{
				break;
			}

			if (c == '\\' && i + 1 < end)
			{
				i++;
				int hexStart = i;
				int code = 0;
				while (i < end && i - hexStart < 6 && IsHexDigit(text[i]))
				{
					code = (code * 16) + HexValue(text[i]);
					i++;
				}

				if (i > hexStart)
				{
					if (i < end && IsWhiteSpace(text[i]))
					{
						i++;
					}

					AppendCodePoint(builder, code);
					continue;
				}

				c = text[i];
				if (c == '\n')
				{
					i++;
					continue;
				}
			}

			builder.Append(c);
			i++;
		}

		if (i >= end)
		{
			// Unterminated at end of input: CSS accepts it.
			value = builder.ToString();
			pos = i;
			return true;
		}

		value = string.Empty;
		return false;
	}

	/// <summary>Returns true when <paramref name="text"/> at <paramref name="pos"/> starts with <paramref name="keyword"/> (case-insensitive) followed by a non-identifier character or the end.</summary>
	internal static bool MatchKeyword(string text, int pos, int end, string keyword)
	{
		int length = keyword.Length;
		return end - pos >= length
			&& string.Compare(text, pos, keyword, 0, length, StringComparison.OrdinalIgnoreCase) == 0
			&& (pos + length == end || !IsIdentifierChar(text[pos + length]));
	}

	/// <summary>Returns true for characters allowed in a CSS identifier (letters, digits, '-', '_', non-ASCII).</summary>
	internal static bool IsIdentifierChar(char c) => IsAsciiLetter(c) || IsDigit(c) || c == '-' || c == '_' || c >= 0x80;

	internal static bool IsDigit(char c) => c >= '0' && c <= '9';

	internal static bool IsAsciiLetter(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');

	internal static bool IsHexDigit(char c) => IsDigit(c) || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');

	internal static int HexValue(char c) => c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;

	private static void AppendCodePoint(global::System.Text.StringBuilder builder, int code)
	{
		if (code == 0 || code > 0x10FFFF || (code >= 0xD800 && code <= 0xDFFF))
		{
			builder.Append('�');
		}
		else
		{
			builder.Append(char.ConvertFromUtf32(code));
		}
	}

	/// <summary>Skips a list separator: whitespace, or a comma with optional whitespace around it. Also accepts the end of the text.</summary>
	private static bool TrySkipListSeparator(string text, ref int pos, int end)
	{
		bool space = SkipWhiteSpace(text, ref pos, end);
		if (pos >= end)
		{
			return true;
		}

		if (text[pos] == ',')
		{
			pos++;
			SkipWhiteSpace(text, ref pos, end);

			// A trailing or doubled comma is an error.
			return pos < end && text[pos] != ',';
		}

		return space;
	}

	private static bool TryGetUnit(string text, int start, int length, out SvgLengthUnit unit)
	{
		unit = SvgLengthUnit.Number;
		switch (length)
		{
			case 0:
				return true;
			case 2:
				char a = (char)(text[start] | 0x20), b = (char)(text[start + 1] | 0x20);
				switch (a)
				{
					case 'p':
						unit = b == 'x' ? SvgLengthUnit.Px : b == 't' ? SvgLengthUnit.Pt : b == 'c' ? SvgLengthUnit.Pc : SvgLengthUnit.Number;
						break;
					case 'e':
						unit = b == 'm' ? SvgLengthUnit.Em : b == 'x' ? SvgLengthUnit.Ex : SvgLengthUnit.Number;
						break;
					case 'i':
						unit = b == 'n' ? SvgLengthUnit.In : SvgLengthUnit.Number;
						break;
					case 'c':
						unit = b == 'm' ? SvgLengthUnit.Cm : SvgLengthUnit.Number;
						break;
					case 'm':
						unit = b == 'm' ? SvgLengthUnit.Mm : SvgLengthUnit.Number;
						break;
					case 'v':
						unit = b == 'w' ? SvgLengthUnit.Vw : b == 'h' ? SvgLengthUnit.Vh : SvgLengthUnit.Number;
						break;
				}

				return unit != SvgLengthUnit.Number;
			case 3:
				if (string.Compare(text, start, "rem", 0, 3, StringComparison.OrdinalIgnoreCase) == 0)
				{
					unit = SvgLengthUnit.Rem;
					return true;
				}

				return false;
			case 4:
				if (string.Compare(text, start, "vmin", 0, 4, StringComparison.OrdinalIgnoreCase) == 0)
				{
					unit = SvgLengthUnit.Vmin;
					return true;
				}

				if (string.Compare(text, start, "vmax", 0, 4, StringComparison.OrdinalIgnoreCase) == 0)
				{
					unit = SvgLengthUnit.Vmax;
					return true;
				}

				return false;
			default:
				return false;
		}
	}
}
