// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;
using System.Text;

namespace System.Drawing.Barcodes;

/// <summary>
/// GS1 element strings (GS1 General Specifications, sections 3 and 7.8): <c>(01)09501101530003(10)AB-123</c>.
/// </summary>
internal static class Gs1Data
{
	/// <summary>Stands for the FNC1 character that ends an element of variable length.</summary>
	public const char Separator = '\u001D';

	/// <summary>
	/// Checks element strings, and joins them as they are encoded: without the parentheses, and with a separator after each
	/// element without a predefined length, but not after the last one.
	/// </summary>
	/// <param name="text">The element strings, with the application identifiers in parentheses.</param>
	/// <returns>The joined data.</returns>
	/// <exception cref="ArgumentException">The text is not a list of element strings, or a number in it is wrong.</exception>
	public static string Parse(string text)
	{
		StringBuilder joined = new();
		HashSet<string> seen = new(StringComparer.Ordinal);
		int position = 0;
		bool separate = false;
		while (position < text.Length)
		{
			int close = text[position] == '(' ? text.IndexOf(')', position) : -1;
			string identifier = close < 0 ? string.Empty : text.Substring(position + 1, close - position - 1);
			if (identifier.Length is < 2 or > 4 || !IsDigits(identifier))
			{
				throw new ArgumentException("GS1 data starts each element with its application identifier in parentheses, 2 to 4 digits: (01)09501101530003(10)AB-123.", nameof(text));
			}

			// A parenthesis in a value is not the start of an identifier unless digits and a closing one follow it.
			int end = close + 1;
			while (end < text.Length && !StartsIdentifier(text, end))
			{
				end++;
			}

			string value = text.Substring(close + 1, end - close - 1);
			Check(identifier, value);
			if (!seen.Add(identifier + value))
			{
				throw new ArgumentException($"The GS1 element ({identifier}){value} is there twice.", nameof(text));
			}

			if (separate)
			{
				joined.Append(Separator);
			}

			joined.Append(identifier).Append(value);
			separate = PredefinedLength(identifier) == 0;
			position = end;
		}

		return joined.ToString();
	}

	/// <summary>Divides joined data into element strings: the opposite of <see cref="Parse"/>.</summary>
	/// <param name="joined">The data, with a separator after elements without a predefined length.</param>
	/// <returns>The element strings with their identifiers in parentheses, or the data as they are when they are none.</returns>
	public static string Format(string joined)
	{
		StringBuilder text = new();
		int position = 0;
		while (position < joined.Length)
		{
			if (joined[position] == Separator)
			{
				position++;
				continue;
			}

			int digits = position + 2 <= joined.Length ? IdentifierLength(joined.Substring(position, 2)) : 0;
			if (digits == 0 || position + digits > joined.Length || !IsDigits(joined.Substring(position, digits)))
			{
				return joined;
			}

			string identifier = joined.Substring(position, digits);
			position += digits;
			int length = PredefinedLength(identifier);
			int end = joined.IndexOf(Separator, position);
			end = end < 0 ? joined.Length : end;
			if (length > 0)
			{
				if (position + length > end)
				{
					return joined;
				}

				end = position + length;
			}

			text.Append('(').Append(identifier).Append(')').Append(joined, position, end - position);
			position = end;
		}

		return text.ToString();
	}

	/// <summary>Returns the check digit of GS1 numbers (section 7.9): modulo 10 with the weights 3 and 1 from the right.</summary>
	/// <param name="digits">The digits without the check digit.</param>
	/// <returns>The check digit.</returns>
	public static char CheckDigit(string digits)
	{
		int sum = 0;
		for (int i = 0; i < digits.Length; i++)
		{
			sum += (digits[digits.Length - 1 - i] - '0') * (i % 2 == 0 ? 3 : 1);
		}

		return (char)('0' + ((10 - (sum % 10)) % 10));
	}

	/// <summary>Returns a value indicating whether a text has only the digits 0 to 9, and at least one.</summary>
	/// <param name="text">The text.</param>
	/// <returns>Whether it is a number.</returns>
	public static bool IsDigits(string text)
	{
		foreach (char c in text)
		{
			if (c is < '0' or > '9')
			{
				return false;
			}
		}

		return text.Length > 0;
	}

	/// <summary>Returns the number of digits of the identifiers that start with two digits (section 3.2), or 0.</summary>
	private static int IdentifierLength(string start) => !IsDigits(start) ? 0 : start[0] switch
	{
		'0' => start[1] <= '4' ? 2 : 0,
		'1' => 2,
		'2' => start[1] <= '2' ? 2 : start[1] <= '5' ? 3 : 0,
		'3' => start[1] is '0' or '7' ? 2 : start[1] == '8' ? 0 : 4,
		'4' => start[1] <= '2' ? 3 : start[1] == '3' ? 4 : 0,
		'7' => start[1] == '1' ? 3 : start[1] is '0' or '2' ? 4 : 0,
		'8' => start[1] <= '2' ? 4 : 0,
		'9' => 2,
		_ => 0,
	};

	private static bool StartsIdentifier(string text, int position)
	{
		if (text[position] != '(')
		{
			return false;
		}

		int close = text.IndexOf(')', position);
		return close - position is >= 3 and <= 5 && IsDigits(text.Substring(position + 1, close - position - 1));
	}

	/// <summary>
	/// Returns the length of the value of an identifier that needs no separator (the table of predefined lengths of section
	/// 7.8), or 0.
	/// </summary>
	private static int PredefinedLength(string identifier) => identifier.Substring(0, 2) switch
	{
		"00" => 18,
		"01" or "02" or "03" => 14,
		"04" => 16,
		"11" or "12" or "13" or "14" or "15" or "16" or "17" or "18" or "19" => 6,
		"20" => 2,
		"31" or "32" or "33" or "34" or "35" or "36" => 6,
		"41" => 13,
		_ => 0,
	};

	private static void Check(string identifier, string value)
	{
		int digits = identifier[0] == '3' && identifier[1] is >= '1' and <= '6' ? 4 : identifier.StartsWith("41", StringComparison.Ordinal) ? 3 : 2;
		int length = PredefinedLength(identifier);
		if (length > 0)
		{
			if (identifier.Length != digits)
			{
				throw new ArgumentException($"The GS1 application identifier ({identifier}) needs {digits} digits.", "text");
			}

			if (value.Length != length || !IsDigits(value))
			{
				throw new ArgumentException($"The GS1 element ({identifier}) needs {length} digits, not '{value}'.", "text");
			}

			if (identifier is "00" or "01" or "02" or "03" || digits == 3)
			{
				char expected = CheckDigit(value.Substring(0, length - 1));
				if (value[length - 1] != expected)
				{
					throw new ArgumentException($"The check digit of the GS1 element ({identifier}){value} must be {expected}.", "text");
				}
			}
			else if (identifier is "11" or "12" or "13" or "15" or "16" or "17")
			{
				// The day 00 is the end of the month.
				int month = ((value[2] - '0') * 10) + value[3] - '0';
				int day = ((value[4] - '0') * 10) + value[5] - '0';
				if (month is < 1 or > 12 || day > 31)
				{
					throw new ArgumentException($"The GS1 element ({identifier}) needs a date as YYMMDD, not '{value}'.", "text");
				}
			}

			return;
		}

		if (value.Length is < 1 or > 90)
		{
			throw new ArgumentException($"The GS1 element ({identifier}) needs 1 to 90 characters.", "text");
		}

		foreach (char c in value)
		{
			if (c is <= ' ' or > 'z' or '#' or '$' or '@' or '[' or '\\' or ']' or '^' or '`')
			{
				throw new ArgumentException($"The GS1 element ({identifier}) cannot have the character '{c}' (U+{(int)c:X4}).", "text");
			}
		}
	}
}
