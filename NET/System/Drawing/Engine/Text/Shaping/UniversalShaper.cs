// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Unicode;

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>
/// The Universal Shaping Engine ("Creating and supporting OpenType fonts for the Universal Shaping Engine"), for the
/// complex scripts without a dedicated shaper, and for Khmer and Myanmar.
/// </summary>
/// <remarks>
/// <para>
/// Characters get a USE category from their Indic_Syllabic_Category, Indic_Positional_Category and general category
/// (<see cref="GetCategory"/>). Clusters: an optional repha, a base (or generic base), further bases joined by halants
/// or subjoined consonants, then medials, vowels, vowel modifiers, finals and syllable modifiers. A cluster of marks
/// without a base is broken and gets a dotted circle.
/// </para>
/// <para>
/// Features, in the USE stages: preprocessing <c>locl</c>, <c>ccmp</c>, <c>nukt</c>, <c>akhn</c>; orthographic
/// units <c>rphf</c> (cluster start), <c>pref</c>; reordering (the repha moves before the first vowel or modifier
/// after the bases, pre-base vowels, medials and <c>pref</c> glyphs move to the cluster start); <c>rkrf</c>,
/// <c>abvf</c>, <c>blwf</c>, <c>half</c>, <c>pstf</c>, <c>vatu</c>, <c>cjct</c>; presentation <c>abvs</c>,
/// <c>blws</c>, <c>haln</c>, <c>pres</c>, <c>psts</c>, then <c>calt</c>, <c>clig</c>, <c>rlig</c>; GPOS <c>abvm</c>,
/// <c>blwm</c>, <c>dist</c>, <c>mark</c>, <c>mkmk</c>, <c>curs</c>.
/// </para>
/// <para>
/// Simplified against the specification: the joining features of USE scripts with cursive joining are not applied,
/// the cluster grammar is lenient (it never rejects a cluster that has a base), Khmer split vowels are not decomposed
/// and Myanmar kinzi is not reordered.
/// </para>
/// </remarks>
internal sealed class UniversalShaper : ComplexShaper
{
	private const int StageReorder = 3;

	/// <summary>The position value of a halant + consonant pair that the font's <c>pref</c> substitutes.</summary>
	private const byte PrefPosition = 1;

	/// <inheritdoc/>
	public override ShaperKind Kind => ShaperKind.Universal;

	/// <inheritdoc/>
	public override int PauseStage => StageReorder;

	/// <inheritdoc/>
	public override (IReadOnlyList<FeatureRequest> Gsub, IReadOnlyList<FeatureRequest> Gpos) GetFeatures(UnicodeScript script)
	{
		var gsub = new List<FeatureRequest>
		{
			new(FeatureTags.Locl, 0), new(FeatureTags.Ccmp, 0), new(FeatureTags.Nukt, 0), new(FeatureTags.Akhn, 0),
			new(FeatureTags.Rphf, 1, false), new(FeatureTags.Pref, 2),
			new(FeatureTags.Rkrf, StageReorder), new(FeatureTags.Abvf, StageReorder), new(FeatureTags.Blwf, StageReorder),
			new(FeatureTags.Half, StageReorder), new(FeatureTags.Pstf, StageReorder), new(FeatureTags.Vatu, StageReorder),
			new(FeatureTags.Cjct, StageReorder), new(FeatureTags.Cfar, StageReorder),
			new(FeatureTags.Abvs, 5), new(FeatureTags.Blws, 5), new(FeatureTags.Haln, 5), new(FeatureTags.Pres, 5), new(FeatureTags.Psts, 5),
			new(FeatureTags.Calt, 6), new(FeatureTags.Clig, 6), new(FeatureTags.Rlig, 6),
		};
		var gpos = new List<FeatureRequest>
		{
			new(FeatureTags.Abvm, 0), new(FeatureTags.Blwm, 0), new(FeatureTags.Dist, 0), new(FeatureTags.Mark, 0), new(FeatureTags.Mkmk, 0),
			new(FeatureTags.Curs, 0),
		};
		return (gsub, gpos);
	}

	/// <summary>Returns the USE category of <paramref name="cp"/>.</summary>
	internal static UseCategory GetCategory(int cp)
	{
		switch (cp)
		{
			case ShapingProperties.Zwnj: return UseCategory.Zwnj;
			case ShapingProperties.Zwj: return UseCategory.Zwj;
			case 0x034F: return UseCategory.Cgj;

			// The Myanmar asat (a pure killer) closes its syllable: unlike a virama it does not join the next consonant
			// to the cluster (stacking uses the virama U+1039).
			case 0x103A: return UseCategory.SyllableModifier;
			case ShapingProperties.DottedCircle or 0x00A0 or 0x00D7 or 0x2010 or 0x2011 or 0x2012 or 0x2013 or 0x2014 or 0x25FB or 0x25FC or 0x25FD or 0x25FE:
				return UseCategory.GenericBase;
		}

		if (cp is >= 0xFE00 and <= 0xFE0F)
		{
			return UseCategory.VariationSelector;
		}

		IndicPositionalCategory position = ShapingProperties.GetPositionalCategory(cp);
		switch (ShapingProperties.GetSyllabicCategory(cp))
		{
			case IndicSyllabicCategory.Consonant or IndicSyllabicCategory.ConsonantDead or IndicSyllabicCategory.VowelIndependent
				or IndicSyllabicCategory.Number or IndicSyllabicCategory.BrahmiJoiningNumber or IndicSyllabicCategory.ToneLetter
				or IndicSyllabicCategory.ConsonantInitialPostfixed or IndicSyllabicCategory.ConsonantHeadLetter or IndicSyllabicCategory.Avagraha:
				return UseCategory.Base;
			case IndicSyllabicCategory.ConsonantPlaceholder:
				return UseCategory.GenericBase;
			case IndicSyllabicCategory.ConsonantWithStacker:
				return UseCategory.ConsonantWithStacker;
			case IndicSyllabicCategory.ConsonantPrecedingRepha or IndicSyllabicCategory.ConsonantPrefixed:
				return UseCategory.Repha;
			case IndicSyllabicCategory.ConsonantSubjoined:
				return UseCategory.Subjoined;
			case IndicSyllabicCategory.ConsonantMedial:
				return IsPreBase(position) ? UseCategory.MedialPre : UseCategory.Medial;
			case IndicSyllabicCategory.ConsonantFinal or IndicSyllabicCategory.ConsonantSucceedingRepha:
				return UseCategory.Final;
			case IndicSyllabicCategory.Virama or IndicSyllabicCategory.InvisibleStacker or IndicSyllabicCategory.PureKiller
				or IndicSyllabicCategory.ConsonantKiller or IndicSyllabicCategory.ReorderingKiller:
				return UseCategory.Halant;
			case IndicSyllabicCategory.Nukta:
				return UseCategory.Nukta;
			case IndicSyllabicCategory.VowelDependent or IndicSyllabicCategory.Vowel:
				return IsPreBase(position) ? UseCategory.VowelPre : UseCategory.Vowel;
			case IndicSyllabicCategory.Bindu or IndicSyllabicCategory.Visarga:
				return IsPreBase(position) ? UseCategory.VowelModifierPre : UseCategory.VowelModifier;
			case IndicSyllabicCategory.SyllableModifier or IndicSyllabicCategory.ToneMark or IndicSyllabicCategory.CantillationMark
				or IndicSyllabicCategory.GeminationMark or IndicSyllabicCategory.RegisterShifter or IndicSyllabicCategory.ModifyingLetter:
				return UseCategory.SyllableModifier;
			case IndicSyllabicCategory.Joiner:
				return UseCategory.Zwj;
			case IndicSyllabicCategory.NonJoiner:
				return UseCategory.Zwnj;
		}

		return ShapingProperties.IsMark(cp) ? UseCategory.SyllableModifier : UseCategory.Other;
	}

	/// <inheritdoc/>
	public override void Prepare(ShapingRun run)
	{
		GlyphBuffer b = run.Buffer;
		for (int i = 0; i < b.Count; i++)
		{
			b[i].Category = (byte)GetCategory(b[i].CodePoint);
		}

		uint rphf = run.Plan.MaskOf(FeatureTags.Rphf);
		ushort number = 0;
		int dottedCircle = -1;
		int start = 0;
		while (start < b.Count)
		{
			int end = Match(b, start, out bool broken);
			if (broken)
			{
				if (dottedCircle < 0)
				{
					dottedCircle = run.GlyphOf(ShapingProperties.DottedCircle);
				}

				if (dottedCircle != 0)
				{
					GlyphInfo dc = run.MakeGlyph(ShapingProperties.DottedCircle, b[start].Cluster, ShapePlan.GlobalBit);
					dc.Category = (byte)UseCategory.GenericBase;
					dc.Flags = GlyphFlags.Inserted;
					if (b.Insert(start, dc))
					{
						end = Match(b, start, out _);
					}
				}
			}

			ushort value = 0;
			if (end > start + 1 || broken || IsBase((UseCategory)b[start].Category))
			{
				number = (ushort)(number == ushort.MaxValue ? 1 : number + 1);
				value = number;
			}

			for (int k = start; k < end; k++)
			{
				b[k].Syllable = value;
			}

			// The repha: a pre-composed repha, or base + halant at the start of a longer cluster (rphf decides).
			if (value != 0 && end - start > 2 && (UseCategory)b[start].Category == UseCategory.Base && (UseCategory)b[start + 1].Category == UseCategory.Halant)
			{
				b[start].Mask |= rphf;
				b[start + 1].Mask |= rphf;
			}

			// Halant + consonant pairs with a pre-base-reordering form.
			for (int k = start + 1; value != 0 && k + 1 < end; k++)
			{
				if ((UseCategory)b[k].Category == UseCategory.Halant && IsBase((UseCategory)b[k + 1].Category)
					&& run.WouldSubstitute(FeatureTags.Pref, [b[k].Glyph, b[k + 1].Glyph]))
				{
					b[k].Position = PrefPosition;
					b[k + 1].Position = PrefPosition;
				}
			}

			start = end;
		}
	}

	/// <inheritdoc/>
	public override void Pause(ShapingRun run)
	{
		GlyphBuffer b = run.Buffer;
		uint rphf = run.Plan.MaskOf(FeatureTags.Rphf);
		int start = 0;
		while (start < b.Count)
		{
			int end = start + 1;
			while (end < b.Count && b[end].Syllable == b[start].Syllable)
			{
				end++;
			}

			if (b[start].Syllable != 0)
			{
				if (end - start <= ShapingLimits.MaxSyllableLength)
				{
					Reorder(b, start, end, rphf);
				}

				b.MergeClusters(start, end);
			}

			start = end;
		}
	}

	private static bool IsPreBase(IndicPositionalCategory p)
		=> p is IndicPositionalCategory.Left or IndicPositionalCategory.VisualOrderLeft or IndicPositionalCategory.LeftAndRight
			or IndicPositionalCategory.TopAndLeft or IndicPositionalCategory.TopAndLeftAndRight or IndicPositionalCategory.BottomAndLeft
			or IndicPositionalCategory.TopAndBottomAndLeft;

	private static bool IsBase(UseCategory c) => c is UseCategory.Base or UseCategory.GenericBase or UseCategory.ConsonantWithStacker;

	private static bool IsMarkLike(UseCategory c)
		=> c is UseCategory.Nukta or UseCategory.Halant or UseCategory.Vowel or UseCategory.VowelPre or UseCategory.VowelModifier
			or UseCategory.VowelModifierPre or UseCategory.SyllableModifier or UseCategory.Final or UseCategory.Medial or UseCategory.MedialPre
			or UseCategory.Subjoined or UseCategory.VariationSelector or UseCategory.Cgj;

	private static UseCategory At(GlyphBuffer b, int i) => i < b.Count ? (UseCategory)b[i].Category : UseCategory.Other;

	/// <summary>Returns the end of the cluster that starts at <paramref name="i"/>.</summary>
	private static int Match(GlyphBuffer b, int i, out bool broken)
	{
		broken = false;
		int j = i;
		if (At(b, j) == UseCategory.Repha && IsBase(At(b, j + 1)))
		{
			j++;
		}

		UseCategory c = At(b, j);
		if (IsBase(c))
		{
			j++;
			while (j < b.Count)
			{
				UseCategory n = At(b, j);
				if (n == UseCategory.Halant && (IsBase(At(b, j + 1)) || (At(b, j + 1) is UseCategory.Zwj or UseCategory.Zwnj && IsBase(At(b, j + 2)))))
				{
					// A halant (stacker) joins the next base to the cluster.
					j += At(b, j + 1) is UseCategory.Zwj or UseCategory.Zwnj ? 3 : 2;
					continue;
				}

				if (IsMarkLike(n) || (n is UseCategory.Zwj or UseCategory.Zwnj && IsMarkLike(At(b, j + 1))))
				{
					j++;
					continue;
				}

				break;
			}

			return j;
		}

		if (IsMarkLike(c))
		{
			broken = true;
			j = i + 1;
			while (j < b.Count && (IsMarkLike(At(b, j)) || (At(b, j) is UseCategory.Zwj or UseCategory.Zwnj && IsMarkLike(At(b, j + 1)))))
			{
				j++;
			}

			return j;
		}

		return i + 1;
	}

	/// <summary>The USE reordering of a cluster after the <c>rphf</c> and <c>pref</c> substitutions.</summary>
	private static void Reorder(GlyphBuffer b, int start, int end, uint rphf)
	{
		// The repha: before the first vowel, vowel modifier, final or syllable modifier after the bases.
		bool repha = (UseCategory)b[start].Category == UseCategory.Repha
			|| (rphf != 0 && (b[start].Mask & rphf) != 0 && (b[start].Flags & GlyphFlags.Substituted) != 0 && (start + 1 >= end || (b[start + 1].Mask & rphf) == 0));
		if (repha && end - start > 1)
		{
			int target = end;
			for (int i = start + 1; i < end; i++)
			{
				if ((UseCategory)b[i].Category is UseCategory.Vowel or UseCategory.VowelPre or UseCategory.VowelModifier or UseCategory.VowelModifierPre
					or UseCategory.Final or UseCategory.SyllableModifier)
				{
					target = i;
					break;
				}
			}

			b.Move(start, target - 1);
		}

		// Pre-base vowels, vowel modifiers and medials, and the glyphs pref formed: to the start of the cluster.
		int insert = start;
		for (int i = start; i < end; i++)
		{
			var c = (UseCategory)b[i].Category;
			bool preBase = c is UseCategory.VowelPre or UseCategory.VowelModifierPre or UseCategory.MedialPre
				|| ((b[i].Flags & GlyphFlags.Substituted) != 0 && i > start && b[i].Position == PrefPosition);
			if (preBase && i > insert)
			{
				b.Move(i, insert);
				insert++;
			}
			else if (preBase)
			{
				insert = i + 1;
			}
		}
	}
}
