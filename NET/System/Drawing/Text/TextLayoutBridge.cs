// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Layout;
using System.Drawing.Engine.Text.OpenType;

namespace System.Drawing.Text;

/// <summary>
/// Converts the public text types (<see cref="StringFormat"/>, <see cref="Font"/>) to the engine layout types.
/// </summary>
internal static class TextLayoutBridge
{
	/// <summary>The name of the AppContext switch that turns pair kerning on for the typographic layout.</summary>
	public const string TypographicKerningSwitch = "System.Drawing.Managed.TypographicKerning";

	/// <summary>
	/// The name of the AppContext switch that keeps glyph advances fractional with the grid-fitting text rendering
	/// hints (see <see cref="FractionalGridFitAdvances"/>).
	/// </summary>
	public const string FractionalGridFitAdvancesSwitch = "System.Drawing.Managed.FractionalGridFitAdvances";

	/// <summary>
	/// The name of the AppContext switch that sets the default <see cref="Graphics.TextLayoutMode"/>: a string,
	/// <c>Gdi</c> (the default) or <c>Css</c>.
	/// </summary>
	public const string TextLayoutModeSwitch = "System.Drawing.Managed.TextLayoutMode";

	[ThreadStatic]
	private static TextLayoutFormat? scratch;

	[ThreadStatic]
	private static TextLayoutFormat? cssDefaultScratch;

	[ThreadStatic]
	private static CssLayoutOptions? cssScratch;

	// The GDI default format with font settings (TextLayoutFormat.Default is shared and never changed).
	[ThreadStatic]
	private static TextLayoutFormat? gdiDefaultScratch;

	[ThreadStatic]
	private static TextFontSettings? fontSettingsScratch;

	/// <summary>
	/// Gets or sets the default <see cref="Graphics.TextLayoutMode"/> of the process. Read once from the
	/// <see cref="TextLayoutModeSwitch"/> AppContext switch; the setter is for tests.
	/// </summary>
	public static TextLayoutMode DefaultTextLayoutMode { get; set; } = ReadTextLayoutMode();

	/// <summary>
	/// Gets or sets a value indicating whether the grid-fitting text rendering hints (<c>SystemDefault</c>,
	/// <c>SingleBitPerPixelGridFit</c>, <c>AntiAliasGridFit</c>, <c>ClearTypeGridFit</c>) keep the glyph advances and
	/// positions fractional, as <c>AntiAlias</c> does, while the glyphs are still hinted and the baselines still on whole
	/// pixels. Off by default (GDI+ places each glyph on a whole pixel, which spaces letters unevenly). Read once from
	/// the <see cref="FractionalGridFitAdvancesSwitch"/> AppContext switch; the setter is for tests.
	/// </summary>
	public static bool FractionalGridFitAdvances { get; set; } = AppContext.TryGetSwitch(FractionalGridFitAdvancesSwitch, out bool enabled) && enabled;

	/// <summary>
	/// Gets a value indicating whether the typographic layout (<see cref="StringFormat.GenericTypographic"/> and its
	/// copies) applies pair kerning for the whole process. GDI+ never kerns, so this is off by default. Internal
	/// callers that need browser-like text (the SVG renderer) set <see cref="StringFormat.Kerning"/> on their own format
	/// instead, which leaves every other caller on the GDI+ behaviour.
	/// </summary>
	/// <remarks>
	/// Read once: <see cref="AppContext.TryGetSwitch"/> takes a process-wide lock, too costly for every DrawString and
	/// MeasureString call when many threads draw text.
	/// </remarks>
	private static bool TypographicKerning { get; } = AppContext.TryGetSwitch(TypographicKerningSwitch, out bool enabled) && enabled;

	/// <summary>
	/// Returns the layout format of <paramref name="format"/>; <see langword="null"/> is the GDI+ default format.
	/// The returned object is a per-thread instance: use it before the next call on the same thread.
	/// </summary>
	/// <param name="format">The format.</param>
	/// <returns>The layout format.</returns>
	public static TextLayoutFormat ToLayoutFormat(StringFormat? format)
	{
		if (format is null)
		{
			return TextLayoutFormat.Default;
		}

		TextLayoutFormat result = scratch ??= new TextLayoutFormat();
		result.Flags = (TextLayoutFlags)format.FormatFlags;
		result.Alignment = (TextAlignment)format.Alignment;
		result.LineAlignment = (TextAlignment)format.LineAlignment;
		result.Trimming = (TextTrimming)format.Trimming;
		result.HotkeyPrefix = (HotkeyPrefixMode)format.HotkeyPrefix;
		result.IsTypographic = format.IsTypographic;
		result.FirstTabOffset = format.FirstTabOffset;
		result.TabStops = format.TabStops;
		result.Kerning = format.Kerning || (format.IsTypographic && TypographicKerning);
		result.Css = null;
		result.FontSettings = null;
		return result;
	}

	/// <summary>
	/// Returns the layout format of <paramref name="format"/> for <paramref name="mode"/>: in
	/// <see cref="TextLayoutMode.Css"/> mode with the CSS settings of the <see cref="Graphics"/>
	/// (<see cref="Graphics.CssTextOptions"/>; <see langword="null"/> is <c>white-space: pre-wrap</c>,
	/// <c>overflow-wrap: break-word</c>, <c>line-height: normal</c>), with <see cref="StringFormatFlags.NoWrap"/>
	/// applied to <c>white-space</c> (see <see cref="ApplyNoWrap"/>). The returned object is a per-thread instance: use
	/// it before the next call on the same thread.
	/// </summary>
	/// <param name="format">The format, or <see langword="null"/> for the default format.</param>
	/// <param name="mode">The layout mode.</param>
	/// <param name="unitsPerPixel">The layout units per CSS pixel (see <see cref="GetUnitsPerCssPixel"/>).</param>
	/// <param name="options">
	/// The CSS properties (a snapshot nobody changes), or <see langword="null"/> for the defaults of a
	/// <see cref="Graphics"/>; ignored unless <paramref name="mode"/> is <see cref="TextLayoutMode.Css"/>.
	/// </param>
	/// <returns>The layout format.</returns>
	public static TextLayoutFormat ToLayoutFormat(StringFormat? format, TextLayoutMode mode, float unitsPerPixel, CssTextOptions? options = null)
	{
		if (mode != TextLayoutMode.Css)
		{
			TextLayoutFormat gdi = ToLayoutFormat(format);
			if (GetFontSettings(options) is not { } settings)
			{
				return gdi;
			}

			// The font settings of CssTextOptions apply to the GDI layout too (on a copy: the default format is shared).
			if (ReferenceEquals(gdi, TextLayoutFormat.Default))
			{
				gdi = gdiDefaultScratch ??= new TextLayoutFormat();
			}

			gdi.FontSettings = settings;
			return gdi;
		}

		TextLayoutFormat result;
		if (format is null)
		{
			result = cssDefaultScratch ??= new TextLayoutFormat();
			result.Flags = 0;
			result.Alignment = TextAlignment.Near;
			result.LineAlignment = TextAlignment.Near;
			result.Trimming = TextTrimming.Character;
			result.HotkeyPrefix = HotkeyPrefixMode.None;
			result.IsTypographic = false;
			result.FirstTabOffset = 0;
			result.TabStops = [];
			result.Kerning = false;
		}
		else
		{
			result = ToLayoutFormat(format);
		}

		CssLayoutOptions css = cssScratch ??= new CssLayoutOptions();
		CssWhiteSpaceMode whiteSpace = options is null ? CssWhiteSpaceMode.PreWrap : ToWhiteSpaceMode(options.WhiteSpace);
		css.WhiteSpace = result.Has(TextLayoutFlags.NoWrap) ? ApplyNoWrap(whiteSpace) : whiteSpace;
		css.BreakWords = options is null || options.OverflowWrap is CssOverflowWrap.BreakWord or CssOverflowWrap.Anywhere;
		SetLineHeight(css, options?.LineHeight ?? CssLineHeight.Normal);
		css.UnitsPerPixel = unitsPerPixel > 0 && MathCompat.IsFinite(unitsPerPixel) ? unitsPerPixel : 1F;
		css.FontScaling = ToFontScaling(options?.Platform ?? CssTextOptions.DefaultPlatform);
		css.Firefox = (options?.Browser ?? CssTextOptions.DefaultBrowser) == CssBrowser.Firefox;
		ApplyTextFeatures(css, options);
		result.Css = css;
		result.FontSettings = null;
		return result;
	}

	/// <summary>
	/// Returns the font settings of <paramref name="options"/> that apply to the GDI layout (font-feature-settings,
	/// font-variation-settings, text-decoration-skip-ink), or null when none is set.
	/// </summary>
	/// <param name="options">The CSS properties, or null.</param>
	/// <returns>The settings (a per-thread instance), or null.</returns>
	private static TextFontSettings? GetFontSettings(CssTextOptions? options)
	{
		if (options is null)
		{
			return null;
		}

		var features = Engine.Text.Shaping.FontFeatureSettings.Parse(options.FontFeatureSettings);
		var variations = Engine.Text.OpenType.FontVariationSettings.Parse(options.FontVariationSettings);
		bool skipInk = options.TextDecorationSkipInk == CssTextDecorationSkipInk.Auto;
		if (features is null && variations is null && !skipInk)
		{
			return null;
		}

		TextFontSettings settings = fontSettingsScratch ??= new TextFontSettings();
		settings.Features = features;
		settings.Variations = variations;
		settings.SkipInk = skipInk;
		return settings;
	}

	/// <summary>
	/// Sets the text properties of <paramref name="options"/> beyond white space and line height on
	/// <paramref name="css"/> (all of them, as the instance is reused): spacing, word breaking, hyphens, justification,
	/// skip-ink, font features and variations. <see cref="CssLayoutOptions.UnitsPerPixel"/> must be set first.
	/// </summary>
	/// <param name="css">The engine options.</param>
	/// <param name="options">The CSS properties, or null for the defaults.</param>
	internal static void ApplyTextFeatures(CssLayoutOptions css, CssTextOptions? options)
	{
		float px = css.UnitsPerPixel;
		css.LetterSpacing = options is not null && MathCompat.IsFinite(options.LetterSpacing) ? options.LetterSpacing * px : 0F;
		css.WordSpacing = options is not null && MathCompat.IsFinite(options.WordSpacing) ? options.WordSpacing * px : 0F;
		css.WordBreak = options?.WordBreak switch
		{
			CssWordBreak.BreakAll => CssWordBreakMode.BreakAll,
			CssWordBreak.KeepAll => CssWordBreakMode.KeepAll,
			_ => CssWordBreakMode.Normal,
		};
		css.Hyphens = options?.Hyphens switch
		{
			CssHyphens.None => CssHyphensMode.None,
			CssHyphens.Manual => CssHyphensMode.Manual,
			_ => CssHyphensMode.Unset,
		};
		css.Justify = options?.TextAlign == CssTextAlign.Justify && options.TextJustify != CssTextJustify.None;
		css.JustifyMode = options?.TextJustify switch
		{
			CssTextJustify.InterWord => CssJustifyMode.InterWord,
			CssTextJustify.InterCharacter => CssJustifyMode.InterCharacter,
			CssTextJustify.None => CssJustifyMode.None,
			_ => CssJustifyMode.Auto,
		};
		css.SkipInk = options?.TextDecorationSkipInk == CssTextDecorationSkipInk.Auto;
		css.Features = Engine.Text.Shaping.FontFeatureSettings.Parse(options?.FontFeatureSettings);
		css.Variations = Engine.Text.OpenType.FontVariationSettings.Parse(options?.FontVariationSettings);
	}

	/// <summary>Returns the engine <c>white-space</c> mode of <paramref name="value"/>.</summary>
	/// <param name="value">The CSS property.</param>
	/// <returns>The engine mode (<c>normal</c> for an unknown value).</returns>
	internal static CssWhiteSpaceMode ToWhiteSpaceMode(CssWhiteSpace value) => value switch
	{
		CssWhiteSpace.NoWrap => CssWhiteSpaceMode.NoWrap,
		CssWhiteSpace.Pre => CssWhiteSpaceMode.Pre,
		CssWhiteSpace.PreWrap => CssWhiteSpaceMode.PreWrap,
		CssWhiteSpace.PreLine => CssWhiteSpaceMode.PreLine,
		_ => CssWhiteSpaceMode.Normal,
	};

	/// <summary>
	/// Applies <see cref="StringFormatFlags.NoWrap"/> to a <c>white-space</c> value: the value that keeps its white space
	/// processing and does not wrap. <c>normal</c> becomes <c>nowrap</c>, <c>pre-wrap</c> becomes <c>pre</c>; <c>pre-line</c>
	/// stays (its spaces collapse and line feeds break lines, the layout does not wrap with the flag); <c>nowrap</c>
	/// and <c>pre</c> do not wrap anyway.
	/// </summary>
	/// <param name="value">The <c>white-space</c> value.</param>
	/// <returns>The value without soft wrapping.</returns>
	internal static CssWhiteSpaceMode ApplyNoWrap(CssWhiteSpaceMode value) => value switch
	{
		CssWhiteSpaceMode.Normal => CssWhiteSpaceMode.NoWrap,
		CssWhiteSpaceMode.PreWrap => CssWhiteSpaceMode.Pre,
		_ => value,
	};

	/// <summary>Sets the line height of <paramref name="css"/> to <paramref name="lineHeight"/>.</summary>
	/// <param name="css">The engine settings.</param>
	/// <param name="lineHeight">The CSS <c>line-height</c>.</param>
	internal static void SetLineHeight(CssLayoutOptions css, CssLineHeight lineHeight)
	{
		css.LineHeightKind = lineHeight.IsNumber ? CssLineHeightKind.Number : lineHeight.IsPixels ? CssLineHeightKind.Pixels : CssLineHeightKind.Normal;
		css.LineHeight = lineHeight.Value;
	}

	/// <summary>Returns the engine font scaling of <paramref name="platform"/>.</summary>
	/// <param name="platform">The browser platform.</param>
	/// <returns>The font scaling.</returns>
	internal static CssFontScaling ToFontScaling(CssTextPlatform platform)
		=> platform == CssTextPlatform.Linux ? CssFontScaling.FreeType : CssFontScaling.Exact;

	/// <summary>
	/// Returns the layout units per CSS pixel for a font laid out at <paramref name="emSize"/> layout units: the size
	/// of a font in pixels (or world units) is its size in CSS pixels, other units convert at 96 pixels per inch.
	/// </summary>
	/// <param name="font">The font.</param>
	/// <param name="emSize">The em size in layout units.</param>
	/// <returns>The layout units per CSS pixel.</returns>
	public static float GetUnitsPerCssPixel(Font font, float emSize)
	{
		float px = font.Unit is GraphicsUnit.Pixel or GraphicsUnit.World ? font.Size : font.SizeInPoints * 96F / 72F;
		float result = emSize / px;
		if (!(result > 0) || !MathCompat.IsFinite(result))
		{
			return 1F;
		}

		// The em size and the CSS size come from the font size along different float paths: 10 pt is 13.333333 world
		// units and 13.333332 px, so the ratio is 1.0000001 and a 17 px line measured 17.000002, which Size.Ceiling
		// makes 18 (Wisej QA #3109: Calibri, Cambria and Segoe UI at 10 and 14 pt). Ratios of real units and
		// resolutions (1, 0.75, 1.25, ...) are on a 1/1024 grid: a ratio within float noise of it is taken exactly.
		float snapped = MathF.Round(result * 1024F) / 1024F;
		return MathF.Abs(result - snapped) <= snapped * 4E-6F ? snapped : result;
	}

	private static TextLayoutMode ReadTextLayoutMode()
	{
		object? data = AppContext.GetData(TextLayoutModeSwitch);
		string? value = data as string ?? data?.ToString();
		return value is not null && Enum.TryParse(value.Trim(), ignoreCase: true, out TextLayoutMode mode) && mode is TextLayoutMode.Gdi or TextLayoutMode.Css
			? mode
			: TextLayoutMode.Gdi;
	}

	/// <summary>Returns the layout font of <paramref name="font"/> at <paramref name="emSize"/> layout units.</summary>
	/// <param name="font">The font.</param>
	/// <param name="emSize">The em size in layout (world) units.</param>
	/// <returns>The layout font.</returns>
	public static LayoutFont CreateLayoutFont(Font font, float emSize)
	{
		// The fallback fonts are regular or bold: bold for the weights CSS takes a bold face for.
		FontStyle style = !font.ShouldSerializeWeight() ? font.Style
			: font.Weight >= FontCollectionIndex.BoldWeight ? font.Style | FontStyle.Bold : font.Style & ~FontStyle.Bold;
		return new LayoutFont(
			font.Face,
			emSize,
			font.Underline,
			font.Strikeout,
			FontFallbackSource.Get(style),
			font.LetterSpacing == 0 ? 0F : font.LetterSpacing * (emSize / font.Size),
			font.ShouldSerializeLineHeight() ? font.LineHeight : 0F);
	}

	/// <summary>Returns the layout font of a family and style at <paramref name="emSize"/> layout units.</summary>
	/// <param name="family">The family.</param>
	/// <param name="style">The style.</param>
	/// <param name="emSize">The em size in layout (world) units.</param>
	/// <returns>The layout font.</returns>
	public static LayoutFont CreateLayoutFont(FontFamily family, FontStyle style, float emSize)
		=> new(
			family.GetLayoutFace(style),
			emSize,
			(style & FontStyle.Underline) != 0,
			(style & FontStyle.Strikeout) != 0,
			FontFallbackSource.Get(style));
}
