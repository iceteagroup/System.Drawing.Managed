// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>The limits that keep shaping of malicious fonts and texts bounded.</summary>
internal static class ShapingLimits
{
	/// <summary>The maximum nesting of contextual lookups (a nested lookup deeper than this is not applied).</summary>
	public const int MaxNestingDepth = 8;

	/// <summary>The operations (subtable attempts and glyph match steps) per run: a base plus a budget per glyph.</summary>
	public const int BaseOperations = 200_000;

	/// <summary>The operations added per glyph of a run.</summary>
	public const int OperationsPerGlyph = 2_000;

	/// <summary>The upper bound of the operations of one run.</summary>
	public const int MaxOperations = 20_000_000;

	/// <summary>The most glyphs a run may grow to through multiple substitutions: a factor of its length plus a margin.</summary>
	public const int GrowthFactor = 4;

	/// <summary>The margin of glyphs a run may grow by beyond the factor.</summary>
	public const int GrowthMargin = 64;

	/// <summary>The maximum length of a context (input, backtrack or lookahead sequence) the engine matches.</summary>
	public const int MaxContextLength = 64;

	/// <summary>The longest syllable the Indic and USE shapers reorder (longer ones are left in logical order).</summary>
	public const int MaxSyllableLength = 64;
}
