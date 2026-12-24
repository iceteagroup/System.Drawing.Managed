// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.Shaping;
using System.Drawing.Engine.Text.Unicode;

namespace System.Drawing.Engine.Text.Layout;

/// <summary>
/// The Firefox (Gecko) variant of the CSS text layout (<see cref="CssLayoutOptions.Firefox"/>).
/// </summary>
/// <remarks>
/// <para>Measured Firefox rules (Firefox 155 on Windows and on Linux, with the comparison harness of
/// <c>tools/CssTextCompare</c>):</para>
/// <list type="bullet">
/// <item>Layout positions are app units, 1/60 px. The font size is rounded to app units (13.333 px -> 800/60); on Linux
/// FreeType then rounds it to 1/64 px (13.333 px -> 853/64).</item>
/// <item>Each glyph advance is rounded to app units (half up). On Windows the advance is the font's advance times the
/// size per unit as single precision floats, truncated to 1/65536 px (Liberation Serif 15.7 px "," = 235/60, its
/// exact 235.5/60 rounds down); a space is the font's space advance rounded from double precision (236/60). On Linux
/// FreeType scales the advance to 1/65536 px with the 1/64 px size (as for Chromium on Linux).</item>
/// <item>Synthetic bold widens every glyph. Windows: by 0.25 + 0.75 x size / 48 px (size / 48 px from 48 px on),
/// rounded to app units and added to the rounded advance (a space adds it before rounding). Linux: by the 1/64 px
/// size / 48 truncated to 1/64 px, added to the advance before rounding. On Windows the glyphs of a monospaced font
/// (largest advance not above the <c>OS/2</c> average width) keep their advances; only the space is widened.</item>
/// <item>Kerning and ligatures as Chromium (the <c>kern</c> table value split between the two glyphs), each glyph's
/// kerned advance rounded to app units; a pair split by a soft wrap keeps its kerning.</item>
/// <item><c>line-height: normal</c>, Windows: the ascent and descent (<c>hhea</c>, <c>OS/2</c> typo metrics with
/// USE_TYPO_METRICS) as single precision floats rounded half up to whole pixels plus the line gap rounded up (Arial 16 px:
/// 14 + 3 + 1 = 18; Chromium 18 rounds the gap too, Arial 9 px 8 + 2 + 1 = 11 where Chromium has 10). Linux: the
/// FreeType grid-fitted ascent and descent (rounded up to whole pixels, from the 1/64 px size; with USE_TYPO_METRICS
/// the typo ascent and descent rounded), no line gap, but at least the <c>OS/2</c> typo line height rounded (DejaVu Sans
/// 28 px: 26 + 7 = 33, typo 33.6 -> 34).</item>
/// <item>A number <c>line-height</c> is the font size in app units times the number, a length is rounded to app units
/// (13.333 px x 1.2 = 960/60 = 16 px); the glyphs sit half the leading (truncated to app units) below the line top.</item>
/// <item>A line fits while its width in app units does not exceed the available width rounded to app units. The width
/// of an unconstrained block is its width in app units (no rounding up to 1/64 px).</item>
/// <item>Line breaking is UAX #14 with Firefox's differences (<see cref="FirefoxLineBreakTailoring"/>): a solidus
/// before a letter is a break opportunity (<c>https://|example.com/|path</c>), and so are the other default
/// opportunities Chromium suppresses (<c>a!|b</c>, <c>C:|\Path</c>).</item>
/// </list>
/// </remarks>
internal sealed partial class TextLayout
{
	/// <summary>App units per CSS pixel (Gecko).</summary>
	private const int AppUnitsPerPixel = 60;

	// The kern table halves of the clusters (1/65536 px, see ApplyFirefoxKernTable).
	private long[] firefoxKernIn = new long[64];
	private long[] firefoxKernOut = new long[64];

	/// <summary>Gets a value indicating whether the CSS layout reproduces Firefox.</summary>
	private bool Firefox => this.css is { Firefox: true };

	/// <summary>Rounds half up to an integer.</summary>
	private static long RoundHalfUp(double value) => (long)Math.Floor(value + 0.5);

	/// <summary>Returns the font size in CSS pixels as Firefox uses it: rounded to app units (1/60 px).</summary>
	private double FirefoxFontPixels()
	{
		double px = this.font.EmSize / this.css!.UnitsPerPixel;
		return RoundHalfUp(px * AppUnitsPerPixel) / (double)AppUnitsPerPixel;
	}

	/// <summary>Returns the FreeType size (26.6 fixed point) Firefox on Linux scales glyphs with.</summary>
	private long FirefoxFreeTypeSize() => RoundHalfUp(this.FirefoxFontPixels() * 64.0);

	/// <summary>
	/// Returns the synthetic bold widening of Firefox on Windows, in pixels: 0.25 + 0.75 x size / 48 below 48 px, else
	/// size / 48.
	/// </summary>
	private static double FirefoxBoldOffset(double px) => px < 48 ? 0.25 + (0.75 * px / 48) : px / 48;

	/// <summary>
	/// Returns the advance of <paramref name="glyph"/> in app units as Firefox rounds it (see the remarks of the class),
	/// with <paramref name="kern"/> font units and <paramref name="adjust"/> 1/65536 px of positioning adjustment.
	/// </summary>
	private int FirefoxAdvanceUnits(LayoutFace face, int glyph, int kern = 0, long adjust = 0)
	{
		int units = face.Face.GetAdvanceWidth(glyph);
		int unitsPerEm = face.UnitsPerEm;
		if (kern != 0)
		{
			adjust += this.FirefoxScaleFixed(kern, unitsPerEm);
		}

		if (this.css!.FontScaling == CssFontScaling.FreeType)
		{
			long size26 = this.FirefoxFreeTypeSize();
			long scale = ((size26 << 16) + (unitsPerEm / 2)) / unitsPerEm;
			long advance = ScaleFixed(units * scale) + adjust;
			if (face.SimulateBold)
			{
				advance += (size26 / 48) << 10;
			}

			return (int)RoundHalfUp(advance * (double)AppUnitsPerPixel / 65536.0);
		}

		double px = this.FirefoxFontPixels();
		double bold = face.SimulateBold ? FirefoxBoldOffset(px) : 0;
		if (adjust == 0 && glyph == face.GetGlyph(' '))
		{
			return (int)RoundHalfUp(((units * px / unitsPerEm) + bold) * AppUnitsPerPixel);
		}

		float perUnit = (float)(px / unitsPerEm);
		long fixedAdvance = (long)Math.Floor((float)(units * perUnit) * 65536.0) + adjust;
		// The glyphs of a monospaced font (largest advance not above the average) are not widened, only the space.
		OpenTypeFace font = face.Face;
		if (bold > 0 && font.Hhea.AdvanceMax <= (font.Os2?.XAvgCharWidth ?? 0))
		{
			bold = 0;
		}

		return (int)(RoundHalfUp(fixedAdvance * (double)AppUnitsPerPixel / 65536.0) + RoundHalfUp(bold * AppUnitsPerPixel));
	}

	/// <summary>Scales <paramref name="units"/> font units to 1/65536 px at the Firefox font size.</summary>
	private long FirefoxScaleFixed(int units, int unitsPerEm)
	{
		double px = this.css!.FontScaling == CssFontScaling.FreeType ? this.FirefoxFreeTypeSize() / 64.0 : this.FirefoxFontPixels();
		return RoundHalfUp(units * px * 65536.0 / unitsPerEm);
	}

	/// <summary>Converts a product of font units and a 16.16 scale to 1/65536 px (26.6 rounding as FreeType's FT_MulFix).</summary>
	private static long ScaleFixed(long product) => product >= 0 ? (product + 32) / 64 : -((-product + 32) / 64);

	/// <summary>Returns the advance of <paramref name="glyph"/> in layout units as Firefox rounds it.</summary>
	private float FirefoxAdvance(LayoutFace face, int glyph, int kern = 0)
		=> this.FirefoxAdvanceUnits(face, glyph, kern) / (float)AppUnitsPerPixel * this.css!.UnitsPerPixel;

	/// <summary>
	/// Returns the advance of the shaped cluster headed by <paramref name="head"/> in layout units as Firefox rounds it
	/// (each glyph to app units): the glyphs' GPOS adjustments, plus <paramref name="kernIn"/> on the first glyph and
	/// <paramref name="kernOut"/> on the last (the halves of the <c>kern</c> table pairs, in 1/65536 px).
	/// </summary>
	private float FirefoxClusterAdvance(int head, LayoutFace face, long kernIn = 0, long kernOut = 0)
	{
		bool gpos = face.Face.Gpos is { HasKerning: true };
		int first = this.clusterFirst[head];
		int count = this.clusterCount[head];
		int units = 0;
		for (int k = first; k < first + count; k++)
		{
			ClusterGlyph cg = this.clusterGlyphs[k];
			if (cg.AdvanceUnits == 0 && count > 1)
			{
				continue;
			}

			long adjust = (k == first ? kernIn : 0) + (k == first + count - 1 ? kernOut : 0);
			int kern = gpos ? cg.AdvanceUnits - face.Face.GetAdvanceWidth(cg.Glyph) : 0;
			units += this.FirefoxAdvanceUnits(face, cg.Glyph, kern, adjust);
		}

		return units / (float)AppUnitsPerPixel * this.css!.UnitsPerPixel;
	}

	/// <summary>
	/// Applies the <c>kern</c> table of faces without GPOS kerning as Firefox does (HarfBuzz scales the pair value and
	/// gives each glyph half of it: Arial 32 px "Te", -227 units = -3.546875 px, takes 1/60 px more than halving the
	/// font units); the pairs of one word only (each word is shaped on its own).
	/// </summary>
	private void ApplyFirefoxKernTable()
	{
		int n = this.length;
		Grow(ref this.firefoxKernIn, n);
		Grow(ref this.firefoxKernOut, n);
		Array.Clear(this.firefoxKernIn, 0, n);
		Array.Clear(this.firefoxKernOut, 0, n);
		int previous = -1;
		for (int i = 0; i < n; i++)
		{
			if (this.clusterRole[i] is not (RoleHead or RoleHeadRtl) || this.kinds[i] is not (CharKind.Glyph or CharKind.Space))
			{
				if (this.clusterRole[i] != RoleContinuation && this.kinds[i] != CharKind.Trail)
				{
					previous = -1;
				}

				continue;
			}

			if (previous >= 0 && this.faceOf[previous] == this.faceOf[i] && this.clusterRole[previous] == RoleHead && this.clusterRole[i] == RoleHead
				&& this.chars[previous] != ' ' && this.chars[i] != ' ')
			{
				LayoutFace face = this.faces[this.faceOf[i]];
				if (face.Face.Gpos is not { HasKerning: true })
				{
					int left = this.clusterGlyphs[this.clusterFirst[previous] + this.clusterCount[previous] - 1].Glyph;
					int right = this.clusterGlyphs[this.clusterFirst[i]].Glyph;
					int kern = face.Face.GetKerning(left, right);
					if (kern != 0)
					{
						long scaled = this.FirefoxScaleFixed(kern, face.UnitsPerEm);
						this.firefoxKernOut[previous] = scaled >> 1;
						this.firefoxKernIn[i] = scaled - (scaled >> 1);
					}
				}
			}

			previous = i;
		}

		for (int i = 0; i < n; i++)
		{
			if (this.firefoxKernIn[i] != 0 || this.firefoxKernOut[i] != 0)
			{
				this.advances[i] = this.FirefoxClusterAdvance(i, this.faces[this.faceOf[i]], this.firefoxKernIn[i], this.firefoxKernOut[i]);
			}
		}
	}

	/// <summary>
	/// Returns the ascent, descent and <c>line-height: normal</c> of Firefox in whole pixels (see the remarks of the
	/// class).
	/// </summary>
	private (int Ascent, int Descent, int Line) GetFirefoxNormalMetrics(LayoutFace face)
	{
		(int a, int d, int g) = GetCssVerticalMetrics(face.Face);
		if (this.css!.FontScaling == CssFontScaling.FreeType)
		{
			long size26 = this.FirefoxFreeTypeSize();
			long scale = ((size26 << 16) + (face.UnitsPerEm / 2)) / face.UnitsPerEm;
			double pixelsPerUnit = scale / 65536.0 / 64.0;
			Os2Table? os2 = face.Face.Os2;
			int ascent, descent;
			if (os2 is { HasTypoAndWinMetrics: true } && (os2.FsSelection & 0x80) != 0)
			{
				// USE_TYPO_METRICS: the typo ascent and descent rounded to whole pixels.
				ascent = (int)RoundHalfUp(a * pixelsPerUnit);
				descent = (int)RoundHalfUp(d * pixelsPerUnit);
			}
			else
			{
				// FreeType's grid-fitted size metrics: the scaled ascent and descent rounded up to whole pixels.
				ascent = (int)((MulFix(a, scale) + 63) >> 6);
				descent = (int)((MulFix(d, scale) + 63) >> 6);
			}

			int line = ascent + descent;
			if (os2 is { HasTypoAndWinMetrics: true })
			{
				// The line is at least the typo line height (ascent, descent and line gap) rounded to whole pixels.
				line = Math.Max(line, (int)RoundHalfUp((os2.TypoAscender - os2.TypoDescender + os2.TypoLineGap) * pixelsPerUnit));
			}

			return (ascent, descent, line);
		}

		float perUnit = (float)(this.FirefoxFontPixels() / face.UnitsPerEm);
		int ascentPx = (int)MathF.Floor((float)(a * perUnit) + 0.5F);
		int descentPx = (int)MathF.Floor((float)(d * perUnit) + 0.5F);
		int gap = Math.Max(0, (int)MathF.Ceiling((float)(g * perUnit)));
		return (ascentPx, descentPx, ascentPx + descentPx + gap);
	}

	/// <summary>FreeType's FT_MulFix: a x b / 65536 rounded (26.6 result of font units times a 16.16 scale).</summary>
	private static long MulFix(long a, long b)
	{
		long product = a * b;
		return product >= 0 ? (product + 0x8000) >> 16 : -((-product + 0x8000) >> 16);
	}

	/// <summary>Sets the line height and the baseline offset of the Firefox layout.</summary>
	private void SetFirefoxMetrics()
	{
		CssLayoutOptions options = this.css!;
		(CssLineHeightKind lineHeightKind, float lineHeight) = this.GetCssLineHeight();
		(int ascent, int descent, int normal) = this.GetFirefoxNormalMetrics(this.font.Face);
		long sizeUnits = RoundHalfUp(this.FirefoxFontPixels() * AppUnitsPerPixel);
		long line = lineHeightKind switch
		{
			CssLineHeightKind.Number => RoundHalfUp(sizeUnits * (double)lineHeight),
			CssLineHeightKind.Pixels => RoundHalfUp(lineHeight * (double)AppUnitsPerPixel),
			_ => normal * AppUnitsPerPixel,
		};

		// The glyphs' ascent + descent box is centred in the line box, the half leading truncated to app units.
		long halfLeading = (line - ((ascent + descent) * AppUnitsPerPixel)) / 2;
		float unitsPerPixel = options.UnitsPerPixel;
		this.lineHeight = line / (float)AppUnitsPerPixel * unitsPerPixel;
		this.ascent = (halfLeading + (ascent * AppUnitsPerPixel)) / (float)AppUnitsPerPixel * unitsPerPixel;
	}

	/// <summary>
	/// Returns whether a line content ending at <paramref name="right"/> does not fit the available width in Firefox:
	/// its width in app units exceeds the width rounded to app units.
	/// </summary>
	private bool ExceedsFirefoxLine(float right)
	{
		float unitsPerPixel = this.css!.UnitsPerPixel;
		return RoundHalfUp(right / unitsPerPixel * AppUnitsPerPixel) > RoundHalfUp(this.avail / unitsPerPixel * AppUnitsPerPixel);
	}

	/// <summary>
	/// Computes the break opportunities of the first <paramref name="n"/> characters with Firefox's rules (see
	/// <see cref="FirefoxLineBreakTailoring"/>): a hyphen at the start of a word stays with the digit after it.
	/// </summary>
	private void GetFirefoxBreakOpportunities(int n)
	{
		LineBreaker.GetBreakOpportunities(new ReadOnlySpan<char>(this.chars, 0, n), this.breaks, FirefoxLineBreakTailoring.Instance);
		for (int i = 1; i < n; i++)
		{
			if (this.chars[i - 1] == '-' && this.breaks[i] == LineBreakKind.Allowed && char.IsDigit(this.chars[i])
				&& (i == 1 || char.IsWhiteSpace(this.chars[i - 2]) || char.GetUnicodeCategory(this.chars[i - 2]) == Globalization.UnicodeCategory.OpenPunctuation))
			{
				this.breaks[i] = LineBreakKind.None;
			}
		}
	}

	/// <summary>Rounds a width in layout units to app units (Firefox).</summary>
	private float RoundToAppUnits(float value)
	{
		float unitsPerPixel = this.css!.UnitsPerPixel;
		return RoundHalfUp(value / unitsPerPixel * AppUnitsPerPixel) / (float)AppUnitsPerPixel * unitsPerPixel;
	}
}
