// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.Shaping;
using System.Drawing.Engine.Text.Unicode;

namespace System.Drawing.Engine.Text.Layout;

/// <summary>
/// Complex script shaping of the analyzed text: runs of one script (UAX #24 script runs), face and direction go
/// through <see cref="TextShaper"/>; the glyphs come back as clusters, each drawn at its first code unit.
/// </summary>
/// <remarks>
/// <para>
/// A cluster is the smallest group of consecutive code units whose glyphs do not mix with other code units (a
/// ligature, a reordered Indic syllable, a base with its marks). Its first code unit carries the advance of the whole
/// cluster and places all its glyphs; the other code units have no advance. For hit testing
/// (<c>MeasureCharacterRanges</c>) the cluster's extent is split evenly between its code points, in the run direction.
/// </para>
/// <para>
/// Only runs that need it are shaped: complex scripts, and runs of simple scripts that contain combining marks
/// (default shaping: <c>ccmp</c>, <c>locl</c>, <c>rlig</c>, mark positioning). Plain Latin, Greek, Cyrillic or CJK text
/// keeps the nominal glyphs, as GDI+ applies no optional ligatures or kerning there.
/// </para>
/// </remarks>
internal sealed partial class TextLayout
{
	/// <summary>Cluster role: a code unit that is not part of a shaped run.</summary>
	private const byte RoleNone = 0;

	/// <summary>Cluster role: the first code unit of a left-to-right cluster.</summary>
	private const byte RoleHead = 1;

	/// <summary>Cluster role: the first code unit of a right-to-left cluster.</summary>
	private const byte RoleHeadRtl = 2;

	/// <summary>Cluster role: another code unit of a cluster (no advance, no glyph).</summary>
	private const byte RoleContinuation = 3;

	private readonly List<ScriptRun> scriptRuns = new();
	private byte[] clusterRole = new byte[64];
	private int[] clusterFirst = new int[64];
	private int[] clusterEnd = new int[64];
	private int[] clusterCount = new int[64];
	private bool[] clusterIndic = new bool[64];
	private ClusterGlyph[] clusterGlyphs = new ClusterGlyph[64];
	private int clusterGlyphCount;
	private bool shaped;

	/// <summary>Returns whether code point <paramref name="cp"/> (at least U+0300) may need shaping.</summary>
	private static bool NeedsShaping(int cp)
		=> ShapingProperties.IsMark(cp) || ScriptShaping.GetShaper(UnicodeProperties.GetScript(cp)) != ShaperKind.None;

	/// <summary>Shapes the runs of the text that need it.</summary>
	private void Shape()
	{
		int n = this.length;
		Grow(ref this.clusterRole, n);
		Grow(ref this.clusterFirst, n);
		Grow(ref this.clusterEnd, n);
		Grow(ref this.clusterCount, n);
		Grow(ref this.clusterIndic, n);
		Array.Clear(this.clusterRole, 0, n);
		this.clusterGlyphCount = 0;
		this.shaped = true;
		ReadOnlySpan<char> text = new(this.chars, 0, n);
		this.scriptRuns.Clear();
		ScriptRuns.Get(text, this.scriptRuns);
		TextShaper shaper = TextShaper.Rent();
		bool firefox = this.Firefox;
		try
		{
			foreach (ScriptRun sr in this.scriptRuns)
			{
				// A run of marks only (no base letter) resolves to Common: take the script of the marks themselves, so a
				// broken Indic cluster still gets its shaper (and a dotted circle).
				UnicodeScript script = sr.Script;
				if (script is UnicodeScript.Common or UnicodeScript.Inherited or UnicodeScript.Unknown)
				{
					script = OwnScript(text, sr.Start, sr.Start + sr.Length);
				}

				ShaperKind scriptKind = ScriptShaping.GetShaper(script);
				int end = sr.Start + sr.Length;
				int i = sr.Start;
				while (i < end)
				{
					if (!this.IsShapeable(i))
					{
						i++;
						continue;
					}

					// A segment: shapeable code units of one face and one direction.
					int face = this.SegmentFace(i);
					bool rtl = this.bidi is not null && (this.bidi.Levels[i] & 1) != 0;
					int s = i;
					bool hasMarks = false;
					while (i < end && this.IsShapeable(i))
					{
						// Firefox shapes each word on its own: a space is not kerned with its neighbours.
						if (firefox && i > s && (this.chars[i] == ' ' || this.chars[i - 1] == ' '))
						{
							break;
						}

						CharKind kind = this.kinds[i];
						if (kind != CharKind.Trail)
						{
							if (kind != CharKind.Invisible && this.faceOf[i] != face)
							{
								break;
							}

							if (this.bidi is not null && ((this.bidi.Levels[i] & 1) != 0) != rtl)
							{
								break;
							}

							hasMarks |= this.chars[i] >= '\u0300' && ShapingProperties.IsMark(UnicodeProperties.DecodeAt(text, i, out _));
						}

						i++;
					}

					// Simple scripts are shaped for marks, in the CSS layout, and for the OpenType features the GDI layout sets.
					ShaperKind kindToUse = scriptKind == ShaperKind.None && (hasMarks || this.css is not null || this.format.FontSettings?.Features is not null) ? ShaperKind.Default : scriptKind;
					if (kindToUse != ShaperKind.None && i > s)
					{
						this.ShapeSegment(shaper, s, i - s, face, script, kindToUse, rtl);
					}
				}
			}
		}
		finally
		{
			TextShaper.Return(shaper);
		}
	}

	/// <summary>Returns the first script of [<paramref name="start"/>, <paramref name="end"/>) that has a shaper, else Common.</summary>
	private static UnicodeScript OwnScript(ReadOnlySpan<char> text, int start, int end)
	{
		for (int i = start; i < end;)
		{
			int cp = UnicodeProperties.DecodeAt(text, i, out int units);
			UnicodeScript s = UnicodeProperties.GetScript(cp);
			if (ScriptShaping.GetShaper(s) != ShaperKind.None)
			{
				return s;
			}

			i += units;
		}

		return UnicodeScript.Common;
	}

	/// <summary>Returns whether code unit <paramref name="i"/> takes part in shaping.</summary>
	private bool IsShapeable(int i)
	{
		switch (this.kinds[i])
		{
			case CharKind.Glyph or CharKind.Space or CharKind.Trail:
				return true;
			case CharKind.Invisible:
				// Joiners and other default ignorables that affect shaping stay in the run (never drawn).
				// Tag characters (U+E0020 to U+E007F, a subdivision flag) stay with their emoji.
				char c = this.chars[i];
				return c is '\u200C' or '\u200D' or '\u034F' || (c >= '\uFE00' && c <= '\uFE0F')
					|| (c == '\uDB40' && i + 1 < this.length && this.chars[i + 1] is >= '\uDC20' and <= '\uDC7F');
			default:
				return false;
		}
	}

	/// <summary>Returns the face of the segment starting at <paramref name="i"/> (joiners take the face of what follows).</summary>
	private int SegmentFace(int i)
	{
		for (int k = i; k < this.length && this.IsShapeable(k); k++)
		{
			if (this.kinds[k] is CharKind.Glyph or CharKind.Space)
			{
				return this.faceOf[k];
			}
		}

		return 0;
	}

	/// <summary>Returns the extra advance the shaper adds to the glyphs of <paramref name="face"/> (simulated bold), or <see langword="null"/>.</summary>
	private Func<int, int>? ExtraAdvance(LayoutFace face)
		=> this.WidensBold(face) ? face.GetBoldUnits : null;

	/// <summary>
	/// Returns the OpenType features the CSS text turns on or off (<c>font-feature-settings</c>; a letter spacing turns
	/// the common ligatures off, as browsers do), or null.
	/// </summary>
	private FontFeatureSettings? ShapingFeatures()
	{
		if (this.css is not { } css)
		{
			// The GDI layout: the features set (no browser defaults).
			return this.format.FontSettings?.Features;
		}

		return this.letterSpacing != 0
			? FontFeatureSettings.Combine(css.Features, (FeatureTags.Liga, 0), (FeatureTags.Clig, 0))
			: css.Features;
	}

	/// <summary>Shapes one segment and stores its clusters.</summary>
	private void ShapeSegment(TextShaper shaper, int start, int count, int faceIndex, UnicodeScript script, ShaperKind kind, bool rtl)
	{
		LayoutFace face = this.faces[faceIndex];

		// GDI+ parity: GDI+ shapes complex scripts with their OpenType kern feature on (it never kerns simple runs, and
		// runs of simple scripts with marks are default-shaped without it). The GPOS kern values account exactly for
		// the typographic MeasureString widths: text/complex-arabic-drawstring-12/20 (-40 units, GDI+ 108.67 at 16 px),
		// text/complex-hebrew-drawstring-12/20 (-10 units) and text/complex-hebrew-points (-65 units, 107.89 at 32 px);
		// Noto Sans Devanagari has no kern pairs in its corpus strings.
		// The CSS layout applies the browser's default features: kerning (GPOS, else the kern table) and ligatures.
		bool browser = this.css is not null;
		FontFeatureSettings? features = this.ShapingFeatures();
		bool kerning = (browser || this.format.Kerning || kind is ShaperKind.Arabic or ShaperKind.Hebrew or ShaperKind.Indic or ShaperKind.Universal)
			&& features?.ValueOf(Tags.KernFeature) is not 0;
		shaper.Shape(face.Face, new ReadOnlyMemory<char>(this.chars, 0, this.length), start, count, new ReadOnlySpan<int>(this.glyphs, 0, this.length), script, kind, rtl, kerning, browserFeatures: browser, extraAdvance: this.ExtraAdvance(face), features: features);
		ReadOnlySpan<ShapedGlyph> glyphs = shaper.Glyphs;
		int g = glyphs.Length;
		float scale = this.font.EmSize / face.UnitsPerEm;
		int segmentEnd = start + count;

		// Cluster boundaries: between glyphs k-1 and k when every cluster before is smaller than every cluster after.
		Span<int> suffixMin = g <= 512 ? stackalloc int[g + 1] : new int[g + 1];
		suffixMin[g] = segmentEnd;
		for (int k = g - 1; k >= 0; k--)
		{
			suffixMin[k] = Math.Min(suffixMin[k + 1], glyphs[k].Cluster);
		}

		int cumulative = 0;
		int total = shaper.Advance;
		int groupStart = 0;
		int prefixMax = int.MinValue;
		int charStart = start;
		for (int k = 0; k < g; k++)
		{
			prefixMax = Math.Max(prefixMax, glyphs[k].Cluster);
			bool boundary = k == g - 1 || prefixMax < suffixMin[k + 1];
			if (!boundary)
			{
				continue;
			}

			int charEnd = k == g - 1 ? segmentEnd : MathCompat.Clamp(suffixMin[k + 1], charStart + 1, segmentEnd);
			int width = 0;
			for (int j = groupStart; j <= k; j++)
			{
				width += glyphs[j].Advance;
			}

			int left = rtl ? total - cumulative - width : cumulative;
			this.StoreCluster(glyphs.Slice(groupStart, k - groupStart + 1), charStart, charEnd, left, width, scale, rtl, face);
			this.clusterIndic[charStart] = kind == ShaperKind.Indic;
			cumulative += width;
			groupStart = k + 1;
			charStart = charEnd;
		}
	}

	private void StoreCluster(ReadOnlySpan<ShapedGlyph> glyphs, int charStart, int charEnd, int left, int width, float scale, bool rtl, LayoutFace face)
	{
		int head = charStart;
		Grow(ref this.clusterGlyphs, this.clusterGlyphCount + glyphs.Length);
		this.clusterFirst[head] = this.clusterGlyphCount;
		this.clusterCount[head] = glyphs.Length;
		this.clusterEnd[head] = charEnd;
		this.clusterRole[head] = rtl ? RoleHeadRtl : RoleHead;
		bool visible = false;
		foreach (ShapedGlyph sg in glyphs)
		{
			this.clusterGlyphs[this.clusterGlyphCount++] = new ClusterGlyph(sg.Glyph, (sg.X - left) * scale, sg.Y * scale, (sg.PenX - left) * scale, sg.Advance * scale, sg.Advance, sg.Hidden);
			visible |= !sg.Hidden;
		}

		this.glyphs[head] = glyphs.Length > 0 ? glyphs[0].Glyph : -1;
		this.advances[head] = this.css is null ? width * scale * this.tracking
			: this.Firefox ? this.FirefoxClusterAdvance(head, face)
			: this.CssClusterAdvance(glyphs, face, this.CssFontPixels() * this.css.UnitsPerPixel / face.UnitsPerEm);
		if (visible && (this.kinds[head] == CharKind.Invisible || (this.kinds[head] == CharKind.Space && charEnd - charStart > 1)))
		{
			this.kinds[head] = CharKind.Glyph;
		}

		for (int i = head + 1; i < charEnd; i++)
		{
			if (this.kinds[i] == CharKind.Trail)
			{
				continue;
			}

			this.clusterRole[i] = RoleContinuation;
			this.glyphs[i] = -1;
			this.advances[i] = 0;
		}
	}

	/// <summary>
	/// Returns the advance of a shaped cluster in the CSS layout: the browser-scaled advances of its glyphs (see
	/// <see cref="CssAdvance"/>) plus their positioning adjustments (kerning) scaled with the font size.
	/// </summary>
	private float CssClusterAdvance(ReadOnlySpan<ShapedGlyph> glyphs, LayoutFace face, float scale)
	{
		float advance = 0;
		foreach (ShapedGlyph sg in glyphs)
		{
			if (sg.Advance == 0)
			{
				continue;
			}

			int nominal = this.AdvanceUnits(face, sg.Glyph);
			advance += this.CssAdvance(face, sg.Glyph) + ((sg.Advance - nominal) * scale);
		}

		return advance;
	}

	/// <summary>
	/// Returns whether code unit <paramref name="i"/> heads an Indic cluster whose advance is rounded to whole pixels
	/// without grid fitting (see <see cref="IndicFitScale"/>).
	/// </summary>
	private bool IsIndicFitted(int i)
		=> this.fitScale > 0 && this.shaped && this.clusterRole[i] is RoleHead or RoleHeadRtl && this.clusterIndic[i];

	/// <summary>Places the glyphs of the cluster that starts at code unit <paramref name="head"/>.</summary>
	private void PlaceCluster(int head, float x, float baseline)
	{
		int first = this.clusterFirst[head];
		int end = first + this.clusterCount[head];
		int faceIndex = this.faceOf[head];
		bool fit = this.placing && !this.vertical && (this.SnapsAdvances || this.IsIndicFitted(head));
		int sourceCount = this.clusterEnd[head] - head;
		for (int k = first; k < end; k++)
		{
			ClusterGlyph cg = this.clusterGlyphs[k];
			if (cg.Hidden)
			{
				continue;
			}

			// Grid fitting: the glyph's pen moves to the grid-fitted pen position (the fitted advances of the glyphs
			// before it), its GPOS offset from the pen stays as shaped.
			float pen = fit ? this.FittedPen(faceIndex, first, end, cg.PenX) : cg.PenX * this.tracking;
			this.AddGlyph(faceIndex, cg.Glyph, x + pen + (cg.X - cg.PenX), baseline - cg.Y, head, sourceCount);
			sourceCount = 0;
		}
	}

	/// <summary>Returns the grid-fitted advance of the cluster at <paramref name="head"/> (layout units).</summary>
	private float FitCluster(int head)
	{
		int first = this.clusterFirst[head];
		int end = first + this.clusterCount[head];
		float total = 0;
		for (int k = first; k < end; k++)
		{
			total += this.FitGlyph(this.faceOf[head], this.clusterGlyphs[k]);
		}

		return total;
	}

	/// <summary>
	/// Returns the grid-fitted pen position of a glyph whose nominal pen is <paramref name="penX"/>: the fitted advances
	/// of the glyphs of the cluster that start left of it.
	/// </summary>
	private float FittedPen(int faceIndex, int first, int end, float penX)
	{
		float pen = 0;
		for (int k = first; k < end; k++)
		{
			ClusterGlyph cg = this.clusterGlyphs[k];
			if (cg.PenX < penX - 1E-4F && cg.Advance != 0)
			{
				pen += this.FitGlyph(faceIndex, cg);
			}
		}

		return pen;
	}

	/// <summary>
	/// Returns the grid-fitted advance of a cluster glyph: its hinted advance in whole pixels plus the GPOS change of
	/// its advance (kerning) rounded to whole pixels on its own.
	/// </summary>
	// GDI+ parity: the kern adjustment is rounded separately from the hinted advance. text/complex-hebrew-points
	// (32 ppem: three kerned glyphs of 18.30 - 0.80, 20.22 - 0.64 and 9.44 - 0.64 px are placed 17, 19 and 8 px wide,
	// not 18, 20 and 9) and the last word of text/complex-arabic-drawstring-12/20 (11 - 1 px at 27 ppem).
	private float FitGlyph(int faceIndex, in ClusterGlyph cg)
	{
		if (cg.Advance == 0)
		{
			return 0;
		}

		LayoutFace face = this.faces[faceIndex];
		if (this.KeepsLinearAdvances(face))
		{
			return cg.Advance * this.tracking;
		}

		if (cg.Hidden)
		{
			return MathF.Round(cg.Advance * this.fitScale) / this.fitScale;
		}

		int nominalUnits = this.AdvanceUnits(face, cg.Glyph);
		float unitsToPixels = this.font.EmSize / face.UnitsPerEm * this.fitScale;
		float nominal = MathF.Round(this.HintedPixels(face, cg.Glyph, nominalUnits * unitsToPixels));
		float delta = cg.AdvanceUnits == nominalUnits ? 0F : MathF.Round((cg.AdvanceUnits - nominalUnits) * unitsToPixels);
		return (nominal + delta) / this.fitScale;
	}

	/// <summary>Splits the extent of each cluster of a placed line between its code points (hit testing).</summary>
	private void SplitClusterExtents(int lineIndex, int start, int end)
	{
		for (int i = start; i < end; i++)
		{
			byte role = this.clusterRole[i];
			if (role is not (RoleHead or RoleHeadRtl) || this.lineOf[i] != lineIndex)
			{
				continue;
			}

			int clusterEnd = Math.Min(this.clusterEnd[i], end);
			int count = 0;
			for (int k = i; k < clusterEnd; k++)
			{
				count += this.kinds[k] != CharKind.Trail && this.lineOf[k] == lineIndex ? 1 : 0;
			}

			if (count < 2)
			{
				continue;
			}

			float left = this.posStart[i];
			float step = (this.posEnd[i] - left) / count;
			int c = 0;
			for (int k = i; k < clusterEnd; k++)
			{
				if (this.kinds[k] == CharKind.Trail || this.lineOf[k] != lineIndex)
				{
					continue;
				}

				int slot = role == RoleHeadRtl ? count - 1 - c : c;
				this.posStart[k] = left + (slot * step);
				this.posEnd[k] = left + ((slot + 1) * step);
				c++;
			}
		}
	}

	/// <summary>A glyph of a cluster, in layout units relative to the cluster's left edge (y up).</summary>
	/// <param name="Glyph">The glyph.</param>
	/// <param name="X">The x of the origin.</param>
	/// <param name="Y">The y of the origin, up.</param>
	/// <param name="PenX">The pen position of the glyph (of its base for an attached mark).</param>
	/// <param name="Advance">The advance of the glyph after positioning (layout units, without tracking).</param>
	/// <param name="AdvanceUnits">The same advance in font units.</param>
	/// <param name="Hidden">Whether the glyph is not drawn.</param>
	private readonly record struct ClusterGlyph(int Glyph, float X, float Y, float PenX, float Advance, int AdvanceUnits, bool Hidden);
}
