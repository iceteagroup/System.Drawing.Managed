// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Text;

/// <summary>
/// The browser platform whose glyph scaling the CSS layout reproduces. Chromium lays text out alike on Windows and on
/// Linux without font hinting, except for how the font backend scales glyph advances at sizes that are not a multiple of
/// 1/64 px (13.333 px = 10 pt), where the widths differ by about 0.02%. Firefox (<see cref="CssBrowser.Firefox"/>) differs
/// more between the platforms: its <c>line-height: normal</c> and synthetic bold follow DirectWrite or FreeType.
/// </summary>
public enum CssTextPlatform
{
	/// <summary>
	/// Windows (DirectWrite), the default: the advances scale with the font size truncated to 1/100 px. Also Chromium on
	/// Linux at sizes that are multiples of 1/64 px.
	/// </summary>
	Windows = 0,

	/// <summary>
	/// Linux without font hinting (FreeType): the font size is truncated to 1/64 px before the advances are scaled
	/// (13.333 px text is about 0.01% narrower than on Windows). Chromium on Linux with font hinting (the fontconfig
	/// default of most distributions) places glyphs on whole pixels, which this layout does not reproduce.
	/// </summary>
	Linux = 1,
}
