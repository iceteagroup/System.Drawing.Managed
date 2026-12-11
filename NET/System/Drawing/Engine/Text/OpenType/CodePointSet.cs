// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// An immutable set of code points kept as sorted ranges: the characters a face has glyphs for
/// (<see cref="CmapTable.GetCoverage"/>), a few kilobytes where the <c>cmap</c> table of a CJK font is hundreds.
/// </summary>
internal sealed class CodePointSet
{
	// Inclusive ranges, sorted and neither overlapping nor adjacent: first0, last0, first1, last1, ...
	private readonly int[] ranges;

	private CodePointSet(int[] ranges)
	{
		this.ranges = ranges;
	}

	/// <summary>Gets the set without code points.</summary>
	public static CodePointSet Empty { get; } = new([]);

	/// <summary>Gets the number of ranges.</summary>
	public int RangeCount => this.ranges.Length / 2;

	/// <summary>Returns whether the set has <paramref name="codePoint"/>.</summary>
	/// <param name="codePoint">The code point.</param>
	/// <returns>Whether it is in the set.</returns>
	public bool Contains(int codePoint)
	{
		int[] r = this.ranges;
		int lo = 0, hi = (r.Length / 2) - 1;
		while (lo <= hi)
		{
			int mid = (lo + hi) >> 1;
			if (codePoint < r[2 * mid])
			{
				hi = mid - 1;
			}
			else if (codePoint > r[(2 * mid) + 1])
			{
				lo = mid + 1;
			}
			else
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Collects code points, in any order and with repetitions, into a <see cref="CodePointSet"/>.</summary>
	internal sealed class Builder
	{
		private readonly List<int> ranges = new();
		private bool sorted = true;

		/// <summary>Adds a code point.</summary>
		/// <param name="codePoint">The code point.</param>
		public void Add(int codePoint)
		{
			List<int> r = this.ranges;
			if (r.Count > 0)
			{
				int last = r[r.Count - 1];
				if (codePoint == last + 1)
				{
					// The usual case: tables list their codes in ascending order.
					r[r.Count - 1] = codePoint;
					return;
				}

				if (codePoint <= last)
				{
					if (codePoint >= r[r.Count - 2])
					{
						return;
					}

					this.sorted = false;
				}
			}

			r.Add(codePoint);
			r.Add(codePoint);
		}

		/// <summary>Returns the set of the code points added.</summary>
		/// <returns>The set.</returns>
		public CodePointSet ToSet()
		{
			if (this.ranges.Count == 0)
			{
				return Empty;
			}

			if (this.sorted)
			{
				return new CodePointSet(this.ranges.ToArray());
			}

			var pairs = new (int First, int Last)[this.ranges.Count / 2];
			for (int i = 0; i < pairs.Length; i++)
			{
				pairs[i] = (this.ranges[2 * i], this.ranges[(2 * i) + 1]);
			}

			Array.Sort(pairs, static (a, b) => a.First.CompareTo(b.First));
			var merged = new List<int>(this.ranges.Count);
			foreach ((int first, int last) in pairs)
			{
				if (merged.Count > 0 && first <= (long)merged[merged.Count - 1] + 1)
				{
					merged[merged.Count - 1] = Math.Max(merged[merged.Count - 1], last);
				}
				else
				{
					merged.Add(first);
					merged.Add(last);
				}
			}

			return new CodePointSet(merged.ToArray());
		}
	}
}
