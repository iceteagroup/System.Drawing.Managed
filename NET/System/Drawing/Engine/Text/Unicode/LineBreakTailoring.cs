// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Unicode;

/// <summary>
/// A hook to tailor the default line breaking algorithm (UAX #14 section 8), for example to match the GDI+ line
/// breaker. The default implementation changes nothing.
/// </summary>
/// <remarks>
/// Known differences between GDI+ and the default UAX #14 rules (to be measured by the golden harness and implemented
/// here): GDI+ parity: unverified (GDI+ breaks after a hyphen-minus also before digits, which LB25 forbids in "a -1";
/// GDI+ allows breaks between ideographs and after most CJK punctuation like UAX #14, but treats East Asian quotation
/// marks (QU) as breaking; GDI+ may break before an opening parenthesis after a letter, which LB30 forbids; GDI+ breaks
/// words that do not fit at character (grapheme) boundaries, which is an emergency break done by the layout, not here;
/// Thai/Lao/Khmer/Myanmar (SA) break at the word boundaries of <see cref="DictionaryWordBreaker"/> in every layout).
/// </remarks>
internal class LineBreakTailoring
{
	/// <summary>Gets the shared instance that changes nothing.</summary>
	public static LineBreakTailoring Default { get; } = new();

	/// <summary>
	/// Rule LB1 hook: returns the class to use for a code point before the default resolution of AI, CB, CJ, SA, SG and
	/// XX. Classes of the non-tailorable rules (BK, CM, CR, GL, LF, NL, SP, WJ, ZW, ZWJ) must not be changed.
	/// </summary>
	public virtual LineBreakClass ResolveClass(int codePoint, LineBreakClass lineBreakClass) => lineBreakClass;

	/// <summary>
	/// Adjusts the decision at a boundary between two characters (after rules LB9/LB10, with their effective classes).
	/// Mandatory breaks are not passed here (they cannot be tailored).
	/// </summary>
	/// <param name="before">The effective class before the boundary.</param>
	/// <param name="after">The effective class after the boundary.</param>
	/// <param name="kind">The default decision (<see cref="LineBreakKind.None"/> or <see cref="LineBreakKind.Allowed"/>).</param>
	public virtual LineBreakKind AdjustBreak(LineBreakClass before, LineBreakClass after, LineBreakKind kind) => kind;
}
