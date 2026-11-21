// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Unicode;

/// <summary>Canonical composition of a starter and the character that follows it (the generated table).</summary>
internal static partial class UnicodeComposition
{
	private static Dictionary<int, long>? decompositions;

	/// <summary>Returns the canonical composite of <paramref name="first"/> and <paramref name="second"/>, or 0.</summary>
	/// <param name="first">The starter (or a composite built so far).</param>
	/// <param name="second">The combining character.</param>
	/// <returns>The composite code point, or 0 when the pair does not compose.</returns>
	public static int Compose(int first, int second)
	{
		if ((uint)first > 0x10FFFF || (uint)second > 0x10FFFF)
		{
			return 0;
		}

		int index = Array.BinarySearch(Pairs, ((long)first << 21) | (uint)second);
		return index >= 0 ? Composites[index] : 0;
	}

	/// <summary>
	/// Returns the canonical decomposition of <paramref name="codePoint"/> into two code points (the inverse of
	/// <see cref="Compose"/>), or false.
	/// </summary>
	/// <param name="codePoint">The composite.</param>
	/// <param name="first">The first code point (a starter, which may decompose further).</param>
	/// <param name="second">The second code point (a combining mark for the composites of letters).</param>
	/// <returns>True when the code point is a composite of the table.</returns>
	public static bool TryDecompose(int codePoint, out int first, out int second)
	{
		Dictionary<int, long> map = decompositions ??= BuildDecompositions();
		if (map.TryGetValue(codePoint, out long pair))
		{
			first = (int)(pair >> 21);
			second = (int)(pair & 0x1FFFFF);
			return true;
		}

		first = second = 0;
		return false;
	}

	/// <summary>
	/// Returns whether <paramref name="hasGlyph"/> holds for every part of the full canonical decomposition of
	/// <paramref name="codePoint"/> that the font would draw: the code point is split while the font lacks it.
	/// </summary>
	/// <param name="codePoint">The code point the font lacks.</param>
	/// <param name="hasGlyph">Whether the font has a glyph for a code point.</param>
	/// <returns>True when the font can draw the decomposition.</returns>
	public static bool CanDecompose(int codePoint, Func<int, bool> hasGlyph)
	{
		for (int depth = 0; depth < 4; depth++)
		{
			if (!TryDecompose(codePoint, out int first, out int second) || !hasGlyph(second))
			{
				return false;
			}

			if (hasGlyph(first))
			{
				return true;
			}

			codePoint = first;
		}

		return false;
	}

	private static Dictionary<int, long> BuildDecompositions()
	{
		var map = new Dictionary<int, long>(Pairs.Length);
		for (int i = 0; i < Pairs.Length; i++)
		{
			map[Composites[i]] = Pairs[i];
		}

		return map;
	}
}
