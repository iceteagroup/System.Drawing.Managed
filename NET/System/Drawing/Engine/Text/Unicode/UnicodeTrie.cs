// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Text.Unicode;

/// <summary>Lookup in the generated three-stage tries (<see cref="UnicodeTables"/>).</summary>
/// <remarks>
/// A trie maps a code point to a byte: stage 1 is indexed by <c>cp &gt;&gt; (shift1 + shift2)</c> and gives a stage 2
/// block, stage 2 is indexed by the next <c>shift1</c> bits and gives a leaf block, and the leaf block is indexed by
/// the low <c>shift2</c> bits. Index entries are little-endian UInt16. The generator verifies every code point.
/// </remarks>
internal static class UnicodeTrie
{
	/// <summary>The largest code point.</summary>
	public const int MaxCodePoint = 0x10FFFF;

	/// <summary>Looks up a code point; values outside 0..10FFFF are looked up as U+FFFF (a noncharacter).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static byte Get(ReadOnlySpan<byte> index1, ReadOnlySpan<byte> index2, ReadOnlySpan<byte> leaves, int codePoint, int shift1, int shift2)
	{
		if ((uint)codePoint > MaxCodePoint)
		{
			codePoint = 0xFFFF;
		}

		int i1 = ReadUInt16(index1, codePoint >> (shift1 + shift2));
		int i2 = ReadUInt16(index2, (i1 << shift1) + ((codePoint >> shift2) & ((1 << shift1) - 1)));
		return leaves[(i2 << shift2) + (codePoint & ((1 << shift2) - 1))];
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int ReadUInt16(ReadOnlySpan<byte> data, int index)
	{
		int offset = index * 2;
		if ((uint)(offset + 1) >= (uint)data.Length)
		{
			ThrowCorrupt();
		}

		ref byte b = ref Unsafe.Add(ref MemoryMarshal.GetReference(data), offset);
		return b | (Unsafe.Add(ref b, 1) << 8);
	}

	private static void ThrowCorrupt() => throw new InvalidOperationException("Corrupt Unicode table.");
}
