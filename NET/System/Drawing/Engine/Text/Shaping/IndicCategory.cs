// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>The character categories of the Indic syllable grammar (from Indic_Syllabic_Category).</summary>
internal enum IndicCategory : byte
{
	/// <summary>Not part of a syllable.</summary>
	Other,

	/// <summary>A consonant.</summary>
	Consonant,

	/// <summary>An independent vowel.</summary>
	Vowel,

	/// <summary>A nukta.</summary>
	Nukta,

	/// <summary>A halant (virama).</summary>
	Halant,

	/// <summary>Zero width non-joiner.</summary>
	Zwnj,

	/// <summary>Zero width joiner.</summary>
	Zwj,

	/// <summary>A dependent vowel (matra).</summary>
	Matra,

	/// <summary>A syllable modifier (bindu, visarga, ...).</summary>
	SyllableModifier,

	/// <summary>A Vedic sign (cantillation mark).</summary>
	VedicSign,

	/// <summary>A consonant placeholder (NBSP, dashes).</summary>
	Placeholder,

	/// <summary>The dotted circle.</summary>
	DottedCircle,

	/// <summary>The Ra of the script (forms the reph).</summary>
	Ra,

	/// <summary>A pre-composed repha (Consonant_Preceding_Repha).</summary>
	Repha,

	/// <summary>A consonant after the base with a pre-base-reordering form (set by the initial reordering).</summary>
	PreBaseReordering,
}
