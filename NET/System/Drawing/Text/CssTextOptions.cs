// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Text;

/// <summary>
/// The CSS properties <see cref="CssTextMeasurer"/> and <see cref="Graphics.CssTextOptions"/> lay text out with. The
/// defaults are the CSS initial values (<c>white-space: normal</c>, <c>overflow-wrap: normal</c>,
/// <c>line-height: normal</c>, no letter or word spacing, <c>word-break: normal</c>, no font features, variations or
/// palette), except where the CSS initial value would change text laid out before the property was supported
/// (<see cref="Hyphens"/>, <see cref="TextDecorationSkipInk"/>).
/// </summary>
/// <remarks>
/// <para>
/// The properties apply when text is laid out with CSS (<see cref="Graphics.TextLayoutMode"/>
/// <see cref="TextLayoutMode.Css"/>, <see cref="CssTextMeasurer"/>), except the font properties
/// (<see cref="FontFeatureSettings"/>, <see cref="FontVariationSettings"/>, <see cref="FontPalette"/>,
/// <see cref="TextDecorationSkipInk"/>), which choose or draw glyphs and apply to the GDI layout too when set.
/// </para>
/// <para>
/// The class is mutable and not synchronized: change an instance on one thread only. Reading the same instance from
/// several threads (a shared static instance passed to <see cref="CssTextMeasurer.Measure"/> or assigned to
/// <see cref="Graphics.CssTextOptions"/> by many graphics) is safe while nobody changes it;
/// <see cref="Graphics.CssTextOptions"/> copies the values when it is set.
/// </para>
/// </remarks>
public sealed class CssTextOptions
{
	/// <summary>Gets or sets the <c>white-space</c> property (default <see cref="CssWhiteSpace.Normal"/>).</summary>
	public CssWhiteSpace WhiteSpace { get; set; }

	/// <summary>Gets or sets the <c>overflow-wrap</c> property (default <see cref="CssOverflowWrap.Normal"/>).</summary>
	public CssOverflowWrap OverflowWrap { get; set; }

	/// <summary>Gets or sets the <c>line-height</c> property (default <see cref="CssLineHeight.Normal"/>).</summary>
	public CssLineHeight LineHeight { get; set; }

	/// <summary>
	/// Gets or sets the <c>letter-spacing</c> property, in CSS pixels (default 0): the space added after each character.
	/// A non-zero spacing turns the common ligatures off, as browsers do.
	/// </summary>
	public float LetterSpacing { get; set; }

	/// <summary>
	/// Gets or sets the <c>word-spacing</c> property, in CSS pixels (default 0): the space added to each word separator
	/// (space, no-break space).
	/// </summary>
	public float WordSpacing { get; set; }

	/// <summary>Gets or sets the <c>word-break</c> property (default <see cref="CssWordBreak.Normal"/>).</summary>
	public CssWordBreak WordBreak { get; set; }

	/// <summary>
	/// Gets or sets the <c>hyphens</c> property, or null (the default) for SDM's behavior before it was supported: a soft
	/// hyphen breaks a line without showing a hyphen. CSS's initial value is <see cref="CssHyphens.Manual"/>.
	/// </summary>
	public CssHyphens? Hyphens { get; set; }

	/// <summary>Gets or sets the <c>text-align</c> property (default <see cref="CssTextAlign.Auto"/>: the alignment of the format).</summary>
	public CssTextAlign TextAlign { get; set; }

	/// <summary>Gets or sets the <c>text-justify</c> property (default <see cref="CssTextJustify.Auto"/>), for <see cref="CssTextAlign.Justify"/>.</summary>
	public CssTextJustify TextJustify { get; set; }

	/// <summary>
	/// Gets or sets the <c>text-decoration-skip-ink</c> property (default <see cref="CssTextDecorationSkipInk.None"/>,
	/// unlike CSS: underlines drawn before the property was supported do not change). Applies to both layout modes.
	/// </summary>
	public CssTextDecorationSkipInk TextDecorationSkipInk { get; set; }

	/// <summary>
	/// Gets or sets the <c>font-feature-settings</c> property in CSS syntax (<c>"smcp", "tnum" 1, "liga" 0</c>), or null
	/// (the default) for <c>normal</c>. An invalid value is ignored, as in CSS. Applies to both layout modes: in the GDI
	/// layout, text with features set is shaped with them (and without the ligatures browsers turn on by default).
	/// </summary>
	public string? FontFeatureSettings { get; set; }

	/// <summary>
	/// Gets or sets the <c>font-variation-settings</c> property in CSS syntax (<c>"wght" 537, "wdth" 87.5</c>), or null
	/// (the default) for <c>normal</c>: the axis values of variable fonts, clamped to their ranges. An invalid value is
	/// ignored, as in CSS. Applies to both layout modes.
	/// </summary>
	public string? FontVariationSettings { get; set; }

	/// <summary>
	/// Gets or sets the <c>font-palette</c> property: the palette color fonts are drawn with, or null (the default) for
	/// <see cref="CssFontPalette.Normal"/>. Applies to both layout modes.
	/// </summary>
	public CssFontPalette? FontPalette { get; set; }

	/// <summary>
	/// Gets or sets the browser platform whose glyph scaling is reproduced (default <see cref="DefaultPlatform"/>).
	/// </summary>
	public CssTextPlatform Platform { get; set; } = DefaultPlatform;

	/// <summary>
	/// Gets or sets the default <see cref="Platform"/>, also used by <see cref="Graphics.TextLayoutMode"/>
	/// <see cref="TextLayoutMode.Css"/>. Its initial value is the AppContext switch
	/// <c>System.Drawing.Managed.CssTextPlatform</c> (<c>Windows</c> unless set to <c>Linux</c>). Set it at startup.
	/// </summary>
	public static CssTextPlatform DefaultPlatform { get; set; } = ReadDefaultPlatform();

	/// <summary>
	/// Gets or sets the browser engine whose text layout is reproduced (default <see cref="DefaultBrowser"/>). A server
	/// that knows the browser of each session (from its user agent) sets it per measurement.
	/// </summary>
	public CssBrowser Browser { get; set; } = DefaultBrowser;

	/// <summary>
	/// Gets or sets the default <see cref="Browser"/>, also used by <see cref="Graphics.TextLayoutMode"/>
	/// <see cref="TextLayoutMode.Css"/>. Its initial value is the AppContext switch
	/// <c>System.Drawing.Managed.CssTextBrowser</c> (<c>Chromium</c> unless set to <c>Firefox</c>). Set it at startup.
	/// </summary>
	public static CssBrowser DefaultBrowser { get; set; } = ReadDefaultBrowser();

	/// <summary>Returns a copy of these options.</summary>
	/// <returns>The copy.</returns>
	internal CssTextOptions Clone() => new()
	{
		WhiteSpace = this.WhiteSpace,
		OverflowWrap = this.OverflowWrap,
		LineHeight = this.LineHeight,
		Platform = this.Platform,
		Browser = this.Browser,
		LetterSpacing = this.LetterSpacing,
		WordSpacing = this.WordSpacing,
		WordBreak = this.WordBreak,
		Hyphens = this.Hyphens,
		TextAlign = this.TextAlign,
		TextJustify = this.TextJustify,
		TextDecorationSkipInk = this.TextDecorationSkipInk,
		FontFeatureSettings = this.FontFeatureSettings,
		FontVariationSettings = this.FontVariationSettings,
		FontPalette = this.FontPalette,
	};

	private static CssTextPlatform ReadDefaultPlatform()
	{
		object? data = AppContext.GetData("System.Drawing.Managed.CssTextPlatform");
		string? value = data as string ?? data?.ToString();
		return value is not null && value.Trim().Equals("Linux", StringComparison.OrdinalIgnoreCase) ? CssTextPlatform.Linux : CssTextPlatform.Windows;
	}

	private static CssBrowser ReadDefaultBrowser()
	{
		object? data = AppContext.GetData("System.Drawing.Managed.CssTextBrowser");
		string? value = data as string ?? data?.ToString();
		return value is not null && value.Trim().Equals("Firefox", StringComparison.OrdinalIgnoreCase) ? CssBrowser.Firefox : CssBrowser.Chromium;
	}
}
