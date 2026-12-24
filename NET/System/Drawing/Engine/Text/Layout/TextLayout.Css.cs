// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.Unicode;
using System.Numerics;

namespace System.Drawing.Engine.Text.Layout;

/// <summary>
/// The CSS text layout (<see cref="TextLayoutFormat.Css"/>): the layout of a CSS inline formatting context in one font,
/// as Chromium does it (or Firefox: see <c>TextLayout.Firefox.cs</c>). Clean-room: from CSS Text Level 3, CSS Inline
/// Layout, UAX #14, the OpenType specification and the behaviour of Chromium and Firefox measured with the comparison
/// harness of <c>tools/CssTextCompare</c>.
/// </summary>
/// <remarks>
/// <para>Measured Chromium rules (Chromium 153 on Windows and on Linux without font hinting; every number below is
/// reproduced to 1/64 px by this layout):</para>
/// <list type="bullet">
/// <item>The font backend gets the font size truncated to 1/100 px (13.333 px -> 13.33). On Windows the advances are the
/// font's advances scaled by that size. On Linux FreeType scales them for the size truncated again to 1/64 px: the
/// scale is the size in 26.6 fixed point over the units per em in 16.16 fixed point, and each advance is rounded to
/// 1/65536 px (13.333 px Liberation Sans "n" = 7.41248 px; 7.41350 on Windows; 7.41518 unrounded). Kerning (GPOS
/// <c>kern</c>, else the <c>kern</c> table, whose value is split between the two glyphs) and the default ligatures
/// apply; their adjustments scale with the size in 1/100 px. A pair split by a soft wrap is not kerned.</item>
/// <item>Synthetic bold and italic do not change the advances.</item>
/// <item><c>line-height: normal</c> is the font's ascent, descent and line gap (<c>hhea</c>, or <c>OS/2</c> typo
/// metrics with USE_TYPO_METRICS), each rounded half up to whole pixels; a number or length is truncated to 1/64 px
/// (13.333 px x 1.2 = 15.984375). The block is the sum of the line boxes. The glyphs sit half the leading (rounded
/// down) below the line top.</item>
/// <item>The width of an unconstrained block (max-content) is rounded up to 1/64 px. White space preserved by
/// <c>pre</c> and <c>pre-wrap</c> counts at the end of a line that ends at a line feed or at the end of the text; it
/// hangs at a soft wrap. Collapsible spaces at the start and end of a line are removed.</item>
/// <item>Tab stops are every 8 space advances from the start of the line.</item>
/// </list>
/// </remarks>
internal sealed partial class TextLayout
{
	// Chromium's largest gap around the ink an underline skips, in CSS pixels (kDecorationClipMaxDilation).
	private const float SkipInkMaxDilation = 13F;

	private CssLayoutOptions? css;

	// The per-line boxes of the CSS layout where fallback fonts make lines taller (see SetCssLineBoxes), or null.
	private float[]? lineTops;
	private float[]? lineHeights;
	private float[]? lineAscents;

	// The kerning each cluster head got from the cluster after it (kernAfter) and from the one before it (kernBefore,
	// the kern table's share of the second glyph), in layout units: removed when a line breaks between them.
	private float[] kernAfter = new float[64];
	private float[] kernBefore = new float[64];

	/// <summary>Gets the number of lines laid out.</summary>
	public int LineCount => this.lineCount;

	/// <summary>Returns the extent of line <paramref name="index"/> in the source text and its geometry in layout units.</summary>
	/// <param name="index">The line, from 0 to <see cref="LineCount"/> - 1.</param>
	/// <returns>The line.</returns>
	public LineInfo GetLineInfo(int index)
	{
		Arguments.ThrowIfNegative(index);
		Arguments.ThrowIfGreaterThanOrEqual(index, this.lineCount);
		ref Line line = ref this.lines[index];
		int start = line.Start < this.length ? this.source[line.Start] : this.text.Length;
		if (index == 0)
		{
			start = 0;
		}

		int end = index + 1 < this.lineCount
			? (this.lines[index + 1].Start < this.length ? this.source[this.lines[index + 1].Start] : this.text.Length)
			: this.text.Length;
		float top = this.LineTop(index);
		return new LineInfo(start, end, line.Width, top, this.LineBoxHeight(index), top + this.LineAscent(index));
	}

	/// <summary>Rounds half up, as the browser rounds the font's ascent, descent and line gap.</summary>
	private static float RoundHalfUp(float value) => MathF.Floor(value + 0.5F);

	/// <summary>Truncates to 1/64 px (a layout unit of the browser).</summary>
	private static float FloorToLayoutUnit(float value) => MathF.Floor((value * 64F) + 1E-3F) / 64F;

	/// <summary>Rounds up to 1/64 px (a layout unit of the browser).</summary>
	private static float CeilToLayoutUnit(float value) => MathF.Ceiling((value * 64F) - 1E-3F) / 64F;

	/// <summary>
	/// Returns the ascent, descent and line gap the CSS layout uses, in font units: the <c>OS/2</c> typographic metrics
	/// when the font sets USE_TYPO_METRICS (fsSelection bit 7); else, for Chromium on Windows (DirectWrite), the
	/// <c>OS/2</c> Windows ascent and descent with the rest of the <c>hhea</c> line spacing as the line gap; else the
	/// <c>hhea</c> metrics (FreeType). Most fonts give the same line either way; Calibri does not (hhea 1536 + 512 + 452,
	/// Windows 1950 + 550: at 12 px 9 + 3 + 3 = 15 px from hhea, 11 + 3 = 14 px in Chromium on Windows).
	/// </summary>
	private static (int Ascent, int Descent, int LineGap) GetCssVerticalMetrics(OpenTypeFace face, bool windows = false)
	{
		if (face.Os2 is { HasTypoAndWinMetrics: true } os2 && (os2.FsSelection & 0x80) != 0)
		{
			return (os2.TypoAscender, -os2.TypoDescender, os2.TypoLineGap);
		}

		HorizontalHeaderTable hhea = face.Hhea;
		if (windows && face.Os2 is { HasTypoAndWinMetrics: true } win && win.WinAscent + win.WinDescent > 0)
		{
			int spacing = hhea.Ascender - hhea.Descender + hhea.LineGap;
			return (win.WinAscent, win.WinDescent, Math.Max(0, spacing - (win.WinAscent + win.WinDescent)));
		}

		if (hhea.Ascender == 0 && hhea.Descender == 0 && face.Os2 is { HasTypoAndWinMetrics: true } typo)
		{
			return (typo.TypoAscender, -typo.TypoDescender, typo.TypoLineGap);
		}

		return (hhea.Ascender, -hhea.Descender, hhea.LineGap);
	}

	/// <summary>
	/// Returns the advance of <paramref name="glyph"/> of <paramref name="face"/> in layout units, as the browser
	/// scales it (see the remarks of the class).
	/// </summary>
	private float CssAdvance(LayoutFace face, int glyph)
	{
		if (this.Firefox)
		{
			return this.FirefoxAdvance(face, glyph);
		}

		if (this.GdiClassicPixels(face) is int pixels)
		{
			// Simulated bold widens each glyph by one pixel there, as GDI does (the space too).
			return (face.GetGdiAdvance(glyph, pixels) + (face.SimulateBold ? 1 : 0)) * this.css!.UnitsPerPixel;
		}

		return this.CssUnitsAdvance(face, this.AdvanceUnits(face, glyph));
	}

	/// <summary>
	/// Returns the size in whole pixels at which Chromium on Windows measures <paramref name="face"/> with GDI-compatible
	/// advances, or null: the font size rounded to whole pixels when the face has a bitmap strike of that size.
	/// </summary>
	// Chromium parity (153, Windows Server 2025): Skia measures a DirectWrite face with GDI classic metrics when it has an
	// EBLC strike of the rounded size. Cambria 12, 13, 13.33 and 16 px, SimSun 12 to 16 px and MS PGothic at every size
	// measure whole-pixel advances (digits 70 px at both 12 and 13 px), Cambria 10.67, 14.67, 18.67 and 21.33 px
	// fractional ones; Bold of MS PGothic and SimSun there is one pixel wider per character, the space included.
	private int? GdiClassicPixels(LayoutFace face)
	{
		if (this.css is not { Firefox: false, FontScaling: CssFontScaling.Exact } || face.Face.Bitmaps is not { HasMonochrome: true })
		{
			return null;
		}

		// The strike is looked for at the size truncated to whole pixels, and the text is then measured at the size
		// rounded to whole pixels: Cambria (strikes of 12, 13, 15, 16, 17 and 19 px) measures whole pixels at 13.33 px
		// but not at 14.67 and 18.67 px; SimSun (12 to 17 px) at 14.67 px, with the advances of 15 px.
		float px = this.CssFontPixels();
		return face.HasBitmapStrike((int)MathF.Floor(px)) ? (int)MathF.Round(px) : null;
	}

	/// <summary>Returns an advance of <paramref name="units"/> units of <paramref name="face"/> in layout units, as the browser scales it.</summary>
	private float CssUnitsAdvance(LayoutFace face, int units)
	{
		float unitsPerPixel = this.css!.UnitsPerPixel;
		float px = this.CssFontPixels();
		return (this.css.FontScaling == CssFontScaling.FreeType ? ScaleAdvance(units, face.UnitsPerEm, px) : units * px / face.UnitsPerEm) * unitsPerPixel;
	}

	/// <summary>
	/// Returns the size of the font in CSS pixels as the browser's font backend gets it: truncated to 1/100 px (the
	/// float size times 100, truncated: measured 13.333 px -> 13.33, 17.3 -> 17.29, 15.7 -> 15.7 on Windows).
	/// </summary>
	private float CssFontPixels()
	{
		float px = this.font.EmSize / this.css!.UnitsPerPixel;
		float hundredths = px * 100F;
		return MathF.Floor(hundredths) / 100F;
	}

	/// <summary>
	/// Scales an advance of <paramref name="units"/> font units to pixels at <paramref name="pixelSize"/> as FreeType
	/// scales unhinted advances: the size truncated to 26.6 fixed point, the scale in 16.16 fixed point, the advance
	/// rounded to 1/65536 px.
	/// </summary>
	internal static float ScaleAdvance(int units, int unitsPerEm, float pixelSize)
	{
		long size26 = (long)(pixelSize * 64.0);
		long scale = ((size26 << 16) + (unitsPerEm / 2)) / unitsPerEm;
		long product = units * scale;
		long advance = product >= 0 ? (product + 32) / 64 : -((-product + 32) / 64);
		return advance / 65536F;
	}

	/// <summary>Sets the line height and the baseline offset of the CSS layout.</summary>
	private void SetCssMetrics()
	{
		if (this.Firefox)
		{
			this.SetFirefoxMetrics();
			return;
		}

		CssLayoutOptions options = this.css!;
		(CssLineHeightKind lineHeightKind, float lineHeight) = this.GetCssLineHeight();
		LayoutFace face = this.font.Face;
		float unitsPerPixel = options.UnitsPerPixel;
		float px = this.CssFontPixels();
		(int a, int d, int g) = GetCssVerticalMetrics(face.Face, this.css!.FontScaling == CssFontScaling.Exact);
		float perUnit = px / face.UnitsPerEm;
		float ascent = RoundHalfUp(a * perUnit);
		float descent = RoundHalfUp(d * perUnit);
		float gap = MathF.Max(0F, RoundHalfUp(g * perUnit));
		float line = lineHeightKind switch
		{
			CssLineHeightKind.Number => FloorToLayoutUnit(px * lineHeight),
			CssLineHeightKind.Pixels => FloorToLayoutUnit(lineHeight),
			_ => ascent + descent + gap,
		};

		// The glyphs' ascent + descent box is centred in the line box, the half leading rounded down.
		float halfLeading = MathF.Floor((line - (ascent + descent)) / 2F);
		this.lineHeight = line * unitsPerPixel;
		this.ascent = (halfLeading + ascent) * unitsPerPixel;
	}

	/// <summary>Returns the line height of the CSS settings, or that of the font when theirs is <c>normal</c>.</summary>
	private (CssLineHeightKind Kind, float Value) GetCssLineHeight()
	{
		CssLayoutOptions options = this.css!;
		return options.LineHeightKind == CssLineHeightKind.Normal && this.font.LineHeight > 0
			? (CssLineHeightKind.Number, this.font.LineHeight)
			: (options.LineHeightKind, options.LineHeight);
	}

	/// <summary>
	/// Sets the box of each line (<see cref="LineTop"/>, <see cref="LineBoxHeight"/>, <see cref="LineAscent"/>) where a
	/// fallback font makes it taller. With <c>line-height: normal</c> Chromium gives each font used on a line its own
	/// ascent, descent and half leading (rounded as in <see cref="SetCssMetrics"/>) and the line box spans them all: the
	/// highest top above the baseline and the lowest bottom below it (Liberation Sans 16 px, 14 + 4 = 18 px; with a CJK
	/// fallback font of 15 + 6, the line is 21 px).
	/// </summary>
	private void SetCssLineBoxes()
	{
		this.lineTops = this.lineHeights = this.lineAscents = null;
		if (this.Firefox || this.GetCssLineHeight().Kind != CssLineHeightKind.Normal || this.lineCount == 0 || this.vertical)
		{
			return;
		}

		float[]? above = null, below = null;
		float unitsPerPixel = this.css!.UnitsPerPixel;
		float baseAbove = this.ascent, baseBelow = this.lineHeight - this.ascent;
		for (int k = 0; k < this.lineCount; k++)
		{
			ref Line line = ref this.lines[k];
			float up = baseAbove, down = baseBelow;
			for (int i = line.Start; i < line.End && i < this.length; i++)
			{
				int face = this.faceOf[i];
				if (face == 0 || this.kinds[i] is not (CharKind.Glyph or CharKind.Space))
				{
					continue;
				}

				(float a, float d) = this.CssFaceBox(this.faces[face]);
				up = MathF.Max(up, a * unitsPerPixel);
				down = MathF.Max(down, d * unitsPerPixel);
			}

			if (up != baseAbove || down != baseBelow)
			{
				above ??= new float[this.lineCount];
				below ??= new float[this.lineCount];
			}

			if (above is not null)
			{
				above[k] = up;
				below![k] = down;
			}
		}

		if (above is null)
		{
			return;
		}

		// Lines before the first taller one kept the defaults.
		this.lineTops = new float[this.lineCount];
		this.lineHeights = new float[this.lineCount];
		this.lineAscents = new float[this.lineCount];
		float top = 0F;
		for (int k = 0; k < this.lineCount; k++)
		{
			float a = above[k] == 0F && below![k] == 0F ? baseAbove : above[k];
			float d = above[k] == 0F && below![k] == 0F ? baseBelow : below![k];
			this.lineTops[k] = top;
			this.lineAscents[k] = a;
			this.lineHeights[k] = a + d;
			top += a + d;
		}
	}

	/// <summary>Returns the part of a line box of <paramref name="face"/> above and below the baseline, in CSS pixels.</summary>
	private (float Above, float Below) CssFaceBox(LayoutFace face)
	{
		(int a, int d, int g) = GetCssVerticalMetrics(face.Face, this.css!.FontScaling == CssFontScaling.Exact);
		float perUnit = this.CssFontPixels() / face.UnitsPerEm;
		float ascent = RoundHalfUp(a * perUnit);
		float descent = RoundHalfUp(d * perUnit);
		float line = ascent + descent + MathF.Max(0F, RoundHalfUp(g * perUnit));
		float top = MathF.Floor((line - (ascent + descent)) / 2F) + ascent;
		return (top, line - top);
	}

	/// <summary>
	/// Collapses white space as the CSS <c>white-space</c> property says (<c>normal</c>, <c>nowrap</c>: spaces, tabs
	/// and line feeds become one space; <c>pre-line</c>: spaces and tabs, and the spaces around a line feed).
	/// </summary>
	private void CollapseCssWhiteSpace()
	{
		CssLayoutOptions options = this.css!;
		if (!options.CollapsesSpaces)
		{
			return;
		}

		bool keepLineFeeds = options.WhiteSpace == CssWhiteSpaceMode.PreLine;
		int w = 0;
		int hotkey = 0;
		bool lastSpace = false;
		for (int r = 0; r < this.length; r++)
		{
			while (hotkey < this.hotkeyCount && this.hotkeys[hotkey] == r)
			{
				this.hotkeys[hotkey++] = w;
			}

			char c = this.chars[r];
			bool segmentBreak = c is '\n' or '\r';
			if (segmentBreak && keepLineFeeds)
			{
				// pre-line: the line feed stays; the spaces before it are removed, those after it collapse.
				while (w > 0 && this.chars[w - 1] == ' ')
				{
					w--;
				}

				this.chars[w] = c;
				this.source[w++] = this.source[r];
				lastSpace = true;
				continue;
			}

			if (c is ' ' or '\t' || segmentBreak)
			{
				if (lastSpace)
				{
					continue;
				}

				c = ' ';
				lastSpace = true;
			}
			else
			{
				lastSpace = false;
			}

			this.chars[w] = c;
			this.source[w++] = this.source[r];
		}

		while (hotkey < this.hotkeyCount)
		{
			this.hotkeys[hotkey++] = w;
		}

		this.length = w;
	}

	/// <summary>
	/// Justifies a line (CSS <c>text-align: justify</c>): a line that wraps (not the last of its paragraph, nor one with
	/// an ellipsis) gets the space it lacks to the available width at its justification opportunities (CSS Text 3, 7.3):
	/// the word separators (<c>inter-word</c>), every character (<c>inter-character</c>), or both, the characters of CJK
	/// text counting as words (<c>auto</c>). Returns the stretched width, or null when the line is not justified.
	/// </summary>
	private float? JustifyCssLine(ref Line line, float width)
	{
		if (!line.SoftWrap || line.HasEllipsis || !(width < this.avail))
		{
			return null;
		}

		// The content: the trailing white space hangs and is not stretched.
		int end = line.End;
		while (end > line.Start && this.kinds[end - 1] is CharKind.Space or CharKind.Break or CharKind.Invisible or CharKind.Trail)
		{
			end--;
		}

		CssJustifyMode mode = this.css!.JustifyMode;
		int last = -1;
		for (int i = line.Start; i < end; i++)
		{
			if (this.IsJustifiedUnit(i))
			{
				last = i;
			}
		}

		// The opportunities: after each separator or character of the line but the last.
		int count = 0;
		for (int pass = 0; pass < 2; pass++)
		{
			float each = pass == 1 ? (this.avail - width) / count : 0F;
			for (int i = line.Start; i < end; i++)
			{
				if (i == last || !this.IsJustifiedUnit(i))
				{
					continue;
				}

				bool opportunity = mode switch
				{
					CssJustifyMode.InterCharacter => true,
					CssJustifyMode.InterWord => this.kinds[i] == CharKind.Space && IsWordSeparator(this.chars[i]),
					_ => (this.kinds[i] == CharKind.Space && IsWordSeparator(this.chars[i])) || IsCjk(this.CodePointAt(i)) || IsCjk(this.CodePointAfter(i)),
				};
				if (!opportunity)
				{
					continue;
				}

				if (pass == 0)
				{
					count++;
				}
				else
				{
					this.justify![i] = each;
				}
			}

			if (count == 0)
			{
				return null;
			}
		}

		return this.avail;
	}

	/// <summary>Returns whether code unit <paramref name="i"/> starts a character that justification may stretch after.</summary>
	private bool IsJustifiedUnit(int i)
		=> this.kinds[i] is CharKind.Glyph or CharKind.Space && !(this.shaped && this.clusterRole[i] == RoleContinuation)
		&& !(this.kinds[i] == CharKind.Glyph && this.advances[i] == 0);

	/// <summary>Returns the code point at <paramref name="i"/>.</summary>
	private int CodePointAt(int i)
		=> char.IsHighSurrogate(this.chars[i]) && i + 1 < this.length && char.IsLowSurrogate(this.chars[i + 1]) ? char.ConvertToUtf32(this.chars[i], this.chars[i + 1]) : this.chars[i];

	/// <summary>Returns the code point of the character after the one at <paramref name="i"/>, or 0.</summary>
	private int CodePointAfter(int i)
	{
		int next = i + (char.IsHighSurrogate(this.chars[i]) ? 2 : 1);
		while (next < this.length && this.shaped && this.clusterRole[next] == RoleContinuation)
		{
			next++;
		}

		return next < this.length ? this.CodePointAt(next) : 0;
	}

	/// <summary>Returns whether a code point is CJK text, justified between its characters (ideographs, kana, Hangul, CJK punctuation, full-width forms).</summary>
	private static bool IsCjk(int cp)
		=> cp is (>= 0x1100 and <= 0x11FF) or (>= 0x2E80 and <= 0x9FFF) or (>= 0xA960 and <= 0xA97F) or (>= 0xAC00 and <= 0xD7FF)
			or (>= 0xF900 and <= 0xFAFF) or (>= 0xFE30 and <= 0xFE4F) or (>= 0xFF00 and <= 0xFFEF) or (>= 0x20000 and <= 0x3FFFF);

	/// <summary>
	/// Adds an underline that skips the glyph ink (CSS <c>text-decoration-skip-ink: auto</c>), as Chromium draws it:
	/// where the outline of a glyph of the line crosses the underline band, the underline is cut over the glyph's
	/// crossing extended on each side by the CSS underline thickness (a tenth of the font size, at most 13 px).
	/// </summary>
	private void AddSkipInkUnderline(RectangleF underline, int firstPlaced)
	{
		// The gap around the ink is the CSS underline thickness, text-decoration-thickness: auto (a tenth of the font
		// size; measured in Chromium: 24, 48 and 72 px, and explicit thicknesses of 1 and 6 px), at most 13 px.
		float dilation = this.css is { } css ? Math.Min(this.font.EmSize / 10F, SkipInkMaxDilation * css.UnitsPerPixel) : this.font.EmSize / 10F;
		var gaps = new List<(float Left, float Right)>();
		var lines = new Polylines();
		var sink = new TextGeometry.FlatteningSink();
		for (int k = firstPlaced; k < this.placedCount; k++)
		{
			PlacedGlyph g = this.placed[k];
			LayoutFace face = this.faces[g.FaceIndex];
			GlyphOutline outline = face.Face.GetGlyphOutline(g.Glyph);
			if (outline.IsEmpty)
			{
				continue;
			}

			float scale = this.font.EmSize / face.UnitsPerEm;
			Matrix3x2 toLayout = new(scale, 0, 0, -scale, g.X, g.Y);
			if (face.SimulateItalic)
			{
				toLayout = new Matrix3x2(1, 0, -SyntheticStyle.ItalicShear, 1, 0, 0) * toLayout;
			}

			lines.Clear();
			sink.Reset(lines, 0.05F * scale * face.UnitsPerEm / 64F);
			outline.Replay(sink, toLayout);
			sink.Finish();
			if (Intercept(lines, underline.Top, underline.Bottom) is { } x)
			{
				gaps.Add((x.Left - dilation, x.Right + dilation));
			}
		}

		gaps.Sort((a, b) => a.Left.CompareTo(b.Left));
		float left = underline.Left;
		foreach ((float gl, float gr) in gaps)
		{
			if (gl > left)
			{
				this.decorations.Add(RectangleF.FromLTRB(left, underline.Top, Math.Min(gl, underline.Right), underline.Bottom));
			}

			left = Math.Max(left, gr);
			if (left >= underline.Right)
			{
				return;
			}
		}

		if (left < underline.Right)
		{
			this.decorations.Add(RectangleF.FromLTRB(left, underline.Top, underline.Right, underline.Bottom));
		}
	}

	/// <summary>
	/// Returns the horizontal extent of the parts of closed figures between <paramref name="top"/> and
	/// <paramref name="bottom"/> (the edges clipped to the band), or null when none is in it.
	/// </summary>
	private static (float Left, float Right)? Intercept(Polylines figures, float top, float bottom)
	{
		float min = float.PositiveInfinity, max = float.NegativeInfinity;
		for (int f = 0; f < figures.FigureCount; f++)
		{
			ReadOnlySpan<PointF> pts = figures.GetFigure(f);
			for (int i = 0; i < pts.Length; i++)
			{
				PointF a = pts[i], b = pts[(i + 1) % pts.Length];
				float y0 = Math.Min(a.Y, b.Y), y1 = Math.Max(a.Y, b.Y);
				if (y1 < top || y0 > bottom)
				{
					continue;
				}

				// The part of the edge in the band.
				float ta = 0F, tb = 1F;
				if (a.Y != b.Y)
				{
					float t0 = (top - a.Y) / (b.Y - a.Y), t1 = (bottom - a.Y) / (b.Y - a.Y);
					ta = Math.Max(0F, Math.Min(t0, t1));
					tb = Math.Min(1F, Math.Max(t0, t1));
				}

				float xa = a.X + ((b.X - a.X) * ta), xb = a.X + ((b.X - a.X) * tb);
				min = Math.Min(min, Math.Min(xa, xb));
				max = Math.Max(max, Math.Max(xa, xb));
			}
		}

		return min <= max ? (min, max) : null;
	}

	/// <summary>Returns whether a line that ends at <paramref name="end"/> ends at a soft hyphen that shows a hyphen.</summary>
	private bool EndsWithShownHyphen(int end)
		=> this.css!.Hyphens == CssHyphensMode.Manual && end > 0 && this.chars[end - 1] == '\u00AD';

	/// <summary>
	/// Adds CSS <c>letter-spacing</c> after each typographic character unit (a grapheme cluster: the head of a shaped
	/// cluster) and <c>word-spacing</c> to each word separator (CSS Text 3, 8.1 and 8.2). The GDI layout takes the letter
	/// spacing of the font the same way.
	/// </summary>
	private void ApplySpacing(float wordSpacing)
	{
		for (int i = 0; i < this.length; i++)
		{
			if (!this.TakesSpacing(i))
			{
				continue;
			}

			float extra = this.letterSpacing;
			if (this.kinds[i] == CharKind.Space && IsWordSeparator(this.chars[i]))
			{
				extra += wordSpacing;
			}

			this.advances[i] += extra;
		}
	}

	/// <summary>Returns whether code unit <paramref name="i"/> has letter spacing after it: it starts a typographic character unit.</summary>
	private bool TakesSpacing(int i)
	{
		CharKind kind = this.kinds[i];
		if (kind is not (CharKind.Glyph or CharKind.Space) || (this.shaped && this.clusterRole[i] == RoleContinuation))
		{
			return false;
		}

		// Marks join the character before them (unshaped marks have no advance of their own).
		return kind != CharKind.Glyph || this.advances[i] != 0
			|| !IsMark(char.IsSurrogate(this.chars[i]) && i + 1 < this.length ? char.ConvertToUtf32(this.chars[i], this.chars[i + 1]) : this.chars[i]);
	}

	/// <summary>Returns whether <paramref name="c"/> is a CSS word separator (CSS Text 3, 8.1).</summary>
	private static bool IsWordSeparator(char c) => c is ' ' or '\u00A0' or '\u1361';

	/// <summary>
	/// Records the kerning between consecutive clusters of one face (see <see cref="kernAfter"/>): Chromium shapes each
	/// line on its own, so a pair split by a line break is not kerned (measured: Arial 20 px "VA" broken after the V
	/// leaves the V its whole advance).
	/// </summary>
	private void SetCssBreakKerning()
	{
		int n = this.length;
		Grow(ref this.kernAfter, n);
		Grow(ref this.kernBefore, n);
		Array.Clear(this.kernAfter, 0, n);
		Array.Clear(this.kernBefore, 0, n);

		if (!this.shaped)
		{
			return;
		}

		// Firefox does not reshape at a soft wrap: the pair keeps its kerning.
		if (this.Firefox)
		{
			this.ApplyFirefoxKernTable();
			return;
		}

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

			if (previous >= 0 && this.faceOf[previous] == this.faceOf[i] && this.clusterRole[previous] == RoleHead && this.clusterRole[i] == RoleHead)
			{
				LayoutFace face = this.faces[this.faceOf[i]];
				int left = this.clusterGlyphs[this.clusterFirst[previous] + this.clusterCount[previous] - 1].Glyph;
				int right = this.clusterGlyphs[this.clusterFirst[i]].Glyph;
				int kern = face.Face.GetKerning(left, right);
				if (kern != 0)
				{
					float scale = this.CssFontPixels() * this.css!.UnitsPerPixel / face.UnitsPerEm;
					bool table = face.Face.Gpos is not { HasKerning: true };
					int first = table ? kern >> 1 : kern;
					this.kernAfter[previous] = first * scale;
					this.kernBefore[i] = (kern - first) * scale;
				}
			}

			previous = i;
		}
	}

	/// <summary>Returns the last cluster head before <paramref name="end"/> on the line from <paramref name="start"/>, or -1.</summary>
	private int LastHeadBefore(int start, int end)
	{
		for (int i = end - 1; i >= start; i--)
		{
			if (this.kinds[i] is CharKind.Glyph or CharKind.Space && (!this.shaped || this.clusterRole[i] != RoleContinuation))
			{
				return i;
			}
		}

		return -1;
	}

	/// <summary>Removes the kerning of the pair a soft wrap at <paramref name="at"/> splits (see <see cref="kernAfter"/>).</summary>
	private void UnkernBreak(int start, int at)
	{
		int last = this.LastHeadBefore(start, at);
		if (last >= 0)
		{
			this.advances[last] -= this.kernAfter[last];
			this.kernAfter[last] = 0;
		}

		if (at < this.length)
		{
			this.advances[at] -= this.kernBefore[at];
			this.kernBefore[at] = 0;
		}
	}

	/// <summary>Breaks the text into lines with the CSS rules.</summary>
	private void BreakCssLines()
	{
		CssLayoutOptions options = this.css!;
		int n = this.length;
		bool wrap = options.Wraps && !this.format.Has(TextLayoutFlags.NoWrap) && this.alongBounded;
		Grow(ref this.breaks, n + 1);
		if (wrap)
		{
			if (this.Firefox)
			{
				this.GetFirefoxBreakOpportunities(n);
			}
			else
			{
				LineBreaker.GetBreakOpportunities(new ReadOnlySpan<char>(this.chars, 0, n), this.breaks, CssLineBreakTailoring.For(options.WordBreak, options.Hyphens));
			}
		}

		int maxLines = this.GetMaxLines();
		int start = 0;
		while (start < n)
		{
			int end = start;
			while (end < n && this.kinds[end] != CharKind.Break)
			{
				end++;
			}

			int next = end;
			if (next < n)
			{
				next += this.chars[next] == '\r' && next + 1 < n && this.chars[next + 1] == '\n' ? 2 : 1;
			}

			if (!this.BreakCssParagraph(start, end, next, wrap, maxLines))
			{
				return;
			}

			start = next;
		}
	}

	/// <summary>Breaks one paragraph with the CSS rules; returns false when the line limit was reached.</summary>
	private bool BreakCssParagraph(int start, int end, int next, bool wrap, int maxLines)
	{
		bool collapse = this.css!.CollapsesSpaces;
		int s = start;
		do
		{
			// Collapsible spaces at the start of a line are removed (CSS Text 3, 4.1.2).
			if (collapse)
			{
				while (s < end && this.kinds[s] == CharKind.Space)
				{
					s++;
				}

				// A paragraph of collapsed spaces only has no line box (unless line feeds are preserved).
				if (s == end && start < end && this.css.WhiteSpace != CssWhiteSpaceMode.PreLine)
				{
					return true;
				}
			}

			if (this.lineCount >= maxLines)
			{
				this.TrimLastLine(s, end);
				return false;
			}

			int lineEnd = wrap ? this.FindCssLineEnd(s, end) : end;
			if (lineEnd < end)
			{
				this.UnkernBreak(s, lineEnd);
			}

			int contentEnd = lineEnd == end ? next : lineEnd;
			this.AddLine(s, lineEnd, contentEnd, end);
			this.lines[this.lineCount - 1].SoftWrap = lineEnd < end;
			this.lines[this.lineCount - 1].HasHyphen = lineEnd < end && this.EndsWithShownHyphen(lineEnd);
			if (!wrap && this.alongBounded && this.format.Trimming != TextTrimming.None && this.MeasureRun(s, end).Width > this.avail + Epsilon)
			{
				this.TrimLine(ref this.lines[this.lineCount - 1], end);
			}

			s = lineEnd;
		}
		while (s < end);

		return true;
	}

	/// <summary>
	/// Returns the end of the CSS line that starts at <paramref name="start"/>: greedy at the UAX #14 opportunities,
	/// trailing white space hangs, a word longer than the line overflows it (<c>overflow-wrap: normal</c>) or is broken
	/// between grapheme clusters (<c>break-word</c>, <c>anywhere</c>).
	/// </summary>
	private int FindCssLineEnd(int start, int end)
	{
		float pos = 0;
		int lastBreak = -1;
		bool overflow = false;
		for (int i = start; i < end; i++)
		{
			if (i > start && this.breaks[i] == LineBreakKind.Allowed && (!this.shaped || this.clusterRole[i] != RoleContinuation))
			{
				if (overflow)
				{
					return i;
				}

				// A break at a soft hyphen that shows a hyphen: only when the line fits with the hyphen.
				if (!this.EndsWithShownHyphen(i) || !this.ExceedsCssLine(pos + this.HyphenWidth(i - 1)))
				{
					lastBreak = i;
				}
			}

			CharKind kind = this.kinds[i];
			if (kind == CharKind.Tab)
			{
				// Firefox: a preserved tab does not hang; the line ends before it when its tab stop is beyond the width.
				float stop = this.NextTabStop(pos);
				if (this.Firefox && !overflow && i > start && lastBreak > start && this.ExceedsCssLine(stop))
				{
					return lastBreak;
				}

				pos = stop;
				continue;
			}

			if (kind != CharKind.Glyph)
			{
				// White space hangs at the end of the line; invisible characters have no width.
				pos += this.advances[i];
				continue;
			}

			// Fits when the line can end after this cluster, which then loses its kerning with the next one.
			float right = pos + this.advances[i];
			if (!overflow && i > start && this.ExceedsCssLine(right - this.kernAfter[i]))
			{
				if (lastBreak > start)
				{
					return lastBreak;
				}

				if (!this.css!.BreakWords)
				{
					// overflow-wrap: normal: the word overflows; the line ends at the next opportunity.
					overflow = true;
				}
				else
				{
					int at = this.ClusterStart(i, start);
					while (this.shaped && at > start + 1 && at < end && this.clusterRole[at] == RoleContinuation)
					{
						at--;
					}

					return at;
				}
			}

			pos = right;
		}

		return end;
	}

	/// <summary>
	/// Returns whether a line content ending at <paramref name="right"/> does not fit the available width: the width,
	/// truncated to 1/64 px, may exceed it by up to 1/64 px (measured with widths stepped by 1/256 px: a line of
	/// 3522.06/64 px fits in 3522/64 px but not in 3521/64 px; one of exactly 1281/64 px fits in 1280/64 px).
	/// </summary>
	private bool ExceedsCssLine(float right)
	{
		if (this.Firefox)
		{
			return this.ExceedsFirefoxLine(right);
		}

		float unitsPerPixel = this.css!.UnitsPerPixel;
		return right / unitsPerPixel * 64F > MathF.Floor(this.avail / unitsPerPixel * 64F) + 1F + 1E-3F;
	}

	/// <summary>Returns the CSS tab stop after <paramref name="position"/>: every 8 space advances (<c>tab-size: 8</c>).</summary>
	private float NextCssTabStop(float position)
	{
		LayoutFace face = this.font.Face;
		float interval = 8F * this.CssAdvance(face, face.GetGlyph(' '));
		if (interval <= Epsilon)
		{
			return position;
		}

		return (MathF.Floor((position + Epsilon) / interval) + 1) * interval;
	}

	/// <summary>Computes the measured size of the CSS layout.</summary>
	private void MeasureCss()
	{
		CssLayoutOptions options = this.css!;
		this.SetCssLineBoxes();
		int visible = this.lineCount;
		bool measureTrailing = this.format.Has(TextLayoutFlags.MeasureTrailingSpaces);
		float along = 0;
		for (int k = 0; k < visible; k++)
		{
			ref Line line = ref this.lines[k];
			float extent = line.Width;
			if (measureTrailing)
			{
				extent = line.WidthWithTrailing;
			}
			else if (options.WhiteSpace == CssWhiteSpaceMode.Pre || (options.WhiteSpace == CssWhiteSpaceMode.PreWrap && !line.SoftWrap))
			{
				// Preserved white space before a line feed or at the end counts (it hangs only at a soft wrap); in a
				// width it hangs beyond the edge.
				extent = line.WidthWithTrailing;
				if (this.alongBounded && options.WhiteSpace == CssWhiteSpaceMode.PreWrap)
				{
					extent = MathF.Max(line.Width, MathF.Min(extent, this.avail));
				}
			}

			along = MathF.Max(along, extent);
		}

		float unitsPerPixel = options.UnitsPerPixel;
		along = this.Firefox ? this.RoundToAppUnits(along) : CeilToLayoutUnit(along / unitsPerPixel) * unitsPerPixel;
		float cross = this.LinesHeight(visible);
		if (!this.format.Has(TextLayoutFlags.NoClip))
		{
			if (this.alongBounded)
			{
				along = MathF.Min(along, this.alongLength);
			}

			if (this.crossBounded)
			{
				cross = MathF.Min(cross, this.crossLength);
			}
		}

		this.Size = this.vertical ? new SizeF(cross, along) : new SizeF(along, cross);
		this.LinesFilled = visible;
		int fitted = 0;
		if (visible > 0)
		{
			ref Line last = ref this.lines[visible - 1];
			int end = last.HasEllipsis && last.SuffixEnd > last.SuffixStart ? this.length : last.SourceEnd;
			fitted = end >= this.length ? this.text.Length : this.source[end];
		}

		this.CharactersFitted = fitted;
	}

	/// <summary>A laid out line: its extent in the source text and its geometry in layout units.</summary>
	/// <param name="SourceStart">The first character of the source text on the line.</param>
	/// <param name="SourceEnd">The first character of the next line (the end of the text for the last line).</param>
	/// <param name="Width">The width of the line without its trailing white space.</param>
	/// <param name="Top">The top of the line.</param>
	/// <param name="Height">The height of the line.</param>
	/// <param name="Baseline">The baseline of the line.</param>
	public readonly record struct LineInfo(int SourceStart, int SourceEnd, float Width, float Top, float Height, float Baseline);
}
