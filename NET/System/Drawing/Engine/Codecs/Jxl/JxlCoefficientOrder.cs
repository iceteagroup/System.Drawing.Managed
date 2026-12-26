// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>
/// The orders in which the coefficients of VarDCT blocks are stored (ISO/IEC 18181-1, annex I.2.5).
/// </summary>
internal static class JxlCoefficientOrder
{
	/// <summary>The number of 8x8 blocks along the short side of the blocks of each order.</summary>
	private static readonly byte[] ShortSides = { 1, 1, 2, 4, 1, 1, 2, 8, 4, 16, 8, 32, 16 };

	/// <summary>The number of 8x8 blocks along the long side of the blocks of each order.</summary>
	private static readonly byte[] LongSides = { 1, 1, 2, 4, 2, 4, 4, 8, 8, 16, 16, 32, 32 };

	private static readonly ushort[]?[] Natural = new ushort[]?[JxlBlockKind.OrderCount];

	/// <summary>Reads the orders of a pass.</summary>
	/// <param name="reader">The reader.</param>
	/// <param name="used">A bit for each order that the blocks of the frame use.</param>
	/// <returns>The orders of X, Y and B for each index; null for those that aren't used.</returns>
	public static ushort[]?[] Read(JxlBitReader reader, int used)
	{
		uint coded = reader.ReadU32(0x5F, 0, 0x13, 0, 0, 0, 0, 13);
		ushort[]?[] orders = new ushort[]?[JxlBlockKind.OrderCount * 3];
		JxlSymbolReader? symbols = coded != 0 ? new JxlSymbolReader(JxlEntropyCode.Read(reader, JxlPermutation.Contexts), reader) : null;
		for (int i = 0; i < JxlBlockKind.OrderCount; i++)
		{
			bool isUsed = (used & (1 << i)) != 0;
			bool isCoded = (coded & (1 << i)) != 0;
			if (!isUsed && !isCoded)
			{
				continue;
			}

			ushort[] natural = GetNatural(i);
			for (int c = 0; c < 3; c++)
			{
				ushort[] order = natural;
				if (isCoded)
				{
					int[] permutation = JxlPermutation.Read(symbols!, order.Length, ShortSides[i] * LongSides[i]);
					order = Array.ConvertAll(permutation, index => natural[index]);
				}

				orders[(i * 3) + c] = isUsed ? order : null;
			}
		}

		symbols?.CheckFinalState();
		return orders;
	}

	private static ushort[] GetNatural(int index) => Natural[index] ??= CreateNatural(ShortSides[index], LongSides[index]);

	/// <summary>Returns the zigzag order, with the lowest frequencies, which come from the low frequency image, first.</summary>
	private static ushort[] CreateNatural(int shortSide, int longSide)
	{
		int size = longSide * 8;
		int ratio = longSide / shortSide;
		ushort[] order = new ushort[shortSide * longSide * 64];
		int next = shortSide * longSide;
		for (int diagonal = 0; diagonal < (2 * size) - 1; diagonal++)
		{
			int last = Math.Min(diagonal, size - 1);
			for (int i = diagonal - last; i <= last; i++)
			{
				int x = diagonal % 2 == 0 ? i : diagonal - i;
				int y = diagonal - x;
				if (y % ratio != 0)
				{
					continue;
				}

				y /= ratio;
				int target = x < longSide && y < shortSide ? (y * longSide) + x : next++;
				order[target] = (ushort)((y * size) + x);
			}
		}

		return order;
	}
}
