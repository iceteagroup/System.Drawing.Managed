// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.Unicode;

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>
/// Shapes runs of one face, script and direction: maps characters to glyphs, runs the script's shaper and the GSUB and
/// GPOS lookups of its plan, and resolves the glyph positions. One instance per thread (<see cref="Rent"/>).
/// </summary>
internal sealed class TextShaper
{
	/// <summary>The largest buffers the per-thread instance keeps.</summary>
	private const int MaxCachedGlyphs = 4096;

	private static readonly ComplexShaper DefaultShaper = new DefaultShaper();
	private static readonly ComplexShaper Arabic = new ArabicShaper();
	private static readonly ComplexShaper Hebrew = new HebrewShaper();
	private static readonly ComplexShaper Indic = new IndicShaper();
	private static readonly ComplexShaper Universal = new UniversalShaper();

	[ThreadStatic]
	private static TextShaper? cached;

	private readonly GlyphBuffer buffer = new();
	private readonly GlyphBuffer probe = new();
	private readonly LookupEngine engine = new();
	private readonly ShapingRun run;
	private ShapedGlyph[] output = new ShapedGlyph[64];
	private int[] cursiveY = new int[64];
	private byte[] state = new byte[64];
	private bool inUse;

	private TextShaper()
	{
		this.run = new ShapingRun(this.buffer, this.engine, this.probe);
	}

	/// <summary>Gets the glyphs of the last shaped run.</summary>
	public ReadOnlySpan<ShapedGlyph> Glyphs => new(this.output, 0, this.GlyphCount);

	/// <summary>Gets the number of glyphs of the last shaped run.</summary>
	public int GlyphCount { get; private set; }

	/// <summary>Gets the total advance of the last shaped run, in font units.</summary>
	public int Advance { get; private set; }

	/// <summary>Returns the per-thread shaper, or a new one when it is in use.</summary>
	public static TextShaper Rent()
	{
		TextShaper? shaper = cached;
		if (shaper is null || shaper.inUse)
		{
			shaper = new TextShaper();
			cached ??= shaper;
		}

		shaper.inUse = true;
		return shaper;
	}

	/// <summary>Gives back a shaper obtained from <see cref="Rent"/>.</summary>
	public static void Return(TextShaper shaper)
	{
		shaper.inUse = false;
		shaper.engine.End();
		shaper.run.Face = null!;
		shaper.run.Plan = null!;
		shaper.run.Text = default;
		shaper.buffer.Trim(MaxCachedGlyphs);
		shaper.probe.Trim(MaxCachedGlyphs);
		if (shaper.output.Length > MaxCachedGlyphs)
		{
			shaper.output = new ShapedGlyph[64];
			shaper.cursiveY = new int[64];
			shaper.state = new byte[64];
		}
	}

	/// <summary>Returns the shaper kind a run of <paramref name="script"/> needs, given whether it contains marks.</summary>
	public static ShaperKind GetShaperKind(UnicodeScript script, bool hasMarks)
	{
		ShaperKind kind = ScriptShaping.GetShaper(script);
		return kind == ShaperKind.None && hasMarks ? ShaperKind.Default : kind;
	}

	/// <summary>Returns the glyph class of <paramref name="glyph"/>: GDEF's, or derived from the character's general category.</summary>
	internal static byte ClassOf(GdefTable? gdef, int glyph, int codePoint)
	{
		if (gdef is { HasGlyphClasses: true })
		{
			return (byte)gdef.GetGlyphClass(glyph);
		}

		return ShapingProperties.IsMark(codePoint) ? (byte)GdefTable.ClassMark : (byte)GdefTable.ClassBase;
	}

	/// <summary>
	/// Shapes the code units [<paramref name="start"/>, <paramref name="start"/> + <paramref name="length"/>) of
	/// <paramref name="text"/> (the rest of the text is joining context) with <paramref name="face"/>.
	/// </summary>
	/// <param name="face">The face.</param>
	/// <param name="text">The text.</param>
	/// <param name="start">The first code unit of the run.</param>
	/// <param name="length">The code units of the run.</param>
	/// <param name="nominal">The nominal glyph of each code unit of the text (mirrored for bidi), -1 for trail code units.</param>
	/// <param name="script">The script of the run.</param>
	/// <param name="kind">The shaper (from <see cref="GetShaperKind"/>).</param>
	/// <param name="rightToLeft">Whether the run is right to left.</param>
	/// <param name="kerning">Whether to apply the <c>kern</c> feature (GDI+ does not).</param>
	/// <param name="scriptTags">The OpenType script tags to use instead of the script's (tests of the original Indic tags).</param>
	/// <param name="browserFeatures">
	/// Whether to shape as browsers do by default: the default shaper also applies the standard and contextual
	/// ligatures, and with <paramref name="kerning"/> a face without GPOS kerning is kerned with its <c>kern</c> table.
	/// </param>
	/// <param name="extraAdvance">
	/// Font units added to the nominal advance of each glyph that advances, before positioning (simulated bold).
	/// </param>
	/// <param name="features">The features the text turns on or off (CSS <c>font-feature-settings</c>), or null.</param>
	public void Shape(OpenTypeFace face, ReadOnlyMemory<char> text, int start, int length, ReadOnlySpan<int> nominal, UnicodeScript script, ShaperKind kind, bool rightToLeft, bool kerning = false, uint[]? scriptTags = null, bool browserFeatures = false, Func<int, int>? extraAdvance = null, FontFeatureSettings? features = null)
	{
		Arguments.ThrowIfNull(face);
		ComplexShaper shaper = kind switch
		{
			ShaperKind.Arabic => Arabic,
			ShaperKind.Hebrew => Hebrew,
			ShaperKind.Indic => Indic,
			ShaperKind.Universal => Universal,
			_ => DefaultShaper,
		};

		long key = ((long)script << 16) | ((long)kind << 8) | (kerning ? 1L : 0L) | (browserFeatures ? 2L : 0L);
		if (scriptTags is not null)
		{
			key |= (long)(scriptTags.Length == 0 ? 0 : scriptTags[0]) << 32;
		}

		ShapePlan plan = ShapePlan.Get(face, key, shaper, script, kerning, scriptTags, browserFeatures, features);

		GlyphBuffer b = this.buffer;
		b.Clear(length);
		b.RightToLeft = rightToLeft;
		ReadOnlySpan<char> span = text.Span;
		GdefTable? gdef = plan.Gdef;
		for (int i = start; i < start + length;)
		{
			int cp = UnicodeProperties.DecodeAt(span, i, out int units);
			int glyph = i < nominal.Length && nominal[i] >= 0 ? nominal[i] : face.GetGlyphIndex(cp);
			b.Add(new GlyphInfo
			{
				Glyph = glyph,
				CodePoint = cp,
				Cluster = i,
				Mask = ShapePlan.GlobalBit,
				GlyphClass = ClassOf(gdef, glyph, cp),
				Flags = ShapingProperties.IsDefaultIgnorable(cp) ? GlyphFlags.Hidden : GlyphFlags.None,
			});
			i += units;
		}

		ShapingRun r = this.run;
		r.Face = face;
		r.Plan = plan;
		r.Script = script;
		r.Text = text;
		r.Start = start;
		r.Length = length;
		long operations = Math.Min(ShapingLimits.MaxOperations, ShapingLimits.BaseOperations + ((long)length * ShapingLimits.OperationsPerGlyph));
		this.engine.Begin(b, gdef, (int)operations);
		this.engine.AutoZwj = kind is ShaperKind.Default or ShaperKind.Hebrew;
		try
		{
			if (browserFeatures && kind == ShaperKind.Default)
			{
				DecomposeMissing(b, face, gdef);
				ComposeMarks(b, face);
			}

			shaper.Prepare(r);
			bool paused = false;
			if (plan.Gsub is { } gsub)
			{
				foreach (ShapeStage stage in plan.GsubStages)
				{
					if (!paused && stage.Number >= shaper.PauseStage)
					{
						shaper.Pause(r);
						paused = true;
					}

					for (int k = 0; k < stage.Lookups.Length; k++)
					{
						this.engine.ApplyLookup(gsub, stage.Lookups[k], stage.Masks[k]);
					}
				}
			}

			if (!paused && shaper.PauseStage != int.MaxValue)
			{
				shaper.Pause(r);
			}

			shaper.AfterSubstitution(r);
			this.SetAdvances(face, kind != ShaperKind.Indic, extraAdvance);
			if (plan.Gpos is { } gpos)
			{
				foreach (ShapeStage stage in plan.GposStages)
				{
					for (int k = 0; k < stage.Lookups.Length; k++)
					{
						this.engine.ApplyLookup(gpos, stage.Lookups[k], stage.Masks[k]);
					}
				}
			}

			if (browserFeatures && kerning)
			{
				this.ApplyKernTable(face, plan);
			}

			// The default, Arabic and Hebrew shapers zero the advances of marks again after positioning, as HarfBuzz
			// does ("zero width marks by GDEF, late"): fonts whose marks carry a full advance (monospaced fonts such as
			// Consolas and DejaVu Sans Mono) cancel it with a GPOS adjustment of minus that advance, which applied to
			// an advance already zeroed made the mark take back the width of its base letter.
			if (kind is not (ShaperKind.Indic or ShaperKind.Universal))
			{
				this.ZeroMarkAdvances(byCategory: plan.Gpos is null, byClass: browserFeatures);
			}

			this.Resolve(face.GlyphCount);
		}
		finally
		{
			this.engine.End();
		}
	}

	/// <summary>
	/// Sets the nominal advances (plus <paramref name="extraAdvance"/>): zero for hidden glyphs and, with
	/// <paramref name="zeroMarks"/>, the marks of nonspacing characters.
	/// </summary>
	private void SetAdvances(OpenTypeFace face, bool zeroMarks, Func<int, int>? extraAdvance)
	{
		GlyphBuffer b = this.buffer;
		for (int i = 0; i < b.Count; i++)
		{
			ref GlyphInfo g = ref b[i];
			ref GlyphPosition p = ref b.PositionAt(i);
			p = new GlyphPosition { AttachTo = -1, CursiveParent = -1 };
			if ((uint)g.Glyph >= (uint)face.GlyphCount)
			{
				g.Glyph = 0;
			}

			// Marks of nonspacing characters have no advance (spacing combining marks, e.g. Indic matras, keep theirs).
			// The Indic shaper keeps the advances of marks as the font gives them (HarfBuzz: no zero width marks): Kannada
			// vowel sign e (40 units) and below-base ka (95 in FreeSerif) advance.
			bool zero = (g.Flags & GlyphFlags.Hidden) != 0 || (zeroMarks && g.GlyphClass == GdefTable.ClassMark && ShapingProperties.IsMark(g.CodePoint));
			int advance = zero ? 0 : face.GetAdvanceWidth(g.Glyph);
			p.XAdvance = advance > 0 && extraAdvance is not null ? advance + extraAdvance(g.Glyph) : advance;
		}
	}

	/// <summary>
	/// Splits each character the face lacks into its canonical decomposition when the face has the parts, as HarfBuzz
	/// normalizes: Georgia has no U+1EC7 but e with circumflex and the dot below, so the letter is drawn with them
	/// (Chromium keeps it in Georgia; the Vietnamese letters Georgia cannot build come from the fallback font).
	/// </summary>
	private static void DecomposeMissing(GlyphBuffer b, OpenTypeFace face, GdefTable? gdef)
	{
		for (int i = 0; i < b.Count; i++)
		{
			int cp = b[i].CodePoint;
			if (cp < 0xC0 || face.GetGlyphIndex(cp) != 0 || !UnicodeComposition.CanDecompose(cp, c => face.GetGlyphIndex(c) != 0)
				|| !UnicodeComposition.TryDecompose(cp, out int first, out int second))
			{
				continue;
			}

			GlyphInfo mark = b[i];
			mark.CodePoint = second;
			mark.Glyph = face.GetGlyphIndex(second);
			mark.GlyphClass = ClassOf(gdef, mark.Glyph, second);
			if (!b.Insert(i + 1, mark))
			{
				return;
			}

			b[i].CodePoint = first;
			b[i].Glyph = face.GetGlyphIndex(first);
			b[i].GlyphClass = ClassOf(gdef, b[i].Glyph, first);

			// The first part may be a composite the face lacks too: look at it again.
			i--;
		}
	}

	/// <summary>
	/// Composes each starter with the combining marks that follow it when the face has the composite, as HarfBuzz
	/// normalizes for the default shaper (composed diacritics): e + U+0301 is drawn as é, o + U+0302 + U+0301 as ố.
	/// </summary>
	// Chromium parity: "e\u0301 a\u0308 n\u0303 o\u0302\u0301 q\u0307\u0323" in Courier New 9 pt is 65 px wide (nine
	// advances): the composites are in the font where some of the combining marks are not (Wisej QA #3110).
	private static void ComposeMarks(GlyphBuffer b, OpenTypeFace face)
	{
		int starter = -1;
		for (int i = 0; i < b.Count; i++)
		{
			int cp = b[i].CodePoint;
			if (!ShapingProperties.IsMark(cp))
			{
				starter = i;
				continue;
			}

			// Only a mark right after its starter (or after the marks already composed into it).
			if (starter < 0 || starter != i - 1)
			{
				continue;
			}

			int composite = UnicodeComposition.Compose(b[starter].CodePoint, cp);
			int glyph = composite != 0 ? face.GetGlyphIndex(composite) : 0;
			if (glyph == 0)
			{
				starter = -1;
				continue;
			}

			b[starter].Glyph = glyph;
			b[starter].CodePoint = composite;
			b.RemoveAt(i);
			i--;
		}
	}

	/// <summary>
	/// Zeroes the advances of the marks of nonspacing characters after positioning (see <see cref="SetAdvances"/>): the
	/// glyphs GDEF classes as marks, and with <paramref name="byCategory"/> every nonspacing or enclosing mark whatever its
	/// class.
	/// </summary>
	/// <param name="byCategory">
	/// Whether the face has no GPOS table: HarfBuzz then positions the marks itself (fallback mark positioning), which
	/// zeroes them by their Unicode category; a monospaced font's combining marks keep a full cell otherwise (Courier New:
	/// q + U+0307 + U+0323 is one 7.2 px cell at 12 px in Chromium, Wisej QA #3110).
	/// </param>
	/// <param name="byClass">
	/// Whether every glyph GDEF classes as a mark is zeroed, whatever its character, as HarfBuzz does (the CSS layout:
	/// Ebrima classes a punctuation glyph as a mark; Chromium gives it no advance). GDI+ keeps those advances.
	/// </param>
	private void ZeroMarkAdvances(bool byCategory, bool byClass)
	{
		GlyphBuffer b = this.buffer;
		for (int i = 0; i < b.Count; i++)
		{
			ref GlyphInfo g = ref b[i];
			bool markClass = g.GlyphClass == GdefTable.ClassMark;
			if ((markClass && byClass) || ((byCategory || markClass) && ShapingProperties.IsMark(g.CodePoint)))
			{
				b.PositionAt(i).XAdvance = 0;
			}
		}
	}

	/// <summary>
	/// Kerns a face that has no GPOS kerning with its <c>kern</c> table, as browsers do, for each pair of consecutive
	/// glyphs (marks and hidden glyphs are skipped).
	/// </summary>
	// Segoe UI Emoji has GPOS kerning for its emoji (script DFLT) and none for Latin, whose letters it kerns with the
	// kern table: "AVAVAV To Ty WA LT Yo P. r," is 192.45 px at 16 px in Chromium, 206.2 unkerned.
	private void ApplyKernTable(OpenTypeFace face, ShapePlan plan)
	{
		if (face.Kern is null || plan.HasGposKerning)
		{
			return;
		}

		GlyphBuffer b = this.buffer;
		int previous = -1;
		for (int i = 0; i < b.Count; i++)
		{
			ref GlyphInfo g = ref b[i];
			if ((g.Flags & GlyphFlags.Hidden) != 0 || g.GlyphClass == GdefTable.ClassMark)
			{
				continue;
			}

			if (previous >= 0)
			{
				// The value is split between the two glyphs: the first advance takes half (rounded down), the second the
				// rest, and the second glyph moves back by its part (measured: Chromium places the trailing space of
				// "A " at -55 of the -113 units of Arial's A-space pair).
				int kern = face.GetKerning(b[previous].Glyph, g.Glyph);
				if (kern != 0)
				{
					int first = kern >> 1;
					b.PositionAt(previous).XAdvance += first;
					ref GlyphPosition second = ref b.PositionAt(i);
					second.XAdvance += kern - first;
					second.XOffset += kern - first;
				}
			}

			previous = i;
		}
	}

	/// <summary>Resolves cursive chains and mark attachments into absolute glyph origins.</summary>
	private void Resolve(int glyphCount)
	{
		GlyphBuffer b = this.buffer;
		int n = b.Count;
		if (this.output.Length < n)
		{
			int size = Math.Max(n, this.output.Length * 2);
			this.output = new ShapedGlyph[size];
			this.cursiveY = new int[size];
			this.state = new byte[size];
		}

		// Cursive chains: the vertical offset of each glyph relative to the glyph that stays on the baseline.
		Span<int> cy = new(this.cursiveY, 0, n);
		Span<byte> st = new(this.state, 0, n);
		st.Clear();
		for (int i = 0; i < n; i++)
		{
			cy[i] = this.CursiveOffset(i, st, cy);
		}

		int total = 0;
		for (int i = 0; i < n; i++)
		{
			total += b.PositionAt(i).XAdvance;
		}

		int pen = b.RightToLeft ? total : 0;
		Span<ShapedGlyph> o = new(this.output, 0, n);
		for (int i = 0; i < n; i++)
		{
			ref GlyphInfo g = ref b[i];
			ref GlyphPosition p = ref b.PositionAt(i);
			if (b.RightToLeft)
			{
				pen -= p.XAdvance;
			}

			int x = pen + p.XOffset;
			int y = p.YOffset + cy[i];
			int penX = pen;
			int attach = p.AttachTo;
			if (attach >= 0 && attach < i)
			{
				ShapedGlyph target = o[attach];
				x = target.X + p.XOffset;
				y = target.Y + p.YOffset;
				penX = target.PenX;
			}

			o[i] = new ShapedGlyph((uint)g.Glyph < (uint)glyphCount ? g.Glyph : 0, g.Cluster, x, y, penX, p.XAdvance, (g.Flags & GlyphFlags.Hidden) != 0);
			if (!b.RightToLeft)
			{
				pen += p.XAdvance;
			}
		}

		this.GlyphCount = n;
		this.Advance = total;
	}

	/// <summary>Returns the cursive vertical offset of glyph <paramref name="i"/> (iterative; cycles count as baseline).</summary>
	private int CursiveOffset(int i, Span<byte> st, Span<int> cy)
	{
		GlyphBuffer b = this.buffer;
		if (st[i] == 2)
		{
			return cy[i];
		}

		// Walk to the root of the chain, then accumulate back.
		int sum = 0;
		int k = i;
		int steps = 0;
		while (k >= 0 && b.PositionAt(k).CursiveParent >= 0 && st[k] != 2 && steps++ < b.Count)
		{
			sum += b.PositionAt(k).CursiveDy;
			k = b.PositionAt(k).CursiveParent;
			if ((uint)k >= (uint)b.Count)
			{
				k = -1;
				break;
			}
		}

		if (k >= 0 && st[k] == 2)
		{
			sum += cy[k];
		}

		st[i] = 2;
		return sum;
	}
}
