// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Layout;

/// <summary>The CSS <c>white-space</c> values the CSS layout supports.</summary>
internal enum CssWhiteSpaceMode : byte
{
	/// <summary><c>normal</c>: white space collapses, lines wrap.</summary>
	Normal,

	/// <summary><c>nowrap</c>: white space collapses, lines do not wrap.</summary>
	NoWrap,

	/// <summary><c>pre</c>: white space is preserved, lines do not wrap.</summary>
	Pre,

	/// <summary><c>pre-wrap</c>: white space is preserved, lines wrap.</summary>
	PreWrap,

	/// <summary><c>pre-line</c>: spaces and tabs collapse, line feeds are kept, lines wrap.</summary>
	PreLine,
}

/// <summary>The font scaling of the browser platform the CSS layout reproduces.</summary>
internal enum CssFontScaling : byte
{
	/// <summary>Windows (DirectWrite): the advances scale with the font size.</summary>
	Exact,

	/// <summary>Linux (FreeType, unhinted): the font size is truncated to 1/64 px and the advances rounded to 1/65536 px.</summary>
	FreeType,
}

/// <summary>How a CSS line height is given.</summary>
internal enum CssLineHeightKind : byte
{
	/// <summary><c>normal</c>: from the font's metrics.</summary>
	Normal,

	/// <summary>A multiple of the font size.</summary>
	Number,

	/// <summary>A length in CSS pixels.</summary>
	Pixels,
}

/// <summary>
/// The settings of the CSS text layout (<see cref="TextLayoutFormat.Css"/>): the CSS properties that change the
/// layout of a run of text in one font, and the size of a CSS pixel in layout units.
/// </summary>
/// <summary>The CSS <c>word-break</c> property.</summary>
internal enum CssWordBreakMode : byte
{
	/// <summary><c>normal</c>: the Unicode line breaking rules.</summary>
	Normal,

	/// <summary><c>break-all</c>: lines may break between any two letters.</summary>
	BreakAll,

	/// <summary><c>keep-all</c>: no breaks between the letters of CJK text (only at spaces and punctuation).</summary>
	KeepAll,
}

/// <summary>The CSS <c>hyphens</c> property.</summary>
internal enum CssHyphensMode : byte
{
	/// <summary>SDM's behavior before the property: a soft hyphen is a break opportunity that shows no hyphen.</summary>
	Unset,

	/// <summary><c>none</c>: soft hyphens are not break opportunities.</summary>
	None,

	/// <summary><c>manual</c>: a line that ends at a soft hyphen shows a hyphen.</summary>
	Manual,
}

/// <summary>The CSS <c>text-justify</c> property.</summary>
internal enum CssJustifyMode : byte
{
	/// <summary><c>auto</c>: between words, and between the characters of CJK text (as Chromium).</summary>
	Auto,

	/// <summary><c>inter-word</c>: between words only.</summary>
	InterWord,

	/// <summary><c>inter-character</c>: between characters.</summary>
	InterCharacter,

	/// <summary><c>none</c>: no justification.</summary>
	None,
}

internal sealed class CssLayoutOptions
{
	/// <summary>Gets or sets the CSS <c>letter-spacing</c>, in layout units (added after each character).</summary>
	public float LetterSpacing { get; set; }

	/// <summary>Gets or sets the CSS <c>word-spacing</c>, in layout units (added to each word separator).</summary>
	public float WordSpacing { get; set; }

	/// <summary>Gets or sets the CSS <c>word-break</c> property.</summary>
	public CssWordBreakMode WordBreak { get; set; }

	/// <summary>Gets or sets the CSS <c>hyphens</c> property.</summary>
	public CssHyphensMode Hyphens { get; set; }

	/// <summary>Gets or sets a value indicating whether the lines are justified (CSS <c>text-align: justify</c>).</summary>
	public bool Justify { get; set; }

	/// <summary>Gets or sets the CSS <c>text-justify</c> property.</summary>
	public CssJustifyMode JustifyMode { get; set; }

	/// <summary>Gets or sets a value indicating whether underlines skip the glyph ink (CSS <c>text-decoration-skip-ink: auto</c>).</summary>
	public bool SkipInk { get; set; }

	/// <summary>Gets or sets the OpenType features turned on or off (CSS <c>font-feature-settings</c>), or null.</summary>
	public Shaping.FontFeatureSettings? Features { get; set; }

	/// <summary>Gets or sets the variation axis values (CSS <c>font-variation-settings</c>), or null.</summary>
	public OpenType.FontVariationSettings? Variations { get; set; }

	/// <summary>Gets a value indicating whether the text has spacing (letter or word spacing).</summary>
	public bool HasSpacing => this.LetterSpacing != 0 || this.WordSpacing != 0;

	/// <summary>Gets or sets the <c>white-space</c> property.</summary>
	public CssWhiteSpaceMode WhiteSpace { get; set; } = CssWhiteSpaceMode.PreWrap;

	/// <summary>
	/// Gets or sets a value indicating whether a word that does not fit on a line by itself is broken between grapheme
	/// clusters (<c>overflow-wrap: break-word</c> or <c>anywhere</c>); otherwise it overflows the line.
	/// </summary>
	public bool BreakWords { get; set; }

	/// <summary>Gets or sets how <see cref="LineHeight"/> is given.</summary>
	public CssLineHeightKind LineHeightKind { get; set; }

	/// <summary>Gets or sets the line height: a multiple of the font size or CSS pixels (see <see cref="LineHeightKind"/>).</summary>
	public float LineHeight { get; set; }

	/// <summary>
	/// Gets or sets the layout units per CSS pixel (1 when the layout is in pixels). The CSS layout rounds metrics and
	/// widths in CSS pixels, as the browser does, and maps them back to layout units.
	/// </summary>
	public float UnitsPerPixel { get; set; } = 1F;

	/// <summary>Gets or sets the font scaling of the reproduced browser platform.</summary>
	public CssFontScaling FontScaling { get; set; }

	/// <summary>Gets or sets a value indicating whether the layout reproduces Firefox (Gecko) instead of Chromium.</summary>
	public bool Firefox { get; set; }

	/// <summary>Gets a value indicating whether white space collapses (<c>normal</c>, <c>nowrap</c>, <c>pre-line</c>).</summary>
	public bool CollapsesSpaces => this.WhiteSpace is CssWhiteSpaceMode.Normal or CssWhiteSpaceMode.NoWrap or CssWhiteSpaceMode.PreLine;

	/// <summary>Gets a value indicating whether line feeds break lines (<c>pre</c>, <c>pre-wrap</c>, <c>pre-line</c>).</summary>
	public bool PreservesLineFeeds => this.WhiteSpace is CssWhiteSpaceMode.Pre or CssWhiteSpaceMode.PreWrap or CssWhiteSpaceMode.PreLine;

	/// <summary>Gets a value indicating whether lines wrap (<c>normal</c>, <c>pre-wrap</c>, <c>pre-line</c>).</summary>
	public bool Wraps => this.WhiteSpace is CssWhiteSpaceMode.Normal or CssWhiteSpaceMode.PreWrap or CssWhiteSpaceMode.PreLine;

	/// <summary>Copies the settings of <paramref name="other"/>.</summary>
	/// <param name="other">The settings to copy.</param>
	public void CopyFrom(CssLayoutOptions other)
	{
		this.WhiteSpace = other.WhiteSpace;
		this.BreakWords = other.BreakWords;
		this.LineHeightKind = other.LineHeightKind;
		this.LineHeight = other.LineHeight;
		this.UnitsPerPixel = other.UnitsPerPixel;
		this.FontScaling = other.FontScaling;
		this.Firefox = other.Firefox;
	}
}
