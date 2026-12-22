// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Layout;

namespace System.Drawing.Text;

/// <summary>
/// Measures text as a browser lays it out with CSS: the size and the lines of an element that holds the text in one
/// font, without a <see cref="Graphics"/>. This is an extension of System.Drawing.Managed.
/// </summary>
/// <remarks>
/// <para>
/// The layout follows Chromium, or Firefox with <see cref="CssTextOptions.Browser"/> (see
/// <see cref="TextLayoutMode.Css"/>): fractional advances with kerning and the
/// standard ligatures, CSS white space processing and line breaking (UAX #14), <c>line-height</c> and the rounding of
/// the browser. Sizes are in CSS pixels: a font in <see cref="GraphicsUnit.Pixel"/> (or
/// <see cref="GraphicsUnit.World"/>) has its size in CSS pixels, other units convert at 96 pixels per inch (a 9 pt
/// font is 12 px).
/// </para>
/// <para>
/// The measurement is that of a block with <c>width: <i>maxWidth</i>px</c> (or an inline-block without a maximum width)
/// and no padding or border, in the given font only: characters the font does not have are
/// measured with SDM's fallback fonts, which need not be the browser's.
/// </para>
/// <para>This method is thread-safe.</para>
/// </remarks>
public static class CssTextMeasurer
{
	[ThreadStatic]
	private static TextLayoutFormat? format;

	/// <summary>Measures <paramref name="text"/> laid out with CSS in <paramref name="font"/>.</summary>
	/// <param name="text">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="maxWidth">
	/// The width the lines wrap in, in CSS pixels; 0, a negative value or infinity for no wrapping (the max-content
	/// width).
	/// </param>
	/// <param name="options">The CSS properties, or <see langword="null"/> for the CSS initial values.</param>
	/// <returns>The size and the lines of the text (no lines for an empty text).</returns>
	/// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
	public static CssTextMetrics Measure(string? text, Font font, float maxWidth = float.PositiveInfinity, CssTextOptions? options = null)
	{
		Arguments.ThrowIfNull(font);
		if (text is null || text.Length == 0)
		{
			return new CssTextMetrics(0, 0, [], 0, 0);
		}

		TextLayoutFormat f = format ??= new TextLayoutFormat
		{
			Flags = TextLayoutFlags.NoClip,
			Trimming = TextTrimming.None,
			Css = new CssLayoutOptions(),
		};
		CssLayoutOptions css = f.Css!;
		css.WhiteSpace = TextLayoutBridge.ToWhiteSpaceMode(options?.WhiteSpace ?? CssWhiteSpace.Normal);
		css.BreakWords = options?.OverflowWrap is CssOverflowWrap.BreakWord or CssOverflowWrap.Anywhere;
		TextLayoutBridge.SetLineHeight(css, options?.LineHeight ?? CssLineHeight.Normal);
		css.UnitsPerPixel = 1F;
		css.FontScaling = TextLayoutBridge.ToFontScaling(options?.Platform ?? CssTextOptions.DefaultPlatform);
		css.Firefox = (options?.Browser ?? CssTextOptions.DefaultBrowser) == CssBrowser.Firefox;
		TextLayoutBridge.ApplyTextFeatures(css, options);

		float px = font.Unit is GraphicsUnit.Pixel or GraphicsUnit.World ? font.Size : font.SizeInPoints * 96F / 72F;
		float width = maxWidth > 0 && MathCompat.IsFinite(maxWidth) ? maxWidth : 0F;
		TextLayout layout = TextLayout.Rent();
		try
		{
			layout.Run(text, TextLayoutBridge.CreateLayoutFont(font, px), new RectangleF(0, 0, width, 0), f);
			return CreateMetrics(layout);
		}
		finally
		{
			TextLayout.Return(layout);
		}
	}

	/// <summary>
	/// Measures <paramref name="text"/> laid out with CSS in <paramref name="font"/> with the settings of a
	/// <see cref="StringFormat"/>: tab stops, trimming, hotkey prefixes, alignment, direction, vertical text and the other
	/// flags.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="layoutArea">
	/// The size of the area the text is laid out in, in CSS pixels; a width or height of 0 is no limit. The size of the
	/// text does not include the lines that do not fit in the height.
	/// </param>
	/// <param name="format">The format, or <see langword="null"/> for the default one. Its tab stops are in CSS pixels.</param>
	/// <param name="options">The CSS properties, or <see langword="null"/> for the CSS initial values.</param>
	/// <returns>The size and the lines of the text (no lines for an empty text), and how much of it fits.</returns>
	/// <remarks>
	/// <para>
	/// The result is that of <see cref="Graphics.MeasureString(string, Font, SizeF, StringFormat)"/> at 96 dots per inch
	/// with <see cref="TextLayoutMode.Css"/> and the same <see cref="Graphics.CssTextOptions"/>, without a
	/// <see cref="Graphics"/>.
	/// </para>
	/// <para>
	/// Tabs only advance to the tab stops where white space is preserved (<see cref="CssWhiteSpace.Pre"/>,
	/// <see cref="CssWhiteSpace.PreWrap"/>): with the CSS initial value they collapse to a space, as in a browser.
	/// <see cref="StringFormatFlags.NoWrap"/> keeps the text from wrapping whatever the options are.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
	public static CssTextMetrics Measure(string? text, Font font, SizeF layoutArea, StringFormat? format, CssTextOptions? options = null)
	{
		Arguments.ThrowIfNull(font);
		if (text is null || text.Length == 0)
		{
			return new CssTextMetrics(0, 0, [], 0, 0);
		}

		float px = font.GetSizeInPixels(96F);
		TextLayoutFormat f = TextLayoutBridge.ToLayoutFormat(format, TextLayoutMode.Css, TextLayoutBridge.GetUnitsPerCssPixel(font, px), options ?? new CssTextOptions());
		TextLayout layout = TextLayout.Rent();
		try
		{
			layout.Run(text, TextLayoutBridge.CreateLayoutFont(font, px), new RectangleF(PointF.Empty, layoutArea), f);
			return CreateMetrics(layout);
		}
		finally
		{
			TextLayout.Return(layout);
		}
	}

	private static CssTextMetrics CreateMetrics(TextLayout layout)
	{
		var lines = new CssTextLine[layout.LineCount];
		for (int k = 0; k < lines.Length; k++)
		{
			TextLayout.LineInfo line = layout.GetLineInfo(k);
			lines[k] = new CssTextLine(line.SourceStart, line.SourceEnd - line.SourceStart, line.Width, line.Top, line.Height, line.Baseline);
		}

		return new CssTextMetrics(layout.Size.Width, layout.Size.Height, lines, layout.CharactersFitted, layout.LinesFilled);
	}
}
