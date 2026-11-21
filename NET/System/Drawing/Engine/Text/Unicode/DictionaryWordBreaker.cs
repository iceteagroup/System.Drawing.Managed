// Copyright (c) Ice Tea Group LLC.

using System.Buffers;
using System.Collections.Generic;
using System.Globalization;

namespace System.Drawing.Engine.Text.Unicode;

/// <summary>
/// Dictionary-based word segmentation of the scripts written without spaces between words (Thai, Lao, Khmer,
/// Myanmar: the characters of Line_Break class SA, "complex context dependent"), which gives the line breaker its
/// break opportunities inside such text, as browsers (ICU) and Uniscribe do.
/// </summary>
/// <remarks>
/// <para>
/// The segmentation is maximal matching with lookahead: at each position the words of the <see cref="WordDictionary"/>
/// that the text starts with are candidates; the candidate after which the longest chain of further dictionary words
/// follows (up to <see cref="Lookahead"/> words, the end of the run counting as a complete chain) wins, the longest
/// one among equals. Text that no word matches (names, loan words, misspellings) is kept together up to the next
/// position where a dictionary word starts; in Khmer it is also joined to the word before it.
/// </para>
/// <para>
/// A word never starts at a character that cannot begin a syllable: a combining mark (vowel signs, tone marks,
/// medials, subjoined consonants), a joiner, a consonant after a stacking sign (Khmer coeng, Myanmar virama), a
/// following vowel letter (Thai sara a, sara aa, sara am, lakkhangyao and their Lao counterparts) or a repetition or
/// abbreviation mark (Thai mai yamok and paiyannoi, Lao ko la and ellipsis, Khmer lek too: these end the word before
/// them); and it never starts after a preposed vowel (Thai and Lao sara e to sara ai). So a break never falls inside
/// a grapheme cluster or before a dependent vowel.
/// </para>
/// <para>
/// The algorithm is our own, tuned against the line breaks of Chromium (which uses ICU's dictionary break engines)
/// with the comparison described in <c>tools/Engine/Dictionaries/README.md</c>.
/// </para>
/// </remarks>
internal static class DictionaryWordBreaker
{
	/// <summary>The number of words after a candidate that the lookahead tries to match.</summary>
	private const int Lookahead = 2;

	/// <summary>The most dictionary words considered at one position.</summary>
	private const int MaxCandidates = 24;

	/// <summary>
	/// Adds the word boundaries of the runs of Thai, Lao, Khmer and Myanmar text in <paramref name="text"/> to the
	/// break opportunities <paramref name="breaks"/> of <see cref="LineBreaker"/> (one entry per code unit and one for
	/// the end).
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="breaks">The break opportunities, changed from <see cref="LineBreakKind.None"/> to <see cref="LineBreakKind.Allowed"/> at word boundaries.</param>
	public static void AddBreakOpportunities(ReadOnlySpan<char> text, Span<LineBreakKind> breaks)
	{
		List<int>? boundaries = null;
		for (int i = 0; i < text.Length;)
		{
			UnicodeScript script = GetDictionaryScript(text[i]);
			if (script == UnicodeScript.Unknown)
			{
				i++;
				continue;
			}

			int end = i + 1;
			while (end < text.Length)
			{
				char c = text[end];
				if (GetDictionaryScript(c) == script)
				{
					end++;
				}
				else if (c is '\u200C' or '\u200D' && end + 1 < text.Length && GetDictionaryScript(text[end + 1]) == script)
				{
					end += 2;
				}
				else
				{
					break;
				}
			}

			if (end - i > 1 && WordDictionary.Get(script) is { } dictionary)
			{
				boundaries ??= new List<int>();
				boundaries.Clear();
				Segment(text.Slice(i, end - i), script, dictionary, boundaries);
				foreach (int b in boundaries)
				{
					if (b > 0 && b < end - i && breaks[i + b] == LineBreakKind.None)
					{
						breaks[i + b] = LineBreakKind.Allowed;
					}
				}
			}

			i = end;
		}
	}

	/// <summary>
	/// Splits a run of text of one dictionary script into words: adds the offsets of the word boundaries inside the
	/// run (between 1 and the length minus 1, ascending) to <paramref name="boundaries"/>.
	/// </summary>
	/// <param name="run">The text of the run (characters of <paramref name="script"/>).</param>
	/// <param name="script">The script: <see cref="UnicodeScript.Thai"/>, <see cref="UnicodeScript.Lao"/>, <see cref="UnicodeScript.Khmer"/> or <see cref="UnicodeScript.Myanmar"/>.</param>
	/// <param name="boundaries">The boundaries.</param>
	public static void Segment(ReadOnlySpan<char> run, UnicodeScript script, List<int> boundaries)
	{
		if (WordDictionary.Get(script) is { } dictionary)
		{
			Segment(run, script, dictionary, boundaries);
		}
	}

	/// <summary>
	/// Gets the script of a character that the dictionary breaking handles (a character of Line_Break class SA of
	/// Thai, Lao, Khmer or Myanmar), or <see cref="UnicodeScript.Unknown"/>.
	/// </summary>
	/// <param name="c">The character.</param>
	public static UnicodeScript GetDictionaryScript(char c)
	{
		if (c < '\u0E00' || c > '\u17FF' || (c > '\u0EFF' && c < '\u1000') || (c > '\u109F' && c < '\u1780'))
		{
			return UnicodeScript.Unknown;
		}

		if (UnicodeProperties.GetLineBreakClass(c) != LineBreakClass.SA)
		{
			return UnicodeScript.Unknown;
		}

		return c switch
		{
			<= '\u0E7F' => UnicodeScript.Thai,
			<= '\u0EFF' => UnicodeScript.Lao,
			<= '\u109F' => UnicodeScript.Myanmar,
			_ => UnicodeScript.Khmer,
		};
	}

	private static void Segment(ReadOnlySpan<char> run, UnicodeScript script, WordDictionary dictionary, List<int> boundaries)
	{
		int n = run.Length;
		bool[] startPool = ArrayPool<bool>.Shared.Rent(n + 1);
		int[] matchStartPool = ArrayPool<int>.Shared.Rent(n + 1);
		int[] matchCountPool = ArrayPool<int>.Shared.Rent(n + 1);
		var matches = new List<int>();
		try
		{
			Span<bool> canStart = startPool.AsSpan(0, n + 1);
			for (int p = 0; p <= n; p++)
			{
				canStart[p] = p == 0 || p == n || CanStartWord(run, p, script);
			}

			// The dictionary words at each position that end where a word can start.
			Span<int> lengths = stackalloc int[MaxCandidates];
			for (int p = 0; p < n; p++)
			{
				matchStartPool[p] = matches.Count;
				if (canStart[p])
				{
					int count = dictionary.Match(run.Slice(p), lengths);
					for (int k = 0; k < count; k++)
					{
						// A repetition or abbreviation mark after a word belongs to it.
						int end = p + lengths[k];
						while (end < n && IsWordSuffix(run[end]))
						{
							end++;
						}

						if (canStart[end] && (matches.Count == matchStartPool[p] || matches[matches.Count - 1] != end - p))
						{
							matches.Add(end - p);
						}
					}
				}

				matchCountPool[p] = matches.Count - matchStartPool[p];
			}

			var context = new Context(n, matches, matchStartPool, matchCountPool);
			int pos = 0;
			while (pos < n)
			{
				int best = 0;
				int bestScore = -1;
				int start = matchStartPool[pos];
				for (int k = matchCountPool[pos] - 1; k >= 0; k--)
				{
					int length = matches[start + k];
					int score = context.Chain(pos + length, Lookahead);
					if (score > bestScore)
					{
						best = length;
						bestScore = score;
					}
				}

				int next;
				if (best > 0)
				{
					next = pos + best;
				}
				else
				{
					// Unknown text: up to the next position where a dictionary word starts.
					next = pos + 1;
					while (next < n && (!canStart[next] || matchCountPool[next] == 0))
					{
						next++;
					}

					// Khmer joins it to the word before it (as Chromium does).
					if (script == UnicodeScript.Khmer && boundaries.Count > 0 && boundaries[boundaries.Count - 1] == pos)
					{
						boundaries.RemoveAt(boundaries.Count - 1);
					}
				}

				if (next < n)
				{
					boundaries.Add(next);
				}

				pos = next;
			}
		}
		finally
		{
			ArrayPool<bool>.Shared.Return(startPool);
			ArrayPool<int>.Shared.Return(matchStartPool);
			ArrayPool<int>.Shared.Return(matchCountPool);
		}
	}

	/// <summary>Returns whether a word can start at <paramref name="p"/> (0 &lt; p &lt; run length).</summary>
	private static bool CanStartWord(ReadOnlySpan<char> run, int p, UnicodeScript script)
	{
		char c = run[p];
		char before = run[p - 1];
		if (c is '\u200C' or '\u200D' || before is '\u200C' or '\u200D' || IsMark(c) || IsWordSuffix(c))
		{
			return false;
		}

		switch (script)
		{
			case UnicodeScript.Thai:
				// Preposed vowels (sara e to sara ai) stay with the consonant after them; sara a, sara aa, sara am and
				// lakkhangyao never begin a syllable.
				return before is not (>= '\u0E40' and <= '\u0E44') && c is not ('\u0E30' or '\u0E32' or '\u0E33' or '\u0E45');
			case UnicodeScript.Lao:
				return before is not (>= '\u0EC0' and <= '\u0EC4') && c is not ('\u0EB0' or '\u0EB2' or '\u0EB3');
			case UnicodeScript.Khmer:
				// A consonant after the coeng is subjoined.
				return before != '\u17D2';
			default:
				// Myanmar: a consonant after the virama is stacked.
				return before != '\u1039';
		}
	}

	/// <summary>
	/// Returns whether <paramref name="c"/> is a repetition or abbreviation mark that belongs to the word before it
	/// (Thai paiyannoi and mai yamok, Lao ellipsis and ko la, Khmer lek too).
	/// </summary>
	private static bool IsWordSuffix(char c) => c is '\u0E2F' or '\u0E46' or '\u0EAF' or '\u0EC6' or '\u17D7';

	private static bool IsMark(char c) => UnicodeProperties.GetGeneralCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

	/// <summary>The matches of a run, for the lookahead.</summary>
	private readonly ref struct Context
	{
		private readonly int length;
		private readonly List<int> matches;
		private readonly int[] matchStart;
		private readonly int[] matchCount;

		public Context(int length, List<int> matches, int[] matchStart, int[] matchCount)
		{
			this.length = length;
			this.matches = matches;
			this.matchStart = matchStart;
			this.matchCount = matchCount;
		}

		/// <summary>
		/// The number of dictionary words (at most <paramref name="depth"/>) that can follow one another from
		/// <paramref name="pos"/>; reaching the end of the run counts as <paramref name="depth"/>.
		/// </summary>
		public int Chain(int pos, int depth)
		{
			if (pos >= this.length || depth == 0)
			{
				return depth;
			}

			int best = 0;
			int start = this.matchStart[pos];
			for (int k = this.matchCount[pos] - 1; k >= 0 && best < depth; k--)
			{
				int score = 1 + this.Chain(pos + this.matches[start + k], depth - 1);
				if (score > best)
				{
					best = score;
				}
			}

			return best;
		}
	}
}
