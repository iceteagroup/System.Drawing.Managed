// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The <c>kern</c> table: format 0 subtables of the Windows (version 0) and Apple (version 1.0) headers. Horizontal,
/// non-cross-stream, non-minimum subtables are summed (an override subtable replaces the sum so far).
/// </summary>
internal sealed class KernTable
{
	private readonly List<(uint[] Keys, short[] Values, bool Override)> subtables = new();

	private KernTable()
	{
	}

	/// <summary>Gets the number of usable pair subtables.</summary>
	public int SubtableCount => this.subtables.Count;

	/// <summary>Gets the total number of pairs.</summary>
	public int PairCount { get; private set; }

	/// <summary>Parses the table.</summary>
	public static KernTable Parse(ReadOnlySpan<byte> d)
	{
		var table = new KernTable();
		int version = BigEndian.U16(d, 0);
		bool apple = version == 1 && BigEndian.U16(d, 2) == 0;
		uint count = apple ? BigEndian.U32(d, 4) : BigEndian.U16(d, 2);
		int pos = apple ? 8 : 4;
		for (uint i = 0; i < count && pos < d.Length; i++)
		{
			int length, format, header;
			bool horizontal, cross, minimum, isOverride;
			if (apple)
			{
				length = (int)Math.Min(BigEndian.U32(d, pos), int.MaxValue);
				int coverage = BigEndian.U16(d, pos + 4);
				format = coverage & 0xFF;
				horizontal = (coverage & 0x8000) == 0;
				cross = (coverage & 0x4000) != 0;
				minimum = (coverage & 0x2000) != 0; // variation subtable: skipped like a minimum one
				isOverride = false;
				header = 8;
			}
			else
			{
				length = BigEndian.U16(d, pos + 2);
				int coverage = BigEndian.U16(d, pos + 4);
				format = coverage >> 8;
				horizontal = (coverage & 1) != 0;
				minimum = (coverage & 2) != 0;
				cross = (coverage & 4) != 0;
				isOverride = (coverage & 8) != 0;
				header = 6;
			}

			if (format == 0)
			{
				int nPairs = BigEndian.U16(d, pos + header);
				int computed = header + 8 + (6 * nPairs);

				// Windows subtables with more than 10920 pairs overflow the 16-bit length: trust nPairs, bounded by the data.
				int available = Math.Max(0, (d.Length - (pos + header + 8)) / 6);
				nPairs = Math.Min(nPairs, available);
				if (!apple && computed > length)
				{
					length = computed;
				}

				if (horizontal && !cross && !minimum && nPairs > 0)
				{
					var keys = new uint[nPairs];
					var values = new short[nPairs];
					bool sorted = true;
					for (int k = 0; k < nPairs; k++)
					{
						int r = pos + header + 8 + (6 * k);
						keys[k] = BigEndian.U32(d, r);
						values[k] = BigEndian.I16(d, r + 4);
						sorted &= k == 0 || keys[k] > keys[k - 1];
					}

					if (!sorted)
					{
						Array.Sort(keys, values);
					}

					table.subtables.Add((keys, values, isOverride));
					table.PairCount += nPairs;
				}
			}

			if (length <= 0)
			{
				break;
			}

			pos += length;
		}

		return table;
	}

	/// <summary>Returns the kerning value of the pair in font units (0 when not kerned).</summary>
	public int GetKerning(int left, int right)
	{
		uint key = ((uint)left << 16) | (uint)(right & 0xFFFF);
		int sum = 0;
		foreach ((uint[] keys, short[] values, bool isOverride) in this.subtables)
		{
			int i = Array.BinarySearch(keys, key);
			if (i >= 0)
			{
				sum = isOverride ? values[i] : sum + values[i];
			}
		}

		return sum;
	}
}
