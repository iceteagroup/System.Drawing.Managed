// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.IO;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>Reads permutations stored as Lehmer codes (ISO/IEC 18181-1, C.3.2).</summary>
internal static class JxlPermutation
{
	/// <summary>The number of contexts of the entropy code of permutations.</summary>
	public const int Contexts = 8;

	/// <summary>Reads a permutation with an entropy code of its own.</summary>
	/// <param name="reader">The reader.</param>
	/// <param name="size">The number of elements.</param>
	/// <returns>The permutation.</returns>
	public static int[] Read(JxlBitReader reader, int size)
	{
		JxlSymbolReader symbols = new(JxlEntropyCode.Read(reader, Contexts), reader);
		int[] permutation = Read(symbols, size, 0);
		symbols.CheckFinalState();
		return permutation;
	}

	/// <summary>Reads a permutation.</summary>
	/// <param name="symbols">The entropy coded stream.</param>
	/// <param name="size">The number of elements.</param>
	/// <param name="skip">The number of elements at the start that stay where they are.</param>
	/// <returns>The permutation.</returns>
	public static int[] Read(JxlSymbolReader symbols, int size, int skip)
	{
		uint count = symbols.ReadUint(Context((uint)size));
		if (count > size - skip)
		{
			throw new InvalidDataException("A JPEG XL permutation is invalid.");
		}

		int end = skip + (int)count;
		int[] code = new int[end];
		uint last = 0;
		for (int i = skip; i < end; i++)
		{
			last = symbols.ReadUint(Context(last));
			if (last >= size - i)
			{
				throw new InvalidDataException("A JPEG XL permutation is invalid.");
			}

			code[i] = (int)last;
		}

		return Decode(code, size);
	}

	private static int Context(uint value) => value == 0 ? 0 : Math.Min(JxlEntropyCode.FloorLog2(value) + 1, Contexts - 1);

	private static int[] Decode(int[] code, int size)
	{
		// A binary indexed tree counts the elements not used yet.
		int log = JxlEntropyCode.CeilLog2((uint)size);
		int padded = 1 << log;
		int[] tree = new int[padded + 1];
		for (int i = 1; i <= padded; i++)
		{
			tree[i] = i & -i;
		}

		int[] permutation = new int[size];
		for (int i = 0; i < size; i++)
		{
			int rank = (i < code.Length ? code[i] : 0) + 1;
			int next = 0;
			for (int bit = padded; bit != 0; bit >>= 1)
			{
				int candidate = next + bit;
				if (candidate <= padded && tree[candidate] < rank)
				{
					next = candidate;
					rank -= tree[candidate];
				}
			}

			permutation[i] = next;
			for (next++; next <= padded; next += next & -next)
			{
				tree[next]--;
			}
		}

		return permutation;
	}
}
