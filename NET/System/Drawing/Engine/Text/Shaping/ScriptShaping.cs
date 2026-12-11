// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Unicode;

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>The shaper and the OpenType script tags (OpenType "Script tags" registry) of each Unicode script.</summary>
internal static class ScriptShaping
{
	private static readonly ShaperKind[] Kinds = BuildKinds();
	private static readonly uint[]?[] TagCache = new uint[Kinds.Length][];

	/// <summary>Returns the shaper of <paramref name="script"/>.</summary>
	public static ShaperKind GetShaper(UnicodeScript script) => (int)script < Kinds.Length ? Kinds[(int)script] : ShaperKind.None;

	/// <summary>
	/// Returns the OpenType script tags to try, in order, for <paramref name="script"/>: the version 2 tag of the Indic
	/// scripts first, then the original tag.
	/// </summary>
	public static uint[] GetScriptTags(UnicodeScript script)
	{
		// Idempotent cache, published with Volatile (the arrays are never written after creation; callers must not).
		if ((uint)script < (uint)TagCache.Length)
		{
			uint[]? tags = Volatile.Read(ref TagCache[(int)script]);
			if (tags is null)
			{
				tags = BuildScriptTags(script);
				Volatile.Write(ref TagCache[(int)script], tags);
			}

			return tags;
		}

		return BuildScriptTags(script);
	}

	private static uint[] BuildScriptTags(UnicodeScript script)
	{
		switch (script)
		{
			case UnicodeScript.Devanagari: return [Tag("dev2"), Tag("deva")];
			case UnicodeScript.Bengali: return [Tag("bng2"), Tag("beng")];
			case UnicodeScript.Gurmukhi: return [Tag("gur2"), Tag("guru")];
			case UnicodeScript.Gujarati: return [Tag("gjr2"), Tag("gujr")];
			case UnicodeScript.Oriya: return [Tag("ory2"), Tag("orya")];
			case UnicodeScript.Tamil: return [Tag("tml2"), Tag("taml")];
			case UnicodeScript.Telugu: return [Tag("tel2"), Tag("telu")];
			case UnicodeScript.Kannada: return [Tag("knd2"), Tag("knda")];
			case UnicodeScript.Malayalam: return [Tag("mlm2"), Tag("mlym")];
			case UnicodeScript.Myanmar: return [Tag("mym2"), Tag("mymr")];
			case UnicodeScript.Common or UnicodeScript.Inherited or UnicodeScript.Unknown: return [];
			case UnicodeScript.Hiragana or UnicodeScript.Katakana: return [Tag("kana")];
		}

		string code = UnicodeProperties.GetScriptCode(script);
		string tag = code switch
		{
			"Laoo" => "lao ",
			"Nkoo" => "nko ",
			"Yiii" => "yi  ",
			"Vaii" => "vai ",
			_ => code.ToLowerInvariant(),
		};
		return [Tag(tag)];
	}

	/// <summary>Returns whether <paramref name="tag"/> is an Indic version 2 script tag (ending in '2', the new shaping model).</summary>
	public static bool IsIndicV2(uint tag) => (tag & 0xFF) == '2';

	private static uint Tag(string s) => ((uint)s[0] << 24) | ((uint)s[1] << 16) | ((uint)s[2] << 8) | s[3];

	private static ShaperKind[] BuildKinds()
	{
		int count = 0;
#if NET
		foreach (UnicodeScript s in Enum.GetValues<UnicodeScript>())
#else
		foreach (UnicodeScript s in (UnicodeScript[])Enum.GetValues(typeof(UnicodeScript)))
#endif
		{
			count = Math.Max(count, (int)s + 1);
		}

		var kinds = new ShaperKind[count];

		// Every script with letters of an Indic syllabic category (consonants, vowels) is complex: the Universal
		// Shaping Engine, unless a dedicated shaper handles it below.
		ReadOnlySpan<uint> syllabic = ShapingTables.Syllabic;
		for (int i = 0; i < syllabic.Length; i += 2)
		{
			var category = (IndicSyllabicCategory)(syllabic[i] & 0xFF);
			if (category is IndicSyllabicCategory.Consonant or IndicSyllabicCategory.VowelIndependent or IndicSyllabicCategory.VowelDependent)
			{
				UnicodeScript s = UnicodeProperties.GetScript((int)(syllabic[i] >> 8));
				if ((int)s < count && s is not (UnicodeScript.Common or UnicodeScript.Inherited or UnicodeScript.Unknown))
				{
					kinds[(int)s] = ShaperKind.Universal;
				}
			}
		}

		foreach (UnicodeScript s in new[]
		{
			UnicodeScript.Devanagari, UnicodeScript.Bengali, UnicodeScript.Gurmukhi, UnicodeScript.Gujarati, UnicodeScript.Oriya,
			UnicodeScript.Tamil, UnicodeScript.Telugu, UnicodeScript.Kannada, UnicodeScript.Malayalam, UnicodeScript.Sinhala,
		})
		{
			kinds[(int)s] = ShaperKind.Indic;
		}

		// Cursive joining scripts: the scripts of the dual- and left-joining letters of ArabicShaping.txt.
		ReadOnlySpan<uint> joining = ShapingTables.Joining;
		for (int i = 0; i < joining.Length; i += 2)
		{
			var type = (JoiningType)(joining[i] & 0xFF);
			if (type is JoiningType.DualJoining or JoiningType.LeftJoining)
			{
				UnicodeScript s = UnicodeProperties.GetScript((int)(joining[i] >> 8));
				if ((int)s < count && s is not (UnicodeScript.Common or UnicodeScript.Inherited or UnicodeScript.Unknown))
				{
					kinds[(int)s] = ShaperKind.Arabic;
				}
			}
		}

		kinds[(int)UnicodeScript.Hebrew] = ShaperKind.Hebrew;

		// Scripts with their own Microsoft engines that this shaper handles with the default model plus marks.
		foreach (UnicodeScript s in new[] { UnicodeScript.Thai, UnicodeScript.Lao, UnicodeScript.Tibetan })
		{
			kinds[(int)s] = ShaperKind.Default;
		}

		return kinds;
	}
}
