// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Layout;

namespace System.Drawing.Text;

/// <summary>
/// Measures text as <see cref="Graphics.MeasureString(string, Font, SizeF, StringFormat)"/> does, without a
/// <see cref="Graphics"/>. This is an extension of System.Drawing.Managed.
/// </summary>
/// <remarks>
/// <para>
/// The result is that of a new <see cref="Graphics"/> of an image with the resolution <c>dpi</c>: sizes are in pixels
/// (<see cref="Graphics.PageUnit"/> <see cref="GraphicsUnit.Display"/>, <see cref="Graphics.PageScale"/> 1), and the
/// layout is the default <see cref="Graphics.TextLayoutMode"/> of the process, without
/// <see cref="Graphics.CssTextOptions"/>. The resolution only matters to fonts in points, inches, millimeters or document
/// units: fonts in <see cref="GraphicsUnit.Pixel"/> or <see cref="GraphicsUnit.World"/> measure the same at any.
/// </para>
/// <para>
/// The <see cref="Graphics.TextRenderingHint"/> and the transformation are not parameters because
/// <c>Graphics.MeasureString</c> does not depend on them. For a <see cref="Graphics"/> with another page unit, page scale,
/// layout mode or CSS options, and for a printer, use its own <c>MeasureString</c>. For the layout of a browser use
/// <see cref="CssTextMeasurer"/>.
/// </para>
/// <para>The methods are thread-safe.</para>
/// </remarks>
public static class TextMeasurer
{
	/// <summary>Measures <paramref name="text"/> in <paramref name="font"/>.</summary>
	/// <param name="text">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="width">The width the lines wrap in, in pixels; 0 for no wrapping.</param>
	/// <param name="format">The format, or <see langword="null"/> for the default one.</param>
	/// <param name="dpi">The resolution of the surface the text is for, in dots per inch.</param>
	/// <returns>The size in pixels (empty for an empty text).</returns>
	/// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="dpi"/> is not a positive, finite number.</exception>
	public static SizeF MeasureString(string? text, Font font, float width = 0, StringFormat? format = null, float dpi = 96)
		=> MeasureString(text, font, new SizeF(width, 0), format, out _, out _, dpi);

	/// <summary>Measures <paramref name="text"/> in <paramref name="font"/> within a layout area.</summary>
	/// <param name="text">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="layoutArea">The maximum size of the text, in pixels; a width or height of 0 is no limit.</param>
	/// <param name="format">The format, or <see langword="null"/> for the default one.</param>
	/// <param name="dpi">The resolution of the surface the text is for, in dots per inch.</param>
	/// <returns>The size in pixels (empty for an empty text).</returns>
	/// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="dpi"/> is not a positive, finite number.</exception>
	public static SizeF MeasureString(string? text, Font font, SizeF layoutArea, StringFormat? format = null, float dpi = 96)
		=> MeasureString(text, font, layoutArea, format, out _, out _, dpi);

	/// <summary>
	/// Measures <paramref name="text"/> in <paramref name="font"/> within a layout area, and returns how much of it fits.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="layoutArea">The maximum size of the text, in pixels; a width or height of 0 is no limit.</param>
	/// <param name="format">The format, or <see langword="null"/> for the default one.</param>
	/// <param name="charactersFitted">The number of characters that fit in the layout area.</param>
	/// <param name="linesFilled">The number of lines that fit in the layout area.</param>
	/// <param name="dpi">The resolution of the surface the text is for, in dots per inch.</param>
	/// <returns>The size in pixels (empty for an empty text).</returns>
	/// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="dpi"/> is not a positive, finite number.</exception>
	public static SizeF MeasureString(
		string? text,
		Font font,
		SizeF layoutArea,
		StringFormat? format,
		out int charactersFitted,
		out int linesFilled,
		float dpi = 96)
	{
		Arguments.ThrowIfNull(font);
		if (!(dpi > 0) || !MathCompat.IsFinite(dpi))
		{
			throw new ArgumentOutOfRangeException(nameof(dpi));
		}

		return Measure(text, font, font.GetSizeInPixels(dpi), layoutArea, format, TextLayoutBridge.DefaultTextLayoutMode, null, out charactersFitted, out linesFilled);
	}

	/// <summary>
	/// Measures a text at an em size: the measurement of this class and of <c>Graphics.MeasureString</c>.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="font">The font.</param>
	/// <param name="emSize">The em size in layout units.</param>
	/// <param name="layoutArea">The maximum size of the text, in layout units.</param>
	/// <param name="format">The format, or <see langword="null"/> for the default one.</param>
	/// <param name="mode">The layout mode.</param>
	/// <param name="options">The CSS properties, or <see langword="null"/> for the defaults of a <see cref="Graphics"/>.</param>
	/// <param name="charactersFitted">The number of characters that fit in the layout area.</param>
	/// <param name="linesFilled">The number of lines that fit in the layout area.</param>
	/// <returns>The size in layout units.</returns>
	internal static SizeF Measure(
		string? text,
		Font font,
		float emSize,
		SizeF layoutArea,
		StringFormat? format,
		TextLayoutMode mode,
		CssTextOptions? options,
		out int charactersFitted,
		out int linesFilled)
	{
		charactersFitted = 0;
		linesFilled = 0;
		if (text is null || text.Length == 0)
		{
			return SizeF.Empty;
		}

		// One line of printable ASCII in the default format without a limit: the sum of the advances, without a layout.
		if (format is null && options is null && mode != TextLayoutMode.Css
			&& !(layoutArea.Width > 0 && MathCompat.IsFinite(layoutArea.Width)) && !(layoutArea.Height > 0 && MathCompat.IsFinite(layoutArea.Height))
			&& font.LetterSpacing == 0 && !font.ShouldSerializeLineHeight()
			&& TextLayout.TryMeasureSimpleLine(text, font.Face, emSize, out SizeF simple))
		{
			charactersFitted = text.Length;
			linesFilled = 1;
			return simple;
		}

		TextLayout layout = TextLayout.Rent();
		try
		{
			layout.Run(
				text,
				TextLayoutBridge.CreateLayoutFont(font, emSize),
				new RectangleF(PointF.Empty, layoutArea),
				TextLayoutBridge.ToLayoutFormat(format, mode, TextLayoutBridge.GetUnitsPerCssPixel(font, emSize), options));
			charactersFitted = layout.CharactersFitted;
			linesFilled = layout.LinesFilled;
			return layout.Size;
		}
		finally
		{
			TextLayout.Return(layout);
		}
	}
}
