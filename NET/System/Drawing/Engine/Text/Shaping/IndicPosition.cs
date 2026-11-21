// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>The order of the parts of an Indic syllable after the initial reordering.</summary>
internal enum IndicPosition : byte
{
	/// <summary>Before the first character (no position yet).</summary>
	Start = 0,

	/// <summary>The reph (Ra + halant at the start).</summary>
	Reph = 1,

	/// <summary>A pre-base matra.</summary>
	PreMatra = 2,

	/// <summary>A consonant before the base (half form).</summary>
	PreConsonant = 3,

	/// <summary>The base consonant.</summary>
	Base = 4,

	/// <summary>An above-base consonant form.</summary>
	AboveConsonant = 5,

	/// <summary>A below-base consonant form.</summary>
	BelowConsonant = 6,

	/// <summary>An above-base matra.</summary>
	AboveMatra = 7,

	/// <summary>A below-base matra.</summary>
	BelowMatra = 8,

	/// <summary>A post-base consonant form.</summary>
	PostConsonant = 9,

	/// <summary>A post-base matra.</summary>
	PostMatra = 10,

	/// <summary>A syllable modifier or Vedic sign.</summary>
	SyllableModifier = 11,

	/// <summary>Not set yet (the halant of a consonant after the base takes the consonant's position).</summary>
	Unset = 255,
}
