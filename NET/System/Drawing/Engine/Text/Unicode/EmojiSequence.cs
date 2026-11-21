// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Unicode;

/// <summary>
/// Finds the emoji sequences of a text (UTS #51 ED-14 to ED-17): the code points a browser shapes together with one
/// font, so that a color emoji font draws (and measures) the whole sequence as one glyph.
/// </summary>
/// <remarks>
/// A browser behaviour reference: Chromium segments the text by emoji sequence (its emoji presentation grammar) and
/// picks the font of each grapheme cluster as a whole, preferring a color emoji font for emoji presentation; the
/// font's <c>GSUB</c> then ligates the sequence.
/// </remarks>
internal static class EmojiSequence
{
	/// <summary>U+FE0E VARIATION SELECTOR-15 (text presentation).</summary>
	public const int TextSelector = 0xFE0E;

	/// <summary>U+FE0F VARIATION SELECTOR-16 (emoji presentation).</summary>
	public const int EmojiSelector = 0xFE0F;

	private const int ZeroWidthJoiner = 0x200D;
	private const int CombiningKeycap = 0x20E3;
	private const int CancelTag = 0xE007F;

	/// <summary>
	/// Returns whether code point <paramref name="cp"/> may start an emoji sequence (a cheap test before
	/// <see cref="Match"/>; ASCII only for the keycap bases).
	/// </summary>
	public static bool MayStart(int cp)
		=> cp < 0x80 ? cp is (>= '0' and <= '9') or '#' or '*'
			: IsRegionalIndicator(cp) || UnicodeProperties.IsExtendedPictographic(cp);

	/// <summary>Returns the length (code units) of the emoji sequence at <paramref name="start"/>, 0 when none.</summary>
	/// <param name="text">The text.</param>
	/// <param name="start">The code unit where the sequence would start.</param>
	/// <param name="presentation">
	/// The presentation of the sequence; <see cref="EmojiPresentation.None"/> (and length 0) for a single character
	/// presented as text by default, which keeps the per character font fallback.
	/// </param>
	/// <param name="selector">The variation selector that follows the first character (0 when none).</param>
	/// <returns>The length in code units.</returns>
	public static int Match(ReadOnlySpan<char> text, int start, out EmojiPresentation presentation, out int selector)
	{
		presentation = EmojiPresentation.None;
		selector = 0;
		int first = UnicodeProperties.DecodeAt(text, start, out int units);
		int pos = start + units;

		// A flag: a pair of regional indicators (a lone one is text).
		if (IsRegionalIndicator(first))
		{
			if (pos < text.Length && IsRegionalIndicator(Peek(text, pos, out int n)))
			{
				presentation = EmojiPresentation.Emoji;
				return pos + n - start;
			}

			return 0;
		}

		// A keycap: 0-9, # or * with an optional VS16, then U+20E3.
		if (first < 0x80)
		{
			if (first is not ((>= '0' and <= '9') or '#' or '*'))
			{
				return 0;
			}

			if (pos < text.Length && text[pos] == (char)EmojiSelector)
			{
				selector = EmojiSelector;
				pos++;
			}

			if (pos < text.Length && text[pos] == (char)CombiningKeycap)
			{
				presentation = EmojiPresentation.Emoji;
				return pos + 1 - start;
			}

			selector = 0;
			return 0;
		}

		if (!UnicodeProperties.IsExtendedPictographic(first))
		{
			return 0;
		}

		// The first element: a modifier, a variation selector or a tag sequence makes it an emoji (VS15: text).
		pos = Element(text, first, pos, out int firstSelector, out bool sequence);
		selector = firstSelector;
		bool joined = false;

		// Zero-width-joiner sequences: ZWJ followed by another pictographic element.
		while (pos + 1 < text.Length && text[pos] == (char)ZeroWidthJoiner)
		{
			int next = Peek(text, pos + 1, out int n);
			if (!UnicodeProperties.IsExtendedPictographic(next))
			{
				break;
			}

			pos = Element(text, next, pos + 1 + n, out _, out _);
			joined = true;
		}

		if (joined || sequence || firstSelector == EmojiSelector)
		{
			presentation = EmojiPresentation.Emoji;
		}
		else if (firstSelector == TextSelector)
		{
			presentation = EmojiPresentation.Text;
		}
		else if (UnicodeProperties.IsEmojiPresentation(first))
		{
			presentation = EmojiPresentation.Emoji;
		}
		else
		{
			return 0;
		}

		return pos - start;
	}

	/// <summary>Returns whether <paramref name="cp"/> is an emoji modifier (a skin tone, U+1F3FB to U+1F3FF).</summary>
	public static bool IsModifier(int cp) => cp is >= 0x1F3FB and <= 0x1F3FF;

	/// <summary>Returns whether <paramref name="cp"/> is a regional indicator (U+1F1E6 to U+1F1FF).</summary>
	public static bool IsRegionalIndicator(int cp) => cp is >= 0x1F1E6 and <= 0x1F1FF;

	/// <summary>
	/// Skips the rest of an element whose character <paramref name="cp"/> ends before <paramref name="pos"/>: a
	/// variation selector, a modifier (after an emoji modifier base) and a tag sequence.
	/// </summary>
	private static int Element(ReadOnlySpan<char> text, int cp, int pos, out int selector, out bool sequence)
	{
		selector = 0;
		sequence = false;
		if (pos < text.Length && text[pos] is (char)TextSelector or (char)EmojiSelector)
		{
			selector = text[pos];
			pos++;
		}

		if (pos < text.Length && IsModifier(Peek(text, pos, out int n))
			&& UnicodeProperties.GetLineBreakClass(cp) == LineBreakClass.EB)
		{
			pos += n;
			sequence = true;
		}

		// A tag sequence (a subdivision flag): tag characters U+E0020 to U+E007E, then CANCEL TAG.
		int tags = pos;
		while (tags < text.Length && Peek(text, tags, out n) is >= 0xE0020 and <= 0xE007E)
		{
			tags += n;
		}

		if (tags > pos && tags < text.Length && Peek(text, tags, out n) == CancelTag)
		{
			pos = tags + n;
			sequence = true;
		}

		return pos;
	}

	private static int Peek(ReadOnlySpan<char> text, int pos, out int units) => UnicodeProperties.DecodeAt(text, pos, out units);
}
