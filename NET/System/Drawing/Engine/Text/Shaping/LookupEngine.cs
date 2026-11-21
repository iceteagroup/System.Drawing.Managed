// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>
/// Applies GSUB and GPOS lookups to a <see cref="GlyphBuffer"/> (OpenType 1.9: "GSUB - The Glyph Substitution Table",
/// "GPOS - The Glyph Positioning Table", "OpenType Layout Common Table Formats"): every lookup type of both tables,
/// lookup flags with GDEF glyph classes, mark attachment classes and mark filtering sets, and nested lookups of
/// contextual subtables.
/// </summary>
/// <remarks>
/// Bounded: every subtable attempt and glyph match step costs one operation of the run's budget (when it is spent,
/// no further lookup applies), nested lookups stop at <see cref="ShapingLimits.MaxNestingDepth"/>, contexts longer
/// than <see cref="ShapingLimits.MaxContextLength"/> never match and the buffer grows at most to the limit of
/// <see cref="GlyphBuffer.Clear"/>. A malformed subtable (an offset out of range) ends that lookup application only.
/// </remarks>
internal sealed partial class LookupEngine
{
	private GlyphBuffer buffer = null!;
	private LayoutTable table = null!;
	private byte[] data = [];
	private GdefTable? gdef;
	private bool isGpos;

	// WouldSubstitute without context: chaining rules match their input only (backtrack and lookahead are not checked),
	// and a rule whose input matches counts as applying (contextMatched), whatever its nested lookups do.
	private bool ignoreContext;
	private bool contextMatched;
	private int budget;
	private int depth;
	private int flags;
	private int markSet = -1;
	private int next;

	/// <summary>The kind of the items of a context sequence.</summary>
	private enum SequenceKind
	{
		/// <summary>Glyph ids.</summary>
		Glyphs,

		/// <summary>Class values of a class definition.</summary>
		Classes,

		/// <summary>Offsets to coverage tables.</summary>
		Coverages,
	}

	/// <summary>Gets a value indicating whether the operation budget is spent.</summary>
	public bool Exhausted => this.budget <= 0;

	/// <summary>Gets the remaining operations.</summary>
	public int Budget => this.budget;

	/// <summary>
	/// Gets or sets a value indicating whether a zero width joiner that does not match a ligature component is skipped
	/// (HarfBuzz's automatic joiners), else it breaks the ligature (the Indic, Arabic and Universal shapers, whose
	/// features handle the joiners themselves).
	/// </summary>
	public bool AutoZwj { get; set; }

	/// <summary>Starts a run.</summary>
	/// <param name="glyphs">The buffer.</param>
	/// <param name="definitions">The GDEF table of the font, if any.</param>
	/// <param name="operations">The operation budget of the run.</param>
	public void Begin(GlyphBuffer glyphs, GdefTable? definitions, int operations)
	{
		this.buffer = glyphs;
		this.gdef = definitions;
		this.budget = operations;
		this.depth = 0;
		this.AutoZwj = false;
	}

	/// <summary>Releases the references to the run's objects.</summary>
	public void End()
	{
		this.buffer = null!;
		this.table = null!;
		this.data = [];
		this.gdef = null;
	}

	/// <summary>
	/// Applies lookup <paramref name="lookupIndex"/> of <paramref name="layout"/> to every glyph whose mask intersects
	/// <paramref name="mask"/>.
	/// </summary>
	/// <param name="layout">The GSUB or GPOS table.</param>
	/// <param name="lookupIndex">The lookup.</param>
	/// <param name="mask">The feature bits the lookup is enabled by.</param>
	public void ApplyLookup(LayoutTable layout, int lookupIndex, uint mask)
	{
		if (this.budget <= 0)
		{
			return;
		}

		this.table = layout;
		this.data = layout.Data;
		this.isGpos = layout is GposTable;
		LayoutLookup lookup;
		try
		{
			lookup = layout.GetLookup(lookupIndex);
		}
		catch (InvalidDataException)
		{
			return;
		}

		if (lookup.Subtables.Length == 0)
		{
			return;
		}

		this.flags = lookup.Flags;
		this.markSet = lookup.MarkFilteringSet;
		GlyphBuffer b = this.buffer;
		if (!this.isGpos && lookup.Type == 8)
		{
			// Reverse chaining single substitution: from the end of the run to its start.
			for (int i = b.Count - 1; i >= 0 && this.budget > 0; i--)
			{
				if ((b[i].Mask & mask) == 0 || this.Skip(i))
				{
					continue;
				}

				try
				{
					this.ApplySubtables(lookup, i);
				}
				catch (InvalidDataException)
				{
					// A malformed subtable: the glyph stays.
				}
			}

			return;
		}

		// Glyphs that no subtable covers as its first input are passed over without trying the subtables.
		ulong[]? first = layout.GetLookupGlyphSet(lookupIndex);
		int index = 0;
		while (index < b.Count && this.budget > 0)
		{
			int glyph = b[index].Glyph;
			if (first is not null && ((glyph >> 6) >= first.Length || (first[glyph >> 6] & (1UL << (glyph & 63))) == 0))
			{
				index++;
				continue;
			}

			if ((b[index].Mask & mask) != 0 && !this.Skip(index))
			{
				int count = b.Count;
				this.next = index + 1;
				bool applied;
				try
				{
					applied = this.ApplySubtables(lookup, index);
				}
				catch (InvalidDataException)
				{
					applied = false;
				}

				if (applied && (this.next > index || b.Count < count))
				{
					index = this.next;
					continue;
				}
			}

			index++;
		}
	}

	/// <summary>Returns whether a lookup of the GSUB table would substitute something in <paramref name="glyphs"/> at its start.</summary>
	/// <param name="layout">The GSUB table.</param>
	/// <param name="lookups">The lookups of a feature.</param>
	/// <param name="probe">A scratch buffer that receives the glyphs.</param>
	/// <param name="glyphs">The glyph sequence.</param>
	/// <param name="ignoreContext">
	/// Whether chaining rules match their input sequence only, their backtrack and lookahead unchecked (HarfBuzz probes
	/// the forms of Malayalam and of the original Indic scripts so: their fonts give below-base forms in context).
	/// </param>
	/// <returns><see langword="true"/> when a lookup applies at the first glyph.</returns>
	public bool WouldSubstitute(LayoutTable layout, ReadOnlySpan<int> lookups, GlyphBuffer probe, ReadOnlySpan<int> glyphs, bool ignoreContext = false)
	{
		GlyphBuffer saved = this.buffer;
		int savedBudget = this.budget;
		int probeBudget = Math.Min(savedBudget, 10_000);
		probe.Clear(glyphs.Length);
		foreach (int g in glyphs)
		{
			probe.Add(new GlyphInfo { Glyph = g, Mask = 1, GlyphClass = (byte)(this.gdef?.GetGlyphClass(g) ?? GdefTable.ClassBase) });
		}

		this.buffer = probe;
		this.budget = probeBudget;
		this.ignoreContext = ignoreContext;
		this.contextMatched = false;
		bool result = false;
		try
		{
			foreach (int lookup in lookups)
			{
				this.ApplyLookup(layout, lookup, 1);
				bool changed = probe.Count != glyphs.Length;
				for (int i = 0; i < probe.Count && !changed; i++)
				{
					changed = probe[i].Glyph != glyphs[i];
				}

				if (changed || this.contextMatched)
				{
					result = true;
					break;
				}
			}
		}
		finally
		{
			this.buffer = saved;
			this.ignoreContext = false;
			this.budget = savedBudget - (probeBudget - Math.Max(0, this.budget));
		}

		return result;
	}

	private bool ApplySubtables(LayoutLookup lookup, int index)
	{
		foreach (int sub in lookup.Subtables)
		{
			if (--this.budget < 0)
			{
				return false;
			}

			if (this.isGpos ? this.ApplyGposSubtable(lookup.Type, sub, index) : this.ApplyGsubSubtable(lookup.Type, sub, index))
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Applies lookup <paramref name="lookupIndex"/> once at <paramref name="index"/> (a nested lookup of a context).</summary>
	private void ApplyNested(int lookupIndex, int index)
	{
		if (this.depth >= ShapingLimits.MaxNestingDepth || this.budget <= 0 || index >= this.buffer.Count)
		{
			return;
		}

		LayoutLookup lookup;
		try
		{
			lookup = this.table.GetLookup(lookupIndex);
		}
		catch (InvalidDataException)
		{
			return;
		}

		int savedFlags = this.flags;
		int savedSet = this.markSet;
		this.flags = lookup.Flags;
		this.markSet = lookup.MarkFilteringSet;
		this.depth++;
		try
		{
			this.ApplySubtables(lookup, index);
		}
		finally
		{
			this.depth--;
			this.flags = savedFlags;
			this.markSet = savedSet;
		}
	}

	/// <summary>Returns whether the current lookup flags skip glyph <paramref name="index"/>.</summary>
	private bool Skip(int index)
	{
		ref GlyphInfo g = ref this.buffer[index];
		switch (g.GlyphClass)
		{
			case GdefTable.ClassBase:
				return (this.flags & LayoutLookup.IgnoreBaseGlyphs) != 0;
			case GdefTable.ClassLigature:
				return (this.flags & LayoutLookup.IgnoreLigatures) != 0;
			case GdefTable.ClassMark:
				if ((this.flags & LayoutLookup.IgnoreMarks) != 0)
				{
					return true;
				}

				if ((this.flags & LayoutLookup.UseMarkFilteringSet) != 0)
				{
					return this.gdef is null || !this.gdef.IsInMarkGlyphSet(this.markSet, g.Glyph);
				}

				int type = (this.flags & LayoutLookup.MarkAttachmentTypeMask) >> 8;
				return type != 0 && (this.gdef is null || this.gdef.GetMarkAttachClass(g.Glyph) != type);
			default:
				return false;
		}
	}

	/// <summary>
	/// Returns whether glyph <paramref name="index"/> is passed over when it is not the glyph a lookup expects, as
	/// HarfBuzz does (its "maybe skip"): a default ignorable character. The joiners are passed over in positioning
	/// lookups, a zero width joiner also in the backtrack and lookahead of a context and, with <see cref="AutoZwj"/>,
	/// in its input and in ligatures; a zero width non-joiner in a context only with <see cref="AutoZwj"/>.
	/// </summary>
	/// <param name="index">The glyph.</param>
	/// <param name="context">Whether the glyph is matched as backtrack or lookahead.</param>
	// Segoe UI Emoji builds the family emoji with a ligature and a chained context substitution whose context steps
	// over the joiners: four glyphs, 15.05 px at 12 px (Chromium 153; HarfBuzz gives the same glyphs).
	private bool Ignorable(int index, bool context)
	{
		ref GlyphInfo g = ref this.buffer[index];
		if ((g.Flags & GlyphFlags.Hidden) == 0)
		{
			return false;
		}

		return g.CodePoint switch
		{
			0x200C => this.isGpos || (context && this.AutoZwj),
			0x200D => this.isGpos || context || this.AutoZwj,
			_ => true,
		};
	}

	/// <summary>Returns the next glyph the lookup does not skip and that is not ignorable (see <see cref="Ignorable"/>), or -1.</summary>
	private int NextUnignored(int index)
	{
		int j = this.NextMatchable(index);
		while (j >= 0 && this.Ignorable(j, context: false))
		{
			j = this.NextMatchable(j);
		}

		return j;
	}

	/// <summary>Returns the previous glyph the lookup does not skip and that is not ignorable (see <see cref="Ignorable"/>), or -1.</summary>
	private int PreviousUnignored(int index)
	{
		int j = this.PreviousMatchable(index);
		while (j >= 0 && this.Ignorable(j, context: false))
		{
			j = this.PreviousMatchable(j);
		}

		return j;
	}

	private int NextMatchable(int index)
	{
		for (int j = index + 1; j < this.buffer.Count; j++)
		{
			if (--this.budget < 0)
			{
				return -1;
			}

			if (!this.Skip(j))
			{
				return j;
			}
		}

		return -1;
	}

	private int PreviousMatchable(int index)
	{
		for (int j = index - 1; j >= 0; j--)
		{
			if (--this.budget < 0)
			{
				return -1;
			}

			if (!this.Skip(j))
			{
				return j;
			}
		}

		return -1;
	}

	private int Coverage(int offset, int glyph) => LayoutTable.CoverageIndex(this.data, offset, glyph);

	private ushort U16(int offset) => BigEndian.U16(this.data, offset);

	private bool ItemMatches(SequenceKind kind, int array, int item, int glyph, int classDef, int coverageBase)
	{
		int value = this.U16(array + (2 * item));
		return kind switch
		{
			SequenceKind.Glyphs => value == glyph,
			SequenceKind.Classes => LayoutTable.ClassIndex(this.data, classDef, glyph) == value,
			_ => this.Coverage(coverageBase + value, glyph) >= 0,
		};
	}

	/// <summary>
	/// Matches a context at <paramref name="index"/> and applies its sequence lookup records. The first input item is
	/// implicit (already matched) unless <paramref name="firstExplicit"/>.
	/// </summary>
	private bool ApplyContext(
		int index,
		SequenceKind kind,
		int coverageBase,
		bool firstExplicit,
		int inputCount,
		int inputArray,
		int inputClassDef,
		int backtrackCount,
		int backtrackArray,
		int backtrackClassDef,
		int lookaheadCount,
		int lookaheadArray,
		int lookaheadClassDef,
		int recordCount,
		int records)
	{
		if (inputCount <= 0 || inputCount > ShapingLimits.MaxContextLength || backtrackCount > ShapingLimits.MaxContextLength || lookaheadCount > ShapingLimits.MaxContextLength)
		{
			return false;
		}

		GlyphBuffer b = this.buffer;
		Span<int> positions = stackalloc int[inputCount];
		positions[0] = index;
		if (firstExplicit && !this.ItemMatches(kind, inputArray, 0, b[index].Glyph, inputClassDef, coverageBase))
		{
			return false;
		}

		int j = index;
		for (int k = 1; k < inputCount; k++)
		{
			j = this.NextMatchable(j);
			while (j >= 0 && this.Ignorable(j, context: false) && !this.ItemMatches(kind, inputArray, firstExplicit ? k : k - 1, b[j].Glyph, inputClassDef, coverageBase))
			{
				j = this.NextMatchable(j);
			}

			if (j < 0 || !this.ItemMatches(kind, inputArray, firstExplicit ? k : k - 1, b[j].Glyph, inputClassDef, coverageBase))
			{
				return false;
			}

			positions[k] = j;
		}

		int back = index;
		for (int k = 0; k < backtrackCount && !this.ignoreContext; k++)
		{
			back = this.PreviousMatchable(back);
			while (back >= 0 && this.Ignorable(back, context: true) && !this.ItemMatches(kind, backtrackArray, k, b[back].Glyph, backtrackClassDef, coverageBase))
			{
				back = this.PreviousMatchable(back);
			}

			if (back < 0 || !this.ItemMatches(kind, backtrackArray, k, b[back].Glyph, backtrackClassDef, coverageBase))
			{
				return false;
			}
		}

		int ahead = j;
		for (int k = 0; k < lookaheadCount && !this.ignoreContext; k++)
		{
			ahead = this.NextMatchable(ahead);
			while (ahead >= 0 && this.Ignorable(ahead, context: true) && !this.ItemMatches(kind, lookaheadArray, k, b[ahead].Glyph, lookaheadClassDef, coverageBase))
			{
				ahead = this.NextMatchable(ahead);
			}

			if (ahead < 0 || !this.ItemMatches(kind, lookaheadArray, k, b[ahead].Glyph, lookaheadClassDef, coverageBase))
			{
				return false;
			}
		}

		this.contextMatched |= this.ignoreContext;
		this.ApplyRecords(positions, recordCount, records);
		return true;
	}

	/// <summary>Applies the sequence lookup records of a matched context, then sets the next index after the input.</summary>
	private void ApplyRecords(Span<int> positions, int recordCount, int records)
	{
		GlyphBuffer b = this.buffer;
		int n = positions.Length;
		int first = positions[0];
		int end = positions[n - 1] + 1;
		for (int r = 0; r < recordCount && this.budget > 0; r++)
		{
			this.budget--;
			int sequenceIndex = this.U16(records + (4 * r));
			int lookupIndex = this.U16(records + (4 * r) + 2);
			if (sequenceIndex >= n)
			{
				continue;
			}

			int at = positions[sequenceIndex];
			if (at >= b.Count)
			{
				continue;
			}

			int before = b.Count;
			this.ApplyNested(lookupIndex, at);
			int delta = b.Count - before;
			if (delta > 0)
			{
				for (int k = sequenceIndex + 1; k < n; k++)
				{
					positions[k] = MathCompat.Clamp(positions[k] + delta, 0, Math.Max(0, b.Count - 1));
				}
			}
			else if (delta < 0)
			{
				// The nested lookup took glyphs of the input away (a ligature): those positions are gone, as in
				// HarfBuzz, and the matched sequence ends that much earlier (the glyph after it is looked at next).
				int removed = Math.Min(-delta, n - 1 - sequenceIndex);
				for (int k = sequenceIndex + 1; k + removed < n; k++)
				{
					positions[k] = MathCompat.Clamp(positions[k + removed] + delta, 0, Math.Max(0, b.Count - 1));
				}

				n -= removed;
			}

			end = Math.Max(end + delta, at);
		}

		this.next = MathCompat.Clamp(end, first + 1, Math.Max(first + 1, b.Count));
	}

	private bool ApplyContextSubtable(int sub, int index)
	{
		int format = this.U16(sub);
		int glyph = this.buffer[index].Glyph;
		switch (format)
		{
			case 1:
			{
				int coverage = this.Coverage(sub + this.U16(sub + 2), glyph);
				if (coverage < 0 || coverage >= this.U16(sub + 4))
				{
					return false;
				}

				int setOffset = this.U16(sub + 6 + (2 * coverage));
				return setOffset != 0 && this.ApplyRuleSet(index, sub + setOffset, SequenceKind.Glyphs, 0, 0);
			}

			case 2:
			{
				if (this.Coverage(sub + this.U16(sub + 2), glyph) < 0)
				{
					return false;
				}

				int classDef = sub + this.U16(sub + 4);
				int cls = LayoutTable.ClassIndex(this.data, classDef, glyph);
				if (cls >= this.U16(sub + 6))
				{
					return false;
				}

				int setOffset = this.U16(sub + 8 + (2 * cls));
				return setOffset != 0 && this.ApplyRuleSet(index, sub + setOffset, SequenceKind.Classes, classDef, 0);
			}

			case 3:
			{
				int count = this.U16(sub + 2);
				int recordCount = this.U16(sub + 4);
				return this.ApplyContext(index, SequenceKind.Coverages, sub, true, count, sub + 6, 0, 0, 0, 0, 0, 0, 0, recordCount, sub + 6 + (2 * count));
			}

			default:
				return false;
		}
	}

	private bool ApplyRuleSet(int index, int set, SequenceKind kind, int classDef, int coverageBase)
	{
		int ruleCount = this.U16(set);
		for (int r = 0; r < ruleCount; r++)
		{
			if (--this.budget < 0)
			{
				return false;
			}

			int rule = set + this.U16(set + 2 + (2 * r));
			int count = this.U16(rule);
			int recordCount = this.U16(rule + 2);
			if (count == 0)
			{
				continue;
			}

			if (this.ApplyContext(index, kind, coverageBase, false, count, rule + 4, classDef, 0, 0, 0, 0, 0, 0, recordCount, rule + 4 + (2 * (count - 1))))
			{
				return true;
			}
		}

		return false;
	}

	private bool ApplyChainSubtable(int sub, int index)
	{
		int format = this.U16(sub);
		int glyph = this.buffer[index].Glyph;
		switch (format)
		{
			case 1:
			{
				int coverage = this.Coverage(sub + this.U16(sub + 2), glyph);
				if (coverage < 0 || coverage >= this.U16(sub + 4))
				{
					return false;
				}

				int setOffset = this.U16(sub + 6 + (2 * coverage));
				return setOffset != 0 && this.ApplyChainRuleSet(index, sub + setOffset, SequenceKind.Glyphs, 0, 0, 0);
			}

			case 2:
			{
				if (this.Coverage(sub + this.U16(sub + 2), glyph) < 0)
				{
					return false;
				}

				int backtrackClassDef = sub + this.U16(sub + 4);
				int inputClassDef = sub + this.U16(sub + 6);
				int lookaheadClassDef = sub + this.U16(sub + 8);
				int cls = LayoutTable.ClassIndex(this.data, inputClassDef, glyph);
				if (cls >= this.U16(sub + 10))
				{
					return false;
				}

				int setOffset = this.U16(sub + 12 + (2 * cls));
				return setOffset != 0 && this.ApplyChainRuleSet(index, sub + setOffset, SequenceKind.Classes, backtrackClassDef, inputClassDef, lookaheadClassDef);
			}

			case 3:
			{
				int backtrackCount = this.U16(sub + 2);
				int backtrack = sub + 4;
				int inputCount = this.U16(backtrack + (2 * backtrackCount));
				int input = backtrack + (2 * backtrackCount) + 2;
				int lookaheadCount = this.U16(input + (2 * inputCount));
				int lookahead = input + (2 * inputCount) + 2;
				int recordCount = this.U16(lookahead + (2 * lookaheadCount));
				int records = lookahead + (2 * lookaheadCount) + 2;
				return this.ApplyContext(index, SequenceKind.Coverages, sub, true, inputCount, input, 0, backtrackCount, backtrack, 0, lookaheadCount, lookahead, 0, recordCount, records);
			}

			default:
				return false;
		}
	}

	private bool ApplyChainRuleSet(int index, int set, SequenceKind kind, int backtrackClassDef, int inputClassDef, int lookaheadClassDef)
	{
		int ruleCount = this.U16(set);
		for (int r = 0; r < ruleCount; r++)
		{
			if (--this.budget < 0)
			{
				return false;
			}

			int rule = set + this.U16(set + 2 + (2 * r));
			int backtrackCount = this.U16(rule);
			int backtrack = rule + 2;
			int inputCount = this.U16(backtrack + (2 * backtrackCount));
			int input = backtrack + (2 * backtrackCount) + 2;
			if (inputCount == 0)
			{
				continue;
			}

			int lookaheadCount = this.U16(input + (2 * (inputCount - 1)));
			int lookahead = input + (2 * (inputCount - 1)) + 2;
			int recordCount = this.U16(lookahead + (2 * lookaheadCount));
			int records = lookahead + (2 * lookaheadCount) + 2;
			if (this.ApplyContext(index, kind, 0, false, inputCount, input, inputClassDef, backtrackCount, backtrack, backtrackClassDef, lookaheadCount, lookahead, lookaheadClassDef, recordCount, records))
			{
				return true;
			}
		}

		return false;
	}
}
