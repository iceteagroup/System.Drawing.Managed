// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;

namespace System.Drawing.Engine.Text.Shaping;

/// <summary>The GSUB lookup types (OpenType 1.9 "GSUB - The Glyph Substitution Table").</summary>
internal sealed partial class LookupEngine
{
	private bool ApplyGsubSubtable(int type, int sub, int index)
	{
		return type switch
		{
			1 => this.ApplySingle(sub, index),
			2 => this.ApplyMultiple(sub, index),
			3 => this.ApplyAlternate(sub, index),
			4 => this.ApplyLigature(sub, index),
			5 => this.ApplyContextSubtable(sub, index),
			6 => this.ApplyChainSubtable(sub, index),
			8 => this.ApplyReverseChain(sub, index),
			_ => false,
		};
	}

	/// <summary>Replaces glyph <paramref name="index"/> by <paramref name="glyph"/> and updates its class.</summary>
	private void Substitute(int index, int glyph, GlyphFlags extra = GlyphFlags.None)
	{
		ref GlyphInfo g = ref this.buffer[index];
		g.Glyph = glyph;

		// A substituted glyph is no longer the default ignorable character it came from, as in HarfBuzz: Segoe UI Emoji
		// ligates a zero width joiner and the person after it into a glyph that is drawn.
		g.Flags = (g.Flags | GlyphFlags.Substituted | extra) & ~GlyphFlags.Hidden;
		if (this.gdef is { HasGlyphClasses: true })
		{
			g.GlyphClass = (byte)this.gdef.GetGlyphClass(glyph);
		}
		else if ((extra & GlyphFlags.Ligated) != 0)
		{
			g.GlyphClass = GdefTable.ClassLigature;
		}
	}

	/// <summary>Lookup type 1: single substitution, formats 1 (delta) and 2 (glyph array).</summary>
	private bool ApplySingle(int sub, int index)
	{
		int glyph = this.buffer[index].Glyph;
		int coverage = this.Coverage(sub + this.U16(sub + 2), glyph);
		if (coverage < 0)
		{
			return false;
		}

		int format = this.U16(sub);
		int result;
		if (format == 1)
		{
			result = (glyph + BigEndian.I16(this.data, sub + 4)) & 0xFFFF;
		}
		else if (format == 2 && coverage < this.U16(sub + 4))
		{
			result = this.U16(sub + 6 + (2 * coverage));
		}
		else
		{
			return false;
		}

		this.Substitute(index, result);
		this.next = index + 1;
		return true;
	}

	/// <summary>Lookup type 2: multiple substitution (an empty sequence deletes the glyph).</summary>
	private bool ApplyMultiple(int sub, int index)
	{
		if (this.U16(sub) != 1)
		{
			return false;
		}

		int coverage = this.Coverage(sub + this.U16(sub + 2), this.buffer[index].Glyph);
		if (coverage < 0 || coverage >= this.U16(sub + 4))
		{
			return false;
		}

		int sequence = sub + this.U16(sub + 6 + (2 * coverage));
		int count = this.U16(sequence);
		if (count > ShapingLimits.MaxContextLength)
		{
			return false;
		}

		Span<int> glyphs = stackalloc int[count];
		for (int k = 0; k < count; k++)
		{
			glyphs[k] = this.U16(sequence + 2 + (2 * k));
		}

		GlyphBuffer b = this.buffer;
		if (count == 0)
		{
			b.RemoveAt(index);
			this.next = index;
			return true;
		}

		this.Substitute(index, glyphs[0], count > 1 ? GlyphFlags.Multiplied : GlyphFlags.None);
		int inserted = 0;
		for (int k = 1; k < count; k++)
		{
			GlyphInfo copy = b[index];
			copy.Glyph = glyphs[k];
			copy.GlyphClass = (byte)(this.gdef is { HasGlyphClasses: true } ? this.gdef.GetGlyphClass(glyphs[k]) : copy.GlyphClass);
			if (!b.Insert(index + k, copy))
			{
				break;
			}

			inserted++;
		}

		this.next = index + inserted + 1;
		return true;
	}

	/// <summary>Lookup type 3: alternate substitution (the first alternate: no feature selects another).</summary>
	private bool ApplyAlternate(int sub, int index)
	{
		if (this.U16(sub) != 1)
		{
			return false;
		}

		int coverage = this.Coverage(sub + this.U16(sub + 2), this.buffer[index].Glyph);
		if (coverage < 0 || coverage >= this.U16(sub + 4))
		{
			return false;
		}

		int set = sub + this.U16(sub + 6 + (2 * coverage));
		if (this.U16(set) == 0)
		{
			return false;
		}

		this.Substitute(index, this.U16(set + 2));
		this.next = index + 1;
		return true;
	}

	/// <summary>Lookup type 4: ligature substitution (the first matching ligature of the set wins).</summary>
	private bool ApplyLigature(int sub, int index)
	{
		if (this.U16(sub) != 1)
		{
			return false;
		}

		GlyphBuffer b = this.buffer;
		int coverage = this.Coverage(sub + this.U16(sub + 2), b[index].Glyph);
		if (coverage < 0 || coverage >= this.U16(sub + 4))
		{
			return false;
		}

		int set = sub + this.U16(sub + 6 + (2 * coverage));
		int count = this.U16(set);
		Span<int> positions = stackalloc int[ShapingLimits.MaxContextLength];
		for (int l = 0; l < count; l++)
		{
			if (--this.budget < 0)
			{
				return false;
			}

			int ligature = set + this.U16(set + 2 + (2 * l));
			int components = this.U16(ligature + 2);
			if (components == 0 || components > ShapingLimits.MaxContextLength)
			{
				continue;
			}

			positions[0] = index;
			int j = index;
			bool match = true;
			for (int k = 1; k < components && match; k++)
			{
				int expected = this.U16(ligature + 4 + (2 * (k - 1)));
				j = this.NextMatchable(j);

				// A default ignorable between the components (a variation selector inside an emoji zero-width-joiner
				// sequence) is skipped unless the ligature lists it, as HarfBuzz does. ZWNJ breaks the ligature; ZWJ too
				// unless AutoZwj (ZWJ selects the Indic half forms): an emoji font may list the joiners in its ligatures
				// or leave them out (Wisej QA #3111: the family emoji is one glyph in Chromium with Segoe UI Emoji).
				while (j >= 0 && b[j].Glyph != expected && this.Ignorable(j, context: false))
				{
					j = this.NextMatchable(j);
				}

				match = j >= 0 && b[j].Glyph == expected;
				if (match)
				{
					positions[k] = j;
				}
			}

			if (match)
			{
				this.FormLigature(positions.Slice(0, components), this.U16(ligature));
				this.next = index + 1;
				return true;
			}
		}

		return false;
	}

	/// <summary>Replaces the components at <paramref name="positions"/> by <paramref name="ligature"/>; marks between them keep their component.</summary>
	private void FormLigature(ReadOnlySpan<int> positions, int ligature)
	{
		GlyphBuffer b = this.buffer;
		int first = positions[0];
		if (positions.Length == 1)
		{
			this.Substitute(first, ligature);
			return;
		}

		int last = positions[^1];
		b.MergeClusters(first, last + 1);
		ushort id = b.NewLigatureId();
		int component = 0;
		int p = 0;
		for (int i = first; i <= last; i++)
		{
			if (p < positions.Length && positions[p] == i)
			{
				component++;
				p++;
				continue;
			}

			// A skipped glyph between the components: a mark that belongs to the component before it.
			if (b[i].GlyphClass == GdefTable.ClassMark)
			{
				b[i].LigatureId = id;
				b[i].LigatureComponent = (byte)Math.Min(component, 255);
			}
		}

		// The ligature is the syllable base when one of its components is (Indic and USE shapers).
		for (int k = 1; k < positions.Length; k++)
		{
			ref GlyphInfo part = ref b[positions[k]];
			if ((part.Flags & GlyphFlags.Base) != 0 && (b[first].Flags & GlyphFlags.Base) == 0)
			{
				b[first].Flags |= GlyphFlags.Base;
				b[first].Position = part.Position;
			}
		}

		this.Substitute(first, ligature, GlyphFlags.Ligated);
		b[first].LigatureId = id;
		b[first].LigatureComponent = (byte)Math.Min(positions.Length, 255);
		for (int k = positions.Length - 1; k >= 1; k--)
		{
			b.RemoveAt(positions[k]);
		}
	}

	/// <summary>Lookup type 8: reverse chaining contextual single substitution at <paramref name="index"/>.</summary>
	private bool ApplyReverseChain(int sub, int index)
	{
		if (this.U16(sub) != 1)
		{
			return false;
		}

		GlyphBuffer b = this.buffer;
		int coverage = this.Coverage(sub + this.U16(sub + 2), b[index].Glyph);
		if (coverage < 0)
		{
			return false;
		}

		int backtrackCount = this.U16(sub + 4);
		int backtrack = sub + 6;
		int lookaheadCount = this.U16(backtrack + (2 * backtrackCount));
		int lookahead = backtrack + (2 * backtrackCount) + 2;
		int glyphCount = this.U16(lookahead + (2 * lookaheadCount));
		int substitutes = lookahead + (2 * lookaheadCount) + 2;
		if (coverage >= glyphCount || backtrackCount > ShapingLimits.MaxContextLength || lookaheadCount > ShapingLimits.MaxContextLength)
		{
			return false;
		}

		int j = index;
		for (int k = 0; k < backtrackCount; k++)
		{
			j = this.PreviousMatchable(j);
			while (j >= 0 && this.Ignorable(j, context: true) && !this.ItemMatches(SequenceKind.Coverages, backtrack, k, b[j].Glyph, 0, sub))
			{
				j = this.PreviousMatchable(j);
			}

			if (j < 0 || !this.ItemMatches(SequenceKind.Coverages, backtrack, k, b[j].Glyph, 0, sub))
			{
				return false;
			}
		}

		j = index;
		for (int k = 0; k < lookaheadCount; k++)
		{
			j = this.NextMatchable(j);
			while (j >= 0 && this.Ignorable(j, context: true) && !this.ItemMatches(SequenceKind.Coverages, lookahead, k, b[j].Glyph, 0, sub))
			{
				j = this.NextMatchable(j);
			}

			if (j < 0 || !this.ItemMatches(SequenceKind.Coverages, lookahead, k, b[j].Glyph, 0, sub))
			{
				return false;
			}
		}

		this.Substitute(index, this.U16(substitutes + (2 * coverage)));
		this.next = index + 1;
		return true;
	}
}
