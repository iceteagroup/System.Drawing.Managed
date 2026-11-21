// Copyright (c) Ice Tea Group LLC.

namespace System.Numerics;

/// <summary>The bit operations of .NET for .NET Framework, in plain C#.</summary>
internal static class BitOperations
{
	/// <summary>Returns whether <paramref name="value"/> is a power of two.</summary>
	/// <param name="value">The value.</param>
	/// <returns><see langword="true"/> for a power of two.</returns>
	public static bool IsPow2(int value) => (value & (value - 1)) == 0 && value > 0;

	/// <summary>Returns the number of leading zero bits.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The count, 32 for zero.</returns>
	public static int LeadingZeroCount(uint value) => value == 0 ? 32 : 31 - Log2(value);

	/// <summary>Returns the number of leading zero bits.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The count, 64 for zero.</returns>
	public static int LeadingZeroCount(ulong value) => value == 0 ? 64 : 63 - Log2(value);

	/// <summary>Returns the integer base 2 logarithm (0 for zero).</summary>
	/// <param name="value">The value.</param>
	/// <returns>The index of the highest set bit.</returns>
	public static int Log2(uint value)
	{
		int n = 0;
		if (value >= 1u << 16)
		{
			value >>= 16;
			n += 16;
		}

		if (value >= 1u << 8)
		{
			value >>= 8;
			n += 8;
		}

		if (value >= 1u << 4)
		{
			value >>= 4;
			n += 4;
		}

		if (value >= 1u << 2)
		{
			value >>= 2;
			n += 2;
		}

		return value >= 2 ? n + 1 : n;
	}

	/// <summary>Returns the integer base 2 logarithm (0 for zero).</summary>
	/// <param name="value">The value.</param>
	/// <returns>The index of the highest set bit.</returns>
	public static int Log2(ulong value) => (value >> 32) != 0 ? 32 + Log2((uint)(value >> 32)) : Log2((uint)value);

	/// <summary>Returns the number of set bits.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The count.</returns>
	public static int PopCount(uint value)
	{
		value -= (value >> 1) & 0x55555555u;
		value = (value & 0x33333333u) + ((value >> 2) & 0x33333333u);
		return (int)((((value + (value >> 4)) & 0x0F0F0F0Fu) * 0x01010101u) >> 24);
	}

	/// <summary>Returns the number of set bits.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The count.</returns>
	public static int PopCount(ulong value) => PopCount((uint)value) + PopCount((uint)(value >> 32));

	/// <summary>Rounds up to the next power of two (0 for zero and above 2^31).</summary>
	/// <param name="value">The value.</param>
	/// <returns>The power of two.</returns>
	public static uint RoundUpToPowerOf2(uint value)
	{
		value--;
		value |= value >> 1;
		value |= value >> 2;
		value |= value >> 4;
		value |= value >> 8;
		value |= value >> 16;
		return value + 1;
	}

	/// <summary>Returns the number of trailing zero bits.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The count, 32 for zero.</returns>
	public static int TrailingZeroCount(uint value) => value == 0 ? 32 : Log2(value & (uint)-(int)value);

	/// <summary>Returns the number of trailing zero bits.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The count, 32 for zero.</returns>
	public static int TrailingZeroCount(int value) => TrailingZeroCount((uint)value);

	/// <summary>Returns the number of trailing zero bits.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The count, 64 for zero.</returns>
	public static int TrailingZeroCount(ulong value) => value == 0 ? 64 : Log2(value & (ulong)-(long)value);

	/// <summary>Returns the number of trailing zero bits.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The count, 64 for zero.</returns>
	public static int TrailingZeroCount(long value) => TrailingZeroCount((ulong)value);
}
