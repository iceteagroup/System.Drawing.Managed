// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.Unicode;
using System.Globalization;

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>
/// The Indic shaper of the Microsoft specifications "Developing OpenType Fonts for Devanagari / Bengali / Gurmukhi /
/// Gujarati / Oriya / Tamil / Telugu / Kannada / Malayalam Script" (both the original script tags and the version 2
/// tags <c>dev2</c>, <c>bng2</c>, ...) and "Developing OpenType Fonts for Sinhala Script".
/// </summary>
/// <remarks>
/// <para>Steps, as the specifications describe them:</para>
/// <list type="number">
/// <item>Two-part (split) matras are decomposed into their parts.</item>
/// <item>Syllables are identified (consonant, vowel-based, stand-alone and broken syllables, from the
/// Indic_Syllabic_Category of each character); a broken syllable gets a dotted circle (U+25CC) as its base.</item>
/// <item>Initial reordering: the base consonant is the last consonant that has no below-base or post-base form (the
/// font decides: the <c>blwf</c>/<c>pstf</c>/<c>pref</c> lookups are probed with halant + consonant for version 2
/// fonts, consonant + halant for the original ones); an initial Ra + halant becomes a reph when the font's
/// <c>rphf</c> forms one; pre-base matras move to the start of the syllable, the rest is ordered by position (half
/// forms, base, above, below, post-base forms, matras, syllable modifiers).</item>
/// <item>Basic features, one at a time: <c>nukt</c>, <c>akhn</c>, <c>rphf</c>, <c>rkrf</c>, <c>pref</c>, <c>blwf</c>,
/// <c>abvf</c>, <c>half</c>, <c>pstf</c>, <c>vatu</c>, <c>cjct</c> (with <c>locl</c>, <c>ccmp</c> first).</item>
/// <item>Final reordering: pre-base matras move after the last standalone halant before the base, the reph to its
/// script position, pre-base reordering consonants (<c>pref</c>) before the base.</item>
/// <item>Presentation features: <c>init</c> (Bengali word-initial pre-base matras), <c>pres</c>, <c>abvs</c>,
/// <c>blws</c>, <c>psts</c>, <c>haln</c>, <c>calt</c>, <c>clig</c>; GPOS <c>dist</c>, <c>abvm</c>, <c>blwm</c>,
/// <c>mark</c>, <c>mkmk</c>.</item>
/// </list>
/// <para>Each syllable becomes one cluster.</para>
/// </remarks>
internal sealed class IndicShaper : ComplexShaper
{
	private const int StageBasic = 1;
	private const int StagePresentation = 20;

	/// <inheritdoc/>
	public override ShaperKind Kind => ShaperKind.Indic;

	/// <inheritdoc/>
	public override int PauseStage => StagePresentation;

	/// <inheritdoc/>
	public override (IReadOnlyList<FeatureRequest> Gsub, IReadOnlyList<FeatureRequest> Gpos) GetFeatures(UnicodeScript script)
	{
		var gsub = new List<FeatureRequest>
		{
			new(FeatureTags.Locl, 0), new(FeatureTags.Ccmp, 0),
			new(FeatureTags.Nukt, StageBasic), new(FeatureTags.Akhn, StageBasic + 1), new(FeatureTags.Rphf, StageBasic + 2, false),
			new(FeatureTags.Rkrf, StageBasic + 3), new(FeatureTags.Pref, StageBasic + 4, false), new(FeatureTags.Blwf, StageBasic + 5, false),
			new(FeatureTags.Abvf, StageBasic + 6, false), new(FeatureTags.Half, StageBasic + 7, false), new(FeatureTags.Pstf, StageBasic + 8, false),
			new(FeatureTags.Vatu, StageBasic + 9), new(FeatureTags.Cjct, StageBasic + 10),
			new(FeatureTags.Init, StagePresentation, false), new(FeatureTags.Pres, StagePresentation), new(FeatureTags.Abvs, StagePresentation),
			new(FeatureTags.Blws, StagePresentation), new(FeatureTags.Psts, StagePresentation), new(FeatureTags.Haln, StagePresentation),
			new(FeatureTags.Calt, StagePresentation), new(FeatureTags.Clig, StagePresentation),
		};
		var gpos = new List<FeatureRequest>
		{
			new(FeatureTags.Dist, 0), new(FeatureTags.Abvm, 0), new(FeatureTags.Blwm, 0), new(FeatureTags.Mark, 0), new(FeatureTags.Mkmk, 0),
		};
		return (gsub, gpos);
	}

	/// <inheritdoc/>
	public override void Prepare(ShapingRun run)
	{
		GlyphBuffer b = run.Buffer;
		Decompose(run);
		for (int i = 0; i < b.Count; i++)
		{
			b[i].Category = (byte)GetCategory(b[i].CodePoint, run.Script);
		}

		IndicSyllables.Mark(run);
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
				InitialReorder(run, start, end);
			}

			start = end;
		}
	}

	/// <inheritdoc/>
	public override void Pause(ShapingRun run)
	{
		GlyphBuffer b = run.Buffer;
		ScriptInfo info = GetScriptInfo(run.Script);
		int start = 0;
		while (start < b.Count)
		{
			int end = start + 1;
			while (end < b.Count && b[end].Syllable == b[start].Syllable)
			{
				end++;
			}

			if (b[start].Syllable != 0 && end - start <= ShapingLimits.MaxSyllableLength)
			{
				FinalReorder(run, start, end, info);
			}

			if (b[start].Syllable != 0)
			{
				b.MergeClusters(start, end);
			}

			start = end;
		}
	}

	/// <summary>Returns the Indic category of <paramref name="cp"/>.</summary>
	internal static IndicCategory GetCategory(int cp, UnicodeScript script)
	{
		if (cp == ShapingProperties.Zwnj)
		{
			return IndicCategory.Zwnj;
		}

		if (cp == ShapingProperties.Zwj)
		{
			return IndicCategory.Zwj;
		}

		if (cp == ShapingProperties.DottedCircle)
		{
			return IndicCategory.DottedCircle;
		}

		if (cp is 0x00A0 or 0x2010 or 0x2011 or 0x2012 or 0x2013 or 0x2014 or 0x00D7 or 0x25FB or 0x25FC or 0x25FD or 0x25FE)
		{
			return IndicCategory.Placeholder;
		}

		if (cp == GetRa(script))
		{
			return IndicCategory.Ra;
		}

		return ShapingProperties.GetSyllabicCategory(cp) switch
		{
			IndicSyllabicCategory.Consonant or IndicSyllabicCategory.ConsonantDead or IndicSyllabicCategory.ConsonantWithStacker
				or IndicSyllabicCategory.ConsonantPrefixed or IndicSyllabicCategory.ConsonantMedial or IndicSyllabicCategory.ConsonantSubjoined
				or IndicSyllabicCategory.ConsonantFinal or IndicSyllabicCategory.ConsonantHeadLetter => IndicCategory.Consonant,
			IndicSyllabicCategory.ConsonantPlaceholder => IndicCategory.Placeholder,
			IndicSyllabicCategory.ConsonantPrecedingRepha => IndicCategory.Repha,
			IndicSyllabicCategory.VowelIndependent => IndicCategory.Vowel,
			IndicSyllabicCategory.Nukta => IndicCategory.Nukta,
			IndicSyllabicCategory.Virama or IndicSyllabicCategory.InvisibleStacker or IndicSyllabicCategory.PureKiller => IndicCategory.Halant,
			IndicSyllabicCategory.VowelDependent => IndicCategory.Matra,
			IndicSyllabicCategory.Bindu or IndicSyllabicCategory.Visarga or IndicSyllabicCategory.GeminationMark
				or IndicSyllabicCategory.SyllableModifier or IndicSyllabicCategory.ToneMark or IndicSyllabicCategory.RegisterShifter
				or IndicSyllabicCategory.ConsonantKiller => IndicCategory.SyllableModifier,
			IndicSyllabicCategory.CantillationMark => IndicCategory.VedicSign,
			_ => ShapingProperties.IsMark(cp) ? IndicCategory.SyllableModifier : IndicCategory.Other,
		};
	}

	/// <summary>Returns the Ra of <paramref name="script"/> (the consonant that forms a reph), or -1.</summary>
	internal static int GetRa(UnicodeScript script) => script switch
	{
		UnicodeScript.Devanagari => 0x0930,
		UnicodeScript.Bengali => 0x09B0,
		UnicodeScript.Gurmukhi => 0x0A30,
		UnicodeScript.Gujarati => 0x0AB0,
		UnicodeScript.Oriya => 0x0B30,
		UnicodeScript.Tamil => 0x0BB0,
		UnicodeScript.Telugu => 0x0C30,
		UnicodeScript.Kannada => 0x0CB0,
		UnicodeScript.Malayalam => 0x0D30,
		UnicodeScript.Sinhala => 0x0DBB,
		_ => -1,
	};

	private static ScriptInfo GetScriptInfo(UnicodeScript script) => script switch
	{
		// Reph positions of the specifications ("Final reordering", reph).
		UnicodeScript.Devanagari => new(IndicPosition.PostConsonant),
		UnicodeScript.Bengali => new(IndicPosition.AboveMatra),
		UnicodeScript.Gurmukhi => new(IndicPosition.BelowConsonant),
		UnicodeScript.Gujarati => new(IndicPosition.PostConsonant),
		UnicodeScript.Oriya => new(IndicPosition.AboveConsonant),
		UnicodeScript.Tamil => new(IndicPosition.SyllableModifier),
		UnicodeScript.Telugu => new(IndicPosition.SyllableModifier),
		UnicodeScript.Kannada => new(IndicPosition.SyllableModifier),
		UnicodeScript.Malayalam => new(IndicPosition.AboveConsonant),
		_ => new(IndicPosition.AboveConsonant),
	};

	/// <summary>Decomposes two-part matras into their parts (when the font maps every part).</summary>
	private static void Decompose(ShapingRun run)
	{
		GlyphBuffer b = run.Buffer;
		Span<int> parts = stackalloc int[3];
		for (int i = 0; i < b.Count; i++)
		{
			int n = SplitMatra(b[i].CodePoint, parts);
			if (n == 0)
			{
				continue;
			}

			bool mapped = true;
			for (int k = 0; k < n && mapped; k++)
			{
				mapped = run.GlyphOf(parts[k]) != 0;
			}

			if (!mapped)
			{
				continue;
			}

			GlyphInfo template = b[i];
			for (int k = 0; k < n; k++)
			{
				GlyphInfo g = run.MakeGlyph(parts[k], template.Cluster, template.Mask);
				g.Flags = template.Flags;
				if (k == 0)
				{
					b[i] = g;
				}
				else if (!b.Insert(i + k, g))
				{
					break;
				}
			}

			i += n - 1;
		}
	}

	/// <summary>The canonical decompositions (UnicodeData.txt) of the two- and three-part matras.</summary>
	internal static int SplitMatra(int cp, Span<int> parts)
	{
		(int a, int b, int c) = cp switch
		{
			0x09CB => (0x09C7, 0x09BE, 0),
			0x09CC => (0x09C7, 0x09D7, 0),
			0x0B48 => (0x0B47, 0x0B56, 0),
			0x0B4B => (0x0B47, 0x0B3E, 0),
			0x0B4C => (0x0B47, 0x0B57, 0),
			0x0BCA => (0x0BC6, 0x0BBE, 0),
			0x0BCB => (0x0BC7, 0x0BBE, 0),
			0x0BCC => (0x0BC6, 0x0BD7, 0),
			0x0C48 => (0x0C46, 0x0C56, 0),
			0x0CC0 => (0x0CBF, 0x0CD5, 0),
			0x0CC7 => (0x0CC6, 0x0CD5, 0),
			0x0CC8 => (0x0CC6, 0x0CD6, 0),
			0x0CCA => (0x0CC6, 0x0CC2, 0),
			0x0CCB => (0x0CC6, 0x0CC2, 0x0CD5),
			0x0D4A => (0x0D46, 0x0D3E, 0),
			0x0D4B => (0x0D47, 0x0D3E, 0),
			0x0D4C => (0x0D46, 0x0D57, 0),
			0x0DDA => (0x0DD9, 0x0DCA, 0),
			0x0DDC => (0x0DD9, 0x0DCF, 0),
			0x0DDD => (0x0DD9, 0x0DCF, 0x0DCA),
			0x0DDE => (0x0DD9, 0x0DDF, 0),
			_ => (0, 0, 0),
		};
		if (a == 0)
		{
			return 0;
		}

		parts[0] = a;
		parts[1] = b;
		parts[2] = c;
		return c == 0 ? 2 : 3;
	}

	/// <summary>The position class of a matra from its Indic_Positional_Category.</summary>
	private static IndicPosition MatraPosition(int cp)
	{
		return ShapingProperties.GetPositionalCategory(cp) switch
		{
			IndicPositionalCategory.Left or IndicPositionalCategory.VisualOrderLeft or IndicPositionalCategory.LeftAndRight
				or IndicPositionalCategory.TopAndLeft or IndicPositionalCategory.TopAndLeftAndRight or IndicPositionalCategory.BottomAndLeft
				or IndicPositionalCategory.TopAndBottomAndLeft => IndicPosition.PreMatra,
			IndicPositionalCategory.Top or IndicPositionalCategory.TopAndBottom or IndicPositionalCategory.TopAndRight
				or IndicPositionalCategory.TopAndBottomAndRight or IndicPositionalCategory.Overstruck => IndicPosition.AboveMatra,
			IndicPositionalCategory.Bottom or IndicPositionalCategory.BottomAndRight => IndicPosition.BelowMatra,
			_ => IndicPosition.PostMatra,
		};
	}

	/// <summary>Initial reordering of the syllable [<paramref name="start"/>, <paramref name="end"/>).</summary>
	private static void InitialReorder(ShapingRun run, int start, int end)
	{
		GlyphBuffer b = run.Buffer;
		ShapePlan plan = run.Plan;
		if (end - start > ShapingLimits.MaxSyllableLength)
		{
			return;
		}

		bool v2 = plan.IndicV2;
		int halantGlyph = FindHalantGlyph(run, start, end);

		// The reph: Ra + halant at the start of a syllable with more after it, when the font forms one.
		bool reph = false;
		int limit = start;
		if (end - start >= 3 && (IndicCategory)b[start].Category == IndicCategory.Ra && (IndicCategory)b[start + 1].Category == IndicCategory.Halant
			&& (IndicCategory)b[start + 2].Category != IndicCategory.Zwj
			&& run.WouldSubstitute(FeatureTags.Rphf, [b[start].Glyph, b[start + 1].Glyph], ProbeWithoutContext(run, v2)))
		{
			reph = true;
			limit = start + 2;
		}

		// The base: the last consonant without a below-base or post-base form.
		int baseIndex = -1;
		for (int i = end - 1; i >= limit; i--)
		{
			var cat = (IndicCategory)b[i].Category;
			if (cat is IndicCategory.Vowel or IndicCategory.Placeholder or IndicCategory.DottedCircle)
			{
				baseIndex = i;
				break;
			}

			if (cat is not (IndicCategory.Consonant or IndicCategory.Ra))
			{
				continue;
			}

			bool precededByHalant = i > limit && (IndicCategory)b[i - 1].Category == IndicCategory.Halant;
			if (precededByHalant && HasPostForm(run, b[i].Glyph, halantGlyph, v2))
			{
				// A below- or post-base form: keep looking for the base before it.
				continue;
			}

			baseIndex = i;
			break;
		}

		if (baseIndex < 0)
		{
			// A syllable of reph only (Ra + halant + something without a consonant): no reph.
			if (reph)
			{
				reph = false;
				limit = start;
			}

			for (int i = start; i < end; i++)
			{
				if ((IndicCategory)b[i].Category is IndicCategory.Consonant or IndicCategory.Ra or IndicCategory.Vowel or IndicCategory.Placeholder or IndicCategory.DottedCircle)
				{
					baseIndex = i;
					break;
				}
			}

			if (baseIndex < 0)
			{
				baseIndex = start;
			}
		}

		uint rphf = plan.MaskOf(FeatureTags.Rphf);
		uint half = plan.MaskOf(FeatureTags.Half);
		uint blwf = plan.MaskOf(FeatureTags.Blwf);
		uint abvf = plan.MaskOf(FeatureTags.Abvf);
		uint pstf = plan.MaskOf(FeatureTags.Pstf);
		uint pref = plan.MaskOf(FeatureTags.Pref);
		uint init = plan.MaskOf(FeatureTags.Init);

		// Positions.
		IndicPosition last = IndicPosition.Start;
		for (int i = start; i < end; i++)
		{
			ref GlyphInfo g = ref b[i];
			var cat = (IndicCategory)g.Category;
			IndicPosition p;
			if (i < limit)
			{
				p = IndicPosition.Reph;
				g.Mask |= rphf;
			}
			else if (cat == IndicCategory.Repha)
			{
				p = IndicPosition.Reph;
			}
			else if (i == baseIndex)
			{
				p = IndicPosition.Base;
				g.Flags |= GlyphFlags.Base;
			}
			else if (cat is IndicCategory.Consonant or IndicCategory.Ra or IndicCategory.Vowel or IndicCategory.Placeholder)
			{
				if (i < baseIndex)
				{
					p = IndicPosition.PreConsonant;
				}
				else if (WouldForm(run, FeatureTags.Pref, b[i].Glyph, halantGlyph, v2))
				{
					p = IndicPosition.PostConsonant;
					g.Mask |= pref;
					g.Category = (byte)IndicCategory.PreBaseReordering;
				}
				else if (WouldForm(run, FeatureTags.Pstf, b[i].Glyph, halantGlyph, v2))
				{
					p = IndicPosition.PostConsonant;
				}
				else
				{
					p = IndicPosition.BelowConsonant;
				}
			}
			else if (cat == IndicCategory.Matra)
			{
				p = MatraPosition(g.CodePoint);
			}
			else if (cat is IndicCategory.SyllableModifier or IndicCategory.VedicSign)
			{
				p = IndicPosition.SyllableModifier;
			}
			else if (cat == IndicCategory.Halant && i > baseIndex && i + 1 < end
				&& (IndicCategory)b[i + 1].Category is IndicCategory.Consonant or IndicCategory.Ra)
			{
				// The halant of a below/post-base consonant goes with it (set below, after the consonant's position is known).
				p = IndicPosition.Unset;
			}
			else
			{
				// Nukta, halant, joiners: attached to what precedes.
				p = last == IndicPosition.Start ? IndicPosition.Base : last;
			}

			g.Position = (byte)p;
			if (p != IndicPosition.Unset)
			{
				last = p;
			}
		}

		for (int i = end - 2; i >= start; i--)
		{
			if (b[i].Position == (byte)IndicPosition.Unset)
			{
				b[i].Position = b[i + 1].Position;
				if (b[i + 1].Category == (byte)IndicCategory.PreBaseReordering)
				{
					b[i].Mask |= pref;
				}
			}
		}

		// Feature masks of the basic forms: half forms before the base, below/above/post forms after it.
		for (int i = limit; i < end; i++)
		{
			ref GlyphInfo g = ref b[i];
			if (i < baseIndex)
			{
				g.Mask |= half;
			}
			else if (i > baseIndex)
			{
				g.Mask |= blwf | abvf | pstf;
			}
		}

		// Bengali (and the others) word-initial pre-base matra: the init feature.
		if (init != 0 && (start == 0 || !IsLetter(b[start - 1].CodePoint)))
		{
			for (int i = start; i < end; i++)
			{
				if (b[i].Position == (byte)IndicPosition.PreMatra)
				{
					b[i].Mask |= init;
				}
			}
		}

		// The original shaping model puts the halant after a below/post-base consonant (consonant + halant).
		if (!v2)
		{
			for (int i = baseIndex + 1; i + 1 < end; i++)
			{
				if (b[i].Category == (byte)IndicCategory.Halant && b[i + 1].Category is (byte)IndicCategory.Consonant or (byte)IndicCategory.Ra or (byte)IndicCategory.PreBaseReordering)
				{
					b.Move(i, i + 1);
					i++;
				}
			}
		}

		// Stable sort by position (insertion sort: syllables are short).
		for (int i = start + 1; i < end; i++)
		{
			int k = i;
			while (k > start && b[k - 1].Position > b[k].Position)
			{
				b.Move(k, k - 1);
				k--;
			}
		}
	}

	/// <summary>Final reordering of a syllable after the basic features.</summary>
	private static void FinalReorder(ShapingRun run, int start, int end, ScriptInfo info)
	{
		GlyphBuffer b = run.Buffer;
		int baseIndex = -1;
		for (int i = start; i < end; i++)
		{
			if ((b[i].Flags & GlyphFlags.Base) != 0)
			{
				baseIndex = i;
				break;
			}
		}

		if (baseIndex < 0)
		{
			for (int i = start; i < end; i++)
			{
				if (b[i].Position <= (byte)IndicPosition.Base)
				{
					baseIndex = i;
				}
			}

			if (baseIndex < 0)
			{
				return;
			}
		}

		// Pre-base matras: after the last standalone halant (and a joiner after it) before the base.
		int matraStart = start;
		while (matraStart < end && b[matraStart].Position == (byte)IndicPosition.Reph)
		{
			matraStart++;
		}

		int matraCount = 0;
		while (matraStart + matraCount < baseIndex && b[matraStart + matraCount].Position == (byte)IndicPosition.PreMatra)
		{
			matraCount++;
		}

		if (matraCount > 0)
		{
			int target = -1;
			for (int i = matraStart + matraCount; i < baseIndex; i++)
			{
				if (b[i].Category == (byte)IndicCategory.Halant && (b[i].Flags & GlyphFlags.Ligated) == 0)
				{
					target = i + 1;
					while (target < baseIndex && b[target].Category is (byte)IndicCategory.Zwj or (byte)IndicCategory.Zwnj)
					{
						target++;
					}
				}
			}

			if (target > 0)
			{
				for (int k = 0; k < matraCount; k++)
				{
					b.Move(matraStart, target - 1);
				}
			}
		}

		// Pre-base reordering consonants (pref) that the font substituted: before the base. With the version 2 order
		// the pref glyph is a ligature of the halant and the consonant, which keeps the halant's info and mask.
		uint pref = run.Plan.MaskOf(FeatureTags.Pref);
		for (int i = baseIndex + 1; i < end; i++)
		{
			if (pref != 0 && (b[i].Mask & pref) != 0 && (b[i].Flags & GlyphFlags.Substituted) != 0)
			{
				int at = FindBase(b, start, end);
				b.Move(i, at);
			}
		}

		// The reph: from the start of the syllable to its script position.
		if (b[start].Position == (byte)IndicPosition.Reph && (b[start].Category is (byte)IndicCategory.Ra or (byte)IndicCategory.Repha))
		{
			int count = 1;
			while (start + count < end && b[start + count].Position == (byte)IndicPosition.Reph)
			{
				count++;
			}

			int baseNow = FindBase(b, start, end);
			int target = end;
			for (int i = baseNow + 1; i < end; i++)
			{
				if (b[i].Position >= (byte)info.RephBefore)
				{
					target = i;
					break;
				}
			}

			for (int k = 0; k < count; k++)
			{
				b.Move(start, target - 1);
			}
		}
	}

	private static int FindBase(GlyphBuffer b, int start, int end)
	{
		for (int i = start; i < end; i++)
		{
			if ((b[i].Flags & GlyphFlags.Base) != 0)
			{
				return i;
			}
		}

		return start;
	}

	private static bool IsLetter(int cp)
	{
		UnicodeCategory gc = UnicodeProperties.GetGeneralCategory(cp);
		return gc is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
			or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or UnicodeCategory.NonSpacingMark
			or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;
	}

	/// <summary>Returns the halant glyph of the syllable (or of the script's virama).</summary>
	private static int FindHalantGlyph(ShapingRun run, int start, int end)
	{
		GlyphBuffer b = run.Buffer;
		for (int i = start; i < end; i++)
		{
			if (b[i].Category == (byte)IndicCategory.Halant)
			{
				return b[i].Glyph;
			}
		}

		int virama = run.Script switch
		{
			UnicodeScript.Devanagari => 0x094D,
			UnicodeScript.Bengali => 0x09CD,
			UnicodeScript.Gurmukhi => 0x0A4D,
			UnicodeScript.Gujarati => 0x0ACD,
			UnicodeScript.Oriya => 0x0B4D,
			UnicodeScript.Tamil => 0x0BCD,
			UnicodeScript.Telugu => 0x0C4D,
			UnicodeScript.Kannada => 0x0CCD,
			UnicodeScript.Malayalam => 0x0D4D,
			UnicodeScript.Sinhala => 0x0DCA,
			_ => 0,
		};
		return virama == 0 ? 0 : run.GlyphOf(virama);
	}

	private static void PairOf(Span<int> pair, int consonant, int halant, bool v2)
	{
		pair[0] = v2 ? halant : consonant;
		pair[1] = v2 ? consonant : halant;
	}

	/// <summary>Returns whether <paramref name="feature"/> substitutes the consonant with a halant (in the model's order).</summary>
	private static bool WouldForm(ShapingRun run, uint feature, int consonant, int halant, bool v2)
	{
		if (halant == 0)
		{
			return false;
		}

		Span<int> pair = stackalloc int[2];
		PairOf(pair, consonant, halant, v2);
		return run.WouldSubstitute(feature, pair, ProbeWithoutContext(run, v2));
	}

	/// <summary>Returns whether the font has a below-base, post-base or pre-base-reordering form of a consonant.</summary>
	private static bool HasPostForm(ShapingRun run, int consonant, int halant, bool v2)
	{
		if (halant == 0)
		{
			return false;
		}

		Span<int> pair = stackalloc int[2];
		PairOf(pair, consonant, halant, v2);
		bool noContext = ProbeWithoutContext(run, v2);
		return run.WouldSubstitute(FeatureTags.Blwf, pair, noContext) || run.WouldSubstitute(FeatureTags.Pstf, pair, noContext) || run.WouldSubstitute(FeatureTags.Pref, pair, noContext);
	}

	/// <summary>
	/// Returns whether the consonant forms are probed without the context of chaining rules: for Malayalam and the
	/// original (version 1) Indic tags, whose fonts give below- and post-base forms in context, as HarfBuzz probes them
	/// (FreeSans and FreeSerif form Malayalam ka below the base only after a consonant: probed with context, ka was
	/// taken for the base and drawn in full after a visible virama).
	/// </summary>
	private static bool ProbeWithoutContext(ShapingRun run, bool v2) => !v2 || run.Script == UnicodeScript.Malayalam;

	/// <summary>The per-script parameters.</summary>
	/// <param name="RephBefore">The reph moves before the first glyph after the base with this position or later.</param>
	private readonly record struct ScriptInfo(IndicPosition RephBefore);
}
