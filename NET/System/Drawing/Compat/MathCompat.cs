// Copyright (c) Ice Tea Group LLC.

#if !NET
using System.Diagnostics.CodeAnalysis;
#endif
using System.Runtime.CompilerServices;

namespace System.Drawing;

/// <summary>
/// The math members of .NET that .NET Framework lacks (<c>Math.Clamp</c>, <c>float.IsFinite</c>, ...), with the same
/// results: on .NET they are the BCL members.
/// </summary>
internal static class MathCompat
{
	/// <summary>Returns whether <paramref name="f"/> is finite (not NaN and not infinite).</summary>
	/// <param name="f">The value.</param>
	/// <returns><see langword="true"/> when the value is finite.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static bool IsFinite(float f)
#if NET
		=> float.IsFinite(f);
#else
		=> (SingleToInt32Bits(f) & 0x7FFFFFFF) < 0x7F800000;
#endif

	/// <summary>Returns whether <paramref name="d"/> is finite (not NaN and not infinite).</summary>
	/// <param name="d">The value.</param>
	/// <returns><see langword="true"/> when the value is finite.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static bool IsFinite(double d)
#if NET
		=> double.IsFinite(d);
#else
		=> (BitConverter.DoubleToInt64Bits(d) & 0x7FFFFFFFFFFFFFFF) < 0x7FF0000000000000;
#endif

	/// <summary>Returns the bits of a single-precision value.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The bits.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static int SingleToInt32Bits(float value)
#if NET
		=> BitConverter.SingleToInt32Bits(value);
#else
		=> Unsafe.As<float, int>(ref value);
#endif

	/// <summary>Returns the single-precision value of the given bits.</summary>
	/// <param name="value">The bits.</param>
	/// <returns>The value.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static float Int32BitsToSingle(int value)
#if NET
		=> BitConverter.Int32BitsToSingle(value);
#else
		=> Unsafe.As<int, float>(ref value);
#endif

	/// <summary>Returns a value with the magnitude of <paramref name="x"/> and the sign of <paramref name="y"/>.</summary>
	/// <param name="x">The magnitude.</param>
	/// <param name="y">The sign.</param>
	/// <returns>The value.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static double CopySign(double x, double y)
#if NET
		=> Math.CopySign(x, y);
#else
		=> BitConverter.Int64BitsToDouble((BitConverter.DoubleToInt64Bits(x) & long.MaxValue) | (BitConverter.DoubleToInt64Bits(y) & long.MinValue));
#endif

	/// <summary>Returns the base 2 logarithm of <paramref name="x"/>.</summary>
	/// <param name="x">The value.</param>
	/// <returns>The logarithm.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static double Log2(double x)
#if NET
		=> Math.Log2(x);
#else
		=> Math.Log(x, 2);
#endif

	/// <summary>Returns the next smaller value of <paramref name="x"/>.</summary>
	/// <param name="x">The value.</param>
	/// <returns>The next value toward negative infinity.</returns>
	public static double BitDecrement(double x)
	{
#if NET
		return Math.BitDecrement(x);
#else
		long bits = BitConverter.DoubleToInt64Bits(x);
		if (((bits >> 32) & 0x7FF00000) >= 0x7FF00000)
		{
			// NaN returns NaN, -Infinity returns -Infinity, +Infinity returns double.MaxValue.
			return bits == 0x7FF0000000000000 ? double.MaxValue : x;
		}

		if (bits == 0x0000000000000000)
		{
			// +0.0 returns -double.Epsilon.
			return -double.Epsilon;
		}

		// Negative values grow in magnitude, positive ones shrink.
		bits += bits < 0 ? +1 : -1;
		return BitConverter.Int64BitsToDouble(bits);
#endif
	}

	/// <summary>Returns <paramref name="value"/> clamped to the inclusive range of <paramref name="min"/> and <paramref name="max"/>.</summary>
	/// <param name="value">The value.</param>
	/// <param name="min">The lower bound.</param>
	/// <param name="max">The upper bound.</param>
	/// <returns>The clamped value.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static byte Clamp(byte value, byte min, byte max)
	{
#if NET
		return Math.Clamp(value, min, max);
#else
		if (min > max)
		{
			ThrowMinMax(min, max);
		}

		return value < min ? min : value > max ? max : value;
#endif
	}

	/// <summary>Returns <paramref name="value"/> clamped to the inclusive range of <paramref name="min"/> and <paramref name="max"/>.</summary>
	/// <param name="value">The value.</param>
	/// <param name="min">The lower bound.</param>
	/// <param name="max">The upper bound.</param>
	/// <returns>The clamped value.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static sbyte Clamp(sbyte value, sbyte min, sbyte max)
	{
#if NET
		return Math.Clamp(value, min, max);
#else
		if (min > max)
		{
			ThrowMinMax(min, max);
		}

		return value < min ? min : value > max ? max : value;
#endif
	}

	/// <summary>Returns <paramref name="value"/> clamped to the inclusive range of <paramref name="min"/> and <paramref name="max"/>.</summary>
	/// <param name="value">The value.</param>
	/// <param name="min">The lower bound.</param>
	/// <param name="max">The upper bound.</param>
	/// <returns>The clamped value.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static short Clamp(short value, short min, short max)
	{
#if NET
		return Math.Clamp(value, min, max);
#else
		if (min > max)
		{
			ThrowMinMax(min, max);
		}

		return value < min ? min : value > max ? max : value;
#endif
	}

	/// <summary>Returns <paramref name="value"/> clamped to the inclusive range of <paramref name="min"/> and <paramref name="max"/>.</summary>
	/// <param name="value">The value.</param>
	/// <param name="min">The lower bound.</param>
	/// <param name="max">The upper bound.</param>
	/// <returns>The clamped value.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static ushort Clamp(ushort value, ushort min, ushort max)
	{
#if NET
		return Math.Clamp(value, min, max);
#else
		if (min > max)
		{
			ThrowMinMax(min, max);
		}

		return value < min ? min : value > max ? max : value;
#endif
	}

	/// <summary>Returns <paramref name="value"/> clamped to the inclusive range of <paramref name="min"/> and <paramref name="max"/>.</summary>
	/// <param name="value">The value.</param>
	/// <param name="min">The lower bound.</param>
	/// <param name="max">The upper bound.</param>
	/// <returns>The clamped value.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static int Clamp(int value, int min, int max)
	{
#if NET
		return Math.Clamp(value, min, max);
#else
		if (min > max)
		{
			ThrowMinMax(min, max);
		}

		return value < min ? min : value > max ? max : value;
#endif
	}

	/// <summary>Returns <paramref name="value"/> clamped to the inclusive range of <paramref name="min"/> and <paramref name="max"/>.</summary>
	/// <param name="value">The value.</param>
	/// <param name="min">The lower bound.</param>
	/// <param name="max">The upper bound.</param>
	/// <returns>The clamped value.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint Clamp(uint value, uint min, uint max)
	{
#if NET
		return Math.Clamp(value, min, max);
#else
		if (min > max)
		{
			ThrowMinMax(min, max);
		}

		return value < min ? min : value > max ? max : value;
#endif
	}

	/// <summary>Returns <paramref name="value"/> clamped to the inclusive range of <paramref name="min"/> and <paramref name="max"/>.</summary>
	/// <param name="value">The value.</param>
	/// <param name="min">The lower bound.</param>
	/// <param name="max">The upper bound.</param>
	/// <returns>The clamped value.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static long Clamp(long value, long min, long max)
	{
#if NET
		return Math.Clamp(value, min, max);
#else
		if (min > max)
		{
			ThrowMinMax(min, max);
		}

		return value < min ? min : value > max ? max : value;
#endif
	}

	/// <summary>Returns <paramref name="value"/> clamped to the inclusive range of <paramref name="min"/> and <paramref name="max"/>.</summary>
	/// <param name="value">The value.</param>
	/// <param name="min">The lower bound.</param>
	/// <param name="max">The upper bound.</param>
	/// <returns>The clamped value.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static ulong Clamp(ulong value, ulong min, ulong max)
	{
#if NET
		return Math.Clamp(value, min, max);
#else
		if (min > max)
		{
			ThrowMinMax(min, max);
		}

		return value < min ? min : value > max ? max : value;
#endif
	}

	/// <summary>Returns <paramref name="value"/> clamped to the inclusive range of <paramref name="min"/> and <paramref name="max"/>.</summary>
	/// <param name="value">The value.</param>
	/// <param name="min">The lower bound.</param>
	/// <param name="max">The upper bound.</param>
	/// <returns>The clamped value.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static float Clamp(float value, float min, float max)
	{
#if NET
		return Math.Clamp(value, min, max);
#else
		if (min > max)
		{
			ThrowMinMax(min, max);
		}

		if (value < min)
		{
			return min;
		}

		return value > max ? max : value;
#endif
	}

	/// <summary>Returns <paramref name="value"/> clamped to the inclusive range of <paramref name="min"/> and <paramref name="max"/>.</summary>
	/// <param name="value">The value.</param>
	/// <param name="min">The lower bound.</param>
	/// <param name="max">The upper bound.</param>
	/// <returns>The clamped value.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static double Clamp(double value, double min, double max)
	{
#if NET
		return Math.Clamp(value, min, max);
#else
		if (min > max)
		{
			ThrowMinMax(min, max);
		}

		if (value < min)
		{
			return min;
		}

		return value > max ? max : value;
#endif
	}

#if !NET
	[DoesNotReturn]
	private static void ThrowMinMax(object min, object max) => throw new ArgumentException($"'{min}' cannot be greater than {max}.");
#endif
}
