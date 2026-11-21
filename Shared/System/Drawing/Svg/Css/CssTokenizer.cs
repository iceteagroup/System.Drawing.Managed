// Copyright (c) Ice Tea Group LLC.

using System.Globalization;
using System.Text;

namespace System.Drawing.Svg.Css;

/// <summary>
/// The CSS tokenizer, written from CSS Syntax Module Level 3, §3.3 (preprocessing) and §4 (tokenization).
/// Never fails: parse errors produce the tokens the specification prescribes (bad-string, bad-url, delim).
/// Comments are dropped.
/// </summary>
internal sealed class CssTokenizer
{
	private const char Eof = '￿';
	private const char Replacement = '�';

	private readonly string input;
	private readonly StringBuilder buffer = new();
	private int position;

	private CssTokenizer(string input)
	{
		this.input = Preprocess(input);
	}

	/// <summary>
	/// Tokenizes <paramref name="text"/>. The list ends with an <see cref="CssTokenType.EndOfFile"/> token.
	/// </summary>
	/// <param name="text">The CSS text.</param>
	/// <returns>The tokens.</returns>
	public static List<CssToken> Tokenize(string text)
	{
		var tokenizer = new CssTokenizer(text ?? string.Empty);
		var tokens = new List<CssToken>();
		while (true)
		{
			CssToken token = tokenizer.ConsumeToken();
			tokens.Add(token);
			if (token.Type == CssTokenType.EndOfFile)
			{
				return tokens;
			}
		}
	}

	/// <summary>§3.3: CR LF, CR and FF become LF; NUL and surrogate code units without a pair become U+FFFD.</summary>
	private static string Preprocess(string text)
	{
		bool needed = false;
		foreach (char c in text)
		{
			if (c == '\r' || c == '\f' || c == '\0' || c == Eof)
			{
				needed = true;
				break;
			}
		}

		if (!needed)
		{
			return text;
		}

		var builder = new StringBuilder(text.Length);
		for (int i = 0; i < text.Length; i++)
		{
			char c = text[i];
			switch (c)
			{
				case '\r':
					builder.Append('\n');
					if (i + 1 < text.Length && text[i + 1] == '\n')
					{
						i++;
					}

					break;
				case '\f':
					builder.Append('\n');
					break;
				case '\0':
				case Eof:
					builder.Append(Replacement);
					break;
				default:
					builder.Append(c);
					break;
			}
		}

		return builder.ToString();
	}

	private static bool IsDigit(char c) => c >= '0' && c <= '9';

	private static bool IsHexDigit(char c) => IsDigit(c) || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');

	private static bool IsWhitespace(char c) => c == '\n' || c == '\t' || c == ' ';

	private static bool IsIdentStart(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_' || (c >= 0x80 && c != Eof);

	private static bool IsIdentChar(char c) => IsIdentStart(c) || IsDigit(c) || c == '-';

	private static bool IsNonPrintable(char c) => c <= '\u0008' || c == '\u000B' || (c >= '\u000E' && c <= '\u001F') || c == '\u007F';

	private static bool IsValidEscape(char first, char second) => first == '\\' && second != '\n' && second != Eof;

	private static bool WouldStartIdent(char first, char second, char third)
	{
		if (first == '-')
		{
			return IsIdentStart(second) || second == '-' || IsValidEscape(second, third);
		}

		if (IsIdentStart(first))
		{
			return true;
		}

		return first == '\\' && IsValidEscape(first, second);
	}

	private static bool WouldStartNumber(char first, char second, char third)
	{
		if (first == '+' || first == '-')
		{
			return IsDigit(second) || (second == '.' && IsDigit(third));
		}

		if (first == '.')
		{
			return IsDigit(second);
		}

		return IsDigit(first);
	}

	private char Peek(int offset = 0)
	{
		int index = this.position + offset;
		return index < this.input.Length ? this.input[index] : Eof;
	}

	/// <summary>Consumes the next code point; at the end it returns <see cref="Eof"/> without moving.</summary>
	private char Next() => this.position < this.input.Length ? this.input[this.position++] : Eof;

	private CssToken ConsumeToken()
	{
		this.ConsumeComments();
		char c = this.Next();
		switch (c)
		{
			case Eof:
				return new CssToken(CssTokenType.EndOfFile, string.Empty);
			case '\n':
			case '\t':
			case ' ':
				while (IsWhitespace(this.Peek()))
				{
					this.position++;
				}

				return new CssToken(CssTokenType.Whitespace, " ");
			case '"':
			case '\'':
				return this.ConsumeString(c);
			case '#':
				if (IsIdentChar(this.Peek()) || IsValidEscape(this.Peek(), this.Peek(1)))
				{
					bool isId = WouldStartIdent(this.Peek(), this.Peek(1), this.Peek(2));
					return new CssToken(CssTokenType.Hash, this.ConsumeName(), flag: isId);
				}

				return Delim(c);
			case '(':
				return new CssToken(CssTokenType.LeftParen, "(");
			case ')':
				return new CssToken(CssTokenType.RightParen, ")");
			case '[':
				return new CssToken(CssTokenType.LeftBracket, "[");
			case ']':
				return new CssToken(CssTokenType.RightBracket, "]");
			case '{':
				return new CssToken(CssTokenType.LeftBrace, "{");
			case '}':
				return new CssToken(CssTokenType.RightBrace, "}");
			case ',':
				return new CssToken(CssTokenType.Comma, ",");
			case ':':
				return new CssToken(CssTokenType.Colon, ":");
			case ';':
				return new CssToken(CssTokenType.Semicolon, ";");
			case '+':
			case '.':
				if (WouldStartNumber(c, this.Peek(), this.Peek(1)))
				{
					this.position--;
					return this.ConsumeNumeric();
				}

				return Delim(c);
			case '-':
				if (WouldStartNumber(c, this.Peek(), this.Peek(1)))
				{
					this.position--;
					return this.ConsumeNumeric();
				}

				if (this.Peek() == '-' && this.Peek(1) == '>')
				{
					this.position += 2;
					return new CssToken(CssTokenType.Cdc, "-->");
				}

				if (WouldStartIdent(c, this.Peek(), this.Peek(1)))
				{
					this.position--;
					return this.ConsumeIdentLike();
				}

				return Delim(c);
			case '<':
				if (this.Peek() == '!' && this.Peek(1) == '-' && this.Peek(2) == '-')
				{
					this.position += 3;
					return new CssToken(CssTokenType.Cdo, "<!--");
				}

				return Delim(c);
			case '@':
				if (WouldStartIdent(this.Peek(), this.Peek(1), this.Peek(2)))
				{
					return new CssToken(CssTokenType.AtKeyword, this.ConsumeName());
				}

				return Delim(c);
			case '\\':
				if (IsValidEscape(c, this.Peek()))
				{
					this.position--;
					return this.ConsumeIdentLike();
				}

				return Delim(c);
			default:
				if (IsDigit(c))
				{
					this.position--;
					return this.ConsumeNumeric();
				}

				if (IsIdentStart(c))
				{
					this.position--;
					return this.ConsumeIdentLike();
				}

				return Delim(c);
		}

		static CssToken Delim(char c) => new(CssTokenType.Delim, c.ToString());
	}

	private void ConsumeComments()
	{
		while (this.Peek() == '/' && this.Peek(1) == '*')
		{
			int end = this.input.IndexOf("*/", this.position + 2, StringComparison.Ordinal);
			this.position = end < 0 ? this.input.Length : end + 2;
		}
	}

	private CssToken ConsumeNumeric()
	{
		(double value, string text, bool isInteger) = this.ConsumeNumber();
		if (WouldStartIdent(this.Peek(), this.Peek(1), this.Peek(2)))
		{
			return new CssToken(CssTokenType.Dimension, this.ConsumeName(), value, text, isInteger);
		}

		if (this.Peek() == '%')
		{
			this.position++;
			return new CssToken(CssTokenType.Percentage, string.Empty, value, text, isInteger);
		}

		return new CssToken(CssTokenType.Number, string.Empty, value, text, isInteger);
	}

	private (double Value, string Text, bool IsInteger) ConsumeNumber()
	{
		int start = this.position;
		bool isInteger = true;
		if (this.Peek() == '+' || this.Peek() == '-')
		{
			this.position++;
		}

		while (IsDigit(this.Peek()))
		{
			this.position++;
		}

		if (this.Peek() == '.' && IsDigit(this.Peek(1)))
		{
			isInteger = false;
			this.position += 2;
			while (IsDigit(this.Peek()))
			{
				this.position++;
			}
		}

		char e = this.Peek();
		if (e == 'e' || e == 'E')
		{
			char s = this.Peek(1);
			if (IsDigit(s))
			{
				isInteger = false;
				this.position += 2;
			}
			else if ((s == '+' || s == '-') && IsDigit(this.Peek(2)))
			{
				isInteger = false;
				this.position += 3;
			}

			while (!isInteger && IsDigit(this.Peek()))
			{
				this.position++;
			}
		}

		string text = this.input.Substring(start, this.position - start);
		if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || double.IsInfinity(value))
		{
			value = text.StartsWith("-", StringComparison.Ordinal) ? double.MinValue : double.MaxValue;
		}

		return (value, text, isInteger);
	}

	private CssToken ConsumeIdentLike()
	{
		string name = this.ConsumeName();
		if (this.Peek() == '(')
		{
			this.position++;
			if (string.Equals(name, "url", StringComparison.OrdinalIgnoreCase))
			{
				while (IsWhitespace(this.Peek()) && IsWhitespace(this.Peek(1)))
				{
					this.position++;
				}

				char next = this.Peek();
				char afterSpace = IsWhitespace(next) ? this.Peek(1) : next;
				if (afterSpace == '"' || afterSpace == '\'')
				{
					return new CssToken(CssTokenType.Function, name);
				}

				return this.ConsumeUrl();
			}

			return new CssToken(CssTokenType.Function, name);
		}

		return new CssToken(CssTokenType.Ident, name);
	}

	private CssToken ConsumeString(char quote)
	{
		this.buffer.Clear();
		while (true)
		{
			char c = this.Next();
			if (c == quote || c == Eof)
			{
				return new CssToken(CssTokenType.String, this.buffer.ToString());
			}

			if (c == '\n')
			{
				// Do not consume the newline.
				this.position--;
				return new CssToken(CssTokenType.BadString, string.Empty);
			}

			if (c == '\\')
			{
				char next = this.Peek();
				if (next == Eof)
				{
					continue;
				}

				if (next == '\n')
				{
					this.position++;
					continue;
				}

				this.AppendEscape();
				continue;
			}

			this.buffer.Append(c);
		}
	}

	private CssToken ConsumeUrl()
	{
		this.buffer.Clear();
		while (IsWhitespace(this.Peek()))
		{
			this.position++;
		}

		while (true)
		{
			char c = this.Next();
			if (c == ')' || c == Eof)
			{
				return new CssToken(CssTokenType.Url, this.buffer.ToString());
			}

			if (IsWhitespace(c))
			{
				while (IsWhitespace(this.Peek()))
				{
					this.position++;
				}

				if (this.Peek() == ')' || this.Peek() == Eof)
				{
					if (this.Peek() == ')')
					{
						this.position++;
					}

					return new CssToken(CssTokenType.Url, this.buffer.ToString());
				}

				this.ConsumeBadUrlRemnants();
				return new CssToken(CssTokenType.BadUrl, string.Empty);
			}

			if (c == '"' || c == '\'' || c == '(' || IsNonPrintable(c))
			{
				this.ConsumeBadUrlRemnants();
				return new CssToken(CssTokenType.BadUrl, string.Empty);
			}

			if (c == '\\')
			{
				if (IsValidEscape(c, this.Peek()))
				{
					this.AppendEscape();
					continue;
				}

				this.ConsumeBadUrlRemnants();
				return new CssToken(CssTokenType.BadUrl, string.Empty);
			}

			this.buffer.Append(c);
		}
	}

	private void ConsumeBadUrlRemnants()
	{
		while (true)
		{
			char c = this.Next();
			if (c == ')' || c == Eof)
			{
				return;
			}

			if (IsValidEscape(c, this.Peek()))
			{
				// Consume the escape so that an escaped ")" does not end the token.
				var scratch = new StringBuilder();
				this.ConsumeEscape(scratch);
			}
		}
	}

	private string ConsumeName()
	{
		var builder = new StringBuilder();
		while (true)
		{
			char c = this.Peek();
			if (IsIdentChar(c))
			{
				builder.Append(c);
				this.position++;
			}
			else if (IsValidEscape(c, this.Peek(1)))
			{
				this.position++;
				this.ConsumeEscape(builder);
			}
			else
			{
				return builder.ToString();
			}
		}
	}

	/// <summary>Appends the escape after a "\" that was already consumed into <see cref="buffer"/>.</summary>
	private void AppendEscape() => this.ConsumeEscape(this.buffer);

	/// <summary>§4.3.7: consumes an escaped code point (the "\" was already consumed).</summary>
	private void ConsumeEscape(StringBuilder target)
	{
		char c = this.Next();
		if (c == Eof)
		{
			target.Append(Replacement);
			return;
		}

		if (!IsHexDigit(c))
		{
			target.Append(c);
			return;
		}

		int value = HexValue(c);
		for (int i = 1; i < 6 && IsHexDigit(this.Peek()); i++)
		{
			value = (value * 16) + HexValue(this.Next());
		}

		if (IsWhitespace(this.Peek()))
		{
			this.position++;
		}

		if (value == 0 || (value >= 0xD800 && value <= 0xDFFF) || value > 0x10FFFF)
		{
			target.Append(Replacement);
		}
		else if (value > 0xFFFF)
		{
			target.Append(char.ConvertFromUtf32(value));
		}
		else
		{
			target.Append((char)value);
		}

		static int HexValue(char h) => h <= '9' ? h - '0' : (h | 0x20) - 'a' + 10;
	}
}
