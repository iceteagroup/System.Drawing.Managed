// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Unicode;

/// <summary>
/// The resolution phase of the Unicode Bidirectional Algorithm (UAX #9 rules P1-P3, X1-X10, W1-W7, N0-N2, I1-I2) over
/// one array of code points' properties. <see cref="BidiText"/> wraps it for UTF-16 text and adds the line rules.
/// </summary>
/// <remarks>
/// Characters removed by rule X9 (embedding and override controls, BN) are kept in the arrays, flagged as removed, and
/// given the level of the preceding character (or the paragraph level), as section 5.2 of UAX #9 suggests, so that
/// reordering keeps them next to their neighbours.
/// </remarks>
internal sealed class BidiResolver
{
	/// <summary>The deepest explicit embedding level (max_depth, BD2).</summary>
	public const int MaxDepth = 125;

	/// <summary>The size of the bracket stack of BD16.</summary>
	private const int BracketStackSize = 63;

	private readonly BidiClass[] original;
	private readonly BidiClass[] types;
	private readonly byte[] levels;
	private readonly BidiPairedBracketType[] bracketTypes;
	private readonly int[] bracketValues;
	private readonly int[] matchingPdi;
	private readonly int[] matchingInitiator;
	private readonly int length;
	private readonly List<(int Start, int End, byte Level)> paragraphs = new();

	// Scratch reused across isolating run sequences.
	private int[] sequence = Array.Empty<int>();
	private byte[] explicitLevels = Array.Empty<byte>();
	private BidiClass[] sequenceTypes = Array.Empty<BidiClass>();

	/// <summary>Initializes a new instance of the <see cref="BidiResolver"/> class and resolves the levels.</summary>
	/// <param name="classes">The Bidi_Class of each code point.</param>
	/// <param name="bracketTypes">The Bidi_Paired_Bracket_Type of each code point, or empty for none.</param>
	/// <param name="bracketValues">
	/// For brackets, the opening bracket of the pair (canonical equivalents unified), so that an opening and a closing
	/// bracket form a pair when their values are equal; ignored for other characters.
	/// </param>
	/// <param name="direction">The paragraph direction.</param>
	public BidiResolver(ReadOnlySpan<BidiClass> classes, ReadOnlySpan<BidiPairedBracketType> bracketTypes, ReadOnlySpan<int> bracketValues, BidiParagraphDirection direction)
	{
		this.length = classes.Length;
		this.original = classes.ToArray();
		this.types = classes.ToArray();
		this.levels = new byte[this.length];
		this.bracketTypes = bracketTypes.Length == this.length ? bracketTypes.ToArray() : new BidiPairedBracketType[this.length];
		this.bracketValues = bracketValues.Length == this.length ? bracketValues.ToArray() : new int[this.length];
		this.matchingPdi = new int[this.length];
		this.matchingInitiator = new int[this.length];

		// P1: split into paragraphs; a paragraph separator stays with the preceding paragraph.
		int start = 0;
		for (int i = 0; i < this.length; i++)
		{
			if (classes[i] == BidiClass.B)
			{
				this.ResolveParagraph(start, i + 1, direction);
				start = i + 1;
			}
		}

		if (start < this.length || this.length == 0)
		{
			this.ResolveParagraph(start, this.length, direction);
		}
	}

	/// <summary>Gets the resolved embedding levels (rules I1-I2 applied, before the line rules).</summary>
	public byte[] Levels => this.levels;

	/// <summary>Gets the original Bidi_Class values.</summary>
	public BidiClass[] OriginalClasses => this.original;

	/// <summary>Gets the paragraphs: code point ranges and their embedding levels.</summary>
	public IReadOnlyList<(int Start, int End, byte Level)> Paragraphs => this.paragraphs;

	/// <summary>Gets whether rule X9 removes the class (embedding/override controls and BN).</summary>
	public static bool IsRemovedByX9(BidiClass c)
	{
		return c is BidiClass.RLE or BidiClass.LRE or BidiClass.RLO or BidiClass.LRO or BidiClass.PDF or BidiClass.BN;
	}

	private static bool IsIsolateInitiator(BidiClass c) => c is BidiClass.LRI or BidiClass.RLI or BidiClass.FSI;

	private static bool IsNeutralOrIsolate(BidiClass c)
	{
		return c is BidiClass.B or BidiClass.S or BidiClass.WS or BidiClass.ON or BidiClass.LRI or BidiClass.RLI or BidiClass.FSI or BidiClass.PDI;
	}

	private void ResolveParagraph(int start, int end, BidiParagraphDirection direction)
	{
		this.MatchIsolates(start, end);

		// P2, P3.
		byte paragraphLevel = direction switch
		{
			BidiParagraphDirection.LeftToRight => 0,
			BidiParagraphDirection.RightToLeft => 1,
			_ => this.FirstStrong(start, end) == BidiClass.R ? (byte)1 : (byte)0,
		};

		this.paragraphs.Add((start, end, paragraphLevel));
		if (start == end)
		{
			return;
		}

		this.ResolveExplicit(start, end, paragraphLevel);
		this.ResolveSequences(start, end, paragraphLevel);
	}

	/// <summary>BD9: pairs isolate initiators with their matching PDIs inside the paragraph.</summary>
	private void MatchIsolates(int start, int end)
	{
		var stack = new Stack<int>();
		for (int i = start; i < end; i++)
		{
			this.matchingPdi[i] = -1;
			this.matchingInitiator[i] = -1;
			BidiClass c = this.original[i];
			if (IsIsolateInitiator(c))
			{
				stack.Push(i);
			}
			else if (c == BidiClass.PDI && stack.Count > 0)
			{
				int initiator = stack.Pop();
				this.matchingPdi[initiator] = i;
				this.matchingInitiator[i] = initiator;
			}
		}
	}

	/// <summary>P2: the first strong type (L, or R for R/AL) in a range, skipping isolates; ON when there is none.</summary>
	private BidiClass FirstStrong(int start, int end)
	{
		for (int i = start; i < end; i++)
		{
			BidiClass c = this.original[i];
			if (c == BidiClass.L)
			{
				return BidiClass.L;
			}

			if (c is BidiClass.R or BidiClass.AL)
			{
				return BidiClass.R;
			}

			if (IsIsolateInitiator(c))
			{
				int pdi = this.matchingPdi[i];
				if (pdi < 0 || pdi >= end)
				{
					break;
				}

				i = pdi;
			}
		}

		return BidiClass.ON;
	}

	/// <summary>X1-X8: explicit embedding levels and override types.</summary>
	private void ResolveExplicit(int start, int end, byte paragraphLevel)
	{
		Span<byte> stackLevel = stackalloc byte[MaxDepth + 2];
		Span<byte> stackOverride = stackalloc byte[MaxDepth + 2]; // 0 neutral, 1 left-to-right, 2 right-to-left
		Span<bool> stackIsolate = stackalloc bool[MaxDepth + 2];
		int top = 0;
		stackLevel[0] = paragraphLevel;
		stackOverride[0] = 0;
		stackIsolate[0] = false;
		int overflowIsolates = 0;
		int overflowEmbeddings = 0;
		int validIsolates = 0;

		for (int i = start; i < end; i++)
		{
			BidiClass c = this.original[i];
			switch (c)
			{
				case BidiClass.RLE:
				case BidiClass.LRE:
				case BidiClass.RLO:
				case BidiClass.LRO:
				{
					bool rtl = c is BidiClass.RLE or BidiClass.RLO;
					int level = rtl ? (stackLevel[top] + 1) | 1 : (stackLevel[top] + 2) & ~1;
					if (level <= MaxDepth && overflowIsolates == 0 && overflowEmbeddings == 0)
					{
						top++;
						stackLevel[top] = (byte)level;
						stackOverride[top] = c switch { BidiClass.LRO => 1, BidiClass.RLO => 2, _ => 0 };
						stackIsolate[top] = false;
					}
					else if (overflowIsolates == 0)
					{
						overflowEmbeddings++;
					}

					this.levels[i] = stackLevel[top];
					break;
				}

				case BidiClass.RLI:
				case BidiClass.LRI:
				case BidiClass.FSI:
				{
					this.levels[i] = stackLevel[top];
					if (stackOverride[top] != 0)
					{
						this.types[i] = stackOverride[top] == 1 ? BidiClass.L : BidiClass.R;
					}

					bool rtl = c == BidiClass.RLI;
					if (c == BidiClass.FSI)
					{
						// X5c: P2/P3 on the text up to the matching PDI (or the end of the paragraph).
						int pdi = this.matchingPdi[i];
						rtl = this.FirstStrong(i + 1, pdi < 0 ? end : pdi) == BidiClass.R;
					}

					int level = rtl ? (stackLevel[top] + 1) | 1 : (stackLevel[top] + 2) & ~1;
					if (level <= MaxDepth && overflowIsolates == 0 && overflowEmbeddings == 0)
					{
						validIsolates++;
						top++;
						stackLevel[top] = (byte)level;
						stackOverride[top] = 0;
						stackIsolate[top] = true;
					}
					else
					{
						overflowIsolates++;
					}

					break;
				}

				case BidiClass.PDI:
					if (overflowIsolates > 0)
					{
						overflowIsolates--;
					}
					else if (validIsolates > 0)
					{
						overflowEmbeddings = 0;
						while (!stackIsolate[top])
						{
							top--;
						}

						top--;
						validIsolates--;
					}

					this.levels[i] = stackLevel[top];
					if (stackOverride[top] != 0)
					{
						this.types[i] = stackOverride[top] == 1 ? BidiClass.L : BidiClass.R;
					}

					break;

				case BidiClass.PDF:
					if (overflowIsolates > 0)
					{
					}
					else if (overflowEmbeddings > 0)
					{
						overflowEmbeddings--;
					}
					else if (!stackIsolate[top] && top >= 1)
					{
						top--;
					}

					this.levels[i] = stackLevel[top];
					break;

				case BidiClass.B:
					// X8: a paragraph separator gets the paragraph level.
					this.levels[i] = paragraphLevel;
					break;

				case BidiClass.BN:
					this.levels[i] = stackLevel[top];
					break;

				default:
					// X6.
					this.levels[i] = stackLevel[top];
					if (stackOverride[top] != 0)
					{
						this.types[i] = stackOverride[top] == 1 ? BidiClass.L : BidiClass.R;
					}

					break;
			}
		}
	}

	/// <summary>X10 and the implicit rules on each isolating run sequence.</summary>
	private void ResolveSequences(int start, int end, byte paragraphLevel)
	{
		// Level runs (BD7) over the characters X9 keeps.
		var runStarts = new List<int>();
		var runEnds = new List<int>(); // index of the last kept character of the run
		int previous = -1;
		for (int i = start; i < end; i++)
		{
			if (IsRemovedByX9(this.original[i]))
			{
				continue;
			}

			if (previous < 0 || this.levels[i] != this.levels[previous])
			{
				if (previous >= 0)
				{
					runEnds.Add(previous);
				}

				runStarts.Add(i);
			}

			previous = i;
		}

		if (previous < 0)
		{
			this.FixRemovedLevels(start, end, paragraphLevel);
			return;
		}

		runEnds.Add(previous);

		// sos/eos must see the explicit levels, not those already raised by I1/I2 in another sequence.
		this.explicitLevels = this.levels.AsSpan(start, end - start).ToArray();

		// BD13: chain the level runs into isolating run sequences.
		int runCount = runStarts.Count;
		var runByStart = new Dictionary<int, int>(runCount);
		for (int r = 0; r < runCount; r++)
		{
			runByStart[runStarts[r]] = r;
		}

		int[] nextRun = new int[runCount];
		bool[] isContinuation = new bool[runCount];
		for (int r = 0; r < runCount; r++)
		{
			nextRun[r] = -1;
			int last = runEnds[r];
			if (IsIsolateInitiator(this.original[last]))
			{
				int pdi = this.matchingPdi[last];
				if (pdi >= 0 && runByStart.TryGetValue(pdi, out int next))
				{
					nextRun[r] = next;
					isContinuation[next] = true;
				}
			}
		}

		if (this.sequence.Length < end - start)
		{
			this.sequence = new int[end - start];
			this.sequenceTypes = new BidiClass[end - start];
		}

		for (int r = 0; r < runCount; r++)
		{
			if (isContinuation[r])
			{
				continue;
			}

			int count = 0;
			for (int run = r; run >= 0; run = nextRun[run])
			{
				for (int i = runStarts[run]; i <= runEnds[run]; i++)
				{
					if (!IsRemovedByX9(this.original[i]))
					{
						this.sequence[count++] = i;
					}
				}
			}

			this.ResolveSequence(count, start, end, paragraphLevel);
		}

		this.FixRemovedLevels(start, end, paragraphLevel);
	}

	private void FixRemovedLevels(int start, int end, byte paragraphLevel)
	{
		byte level = paragraphLevel;
		for (int i = start; i < end; i++)
		{
			if (IsRemovedByX9(this.original[i]))
			{
				this.levels[i] = level;
			}
			else
			{
				level = this.levels[i];
			}
		}
	}

	private void ResolveSequence(int count, int paragraphStart, int paragraphEnd, byte paragraphLevel)
	{
		int[] seq = this.sequence;
		BidiClass[] t = this.sequenceTypes;
		for (int k = 0; k < count; k++)
		{
			t[k] = this.types[seq[k]];
		}

		int first = seq[0];
		int last = seq[count - 1];
		byte level = this.levels[first];

		// sos / eos.
		int before = paragraphLevel;
		for (int i = first - 1; i >= paragraphStart; i--)
		{
			if (!IsRemovedByX9(this.original[i]))
			{
				before = this.explicitLevels[i - paragraphStart];
				break;
			}
		}

		int after = paragraphLevel;
		if (!IsIsolateInitiator(this.original[last]))
		{
			for (int i = last + 1; i < paragraphEnd; i++)
			{
				if (!IsRemovedByX9(this.original[i]))
				{
					after = this.explicitLevels[i - paragraphStart];
					break;
				}
			}
		}

		BidiClass sos = (Math.Max(before, level) & 1) != 0 ? BidiClass.R : BidiClass.L;
		BidiClass eos = (Math.Max(after, level) & 1) != 0 ? BidiClass.R : BidiClass.L;

		// W1.
		for (int k = 0; k < count; k++)
		{
			if (t[k] == BidiClass.NSM)
			{
				if (k == 0)
				{
					t[k] = sos;
				}
				else
				{
					BidiClass p = t[k - 1];
					t[k] = IsIsolateInitiator(p) || p == BidiClass.PDI ? BidiClass.ON : p;
				}
			}
		}

		// W2, W3.
		BidiClass lastStrong = sos;
		for (int k = 0; k < count; k++)
		{
			BidiClass c = t[k];
			if (c is BidiClass.L or BidiClass.R or BidiClass.AL)
			{
				lastStrong = c;
			}
			else if (c == BidiClass.EN && lastStrong == BidiClass.AL)
			{
				t[k] = BidiClass.AN;
			}
		}

		for (int k = 0; k < count; k++)
		{
			if (t[k] == BidiClass.AL)
			{
				t[k] = BidiClass.R;
			}
		}

		// W4.
		for (int k = 1; k < count - 1; k++)
		{
			BidiClass c = t[k];
			if (c == BidiClass.ES && t[k - 1] == BidiClass.EN && t[k + 1] == BidiClass.EN)
			{
				t[k] = BidiClass.EN;
			}
			else if (c == BidiClass.CS && t[k - 1] == t[k + 1] && t[k - 1] is BidiClass.EN or BidiClass.AN)
			{
				t[k] = t[k - 1];
			}
		}

		// W5.
		for (int k = 0; k < count; k++)
		{
			if (t[k] != BidiClass.ET)
			{
				continue;
			}

			int runEnd = k;
			while (runEnd < count && t[runEnd] == BidiClass.ET)
			{
				runEnd++;
			}

			bool adjacent = (k > 0 && t[k - 1] == BidiClass.EN) || (runEnd < count && t[runEnd] == BidiClass.EN);
			if (adjacent)
			{
				for (int j = k; j < runEnd; j++)
				{
					t[j] = BidiClass.EN;
				}
			}

			k = runEnd - 1;
		}

		// W6.
		for (int k = 0; k < count; k++)
		{
			if (t[k] is BidiClass.ES or BidiClass.ET or BidiClass.CS)
			{
				t[k] = BidiClass.ON;
			}
		}

		// W7.
		lastStrong = sos;
		for (int k = 0; k < count; k++)
		{
			BidiClass c = t[k];
			if (c is BidiClass.L or BidiClass.R)
			{
				lastStrong = c;
			}
			else if (c == BidiClass.EN && lastStrong == BidiClass.L)
			{
				t[k] = BidiClass.L;
			}
		}

		BidiClass embedding = (level & 1) != 0 ? BidiClass.R : BidiClass.L;

		// N0.
		this.ResolveBrackets(count, sos, embedding);

		// N1, N2.
		for (int k = 0; k < count; k++)
		{
			if (!IsNeutralOrIsolate(t[k]))
			{
				continue;
			}

			int runEnd = k;
			while (runEnd < count && IsNeutralOrIsolate(t[runEnd]))
			{
				runEnd++;
			}

			BidiClass leading = k == 0 ? sos : StrongForNeutrals(t[k - 1]);
			BidiClass trailing = runEnd == count ? eos : StrongForNeutrals(t[runEnd]);
			BidiClass resolved = leading == trailing ? leading : embedding;
			for (int j = k; j < runEnd; j++)
			{
				t[j] = resolved;
			}

			k = runEnd - 1;
		}

		// I1, I2.
		for (int k = 0; k < count; k++)
		{
			int index = seq[k];
			BidiClass c = t[k];
			int l = this.levels[index];
			if ((l & 1) == 0)
			{
				if (c == BidiClass.R)
				{
					l += 1;
				}
				else if (c is BidiClass.AN or BidiClass.EN)
				{
					l += 2;
				}
			}
			else if (c is BidiClass.L or BidiClass.EN or BidiClass.AN)
			{
				l += 1;
			}

			this.levels[index] = (byte)l;
			this.types[index] = c;
		}
	}

	/// <summary>EN and AN count as R for neutrals (N1) and brackets (N0).</summary>
	private static BidiClass StrongForNeutrals(BidiClass c)
	{
		return c is BidiClass.EN or BidiClass.AN ? BidiClass.R : c;
	}

	/// <summary>BD16 and N0: paired brackets.</summary>
	private void ResolveBrackets(int count, BidiClass sos, BidiClass embedding)
	{
		int[] seq = this.sequence;
		BidiClass[] t = this.sequenceTypes;

		// BD16: find the pairs.
		List<(int Open, int Close)>? pairs = null;
		Span<int> stackValue = stackalloc int[BracketStackSize];
		Span<int> stackPosition = stackalloc int[BracketStackSize];
		int depth = 0;
		for (int k = 0; k < count; k++)
		{
			BidiPairedBracketType type = this.bracketTypes[seq[k]];
			if (type == BidiPairedBracketType.None || t[k] != BidiClass.ON)
			{
				continue;
			}

			if (type == BidiPairedBracketType.Open)
			{
				if (depth == BracketStackSize)
				{
					pairs = null;
					break;
				}

				stackValue[depth] = this.bracketValues[seq[k]];
				stackPosition[depth] = k;
				depth++;
			}
			else
			{
				int value = this.bracketValues[seq[k]];
				for (int d = depth - 1; d >= 0; d--)
				{
					if (stackValue[d] == value)
					{
						(pairs ??= new()).Add((stackPosition[d], k));
						depth = d;
						break;
					}
				}
			}
		}

		if (pairs == null)
		{
			return;
		}

		pairs.Sort((a, b) => a.Open.CompareTo(b.Open));
		BidiClass opposite = embedding == BidiClass.L ? BidiClass.R : BidiClass.L;
		foreach ((int open, int close) in pairs)
		{
			bool foundEmbedding = false;
			bool foundOpposite = false;
			for (int k = open + 1; k < close; k++)
			{
				BidiClass c = StrongForNeutrals(t[k]);
				if (c == embedding)
				{
					foundEmbedding = true;
					break;
				}

				if (c == opposite)
				{
					foundOpposite = true;
				}
			}

			BidiClass resolved;
			if (foundEmbedding)
			{
				resolved = embedding;
			}
			else if (foundOpposite)
			{
				BidiClass context = sos;
				for (int k = open - 1; k >= 0; k--)
				{
					BidiClass c = StrongForNeutrals(t[k]);
					if (c is BidiClass.L or BidiClass.R)
					{
						context = c;
						break;
					}
				}

				resolved = context == opposite ? opposite : embedding;
			}
			else
			{
				continue;
			}

			t[open] = resolved;
			t[close] = resolved;

			// NSMs (original type) right after a bracket that changed take its type.
			for (int k = open + 1; k < count && this.original[seq[k]] == BidiClass.NSM; k++)
			{
				t[k] = resolved;
			}

			for (int k = close + 1; k < count && this.original[seq[k]] == BidiClass.NSM; k++)
			{
				t[k] = resolved;
			}
		}
	}
}
