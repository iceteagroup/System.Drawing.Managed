// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Unicode;

/// <summary>
/// Default text segmentation (UAX #29, revision 49 for Unicode 18.0): extended grapheme clusters and word boundaries
/// on UTF-16 text. Lone surrogates are treated as single characters (Grapheme_Cluster_Break=Control).
/// </summary>
internal static class TextSegmenter
{
	/// <summary>
	/// Returns the end of the extended grapheme cluster that starts at <paramref name="start"/> (which must be a
	/// boundary), or <paramref name="start"/> when it is the end of the text.
	/// </summary>
	public static int NextGraphemeClusterBoundary(ReadOnlySpan<char> text, int start)
	{
		if ((uint)start >= (uint)text.Length)
		{
			return text.Length;
		}

		int cp = UnicodeProperties.DecodeAt(text, start, out int n);
		int i = start + n;
		byte packed = UnicodeTables.GetGrapheme(cp);
		var previous = (GraphemeClusterBreak)(packed & 0x0F);
		bool pictographicRun = (packed & 0x40) != 0; // ExtPict Extend* ending here
		bool pictographicZwj = false;                // ExtPict Extend* ZWJ ending here
		bool linker = (IndicConjunctBreak)((packed >> 4) & 3) == IndicConjunctBreak.Linker; // Linker InCB_Extend* ending here
		int regionalIndicators = previous == GraphemeClusterBreak.RegionalIndicator ? 1 : 0;

		while (i < text.Length)
		{
			cp = UnicodeProperties.DecodeAt(text, i, out n);
			packed = UnicodeTables.GetGrapheme(cp);
			var current = (GraphemeClusterBreak)(packed & 0x0F);
			var incb = (IndicConjunctBreak)((packed >> 4) & 3);
			bool pictographic = (packed & 0x40) != 0;

			if (!IsGraphemeContinuation(previous, current, incb, pictographic, pictographicZwj, linker, regionalIndicators))
			{
				return i;
			}

			pictographicZwj = current == GraphemeClusterBreak.ZWJ && pictographicRun;
			pictographicRun = pictographic || (pictographicRun && current == GraphemeClusterBreak.Extend);
			linker = incb == IndicConjunctBreak.Linker || (linker && incb == IndicConjunctBreak.Extend);
			regionalIndicators = current == GraphemeClusterBreak.RegionalIndicator ? regionalIndicators + 1 : 0;
			previous = current;
			i += n;
		}

		return text.Length;
	}

	private static bool IsGraphemeContinuation(GraphemeClusterBreak previous, GraphemeClusterBreak current, IndicConjunctBreak incb, bool pictographic, bool pictographicZwj, bool linker, int regionalIndicators)
	{
		// GB3, GB4, GB5.
		if (previous == GraphemeClusterBreak.CR && current == GraphemeClusterBreak.LF)
		{
			return true;
		}

		if (previous is GraphemeClusterBreak.Control or GraphemeClusterBreak.CR or GraphemeClusterBreak.LF ||
			current is GraphemeClusterBreak.Control or GraphemeClusterBreak.CR or GraphemeClusterBreak.LF)
		{
			return false;
		}

		// GB6, GB7, GB8.
		switch (previous)
		{
			case GraphemeClusterBreak.L when current is GraphemeClusterBreak.L or GraphemeClusterBreak.V or GraphemeClusterBreak.LV or GraphemeClusterBreak.LVT:
			case GraphemeClusterBreak.LV or GraphemeClusterBreak.V when current is GraphemeClusterBreak.V or GraphemeClusterBreak.T:
			case GraphemeClusterBreak.LVT or GraphemeClusterBreak.T when current == GraphemeClusterBreak.T:
				return true;
		}

		// GB9, GB9a, GB9b.
		if (current is GraphemeClusterBreak.Extend or GraphemeClusterBreak.ZWJ or GraphemeClusterBreak.SpacingMark || previous == GraphemeClusterBreak.Prepend)
		{
			return true;
		}

		// GB9c.
		if (linker && incb == IndicConjunctBreak.Consonant)
		{
			return true;
		}

		// GB11.
		if (pictographicZwj && pictographic)
		{
			return true;
		}

		// GB12, GB13.
		return previous == GraphemeClusterBreak.RegionalIndicator && current == GraphemeClusterBreak.RegionalIndicator && (regionalIndicators & 1) == 1;
	}

	/// <summary>
	/// Marks the extended grapheme cluster boundaries: <paramref name="boundaries"/>[i] is true when a cluster starts or
	/// ends before code unit i (i in 0..text.Length; both ends of non-empty text are boundaries).
	/// </summary>
	public static void GetGraphemeClusterBoundaries(ReadOnlySpan<char> text, Span<bool> boundaries)
	{
		Mark(text, boundaries, words: false);
	}

	/// <summary>
	/// Returns the next word boundary after <paramref name="start"/> (which must be a boundary), or
	/// <paramref name="start"/> when it is the end of the text.
	/// </summary>
	public static int NextWordBoundary(ReadOnlySpan<char> text, int start)
	{
		if ((uint)start >= (uint)text.Length)
		{
			return text.Length;
		}

		int cp = UnicodeProperties.DecodeAt(text, start, out int n);
		int i = start + n;
		WordBreakProperty raw = UnicodeProperties.GetWordBreak(cp);
		bool rawZwj = raw == WordBreakProperty.ZWJ;

		// The last two characters that WB4 does not ignore (WB4: X (Extend | Format | ZWJ)* is treated as X).
		WordBreakProperty last = raw;
		WordBreakProperty beforeLast = WordBreakProperty.Other;
		int regionalIndicators = raw == WordBreakProperty.RegionalIndicator ? 1 : 0;

		while (i < text.Length)
		{
			cp = UnicodeProperties.DecodeAt(text, i, out n);
			WordBreakProperty current = UnicodeProperties.GetWordBreak(cp);

			// WB3, WB3a, WB3b.
			if (raw == WordBreakProperty.CR && current == WordBreakProperty.LF)
			{
				goto Continue;
			}

			if (raw is WordBreakProperty.CR or WordBreakProperty.LF or WordBreakProperty.Newline ||
				current is WordBreakProperty.CR or WordBreakProperty.LF or WordBreakProperty.Newline)
			{
				return i;
			}

			// WB3c, WB3d.
			if ((rawZwj && UnicodeProperties.IsExtendedPictographic(cp)) ||
				(raw == WordBreakProperty.WSegSpace && current == WordBreakProperty.WSegSpace))
			{
				goto Continue;
			}

			// WB4.
			if (current is WordBreakProperty.Extend or WordBreakProperty.Format or WordBreakProperty.ZWJ)
			{
				raw = current;
				rawZwj = current == WordBreakProperty.ZWJ;
				i += n;
				continue;
			}

			if (!IsWordContinuation(text, i + n, beforeLast, last, current, regionalIndicators))
			{
				return i;
			}

		Continue:
			raw = current;
			rawZwj = current == WordBreakProperty.ZWJ;
			if (current is not (WordBreakProperty.Extend or WordBreakProperty.Format or WordBreakProperty.ZWJ))
			{
				beforeLast = last;
				last = current;
				regionalIndicators = current == WordBreakProperty.RegionalIndicator ? regionalIndicators + 1 : 0;
			}

			i += n;
		}

		return text.Length;
	}

	private static bool IsAHLetter(WordBreakProperty p) => p is WordBreakProperty.ALetter or WordBreakProperty.HebrewLetter;

	private static bool IsMidLetterOrQ(WordBreakProperty p) => p is WordBreakProperty.MidLetter or WordBreakProperty.MidNumLet or WordBreakProperty.SingleQuote;

	private static bool IsMidNumOrQ(WordBreakProperty p) => p is WordBreakProperty.MidNum or WordBreakProperty.MidNumLet or WordBreakProperty.SingleQuote;

	/// <summary>The next character that WB4 does not ignore, starting at <paramref name="index"/>.</summary>
	private static WordBreakProperty NextNonIgnored(ReadOnlySpan<char> text, int index)
	{
		while (index < text.Length)
		{
			int cp = UnicodeProperties.DecodeAt(text, index, out int n);
			WordBreakProperty p = UnicodeProperties.GetWordBreak(cp);
			if (p is not (WordBreakProperty.Extend or WordBreakProperty.Format or WordBreakProperty.ZWJ))
			{
				return p;
			}

			index += n;
		}

		return WordBreakProperty.Other; // eot
	}

	private static bool IsWordContinuation(ReadOnlySpan<char> text, int after, WordBreakProperty beforeLast, WordBreakProperty last, WordBreakProperty current, int regionalIndicators)
	{
		// WB5.
		if (IsAHLetter(last) && IsAHLetter(current))
		{
			return true;
		}

		// WB6, WB7.
		if (IsAHLetter(last) && IsMidLetterOrQ(current) && IsAHLetter(NextNonIgnored(text, after)))
		{
			return true;
		}

		if (IsAHLetter(beforeLast) && IsMidLetterOrQ(last) && IsAHLetter(current))
		{
			return true;
		}

		// WB7a, WB7b, WB7c.
		if (last == WordBreakProperty.HebrewLetter && current == WordBreakProperty.SingleQuote)
		{
			return true;
		}

		if (last == WordBreakProperty.HebrewLetter && current == WordBreakProperty.DoubleQuote && NextNonIgnored(text, after) == WordBreakProperty.HebrewLetter)
		{
			return true;
		}

		if (beforeLast == WordBreakProperty.HebrewLetter && last == WordBreakProperty.DoubleQuote && current == WordBreakProperty.HebrewLetter)
		{
			return true;
		}

		// WB8, WB9, WB10.
		if ((last == WordBreakProperty.Numeric || IsAHLetter(last)) && current == WordBreakProperty.Numeric)
		{
			return true;
		}

		if (last == WordBreakProperty.Numeric && IsAHLetter(current))
		{
			return true;
		}

		// WB11, WB12.
		if (beforeLast == WordBreakProperty.Numeric && IsMidNumOrQ(last) && current == WordBreakProperty.Numeric)
		{
			return true;
		}

		if (last == WordBreakProperty.Numeric && IsMidNumOrQ(current) && NextNonIgnored(text, after) == WordBreakProperty.Numeric)
		{
			return true;
		}

		// WB13, WB13a, WB13b.
		if (last == WordBreakProperty.Katakana && current == WordBreakProperty.Katakana)
		{
			return true;
		}

		if (current == WordBreakProperty.ExtendNumLet &&
			(IsAHLetter(last) || last is WordBreakProperty.Numeric or WordBreakProperty.Katakana or WordBreakProperty.ExtendNumLet))
		{
			return true;
		}

		if (last == WordBreakProperty.ExtendNumLet && (IsAHLetter(current) || current is WordBreakProperty.Numeric or WordBreakProperty.Katakana))
		{
			return true;
		}

		// WB15, WB16.
		return last == WordBreakProperty.RegionalIndicator && current == WordBreakProperty.RegionalIndicator && (regionalIndicators & 1) == 1;
	}

	/// <summary>
	/// Marks the word boundaries: <paramref name="boundaries"/>[i] is true when there is a word boundary before code
	/// unit i (i in 0..text.Length; both ends of non-empty text are boundaries).
	/// </summary>
	public static void GetWordBoundaries(ReadOnlySpan<char> text, Span<bool> boundaries)
	{
		Mark(text, boundaries, words: true);
	}

	private static void Mark(ReadOnlySpan<char> text, Span<bool> boundaries, bool words)
	{
		if (boundaries.Length < text.Length + 1)
		{
			throw new ArgumentException("The boundary array must be one longer than the text.", nameof(boundaries));
		}

		boundaries.Slice(0, text.Length + 1).Clear();
		if (text.Length == 0)
		{
			return;
		}

		for (int i = 0; i < text.Length; i = words ? NextWordBoundary(text, i) : NextGraphemeClusterBoundary(text, i))
		{
			boundaries[i] = true;
		}

		boundaries[text.Length] = true;
	}

	/// <summary>Enumerates the extended grapheme clusters of UTF-16 text as (start, length) ranges.</summary>
	public static SegmentEnumerator EnumerateGraphemeClusters(ReadOnlySpan<char> text) => new(text, false);

	/// <summary>Enumerates the segments between word boundaries (words, spaces, punctuation) as (start, length) ranges.</summary>
	public static SegmentEnumerator EnumerateWords(ReadOnlySpan<char> text) => new(text, true);

	/// <summary>An allocation-free enumerator of text segments.</summary>
	internal ref struct SegmentEnumerator
	{
		private readonly ReadOnlySpan<char> text;
		private readonly bool words;
		private int end;

		/// <summary>Initializes a new instance of the <see cref="SegmentEnumerator"/> struct.</summary>
		public SegmentEnumerator(ReadOnlySpan<char> text, bool words)
		{
			this.text = text;
			this.words = words;
			this.end = 0;
			this.Current = default;
		}

		/// <summary>Gets the current segment.</summary>
		public (int Start, int Length) Current { get; private set; }

		/// <summary>Returns this enumerator (foreach support).</summary>
		public readonly SegmentEnumerator GetEnumerator() => this;

		/// <summary>Moves to the next segment.</summary>
		public bool MoveNext()
		{
			int start = this.end;
			if (start >= this.text.Length)
			{
				return false;
			}

			this.end = this.words ? NextWordBoundary(this.text, start) : NextGraphemeClusterBoundary(this.text, start);
			this.Current = (start, this.end - start);
			return true;
		}
	}
}
