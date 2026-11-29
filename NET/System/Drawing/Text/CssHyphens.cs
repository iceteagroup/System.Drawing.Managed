// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Text;

/// <summary>
/// The CSS <c>hyphens</c> property: whether soft hyphens (U+00AD) break lines, showing a hyphen. Without it
/// (<see cref="CssTextOptions.Hyphens"/> null) a soft hyphen breaks a line without showing a hyphen, as before the
/// property was supported.
/// </summary>
public enum CssHyphens
{
	/// <summary><c>none</c>: soft hyphens do not break lines.</summary>
	None = 0,

	/// <summary>
	/// <c>manual</c> (the CSS initial value): a line may break at a soft hyphen, and then ends with a hyphen (U+2010 when
	/// the font has it, else U+002D) that must fit the line.
	/// </summary>
	Manual = 1,
}
