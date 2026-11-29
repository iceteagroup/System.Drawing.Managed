// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// Font metrics in font design units with the meaning GDI+ gives them in <c>FontFamily</c> and <c>Font</c>.
/// </summary>
/// <remarks>
/// <para>Rules (Windows GDI TEXTMETRIC derivation for TrueType/OpenType fonts, used by GDI+):</para>
/// <list type="bullet">
/// <item><see cref="EmHeight"/> = <c>head.unitsPerEm</c>.</item>
/// <item><see cref="CellAscent"/> = <c>OS/2.usWinAscent</c>, <see cref="CellDescent"/> = <c>OS/2.usWinDescent</c>.
/// Without OS/2 (or with a 68-byte version 0 table lacking them, or both zero): <c>hhea.ascender</c> and
/// <c>-hhea.descender</c>. When <c>OS/2.fsSelection</c> sets <c>USE_TYPO_METRICS</c> (bit 7) and the typo metrics
/// are not zero: <c>sTypoAscender</c> and <c>-sTypoDescender</c>, with <c>sTypoLineGap</c> as the external leading
/// (verified against GDI+ 10.0.26100: Noto Sans Devanagari and Noto Sans Arabic, corpus <c>text/complex-*</c>).</item>
/// <item><see cref="ExternalLeading"/> = max(0, <c>hhea.lineGap</c> - ((winAscent + winDescent) -
/// (hhea.ascender - hhea.descender))), the GDI <c>tmExternalLeading</c> formula.</item>
/// <item><see cref="LineSpacing"/> = CellAscent + CellDescent + ExternalLeading (e.g. Arial: 1854 + 434 + 67 = 2355,
/// Tahoma 2049 + 423 + 0 = 2472, Segoe UI 2210 + 514 + 0 = 2724).</item>
/// <item><c>Font.GetHeight(dpi)</c> = LineSpacing × (size in pixels at dpi) / EmHeight; <c>Font.Height</c> rounds
/// that up at the screen resolution.</item>
/// <item>Underline: <c>post.underlinePosition</c>/<c>underlineThickness</c>; strikeout:
/// <c>OS/2.yStrikeoutPosition</c>/<c>yStrikeoutSize</c>, with fallbacks when missing.</item>
/// </list>
/// </remarks>
// GDI+ parity: unverified (the typo line gap: the verified fonts with USE_TYPO_METRICS have sTypoLineGap = 0, and
// their hhea metrics equal the typo metrics)
internal sealed class GdiFontMetrics
{
	/// <summary>Gets the em height (units per em).</summary>
	public int EmHeight { get; internal init; }

	/// <summary>Gets the cell ascent (GDI+ <c>FontFamily.GetCellAscent</c>).</summary>
	public int CellAscent { get; internal init; }

	/// <summary>Gets the cell descent (GDI+ <c>FontFamily.GetCellDescent</c>), positive.</summary>
	public int CellDescent { get; internal init; }

	/// <summary>Gets the external leading (GDI <c>tmExternalLeading</c>).</summary>
	public int ExternalLeading { get; internal init; }

	/// <summary>Gets the line spacing (GDI+ <c>FontFamily.GetLineSpacing</c>).</summary>
	public int LineSpacing { get; internal init; }

	/// <summary>Gets the underline position: distance of the underline's top edge above the baseline (usually negative).</summary>
	public int UnderlinePosition { get; internal init; }

	/// <summary>Gets the underline thickness.</summary>
	public int UnderlineThickness { get; internal init; }

	/// <summary>Gets the strikeout position: distance of the strikeout's bottom edge above the baseline.</summary>
	public int StrikeoutPosition { get; internal init; }

	/// <summary>Gets the strikeout thickness.</summary>
	public int StrikeoutThickness { get; internal init; }

	/// <summary>Gets the x-height (OS/2 v2+, else 0).</summary>
	public int XHeight { get; internal init; }

	/// <summary>Gets the cap height (OS/2 v2+, else 0).</summary>
	public int CapHeight { get; internal init; }

	/// <summary>Gets the average character width (OS/2 xAvgCharWidth).</summary>
	public int AverageCharWidth { get; internal init; }

	/// <summary>Gets the largest advance width (hhea).</summary>
	public int MaxAdvanceWidth { get; internal init; }

	/// <summary>Gets the italic angle in degrees (post), negative for right-leaning italics.</summary>
	public float ItalicAngle { get; internal init; }

	/// <summary>Computes the metrics of <paramref name="face"/>.</summary>
	public static GdiFontMetrics Compute(OpenTypeFace face)
	{
		Arguments.ThrowIfNull(face);
		return Compute(face.UnitsPerEm, face.Hhea, face.Os2, face.Post);
	}

	/// <summary>
	/// Computes the metrics from the tables they come from, which the font index reads without loading the face
	/// (<see cref="FontFaceInfo.Metrics"/>).
	/// </summary>
	/// <param name="upem">The units per em (head).</param>
	/// <param name="hhea">The horizontal header.</param>
	/// <param name="os2">The OS/2 table, if any.</param>
	/// <param name="post">The post table, if any.</param>
	/// <returns>The metrics.</returns>
	public static GdiFontMetrics Compute(int upem, HorizontalHeaderTable hhea, Os2Table? os2, PostTable? post)
	{
		int ascent, descent;
		int? typoGap = null;
		if (os2 is { HasTypoAndWinMetrics: true, UseTypoMetrics: true } && os2.TypoAscender - os2.TypoDescender > 0)
		{
			ascent = os2.TypoAscender;
			descent = -os2.TypoDescender;
			typoGap = Math.Max((short)0, os2.TypoLineGap);
		}
		else if (os2 is { HasTypoAndWinMetrics: true } && (os2.WinAscent != 0 || os2.WinDescent != 0))
		{
			ascent = os2.WinAscent;
			descent = os2.WinDescent;
		}
		else
		{
			// GDI+ parity: unverified (fallback for fonts without usWin* metrics)
			ascent = hhea.Ascender;
			descent = -hhea.Descender;
		}

		int hheaHeight = hhea.Ascender - hhea.Descender;
		int leading = typoGap ?? Math.Max(0, hhea.LineGap - ((ascent + descent) - hheaHeight));

		int underlineThickness = post is { UnderlineThickness: > 0 } p ? p.UnderlineThickness : Math.Max(1, upem / 14);
		int underlinePosition = post is not null && (post.UnderlinePosition != 0 || post.UnderlineThickness != 0)
			? post.UnderlinePosition
			: -Math.Max(1, descent / 2);

		// GDI+ parity: unverified (strikeout fallbacks when OS/2 yStrikeout* are zero: GDI uses about ascent/3 and the
		// underline thickness)
		int strikeoutThickness = os2 is { StrikeoutSize: > 0 } ? os2.StrikeoutSize : underlineThickness;
		int strikeoutPosition = os2 is { StrikeoutPosition: > 0 } ? os2.StrikeoutPosition : Math.Max(1, ascent / 3);

		return new GdiFontMetrics
		{
			EmHeight = upem,
			CellAscent = ascent,
			CellDescent = descent,
			ExternalLeading = leading,
			LineSpacing = ascent + descent + leading,
			UnderlinePosition = underlinePosition,
			UnderlineThickness = underlineThickness,
			StrikeoutPosition = strikeoutPosition,
			StrikeoutThickness = strikeoutThickness,
			XHeight = os2?.XHeight ?? 0,
			CapHeight = os2?.CapHeight ?? 0,
			AverageCharWidth = os2?.XAvgCharWidth ?? 0,
			MaxAdvanceWidth = hhea.AdvanceMax,
			ItalicAngle = post?.ItalicAngle ?? 0,
		};
	}

	/// <summary>
	/// Converts a font size to pixels at <paramref name="dpi"/> (GDI+: World and Pixel sizes are already pixels).
	/// </summary>
	/// <exception cref="ArgumentException">The unit is <see cref="FontSizeUnit.Display"/>, which GDI+ fonts
	/// reject.</exception>
	public static float SizeInPixels(float size, FontSizeUnit unit, float dpi)
		=> unit switch
		{
			FontSizeUnit.World or FontSizeUnit.Pixel => size,
			FontSizeUnit.Point => size * dpi / 72F,
			FontSizeUnit.Inch => size * dpi,
			FontSizeUnit.Document => size * dpi / 300F,
			FontSizeUnit.Millimeter => size * dpi / 25.4F,
			_ => throw new ArgumentException("Parameter is not valid.", nameof(unit)),
		};

	/// <summary>Returns the line spacing in the font's own size unit (GDI+ <c>Font.GetHeight()</c> scaled by em size).</summary>
	public float GetLineSpacing(float emSize) => this.LineSpacing * emSize / this.EmHeight;

	/// <summary>Returns GDI+ <c>Font.GetHeight(dpi)</c>: the line spacing in pixels at <paramref name="dpi"/>.</summary>
	public float GetHeight(float emSize, FontSizeUnit unit, float dpi) => this.LineSpacing * SizeInPixels(emSize, unit, dpi) / this.EmHeight;

	/// <summary>Returns GDI+ <c>Font.Height</c>: <see cref="GetHeight"/> at <paramref name="dpi"/>, rounded up.</summary>
	// GDI+ parity: unverified (Font.Height is documented as the rounded-up line spacing in pixels at the screen DPI)
	public int GetHeightRounded(float emSize, FontSizeUnit unit, float dpi) => (int)MathF.Ceiling(this.GetHeight(emSize, unit, dpi));
}
