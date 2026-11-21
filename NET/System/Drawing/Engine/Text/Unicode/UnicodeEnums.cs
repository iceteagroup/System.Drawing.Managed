// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Unicode;

// The member names below are matched by the table generator (tools/Engine/U) against the short and long aliases in
// PropertyValueAliases.txt (underscores removed, case-insensitive). Changing a name or adding a value requires
// regenerating the tables. The numeric values are what the generated tables store.

/// <summary>The Bidi_Class property (UAX #9, Table 4).</summary>
internal enum BidiClass : byte
{
	/// <summary>Left_To_Right.</summary>
	L,

	/// <summary>Right_To_Left.</summary>
	R,

	/// <summary>Arabic_Letter.</summary>
	AL,

	/// <summary>European_Number.</summary>
	EN,

	/// <summary>European_Separator.</summary>
	ES,

	/// <summary>European_Terminator.</summary>
	ET,

	/// <summary>Arabic_Number.</summary>
	AN,

	/// <summary>Common_Separator.</summary>
	CS,

	/// <summary>Nonspacing_Mark.</summary>
	NSM,

	/// <summary>Boundary_Neutral.</summary>
	BN,

	/// <summary>Paragraph_Separator.</summary>
	B,

	/// <summary>Segment_Separator.</summary>
	S,

	/// <summary>White_Space.</summary>
	WS,

	/// <summary>Other_Neutral.</summary>
	ON,

	/// <summary>Left_To_Right_Embedding.</summary>
	LRE,

	/// <summary>Left_To_Right_Override.</summary>
	LRO,

	/// <summary>Right_To_Left_Embedding.</summary>
	RLE,

	/// <summary>Right_To_Left_Override.</summary>
	RLO,

	/// <summary>Pop_Directional_Format.</summary>
	PDF,

	/// <summary>Left_To_Right_Isolate.</summary>
	LRI,

	/// <summary>Right_To_Left_Isolate.</summary>
	RLI,

	/// <summary>First_Strong_Isolate.</summary>
	FSI,

	/// <summary>Pop_Directional_Isolate.</summary>
	PDI,
}

/// <summary>The Bidi_Paired_Bracket_Type property (BidiBrackets.txt).</summary>
internal enum BidiPairedBracketType : byte
{
	/// <summary>Not a paired bracket.</summary>
	None,

	/// <summary>An opening paired bracket.</summary>
	Open,

	/// <summary>A closing paired bracket.</summary>
	Close,
}

/// <summary>The Line_Break property (UAX #14, Table 1), short aliases.</summary>
internal enum LineBreakClass : byte
{
	/// <summary>Unknown (default for unassigned code points).</summary>
	XX,

	/// <summary>Ambiguous (Alphabetic or Ideographic).</summary>
	AI,

	/// <summary>Aksara.</summary>
	AK,

	/// <summary>Alphabetic.</summary>
	AL,

	/// <summary>Aksara_Prebase.</summary>
	AP,

	/// <summary>Aksara_Start.</summary>
	AS,

	/// <summary>Break_Both (em dash).</summary>
	B2,

	/// <summary>Break_After.</summary>
	BA,

	/// <summary>Break_Before.</summary>
	BB,

	/// <summary>Mandatory_Break.</summary>
	BK,

	/// <summary>Contingent_Break.</summary>
	CB,

	/// <summary>Conditional_Japanese_Starter.</summary>
	CJ,

	/// <summary>Close_Punctuation.</summary>
	CL,

	/// <summary>Combining_Mark.</summary>
	CM,

	/// <summary>Close_Parenthesis.</summary>
	CP,

	/// <summary>Carriage_Return.</summary>
	CR,

	/// <summary>E_Base (emoji base).</summary>
	EB,

	/// <summary>E_Modifier (emoji modifier).</summary>
	EM,

	/// <summary>Exclamation/Interrogation.</summary>
	EX,

	/// <summary>Glue (non-breaking).</summary>
	GL,

	/// <summary>Hangul LV syllable.</summary>
	H2,

	/// <summary>Hangul LVT syllable.</summary>
	H3,

	/// <summary>Unambiguous_Hyphen.</summary>
	HH,

	/// <summary>Hebrew_Letter.</summary>
	HL,

	/// <summary>Hyphen (hyphen-minus).</summary>
	HY,

	/// <summary>Ideographic.</summary>
	ID,

	/// <summary>Inseparable.</summary>
	IN,

	/// <summary>Infix_Numeric separator.</summary>
	IS,

	/// <summary>Hangul leading jamo.</summary>
	JL,

	/// <summary>Hangul trailing jamo.</summary>
	JT,

	/// <summary>Hangul vowel jamo.</summary>
	JV,

	/// <summary>Line_Feed.</summary>
	LF,

	/// <summary>Next_Line.</summary>
	NL,

	/// <summary>Nonstarter.</summary>
	NS,

	/// <summary>Numeric.</summary>
	NU,

	/// <summary>Open_Punctuation.</summary>
	OP,

	/// <summary>Postfix_Numeric.</summary>
	PO,

	/// <summary>Prefix_Numeric.</summary>
	PR,

	/// <summary>Quotation.</summary>
	QU,

	/// <summary>Regional_Indicator.</summary>
	RI,

	/// <summary>Complex_Context (South East Asian).</summary>
	SA,

	/// <summary>Surrogate.</summary>
	SG,

	/// <summary>Space.</summary>
	SP,

	/// <summary>Break_Symbols (solidus).</summary>
	SY,

	/// <summary>Virama_Final.</summary>
	VF,

	/// <summary>Virama.</summary>
	VI,

	/// <summary>Word_Joiner.</summary>
	WJ,

	/// <summary>ZWSpace (zero width space).</summary>
	ZW,

	/// <summary>Zero width joiner.</summary>
	ZWJ,
}

/// <summary>The East_Asian_Width property (UAX #11).</summary>
internal enum EastAsianWidth : byte
{
	/// <summary>Neutral (not East Asian).</summary>
	Neutral,

	/// <summary>Ambiguous.</summary>
	Ambiguous,

	/// <summary>Halfwidth.</summary>
	Halfwidth,

	/// <summary>Wide.</summary>
	Wide,

	/// <summary>Fullwidth.</summary>
	Fullwidth,

	/// <summary>Narrow.</summary>
	Narrow,
}

/// <summary>The Grapheme_Cluster_Break property (UAX #29, Table 2).</summary>
internal enum GraphemeClusterBreak : byte
{
	/// <summary>Any other code point.</summary>
	Other,

	/// <summary>Carriage return.</summary>
	CR,

	/// <summary>Line feed.</summary>
	LF,

	/// <summary>Controls and separators.</summary>
	Control,

	/// <summary>Grapheme extenders.</summary>
	Extend,

	/// <summary>Zero width joiner.</summary>
	ZWJ,

	/// <summary>Regional indicator.</summary>
	RegionalIndicator,

	/// <summary>Prepended characters.</summary>
	Prepend,

	/// <summary>Spacing marks.</summary>
	SpacingMark,

	/// <summary>Hangul leading jamo.</summary>
	L,

	/// <summary>Hangul vowel jamo (and other conjoining vowels).</summary>
	V,

	/// <summary>Hangul trailing jamo.</summary>
	T,

	/// <summary>Hangul LV syllable.</summary>
	LV,

	/// <summary>Hangul LVT syllable.</summary>
	LVT,
}

/// <summary>The Word_Break property (UAX #29, Table 3).</summary>
internal enum WordBreakProperty : byte
{
	/// <summary>Any other code point.</summary>
	Other,

	/// <summary>Carriage return.</summary>
	CR,

	/// <summary>Line feed.</summary>
	LF,

	/// <summary>Other newlines.</summary>
	Newline,

	/// <summary>Extenders.</summary>
	Extend,

	/// <summary>Zero width joiner.</summary>
	ZWJ,

	/// <summary>Regional indicator.</summary>
	RegionalIndicator,

	/// <summary>Format characters.</summary>
	Format,

	/// <summary>Katakana.</summary>
	Katakana,

	/// <summary>Hebrew letters.</summary>
	HebrewLetter,

	/// <summary>Other letters.</summary>
	ALetter,

	/// <summary>Apostrophe.</summary>
	SingleQuote,

	/// <summary>Quotation mark.</summary>
	DoubleQuote,

	/// <summary>Full stop and similar.</summary>
	MidNumLet,

	/// <summary>Colon and similar.</summary>
	MidLetter,

	/// <summary>Comma and similar.</summary>
	MidNum,

	/// <summary>Digits.</summary>
	Numeric,

	/// <summary>Connector punctuation.</summary>
	ExtendNumLet,

	/// <summary>Horizontal whitespace.</summary>
	WSegSpace,
}

/// <summary>The Indic_Conjunct_Break property (DerivedCoreProperties.txt), used by rule GB9c.</summary>
internal enum IndicConjunctBreak : byte
{
	/// <summary>Not part of a conjunct.</summary>
	None,

	/// <summary>A virama-like linker.</summary>
	Linker,

	/// <summary>A consonant.</summary>
	Consonant,

	/// <summary>An extender inside a conjunct.</summary>
	Extend,
}
