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
/// and no padding, border, letter or word spacing, in the given font only: characters the font does not have are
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
			return new CssTextMetrics(0, 0, []);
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
			var lines = new CssTextLine[layout.LineCount];
			for (int k = 0; k < lines.Length; k++)
			{
				TextLayout.LineInfo line = layout.GetLineInfo(k);
				lines[k] = new CssTextLine(line.SourceStart, line.SourceEnd - line.SourceStart, line.Width, line.Top, line.Height, line.Baseline);
			}

			return new CssTextMetrics(layout.Size.Width, layout.Size.Height, lines);
		}
		finally
		{
			TextLayout.Return(layout);
		}
	}
}
