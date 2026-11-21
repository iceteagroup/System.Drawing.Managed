// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>
/// Builds length-limited canonical prefix codes from symbol frequencies and writes their description in the WebP
/// lossless format (simple or normal code length code, RFC 9649 section 3.7.2.1).
/// </summary>
internal static class Vp8LHuffmanEncoder
{
	private static readonly byte[] CodeLengthCodeOrder = { 17, 18, 0, 1, 2, 3, 4, 5, 16, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 };

	/// <summary>
	/// Computes Huffman code lengths of at most <paramref name="maxLength"/> bits (classic two-queue Huffman; when the
	/// tree is too deep, the frequencies are flattened and the tree rebuilt). Unused symbols get length 0; a single used
	/// symbol gets length 1.
	/// </summary>
	/// <param name="frequencies">The frequencies.</param>
	/// <param name="lengths">Receives the lengths.</param>
	/// <param name="maxLength">The largest length.</param>
	public static void BuildLengths(ReadOnlySpan<uint> frequencies, Span<byte> lengths, int maxLength)
	{
		lengths.Clear();
		int count = 0;
		for (int i = 0; i < frequencies.Length; i++)
		{
			if (frequencies[i] != 0)
			{
				count++;
			}
		}

		if (count == 0)
		{
			return;
		}

		int[] symbols = new int[count];
		long[] weights = new long[count];
		int k = 0;
		for (int i = 0; i < frequencies.Length; i++)
		{
			if (frequencies[i] != 0)
			{
				symbols[k] = i;
				weights[k] = frequencies[i];
				k++;
			}
		}

		if (count == 1)
		{
			lengths[symbols[0]] = 1;
			return;
		}

		long[] nodeWeight = new long[(2 * count) - 1];
		int[] parent = new int[(2 * count) - 1];
		int[] depth = new int[(2 * count) - 1];
		int[] order = new int[count];
		while (true)
		{
			for (int i = 0; i < count; i++)
			{
				order[i] = i;
			}

			long[] w = weights;
			Array.Sort(order, (a, b) => w[a] != w[b] ? w[a].CompareTo(w[b]) : a.CompareTo(b));
			for (int i = 0; i < count; i++)
			{
				nodeWeight[i] = weights[order[i]];
			}

			int leaf = 0;
			int inner = count;
			int next = count;
			for (int n = 0; n < count - 1; n++)
			{
				int first = PickSmallest(nodeWeight, ref leaf, count, ref inner, next);
				int second = PickSmallest(nodeWeight, ref leaf, count, ref inner, next);
				nodeWeight[next] = nodeWeight[first] + nodeWeight[second];
				parent[first] = next;
				parent[second] = next;
				next++;
			}

			int root = next - 1;
			depth[root] = 0;
			int maxDepth = 0;
			for (int n = root - 1; n >= 0; n--)
			{
				depth[n] = depth[parent[n]] + 1;
				if (n < count && depth[n] > maxDepth)
				{
					maxDepth = depth[n];
				}
			}

			if (maxDepth <= maxLength)
			{
				for (int i = 0; i < count; i++)
				{
					lengths[symbols[order[i]]] = (byte)depth[i];
				}

				return;
			}

			for (int i = 0; i < count; i++)
			{
				weights[i] = (weights[i] >> 1) | 1;
			}
		}
	}

	/// <summary>
	/// Computes the canonical codes of <paramref name="lengths"/>, bit-reversed for least-significant-bit-first writing.
	/// </summary>
	/// <param name="lengths">The code lengths.</param>
	/// <param name="codes">Receives the reversed codes.</param>
	public static void BuildCodes(ReadOnlySpan<byte> lengths, Span<ushort> codes)
	{
		Span<int> count = stackalloc int[16];
		count.Clear();
		foreach (byte l in lengths)
		{
			count[l]++;
		}

		count[0] = 0;
		Span<int> next = stackalloc int[16];
		int code = 0;
		for (int l = 1; l < 16; l++)
		{
			code = (code + count[l - 1]) << 1;
			next[l] = code;
		}

		for (int s = 0; s < lengths.Length; s++)
		{
			int l = lengths[s];
			if (l != 0)
			{
				int c = next[l]++;
				int r = 0;
				for (int i = 0; i < l; i++)
				{
					r = (r << 1) | (c & 1);
					c >>= 1;
				}

				codes[s] = (ushort)r;
			}
		}
	}

	/// <summary>
	/// Builds and writes a prefix code for <paramref name="frequencies"/>; returns the bits written per symbol in
	/// <paramref name="bits"/> (0 for unused symbols and for the only symbol of a one-symbol code) and the codes.
	/// </summary>
	/// <param name="writer">The bit writer.</param>
	/// <param name="frequencies">The symbol frequencies.</param>
	/// <param name="bits">Receives the code length used when writing each symbol.</param>
	/// <param name="codes">Receives the reversed codes.</param>
	public static void WriteCode(Vp8LBitWriter writer, ReadOnlySpan<uint> frequencies, Span<byte> bits, Span<ushort> codes)
	{
		int n = frequencies.Length;
		int used = 0;
		int s0 = -1;
		int s1 = -1;
		for (int i = 0; i < n; i++)
		{
			if (frequencies[i] != 0)
			{
				if (used == 0)
				{
					s0 = i;
				}
				else if (used == 1)
				{
					s1 = i;
				}

				used++;
			}
		}

		bits.Clear();
		codes.Clear();
		if (used == 0 || (used <= 2 && s0 < 256 && (used == 1 || s1 < 256)))
		{
			// Simple code length code.
			if (used == 0)
			{
				s0 = 0;
				used = 1;
			}

			writer.WriteBits(1, 1);
			writer.WriteBits((uint)(used - 1), 1);
			if (s0 < 2)
			{
				writer.WriteBits(0, 1);
				writer.WriteBits((uint)s0, 1);
			}
			else
			{
				writer.WriteBits(1, 1);
				writer.WriteBits((uint)s0, 8);
			}

			if (used == 2)
			{
				writer.WriteBits((uint)s1, 8);
				bits[s0] = 1;
				bits[s1] = 1;
				codes[s0] = 0;
				codes[s1] = 1;
			}

			return;
		}

		Span<byte> lengths = n <= 512 ? stackalloc byte[n] : new byte[n];
		BuildLengths(frequencies, lengths, Vp8LPrefixCodes.MaxCodeLength);
		WriteNormalCode(writer, lengths);
		if (used == 1)
		{
			return; // A one-symbol code is read with zero bits.
		}

		lengths.CopyTo(bits);
		BuildCodes(lengths, codes);
	}

	private static void WriteNormalCode(Vp8LBitWriter writer, ReadOnlySpan<byte> lengths)
	{
		// Run-length tokens: (symbol, extra bit count, extra value).
		var tokens = new List<int>(lengths.Length);
		int i = 0;
		while (i < lengths.Length)
		{
			int v = lengths[i];
			int run = 1;
			while (i + run < lengths.Length && lengths[i + run] == v)
			{
				run++;
			}

			i += run;
			if (v == 0)
			{
				while (run >= 11)
				{
					int r = Math.Min(run, 138);
					tokens.Add(18 | ((r - 11) << 8));
					run -= r;
				}

				if (run >= 3)
				{
					tokens.Add(17 | ((run - 3) << 8));
					run = 0;
				}

				while (run-- > 0)
				{
					tokens.Add(0);
				}
			}
			else
			{
				tokens.Add(v);
				run--;
				while (run >= 3)
				{
					int r = Math.Min(run, 6);
					tokens.Add(16 | ((r - 3) << 8));
					run -= r;
				}

				while (run-- > 0)
				{
					tokens.Add(v);
				}
			}
		}

		Span<uint> frequencies = stackalloc uint[19];
		frequencies.Clear();
		foreach (int t in tokens)
		{
			frequencies[t & 0xFF]++;
		}

		Span<byte> codeLengths = stackalloc byte[19];
		BuildLengths(frequencies, codeLengths, 7);
		int symbolsUsed = 0;
		foreach (uint f in frequencies)
		{
			if (f != 0)
			{
				symbolsUsed++;
			}
		}

		int numCodes = 4;
		for (int k = 0; k < 19; k++)
		{
			if (codeLengths[CodeLengthCodeOrder[k]] != 0)
			{
				numCodes = Math.Max(numCodes, k + 1);
			}
		}

		writer.WriteBits(0, 1); // normal code length code
		writer.WriteBits((uint)(numCodes - 4), 4);
		for (int k = 0; k < numCodes; k++)
		{
			writer.WriteBits(codeLengths[CodeLengthCodeOrder[k]], 3);
		}

		writer.WriteBits(0, 1); // max_symbol = alphabet size

		Span<ushort> codes = stackalloc ushort[19];
		codes.Clear();
		BuildCodes(codeLengths, codes);
		bool single = symbolsUsed == 1;
		foreach (int t in tokens)
		{
			int symbol = t & 0xFF;
			if (!single)
			{
				writer.WriteBits(codes[symbol], codeLengths[symbol]);
			}

			switch (symbol)
			{
				case 16:
					writer.WriteBits((uint)(t >> 8), 2);
					break;
				case 17:
					writer.WriteBits((uint)(t >> 8), 3);
					break;
				case 18:
					writer.WriteBits((uint)(t >> 8), 7);
					break;
			}
		}
	}

	private static int PickSmallest(long[] weight, ref int leaf, int leafEnd, ref int inner, int innerEnd)
	{
		if (leaf < leafEnd && (inner >= innerEnd || weight[leaf] <= weight[inner]))
		{
			return leaf++;
		}

		return inner++;
	}
}
