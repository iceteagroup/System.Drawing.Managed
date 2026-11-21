// Copyright (c) Ice Tea Group LLC.

using System.Globalization;

namespace System.Drawing.Text;

/// <summary>
/// The CSS <c>line-height</c> property: <see cref="Normal"/> (from the font's metrics), a number (a multiple of the
/// font size) or a length in CSS pixels.
/// </summary>
public readonly struct CssLineHeight : IEquatable<CssLineHeight>
{
	private readonly byte kind;

	private CssLineHeight(byte kind, float value)
	{
		this.kind = kind;
		this.Value = value;
	}

	/// <summary>
	/// Gets the <c>normal</c> line height: the font's ascent, descent and line gap (<c>hhea</c>, or the <c>OS/2</c>
	/// typographic metrics when the font sets USE_TYPO_METRICS), each rounded to whole pixels.
	/// </summary>
	public static CssLineHeight Normal => default;

	/// <summary>Gets a value indicating whether this is <c>normal</c>.</summary>
	public bool IsNormal => this.kind == 0;

	/// <summary>Gets a value indicating whether <see cref="Value"/> is a multiple of the font size (a CSS number).</summary>
	public bool IsNumber => this.kind == 1;

	/// <summary>Gets a value indicating whether <see cref="Value"/> is a length in CSS pixels.</summary>
	public bool IsPixels => this.kind == 2;

	/// <summary>Gets the number or the length (0 for <see cref="Normal"/>).</summary>
	public float Value { get; }

	/// <summary>Determines whether two line heights are equal.</summary>
	/// <param name="left">The first line height.</param>
	/// <param name="right">The second line height.</param>
	/// <returns><see langword="true"/> when they are equal.</returns>
	public static bool operator ==(CssLineHeight left, CssLineHeight right) => left.Equals(right);

	/// <summary>Determines whether two line heights differ.</summary>
	/// <param name="left">The first line height.</param>
	/// <param name="right">The second line height.</param>
	/// <returns><see langword="true"/> when they differ.</returns>
	public static bool operator !=(CssLineHeight left, CssLineHeight right) => !left.Equals(right);

	/// <summary>Returns a line height that is a multiple of the font size (CSS <c>line-height: 1.2</c>).</summary>
	/// <param name="factor">The multiple, at least 0.</param>
	/// <returns>The line height.</returns>
	public static CssLineHeight FromNumber(float factor)
		=> MathCompat.IsFinite(factor) && factor >= 0 ? new CssLineHeight(1, factor) : throw new ArgumentOutOfRangeException(nameof(factor));

	/// <summary>Returns a line height in CSS pixels (CSS <c>line-height: 20px</c>).</summary>
	/// <param name="pixels">The length, at least 0.</param>
	/// <returns>The line height.</returns>
	public static CssLineHeight FromPixels(float pixels)
		=> MathCompat.IsFinite(pixels) && pixels >= 0 ? new CssLineHeight(2, pixels) : throw new ArgumentOutOfRangeException(nameof(pixels));

	/// <summary>
	/// Parses a CSS <c>line-height</c> value: <c>normal</c>, a number (<c>1.2</c>), a length in <c>px</c> or a
	/// percentage of the font size (<c>120%</c>).
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns>The line height.</returns>
	/// <exception cref="FormatException">The value is not one of these forms.</exception>
	public static CssLineHeight Parse(string value)
	{
		Arguments.ThrowIfNull(value);
		string s = value.Trim();
		if (s.Equals("normal", StringComparison.OrdinalIgnoreCase))
		{
			return Normal;
		}

		NumberStyles styles = NumberStyles.Float;
		if (s.EndsWith("px", StringComparison.OrdinalIgnoreCase)
			&& float.TryParse(s.Substring(0, s.Length - 2), styles, CultureInfo.InvariantCulture, out float px) && px >= 0)
		{
			return FromPixels(px);
		}

		if (s.EndsWith('%') && float.TryParse(s.Substring(0, s.Length - 1), styles, CultureInfo.InvariantCulture, out float percent) && percent >= 0)
		{
			return FromNumber(percent / 100F);
		}

		if (float.TryParse(s, styles, CultureInfo.InvariantCulture, out float number) && number >= 0)
		{
			return FromNumber(number);
		}

		throw new FormatException("Not a CSS line-height: " + value);
	}

	/// <inheritdoc/>
	public bool Equals(CssLineHeight other) => this.kind == other.kind && this.Value.Equals(other.Value);

	/// <inheritdoc/>
	public override bool Equals(object? obj) => obj is CssLineHeight other && this.Equals(other);

	/// <inheritdoc/>
	public override int GetHashCode() => HashCode.Combine(this.kind, this.Value);

	/// <summary>Returns the CSS form of the value (<c>normal</c>, <c>1.2</c> or <c>20px</c>).</summary>
	/// <returns>The CSS value.</returns>
	public override string ToString() => this.kind switch
	{
		1 => this.Value.ToString(CultureInfo.InvariantCulture),
		2 => this.Value.ToString(CultureInfo.InvariantCulture) + "px",
		_ => "normal",
	};
}
