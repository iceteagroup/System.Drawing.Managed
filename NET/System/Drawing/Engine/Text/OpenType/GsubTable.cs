// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The <c>GSUB</c> table: structure (scripts, features, lookups, extension type 7) and a lookup API for single
/// substitutions (type 1) and ligatures (type 4). Contextual shaping belongs to a later stream.
/// </summary>
internal sealed class GsubTable : LayoutTable
{
	/// <summary>Initializes a new instance of the <see cref="GsubTable"/> class.</summary>
	/// <remarks>Parses a copy of the table.</remarks>
	public GsubTable(ReadOnlySpan<byte> table)
		: this(FontBytes.Copy(table))
	{
	}

	/// <summary>Initializes a new instance of the <see cref="GsubTable"/> class.</summary>
	/// <remarks>Parses the table, whose bytes are kept (not copied).</remarks>
	public GsubTable(FontBytes table)
		: base(table, 7)
	{
	}

	/// <inheritdoc/>
	protected override int FirstCoverage(int lookupType, int subtable) => lookupType switch
	{
		1 or 2 or 3 or 4 or 8 => subtable + BigEndian.U16(this.Data, subtable + 2),
		5 => this.ContextFirstCoverage(subtable, false),
		6 => this.ContextFirstCoverage(subtable, true),
		_ => -1,
	};

	/// <summary>Applies the single substitution lookup <paramref name="lookupIndex"/> to <paramref name="glyph"/>.</summary>
	public bool TrySubstituteSingle(int lookupIndex, int glyph, out int result)
	{
		result = glyph;
		LayoutLookup lookup = this.GetLookup(lookupIndex);
		if (lookup.Type != 1)
		{
			return false;
		}

		ReadOnlySpan<byte> d = this.Data;
		int budget = FontLimits.MaxLayoutOperations;
		foreach (int sub in lookup.Subtables)
		{
			if (--budget < 0)
			{
				return false;
			}

			int coverage = this.Coverage(sub + BigEndian.U16(d, sub + 2), glyph);
			if (coverage < 0)
			{
				continue;
			}

			int format = BigEndian.U16(d, sub);
			if (format == 1)
			{
				result = (glyph + BigEndian.I16(d, sub + 4)) & 0xFFFF;
				return true;
			}

			if (format == 2 && coverage < BigEndian.U16(d, sub + 4))
			{
				result = BigEndian.U16(d, sub + 6 + (2 * coverage));
				return true;
			}
		}

		return false;
	}

	/// <summary>
	/// Applies the ligature lookup <paramref name="lookupIndex"/> at the start of <paramref name="glyphs"/>: returns
	/// the
	/// ligature glyph and how many input glyphs it replaces (the first matching ligature in font order wins).
	/// </summary>
	public bool TryLigature(int lookupIndex, ReadOnlySpan<int> glyphs, out int ligature, out int consumed)
	{
		ligature = 0;
		consumed = 0;
		if (glyphs.IsEmpty)
		{
			return false;
		}

		LayoutLookup lookup = this.GetLookup(lookupIndex);
		if (lookup.Type != 4)
		{
			return false;
		}

		ReadOnlySpan<byte> d = this.Data;
		int budget = FontLimits.MaxLayoutOperations;
		foreach (int sub in lookup.Subtables)
		{
			if (BigEndian.U16(d, sub) != 1 || --budget < 0)
			{
				continue;
			}

			int coverage = this.Coverage(sub + BigEndian.U16(d, sub + 2), glyphs[0]);
			if (coverage < 0 || coverage >= BigEndian.U16(d, sub + 4))
			{
				continue;
			}

			int set = sub + BigEndian.U16(d, sub + 6 + (2 * coverage));
			int count = BigEndian.U16(d, set);
			for (int i = 0; i < count; i++)
			{
				int lig = set + BigEndian.U16(d, set + 2 + (2 * i));
				int components = BigEndian.U16(d, lig + 2);
				budget -= components;
				if (budget < 0)
				{
					return false;
				}

				if (components == 0 || components > glyphs.Length)
				{
					continue;
				}

				bool match = true;
				for (int k = 1; k < components && match; k++)
				{
					match = BigEndian.U16(d, lig + 4 + (2 * (k - 1))) == glyphs[k];
				}

				if (match)
				{
					ligature = BigEndian.U16(d, lig);
					consumed = components;
					return true;
				}
			}

			return false;
		}

		return false;
	}
}
