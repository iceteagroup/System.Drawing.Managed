// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>
/// Syllable identification of the Microsoft Indic specifications ("Analyze the text: consonant syllable, vowel-based
/// syllable, stand-alone syllable"), over the <see cref="IndicCategory"/> of each glyph. Marks without a base form a
/// broken syllable, which gets a dotted circle base when the font has one.
/// </summary>
internal static class IndicSyllables
{
	/// <summary>Numbers the syllables of the run (0: not a syllable) and inserts dotted circles.</summary>
	public static void Mark(ShapingRun run)
	{
		GlyphBuffer b = run.Buffer;
		ushort number = 0;
		int dottedCircle = -1;
		int i = 0;
		while (i < b.Count)
		{
			int end = Match(b, i, out bool broken);
			if (broken)
			{
				if (dottedCircle < 0)
				{
					dottedCircle = run.GlyphOf(ShapingProperties.DottedCircle);
				}

				if (dottedCircle != 0)
				{
					GlyphInfo dc = run.MakeGlyph(ShapingProperties.DottedCircle, b[i].Cluster, ShapePlan.GlobalBit);
					dc.Category = (byte)IndicCategory.DottedCircle;
					dc.Flags = GlyphFlags.Inserted;
					if (b.Insert(i, dc))
					{
						end = Match(b, i, out _);
					}
				}
			}

			bool syllable = end > i + 1 || broken || IsBaseLike((IndicCategory)b[i].Category) || (IndicCategory)b[i].Category == IndicCategory.Vowel;
			ushort value = 0;
			if (syllable)
			{
				number = (ushort)(number == ushort.MaxValue ? 1 : number + 1);
				value = number;
			}

			for (int k = i; k < end; k++)
			{
				b[k].Syllable = value;
			}

			i = end;
		}
	}

	private static IndicCategory At(GlyphBuffer b, int i) => i < b.Count ? (IndicCategory)b[i].Category : IndicCategory.Other;

	private static bool IsBaseLike(IndicCategory c) => c is IndicCategory.Consonant or IndicCategory.Ra or IndicCategory.Placeholder or IndicCategory.DottedCircle;

	private static bool IsJoiner(IndicCategory c) => c is IndicCategory.Zwj or IndicCategory.Zwnj;

	/// <summary>Returns the end of the syllable starting at <paramref name="i"/>.</summary>
	private static int Match(GlyphBuffer b, int i, out bool broken)
	{
		broken = false;
		IndicCategory c = At(b, i);
		int j = i;
		if (c == IndicCategory.Repha && IsBaseLike(At(b, i + 1)))
		{
			j++;
			c = At(b, j);
		}

		if (c == IndicCategory.Vowel)
		{
			j = SkipNukta(b, j + 1);
			while (true)
			{
				int k = HalantGroup(b, j);
				if (k > j && IsBaseLike(At(b, k)))
				{
					j = SkipNukta(b, k + 1);
					continue;
				}

				break;
			}

			return Modifiers(b, j);
		}

		if (IsBaseLike(c))
		{
			while (true)
			{
				j = SkipNukta(b, j + 1);
				int k = HalantGroup(b, j);
				if (k == j)
				{
					break;
				}

				if (IsBaseLike(At(b, k)))
				{
					j = k;
					continue;
				}

				// Ra + halant + independent vowel: a vowel-based syllable with a reph.
				if (At(b, k) == IndicCategory.Vowel && k == i + 2 && At(b, i) == IndicCategory.Ra)
				{
					j = SkipNukta(b, k + 1);
					return Modifiers(b, j);
				}

				return Modifiers(b, k);
			}

			return Modifiers(b, j);
		}

		if (c is IndicCategory.Nukta or IndicCategory.Halant or IndicCategory.Matra or IndicCategory.SyllableModifier or IndicCategory.VedicSign
			|| (IsJoiner(c) && At(b, i + 1) is IndicCategory.Halant or IndicCategory.Matra))
		{
			broken = true;
			j = SkipNukta(b, i);
			j = HalantGroup(b, j);
			return Math.Max(i + 1, Modifiers(b, j));
		}

		return i + 1;
	}

	private static int SkipNukta(GlyphBuffer b, int j)
	{
		while (At(b, j) == IndicCategory.Nukta)
		{
			j++;
		}

		return j;
	}

	/// <summary>Returns the index after a halant group (halant [joiner] or joiner halant) at <paramref name="j"/>, or <paramref name="j"/>.</summary>
	private static int HalantGroup(GlyphBuffer b, int j)
	{
		if (At(b, j) == IndicCategory.Halant)
		{
			return IsJoiner(At(b, j + 1)) ? j + 2 : j + 1;
		}

		if (IsJoiner(At(b, j)) && At(b, j + 1) == IndicCategory.Halant)
		{
			return j + 2;
		}

		return j;
	}

	/// <summary>Skips the matras (each with nukta and halant) and the syllable modifiers of a syllable.</summary>
	private static int Modifiers(GlyphBuffer b, int j)
	{
		while (true)
		{
			if (IsJoiner(At(b, j)) && At(b, j + 1) == IndicCategory.Matra)
			{
				j++;
			}

			if (At(b, j) != IndicCategory.Matra)
			{
				break;
			}

			j = SkipNukta(b, j + 1);
			if (At(b, j) == IndicCategory.Halant)
			{
				j++;
			}
		}

		while (At(b, j) is IndicCategory.SyllableModifier or IndicCategory.VedicSign or IndicCategory.Nukta)
		{
			j++;
		}

		return j;
	}
}
