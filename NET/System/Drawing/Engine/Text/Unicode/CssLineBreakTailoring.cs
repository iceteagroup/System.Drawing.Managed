// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Unicode;

/// <summary>
/// The line breaking of the CSS layout (<c>line-break: auto</c>, <c>word-break: normal</c>) as Chromium does it: UAX #14
/// with the differences measured by the comparison harness of <c>tools/CssTextCompare</c>.
/// </summary>
/// <remarks>
/// Chromium does not break after a solidus before a letter (<c>slash/separated/paths</c>,
/// <c>https://example.com/a/b</c> stay whole), which the default rules allow.
/// </remarks>
internal sealed class CssLineBreakTailoring : LineBreakTailoring
{
	// The instances per word-break and hyphens mode (index: 3 * word-break + hyphens); the first is Instance.
	private static readonly CssLineBreakTailoring[] Variants = CreateVariants();

	private readonly Layout.CssWordBreakMode wordBreak;
	private readonly bool noSoftHyphenBreaks;

	private CssLineBreakTailoring(Layout.CssWordBreakMode wordBreak = Layout.CssWordBreakMode.Normal, bool noSoftHyphenBreaks = false)
	{
		this.wordBreak = wordBreak;
		this.noSoftHyphenBreaks = noSoftHyphenBreaks;
	}

	/// <summary>Gets the shared instance (<c>word-break: normal</c>, soft hyphens break).</summary>
	public static CssLineBreakTailoring Instance => Variants[0];

	/// <summary>
	/// Returns the tailoring for CSS <c>word-break</c> and <c>hyphens</c>: <see cref="Instance"/> for <c>normal</c> and
	/// SDM's soft hyphen breaks.
	/// </summary>
	/// <param name="wordBreak">The CSS <c>word-break</c> property.</param>
	/// <param name="hyphens">The CSS <c>hyphens</c> property.</param>
	/// <returns>The tailoring.</returns>
	public static CssLineBreakTailoring For(Layout.CssWordBreakMode wordBreak, Layout.CssHyphensMode hyphens)
		=> Variants[(3 * (int)wordBreak) + (hyphens == Layout.CssHyphensMode.None ? 1 : 0)];

	/// <inheritdoc/>
	public override LineBreakClass ResolveClass(int codePoint, LineBreakClass lineBreakClass)
	{
		// hyphens: none: a soft hyphen is not a break opportunity.
		if (codePoint == 0xAD && this.noSoftHyphenBreaks)
		{
			return LineBreakClass.GL;
		}

		return this.wordBreak switch
		{
			// break-all: letters and numbers break like ideographs (CSS Text 3, 5.2).
			Layout.CssWordBreakMode.BreakAll when lineBreakClass is LineBreakClass.AL or LineBreakClass.HL or LineBreakClass.NU or LineBreakClass.AI or LineBreakClass.SA => LineBreakClass.ID,

			// keep-all: ideographs and Hangul do not break between themselves, like letters.
			Layout.CssWordBreakMode.KeepAll when lineBreakClass is LineBreakClass.ID or LineBreakClass.H2 or LineBreakClass.H3 or LineBreakClass.JL or LineBreakClass.JV or LineBreakClass.JT => LineBreakClass.AL,
			_ => lineBreakClass,
		};
	}

	/// <inheritdoc/>
	public override LineBreakKind AdjustBreak(LineBreakClass before, LineBreakClass after, LineBreakKind kind)
		=> before == LineBreakClass.SY && after is LineBreakClass.AL or LineBreakClass.HL ? LineBreakKind.None : kind;

	private static CssLineBreakTailoring[] CreateVariants()
	{
		var result = new CssLineBreakTailoring[9];
		for (int w = 0; w < 3; w++)
		{
			for (int h = 0; h < 2; h++)
			{
				result[(3 * w) + h] = new CssLineBreakTailoring((Layout.CssWordBreakMode)w, h == 1);
			}
		}

		return result;
	}
}
