// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Css;

/// <summary>
/// The token types of CSS Syntax Level 3, §4.
/// </summary>
internal enum CssTokenType
{
	/// <summary>An identifier.</summary>
	Ident,

	/// <summary>A function name followed by "(".</summary>
	Function,

	/// <summary>"@" followed by a name.</summary>
	AtKeyword,

	/// <summary>"#" followed by a name.</summary>
	Hash,

	/// <summary>A quoted string.</summary>
	String,

	/// <summary>A string interrupted by a newline.</summary>
	BadString,

	/// <summary>An unquoted url(...).</summary>
	Url,

	/// <summary>A malformed unquoted url(...).</summary>
	BadUrl,

	/// <summary>A single code point that is not part of another token.</summary>
	Delim,

	/// <summary>A number.</summary>
	Number,

	/// <summary>A number followed by "%".</summary>
	Percentage,

	/// <summary>A number followed by a unit.</summary>
	Dimension,

	/// <summary>A run of whitespace.</summary>
	Whitespace,

	/// <summary>"&lt;!--".</summary>
	Cdo,

	/// <summary>"--&gt;".</summary>
	Cdc,

	/// <summary>":".</summary>
	Colon,

	/// <summary>";".</summary>
	Semicolon,

	/// <summary>",".</summary>
	Comma,

	/// <summary>"[".</summary>
	LeftBracket,

	/// <summary>"]".</summary>
	RightBracket,

	/// <summary>"(".</summary>
	LeftParen,

	/// <summary>")".</summary>
	RightParen,

	/// <summary>"{".</summary>
	LeftBrace,

	/// <summary>"}".</summary>
	RightBrace,

	/// <summary>The end of the input.</summary>
	EndOfFile,
}

/// <summary>
/// A CSS token.
/// </summary>
internal readonly struct CssToken
{
	/// <summary>
	/// Initializes a new instance of the <see cref="CssToken"/> struct.
	/// </summary>
	/// <param name="type">The token type.</param>
	/// <param name="value">The value (see <see cref="Value"/>).</param>
	/// <param name="number">The numeric value.</param>
	/// <param name="numberText">The source text of the number.</param>
	/// <param name="flag">The type flag (see <see cref="Flag"/>).</param>
	public CssToken(CssTokenType type, string value, double number = 0, string? numberText = null, bool flag = false)
	{
		this.Type = type;
		this.Value = value;
		this.Number = number;
		this.NumberText = numberText;
		this.Flag = flag;
	}

	/// <summary>Gets the token type.</summary>
	public CssTokenType Type { get; }

	/// <summary>
	/// Gets the value with escapes decoded: the name of an ident, function, at-keyword or hash; the text of a
	/// string or url; the code point of a delim; the unit of a dimension. Empty for the other types.
	/// </summary>
	public string Value { get; }

	/// <summary>Gets the numeric value of a number, percentage or dimension.</summary>
	public double Number { get; }

	/// <summary>Gets the source representation of the number of a number, percentage or dimension.</summary>
	public string? NumberText { get; }

	/// <summary>Gets the type flag: "id" for a hash token, "integer" for a numeric token.</summary>
	public bool Flag { get; }

	/// <summary>Returns true when this is a delim token with the given code point.</summary>
	public bool IsDelim(char c) => this.Type == CssTokenType.Delim && this.Value.Length == 1 && this.Value[0] == c;

	/// <summary>Returns true when this is an ident token with the given name (ASCII case-insensitive).</summary>
	public bool IsIdent(string name) => this.Type == CssTokenType.Ident && string.Equals(this.Value, name, StringComparison.OrdinalIgnoreCase);

	/// <inheritdoc/>
	public override string ToString() => this.Type + "(" + (this.NumberText ?? string.Empty) + this.Value + ")";
}
