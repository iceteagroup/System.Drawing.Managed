// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Unicode;

/// <summary>
/// The Unicode Bidirectional Algorithm (UAX #9) on UTF-16 text: resolved embedding levels per code unit, then per line
/// the L1 level reset, the L2 visual order and the L4 mirroring.
/// </summary>
/// <remarks>
/// Both code units of a surrogate pair always get the same level and stay in logical order in the visual map.
/// Rule L3 (moving combining marks after their base in right-to-left runs) is left to the shaper, as UAX #9 allows.
/// </remarks>
internal sealed class BidiText
{
	private readonly byte[] levels;
	private readonly BidiClass[] classes;
	private readonly BidiParagraph[] paragraphs;
	private readonly int[] codePoints;
	private readonly bool[] removed;
	private readonly bool[] trailUnit;

	private BidiText(int length)
	{
		this.levels = new byte[length];
		this.classes = new BidiClass[length];
		this.codePoints = new int[length];
		this.removed = new bool[length];
		this.trailUnit = new bool[length];
		this.paragraphs = Array.Empty<BidiParagraph>();
	}

	private BidiText(int length, BidiParagraph[] paragraphs)
		: this(length)
	{
		this.paragraphs = paragraphs;
	}

	/// <summary>Gets the number of UTF-16 code units.</summary>
	public int Length => this.levels.Length;

	/// <summary>Gets the resolved embedding level of each code unit (before the line rules L1-L2).</summary>
	public ReadOnlySpan<byte> Levels => this.levels;

	/// <summary>Gets the paragraphs.</summary>
	public ReadOnlySpan<BidiParagraph> Paragraphs => this.paragraphs;

	/// <summary>Gets a value indicating whether the text has any right-to-left level (when not, reordering is the identity).</summary>
	public bool HasRightToLeft
	{
		get
		{
			foreach (byte level in this.levels)
			{
				if (level != 0)
				{
					return true;
				}
			}

			return false;
		}
	}

	/// <summary>Runs the bidi algorithm on UTF-16 text.</summary>
	/// <param name="text">The text; lone surrogates are treated as left-to-right characters.</param>
	/// <param name="direction">
	/// The paragraph direction: GDI+ uses <see cref="BidiParagraphDirection.LeftToRight"/> unless
	/// <c>StringFormatFlags.DirectionRightToLeft</c> is set.
	/// </param>
	public static BidiText Create(ReadOnlySpan<char> text, BidiParagraphDirection direction)
	{
		// GDI+ parity: unverified (whether GDI+ ever applies P2/P3 instead of the StringFormat direction).
		int count = 0;
		for (int i = 0; i < text.Length; count++)
		{
			UnicodeProperties.DecodeAt(text, i, out int n);
			i += n;
		}

		var classes = new BidiClass[count];
		var bracketTypes = new BidiPairedBracketType[count];
		var bracketValues = new int[count];
		var unitStart = new int[count + 1];
		var cps = new int[count];
		for (int i = 0, k = 0; i < text.Length; k++)
		{
			int cp = UnicodeProperties.DecodeAt(text, i, out int n);
			unitStart[k] = i;
			cps[k] = cp;
			classes[k] = UnicodeProperties.GetBidiClass(cp);
			BidiPairedBracketType bpt = UnicodeProperties.GetBidiPairedBracketType(cp);
			bracketTypes[k] = bpt;
			if (bpt != BidiPairedBracketType.None)
			{
				int open = bpt == BidiPairedBracketType.Open ? cp : UnicodeProperties.GetBidiPairedBracket(cp);

				// BD16: U+2329/U+232A are canonically equivalent to U+3008/U+3009.
				bracketValues[k] = open == 0x2329 ? 0x3008 : open;
			}

			i += n;
		}

		unitStart[count] = text.Length;
		var resolver = new BidiResolver(classes, bracketTypes, bracketValues, direction);
		var paragraphs = new BidiParagraph[resolver.Paragraphs.Count];
		for (int p = 0; p < paragraphs.Length; p++)
		{
			(int start, int end, byte level) = resolver.Paragraphs[p];
			paragraphs[p] = new BidiParagraph(unitStart[start], unitStart[end] - unitStart[start], level);
		}

		var result = new BidiText(text.Length, paragraphs);
		for (int k = 0; k < count; k++)
		{
			for (int i = unitStart[k]; i < unitStart[k + 1]; i++)
			{
				result.levels[i] = resolver.Levels[k];
				result.classes[i] = classes[k];
				result.codePoints[i] = cps[k];
				result.removed[i] = BidiResolver.IsRemovedByX9(classes[k]);
				result.trailUnit[i] = i > unitStart[k];
			}
		}

		return result;
	}

	/// <summary>
	/// Runs the bidi algorithm on a sequence of bidi classes (one per position, no brackets), as in the conformance file
	/// BidiTest.txt; the positions behave like BMP characters.
	/// </summary>
	public static BidiText CreateFromClasses(ReadOnlySpan<BidiClass> classes, BidiParagraphDirection direction)
	{
		var resolver = new BidiResolver(classes, default, default, direction);
		var paragraphs = new BidiParagraph[resolver.Paragraphs.Count];
		for (int p = 0; p < paragraphs.Length; p++)
		{
			(int start, int end, byte level) = resolver.Paragraphs[p];
			paragraphs[p] = new BidiParagraph(start, end - start, level);
		}

		var result = new BidiText(classes.Length, paragraphs);
		for (int i = 0; i < classes.Length; i++)
		{
			result.levels[i] = resolver.Levels[i];
			result.classes[i] = classes[i];
			result.removed[i] = BidiResolver.IsRemovedByX9(classes[i]);
		}

		return result;
	}

	/// <summary>Gets the paragraph that contains a code unit.</summary>
	public BidiParagraph GetParagraph(int index)
	{
		foreach (BidiParagraph p in this.paragraphs)
		{
			if (index < p.Start + p.Length)
			{
				return p;
			}
		}

		return this.paragraphs.Length > 0 ? this.paragraphs[^1] : default;
	}

	/// <summary>Gets whether rule X9 removed the character (embedding controls, BN): it is invisible.</summary>
	public bool IsRemoved(int index) => this.removed[index];

	/// <summary>
	/// Gets the levels of one line after rule L1 (separators and trailing whitespace reset to the paragraph level).
	/// </summary>
	/// <param name="start">The first code unit of the line.</param>
	/// <param name="length">The number of code units in the line; the line must not cross a paragraph.</param>
	/// <param name="lineLevels">Receives <paramref name="length"/> levels.</param>
	public void GetLineLevels(int start, int length, Span<byte> lineLevels)
	{
		if ((uint)start > (uint)this.Length || (uint)length > (uint)(this.Length - start) || lineLevels.Length < length)
		{
			throw new ArgumentOutOfRangeException(nameof(length));
		}

		this.levels.AsSpan(start, length).CopyTo(lineLevels);
		if (length == 0)
		{
			return;
		}

		byte paragraphLevel = this.GetParagraph(start).Level;

		// L1: walk backwards; "trailing" is true while only whitespace, isolate controls (and characters removed by X9,
		// per UAX #9 section 5.2) have been seen since a separator or the end of the line.
		bool trailing = true;
		for (int i = length - 1; i >= 0; i--)
		{
			BidiClass c = this.classes[start + i];
			if (c is BidiClass.S or BidiClass.B)
			{
				lineLevels[i] = paragraphLevel;
				trailing = true;
			}
			else if (c is BidiClass.WS or BidiClass.FSI or BidiClass.LRI or BidiClass.RLI or BidiClass.PDI || this.removed[start + i])
			{
				if (trailing)
				{
					lineLevels[i] = paragraphLevel;
				}
			}
			else
			{
				trailing = false;
			}
		}
	}

	/// <summary>
	/// Gets the visual order of one line (rules L1 and L2): <paramref name="visualToLogical"/>[v] is the index (in the
	/// whole text) of the code unit displayed at visual position v, from left to right.
	/// </summary>
	public void GetVisualOrder(int start, int length, Span<int> visualToLogical)
	{
		if (visualToLogical.Length < length)
		{
			throw new ArgumentException("The map is too short.", nameof(visualToLogical));
		}

		byte[] lineLevels = new byte[length];
		this.GetLineLevels(start, length, lineLevels);
		for (int i = 0; i < length; i++)
		{
			visualToLogical[i] = start + i;
		}

		ReorderByLevels(lineLevels, visualToLogical.Slice(0, length));

		// Keep surrogate pairs in logical order (they were reversed as units inside right-to-left runs).
		for (int v = 0; v + 1 < length; v++)
		{
			int a = visualToLogical[v];
			int b = visualToLogical[v + 1];
			if (b == a - 1 && this.trailUnit[a] && !this.trailUnit[b])
			{
				visualToLogical[v] = b;
				visualToLogical[v + 1] = a;
				v++;
			}
		}
	}

	/// <summary>
	/// Rule L2: reverses, from the highest level down to the lowest odd level, every run at that level or higher.
	/// <paramref name="map"/> is permuted in place (initialize it to the logical indices).
	/// </summary>
	public static void ReorderByLevels(ReadOnlySpan<byte> levels, Span<int> map)
	{
		int n = levels.Length;
		if (n == 0)
		{
			return;
		}

		byte highest = 0;
		byte lowestOdd = byte.MaxValue;
		foreach (byte l in levels)
		{
			highest = Math.Max(highest, l);
			if ((l & 1) != 0)
			{
				lowestOdd = Math.Min(lowestOdd, l);
			}
		}

		if (lowestOdd == byte.MaxValue)
		{
			return;
		}

		// The levels move with the map, so track them in visual order too.
		byte[] visualLevels = levels.ToArray();
		for (int level = highest; level >= lowestOdd; level--)
		{
			for (int i = 0; i < n; i++)
			{
				if (visualLevels[i] < level)
				{
					continue;
				}

				int j = i;
				while (j < n && visualLevels[j] >= level)
				{
					j++;
				}

				map.Slice(i, j - i).Reverse();
				visualLevels.AsSpan(i, j - i).Reverse();
				i = j;
			}
		}
	}

	/// <summary>
	/// Rule L4: gets whether the character at <paramref name="index"/> must be drawn with its mirrored glyph (its
	/// resolved level is odd and it has Bidi_Mirrored=Yes).
	/// </summary>
	public bool IsMirrored(int index)
	{
		return (this.levels[index] & 1) != 0 && UnicodeProperties.IsBidiMirrored(this.codePoints[index]);
	}

	/// <summary>Gets the code point to draw at <paramref name="index"/>: its Bidi_Mirroring_Glyph when L4 applies.</summary>
	/// <remarks>Characters that are mirrored but have no mirroring glyph need a mirrored rendering by the font/renderer.</remarks>
	public int GetDisplayCodePoint(int index)
	{
		int cp = this.codePoints[index];
		return this.IsMirrored(index) ? UnicodeProperties.GetBidiMirroringGlyph(cp) : cp;
	}
}
