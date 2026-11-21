// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>The Universal Shaping Engine character categories this shaper distinguishes.</summary>
internal enum UseCategory : byte
{
	/// <summary>O: other (not part of a cluster).</summary>
	Other,

	/// <summary>B: base (consonant, independent vowel, number).</summary>
	Base,

	/// <summary>GB: generic base (placeholders, dotted circle).</summary>
	GenericBase,

	/// <summary>CS: consonant with stacker.</summary>
	ConsonantWithStacker,

	/// <summary>R: repha.</summary>
	Repha,

	/// <summary>SUB: subjoined consonant.</summary>
	Subjoined,

	/// <summary>M: medial consonant (not pre-base).</summary>
	Medial,

	/// <summary>MPre: pre-base medial consonant.</summary>
	MedialPre,

	/// <summary>F: final consonant.</summary>
	Final,

	/// <summary>H: halant or stacker.</summary>
	Halant,

	/// <summary>N: nukta.</summary>
	Nukta,

	/// <summary>V: dependent vowel (not pre-base).</summary>
	Vowel,

	/// <summary>VPre: pre-base dependent vowel.</summary>
	VowelPre,

	/// <summary>VM: vowel modifier (not pre-base).</summary>
	VowelModifier,

	/// <summary>VMPre: pre-base vowel modifier.</summary>
	VowelModifierPre,

	/// <summary>SM: syllable modifier, tone mark, other marks.</summary>
	SyllableModifier,

	/// <summary>ZWJ.</summary>
	Zwj,

	/// <summary>ZWNJ.</summary>
	Zwnj,

	/// <summary>CGJ.</summary>
	Cgj,

	/// <summary>VS: variation selector.</summary>
	VariationSelector,
}
