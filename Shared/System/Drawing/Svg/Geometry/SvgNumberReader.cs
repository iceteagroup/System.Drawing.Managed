// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Geometry;

/// <summary>
/// A forward-only scanner for the SVG micro-syntaxes made of numbers, flags and comma-wsp separators
/// (path data, points, transform lists, viewBox). Culture invariant and allocation free.
/// </summary>
internal ref struct SvgNumberReader
{
	private static readonly double[] PowersOf10 =
	{
		1e0, 1e1, 1e2, 1e3, 1e4, 1e5, 1e6, 1e7, 1e8, 1e9, 1e10, 1e11,
		1e12, 1e13, 1e14, 1e15, 1e16, 1e17, 1e18, 1e19, 1e20, 1e21, 1e22,
	};

	private readonly ReadOnlySpan<char> text;

	/// <summary>Initializes a new instance of the <see cref="SvgNumberReader"/> struct.</summary>
	public SvgNumberReader(ReadOnlySpan<char> text)
	{
		this.text = text;
		this.Position = 0;
	}

	/// <summary>Gets or sets the current position.</summary>
	public int Position { get; set; }

	/// <summary>Gets a value indicating whether all input was consumed.</summary>
	public readonly bool AtEnd => this.Position >= this.text.Length;

	/// <summary>Gets the current character, or '\0' at the end.</summary>
	public readonly char Current => this.Position < this.text.Length ? this.text[this.Position] : '\0';

	/// <summary>Returns true for the XML/SVG white space characters (space, tab, CR, LF, FF).</summary>
	public static bool IsWhitespace(char c) => c == ' ' || c == '\t' || c == '\n' || c == '\r' || c == '\f';

	/// <summary>Skips white space.</summary>
	public void SkipWhitespace()
	{
		while (this.Position < this.text.Length && IsWhitespace(this.text[this.Position]))
		{
			this.Position++;
		}
	}

	/// <summary>Skips "wsp* ,? wsp*" and returns true when a comma was skipped.</summary>
	public bool SkipCommaWhitespace()
	{
		this.SkipWhitespace();
		if (this.Position < this.text.Length && this.text[this.Position] == ',')
		{
			this.Position++;
			this.SkipWhitespace();
			return true;
		}

		return false;
	}

	/// <summary>Skips an optional comma-wsp separator; always returns true (for use inside condition chains).</summary>
	public bool SkipSeparator()
	{
		this.SkipCommaWhitespace();
		return true;
	}

	/// <summary>Returns true when the current character can start a number (sign, digit or '.').</summary>
	public readonly bool IsNumberStart()
	{
		char c = this.Current;
		return (c >= '0' && c <= '9') || c == '-' || c == '+' || c == '.';
	}

	/// <summary>Consumes the given character when it is next.</summary>
	public bool TryConsume(char c)
	{
		if (this.Position < this.text.Length && this.text[this.Position] == c)
		{
			this.Position++;
			return true;
		}

		return false;
	}

	/// <summary>Consumes an ASCII keyword (case-sensitive) when it is next.</summary>
	public bool TryConsume(string keyword, bool ignoreCase = false)
	{
		if (this.text.Length - this.Position < keyword.Length)
		{
			return false;
		}

		ReadOnlySpan<char> slice = this.text.Slice(this.Position, keyword.Length);
		if (!slice.Equals(keyword.AsSpan(), ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
		{
			return false;
		}

		this.Position += keyword.Length;
		return true;
	}

	/// <summary>
	/// Reads a number: sign? (digits ('.' digits?)? | '.' digits) (('e'|'E') sign? digits)?. An 'e' that is
	/// not followed by an exponent (as in "1em") is left in the input. Fails, without moving, when there is
	/// no number or the value does not fit a finite float.
	/// </summary>
	public bool TryReadNumber(out float value)
	{
		value = 0;
		ReadOnlySpan<char> s = this.text;
		int i = this.Position;
		bool negative = false;
		if (i < s.Length && (s[i] == '+' || s[i] == '-'))
		{
			negative = s[i] == '-';
			i++;
		}

		ulong mantissa = 0;
		int significant = 0;
		int scale = 0;
		bool anyDigit = false;
		while (i < s.Length && s[i] >= '0' && s[i] <= '9')
		{
			Accumulate(s[i], ref mantissa, ref significant, ref scale, false);
			anyDigit = true;
			i++;
		}

		if (i < s.Length && s[i] == '.')
		{
			int j = i + 1;
			bool fraction = false;
			while (j < s.Length && s[j] >= '0' && s[j] <= '9')
			{
				Accumulate(s[j], ref mantissa, ref significant, ref scale, true);
				fraction = true;
				j++;
			}

			if (fraction || anyDigit)
			{
				anyDigit = true;
				i = j;
			}
		}

		if (!anyDigit)
		{
			return false;
		}

		if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
		{
			int j = i + 1;
			bool expNegative = false;
			if (j < s.Length && (s[j] == '+' || s[j] == '-'))
			{
				expNegative = s[j] == '-';
				j++;
			}

			if (j < s.Length && s[j] >= '0' && s[j] <= '9')
			{
				int exponent = 0;
				while (j < s.Length && s[j] >= '0' && s[j] <= '9')
				{
					if (exponent < 100000)
					{
						exponent = (exponent * 10) + (s[j] - '0');
					}

					j++;
				}

				scale += expNegative ? -exponent : exponent;
				i = j;
			}
		}

		double result = mantissa;
		if (mantissa != 0 && scale != 0)
		{
			if (scale > 0)
			{
				result = scale <= 22 ? result * PowersOf10[scale] : result * Math.Pow(10d, scale);
			}
			else
			{
				result = scale >= -22 ? result / PowersOf10[-scale] : result * Math.Pow(10d, scale);
			}
		}

		float f = (float)(negative ? -result : result);
		if (float.IsInfinity(f) || float.IsNaN(f))
		{
			return false;
		}

		value = f;
		this.Position = i;
		return true;

		static void Accumulate(char c, ref ulong mantissa, ref int significant, ref int scale, bool fraction)
		{
			if (significant < 19)
			{
				mantissa = (mantissa * 10) + (ulong)(c - '0');
				if (mantissa != 0)
				{
					significant++;
				}

				if (fraction)
				{
					scale--;
				}
			}
			else if (!fraction)
			{
				// Integer digits beyond the precision still count towards the magnitude.
				scale++;
			}
		}
	}

	/// <summary>Reads an arc flag: a single '0' or '1' (no separator needed after it).</summary>
	public bool TryReadFlag(out bool flag)
	{
		char c = this.Current;
		if (c == '0' || c == '1')
		{
			flag = c == '1';
			this.Position++;
			return true;
		}

		flag = false;
		return false;
	}
}
