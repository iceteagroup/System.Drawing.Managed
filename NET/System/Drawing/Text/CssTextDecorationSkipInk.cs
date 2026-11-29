// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Text;

/// <summary>
/// The CSS <c>text-decoration-skip-ink</c> property: whether underlines are interrupted where they would cross glyph
/// ink (descenders). The default of <see cref="CssTextOptions.TextDecorationSkipInk"/> is <see cref="None"/>, unlike
/// CSS (<c>auto</c>), so that underlines drawn before the property was supported do not change.
/// </summary>
public enum CssTextDecorationSkipInk
{
	/// <summary><c>none</c>: underlines are continuous.</summary>
	None = 0,

	/// <summary><c>auto</c>: underlines skip the glyph ink, with a gap.</summary>
	Auto = 1,
}
