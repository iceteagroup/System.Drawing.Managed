// Copyright (c) Ice Tea Group LLC.

using System.Numerics;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The <c>GPOS</c> table: pair adjustment (lookup type 2, formats 1 and 2, also through extension lookups type 9) for
/// the <c>kern</c> feature. Other lookup types are parsed structurally only.
/// </summary>
internal sealed class GposTable : LayoutTable
{
	private int[]? kernLookups;

	/// <summary>Initializes a new instance of the <see cref="GposTable"/> class.</summary>
	/// <remarks>Parses a copy of the table.</remarks>
	public GposTable(ReadOnlySpan<byte> table)
		: this(FontBytes.Copy(table))
	{
	}

	/// <summary>Initializes a new instance of the <see cref="GposTable"/> class.</summary>
	/// <remarks>Parses the table, whose bytes are kept (not copied).</remarks>
	public GposTable(FontBytes table)
		: base(table, 9)
	{
	}

	/// <summary>Gets a value indicating whether the default script has a <c>kern</c> feature with pair adjustment lookups.</summary>
	public bool HasKerning => this.KernLookups.Length > 0;

	private int[] KernLookups => this.kernLookups ??= this.FindKernLookups();

	/// <summary>
	/// Returns the summed pair adjustment of the <c>kern</c> feature lookups for the pair (<paramref name="first"/>,
	/// <paramref name="second"/>). Without a script, the lookups of the <c>DFLT</c> and <c>latn</c> scripts (default
	/// language systems) are used together: many fonts register their Latin kerning under <c>latn</c> only.
	/// </summary>
	public PairAdjustment GetPairAdjustment(int first, int second, uint script = 0)
	{
		ValueRecord a = default, b = default;
		int budget = FontLimits.MaxLayoutOperations;
		foreach (int index in script == 0 ? this.KernLookups : this.FindKernLookups(script))
		{
			LayoutLookup lookup = this.GetLookup(index);
			foreach (int sub in lookup.Subtables)
			{
				if (--budget < 0)
				{
					return new PairAdjustment(a, b);
				}

				if (this.TryPair(sub, first, second, out ValueRecord v1, out ValueRecord v2))
				{
					a += v1;
					b += v2;
					break;
				}
			}
		}

		return new PairAdjustment(a, b);
	}

	/// <inheritdoc/>
	protected override int FirstCoverage(int lookupType, int subtable) => lookupType switch
	{
		1 or 2 or 3 or 4 or 5 or 6 => subtable + BigEndian.U16(this.Data, subtable + 2),
		7 => this.ContextFirstCoverage(subtable, false),
		8 => this.ContextFirstCoverage(subtable, true),
		_ => -1,
	};

	/// <summary>Applies a pair adjustment subtable; returns false when the pair is not covered.</summary>
	internal bool TryPair(int sub, int first, int second, out ValueRecord v1, out ValueRecord v2)
	{
		v1 = v2 = default;
		ReadOnlySpan<byte> d = this.Data;
		int format = BigEndian.U16(d, sub);
		int coverage = this.Coverage(sub + BigEndian.U16(d, sub + 2), first);
		if (coverage < 0)
		{
			return false;
		}

		int format1 = BigEndian.U16(d, sub + 4);
		int format2 = BigEndian.U16(d, sub + 6);
		int size1 = ValueSize(format1), size2 = ValueSize(format2);
		if (format == 1)
		{
			int setCount = BigEndian.U16(d, sub + 8);
			if (coverage >= setCount)
			{
				return false;
			}

			int set = sub + BigEndian.U16(d, sub + 10 + (2 * coverage));
			int count = BigEndian.U16(d, set);
			int recordSize = 2 + size1 + size2;
			int lo = 0, hi = count - 1;
			while (lo <= hi)
			{
				int mid = (lo + hi) >> 1;
				int r = set + 2 + (mid * recordSize);
				int g = BigEndian.U16(d, r);
				if (second < g)
				{
					hi = mid - 1;
				}
				else if (second > g)
				{
					lo = mid + 1;
				}
				else
				{
					v1 = ReadValue(d, r + 2, format1);
					v2 = ReadValue(d, r + 2 + size1, format2);
					return true;
				}
			}

			return false;
		}

		if (format == 2)
		{
			int class1 = this.ClassOf(sub + BigEndian.U16(d, sub + 8), first);
			int class2 = this.ClassOf(sub + BigEndian.U16(d, sub + 10), second);
			int class1Count = BigEndian.U16(d, sub + 12);
			int class2Count = BigEndian.U16(d, sub + 14);
			if (class1 >= class1Count || class2 >= class2Count)
			{
				return false;
			}

			int r = sub + 16 + (((class1 * class2Count) + class2) * (size1 + size2));
			v1 = ReadValue(d, r, format1);
			v2 = ReadValue(d, r + size1, format2);
			return true;
		}

		return false;
	}

	private int[] FindKernLookups(uint script = 0)
	{
		int[] all = script != 0
			? this.GetFeatureLookups(Tags.KernFeature, script)
			: this.GetFeatureLookups(Tags.KernFeature, Tags.DefaultScript).Union(this.GetFeatureLookups(Tags.KernFeature, Tags.LatinScript)).Order().ToArray();
		var result = new List<int>();
		foreach (int i in all)
		{
			try
			{
				if (this.GetLookup(i).Type == 2)
				{
					result.Add(i);
				}
			}
			catch (InvalidDataException)
			{
				// Skip a broken lookup; kerning is optional.
			}
		}

		return result.ToArray();
	}

	private static int ValueSize(int format) => 2 * BitOperations.PopCount((uint)format & 0xFF);

	private static ValueRecord ReadValue(ReadOnlySpan<byte> d, int offset, int format)
	{
		short xp = 0, yp = 0, xa = 0, ya = 0;
		int o = offset;
		if ((format & 1) != 0)
		{
			xp = BigEndian.I16(d, o);
			o += 2;
		}

		if ((format & 2) != 0)
		{
			yp = BigEndian.I16(d, o);
			o += 2;
		}

		if ((format & 4) != 0)
		{
			xa = BigEndian.I16(d, o);
			o += 2;
		}

		if ((format & 8) != 0)
		{
			ya = BigEndian.I16(d, o);
		}

		return new ValueRecord(xp, yp, xa, ya);
	}
}
