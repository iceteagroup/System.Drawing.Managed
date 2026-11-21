// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>The Joining_Type property (ArabicShaping.txt, Unicode chapter 9.2).</summary>
internal enum JoiningType : byte
{
	/// <summary>Non_Joining (U); also the default for characters not listed.</summary>
	NonJoining,

	/// <summary>Transparent (T): skipped by the joining analysis (marks, most format characters).</summary>
	Transparent,

	/// <summary>Right_Joining (R): joins on its right side (with the previous letter) only.</summary>
	RightJoining,

	/// <summary>Left_Joining (L): joins on its left side (with the next letter) only.</summary>
	LeftJoining,

	/// <summary>Dual_Joining (D).</summary>
	DualJoining,

	/// <summary>Join_Causing (C): tatweel, ZWJ.</summary>
	JoinCausing,
}

/// <summary>The Indic_Syllabic_Category property (IndicSyllabicCategory.txt).</summary>
internal enum IndicSyllabicCategory : byte
{
	/// <summary>Other (the default).</summary>
	Other,

	/// <summary>Avagraha.</summary>
	Avagraha,

	/// <summary>Bindu (anusvara, candrabindu).</summary>
	Bindu,

	/// <summary>Brahmi_Joining_Number.</summary>
	BrahmiJoiningNumber,

	/// <summary>Cantillation_Mark.</summary>
	CantillationMark,

	/// <summary>Consonant.</summary>
	Consonant,

	/// <summary>Consonant_Dead.</summary>
	ConsonantDead,

	/// <summary>Consonant_Final.</summary>
	ConsonantFinal,

	/// <summary>Consonant_Head_Letter.</summary>
	ConsonantHeadLetter,

	/// <summary>Consonant_Initial_Postfixed.</summary>
	ConsonantInitialPostfixed,

	/// <summary>Consonant_Killer.</summary>
	ConsonantKiller,

	/// <summary>Consonant_Medial.</summary>
	ConsonantMedial,

	/// <summary>Consonant_Placeholder.</summary>
	ConsonantPlaceholder,

	/// <summary>Consonant_Preceding_Repha.</summary>
	ConsonantPrecedingRepha,

	/// <summary>Consonant_Prefixed.</summary>
	ConsonantPrefixed,

	/// <summary>Consonant_Subjoined.</summary>
	ConsonantSubjoined,

	/// <summary>Consonant_Succeeding_Repha.</summary>
	ConsonantSucceedingRepha,

	/// <summary>Consonant_With_Stacker.</summary>
	ConsonantWithStacker,

	/// <summary>Gemination_Mark.</summary>
	GeminationMark,

	/// <summary>Invisible_Stacker.</summary>
	InvisibleStacker,

	/// <summary>Joiner (ZWJ).</summary>
	Joiner,

	/// <summary>Modifying_Letter.</summary>
	ModifyingLetter,

	/// <summary>Non_Joiner (ZWNJ).</summary>
	NonJoiner,

	/// <summary>Nukta.</summary>
	Nukta,

	/// <summary>Number.</summary>
	Number,

	/// <summary>Number_Joiner.</summary>
	NumberJoiner,

	/// <summary>Pure_Killer.</summary>
	PureKiller,

	/// <summary>Register_Shifter.</summary>
	RegisterShifter,

	/// <summary>Reordering_Killer.</summary>
	ReorderingKiller,

	/// <summary>Syllable_Modifier.</summary>
	SyllableModifier,

	/// <summary>Tone_Letter.</summary>
	ToneLetter,

	/// <summary>Tone_Mark.</summary>
	ToneMark,

	/// <summary>Virama.</summary>
	Virama,

	/// <summary>Visarga.</summary>
	Visarga,

	/// <summary>Vowel.</summary>
	Vowel,

	/// <summary>Vowel_Dependent (matra).</summary>
	VowelDependent,

	/// <summary>Vowel_Independent.</summary>
	VowelIndependent,
}

/// <summary>The Indic_Positional_Category property (IndicPositionalCategory.txt).</summary>
internal enum IndicPositionalCategory : byte
{
	/// <summary>NA (the default).</summary>
	None,

	/// <summary>Bottom.</summary>
	Bottom,

	/// <summary>Bottom_And_Left.</summary>
	BottomAndLeft,

	/// <summary>Bottom_And_Right.</summary>
	BottomAndRight,

	/// <summary>Left.</summary>
	Left,

	/// <summary>Left_And_Right.</summary>
	LeftAndRight,

	/// <summary>Overstruck.</summary>
	Overstruck,

	/// <summary>Right.</summary>
	Right,

	/// <summary>Top.</summary>
	Top,

	/// <summary>Top_And_Bottom.</summary>
	TopAndBottom,

	/// <summary>Top_And_Bottom_And_Left.</summary>
	TopAndBottomAndLeft,

	/// <summary>Top_And_Bottom_And_Right.</summary>
	TopAndBottomAndRight,

	/// <summary>Top_And_Left.</summary>
	TopAndLeft,

	/// <summary>Top_And_Left_And_Right.</summary>
	TopAndLeftAndRight,

	/// <summary>Top_And_Right.</summary>
	TopAndRight,

	/// <summary>Visual_Order_Left.</summary>
	VisualOrderLeft,
}
