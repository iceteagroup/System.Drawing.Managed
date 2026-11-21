// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;

namespace System;

/// <summary>
/// The single-precision math of .NET for .NET Framework, through <see cref="Math"/>.
/// </summary>
/// <remarks>
/// Abs, Ceiling, CopySign, Floor, Max, Min, Round, Sign and Sqrt give the bits .NET gives (each is exact, or rounds
/// once, in double precision). The trigonometric functions round the double result to single precision, which can
/// differ from the single-precision C runtime functions of .NET in the last bit.
/// </remarks>
internal static class MathF
{
	/// <summary>The ratio of the circumference of a circle to its diameter.</summary>
	public const float PI = 3.14159265f;

	/// <summary>Returns the absolute value.</summary>
	/// <param name="x">The value.</param>
	/// <returns>The absolute value.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static float Abs(float x) => Math.Abs(x);

	/// <summary>Returns the angle whose tangent is <paramref name="x"/>.</summary>
	/// <param name="x">The tangent.</param>
	/// <returns>The angle, in radians.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static float Atan(float x) => (float)Math.Atan(x);

	/// <summary>Returns the angle whose tangent is the quotient of the two numbers.</summary>
	/// <param name="y">The y coordinate.</param>
	/// <param name="x">The x coordinate.</param>
	/// <returns>The angle, in radians.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static float Atan2(float y, float x) => (float)Math.Atan2(y, x);

	/// <summary>Returns the smallest integral value not less than <paramref name="x"/>.</summary>
	/// <param name="x">The value.</param>
	/// <returns>The ceiling.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static float Ceiling(float x) => (float)Math.Ceiling(x);

	/// <summary>Returns a value with the magnitude of <paramref name="x"/> and the sign of <paramref name="y"/>.</summary>
	/// <param name="x">The magnitude.</param>
	/// <param name="y">The sign.</param>
	/// <returns>The value.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static float CopySign(float x, float y)
	{
		int bits = (Unsafe.As<float, int>(ref x) & int.MaxValue) | (Unsafe.As<float, int>(ref y) & int.MinValue);
		return Unsafe.As<int, float>(ref bits);
	}

	/// <summary>Returns the cosine.</summary>
	/// <param name="x">The angle, in radians.</param>
	/// <returns>The cosine.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static float Cos(float x) => (float)Math.Cos(x);

	/// <summary>Returns the largest integral value not greater than <paramref name="x"/>.</summary>
	/// <param name="x">The value.</param>
	/// <returns>The floor.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static float Floor(float x) => (float)Math.Floor(x);

	/// <summary>Returns the larger of two values (NaN when either is NaN; +0 is larger than -0), as on .NET.</summary>
	/// <param name="x">The first value.</param>
	/// <param name="y">The second value.</param>
	/// <returns>The larger value.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static float Max(float x, float y)
	{
		if (x != y)
		{
			return float.IsNaN(x) ? x : (y < x ? x : y);
		}

		return Unsafe.As<float, int>(ref y) < 0 ? x : y;
	}

	/// <summary>Returns the smaller of two values (NaN when either is NaN; -0 is smaller than +0), as on .NET.</summary>
	/// <param name="x">The first value.</param>
	/// <param name="y">The second value.</param>
	/// <returns>The smaller value.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static float Min(float x, float y)
	{
		if (x != y)
		{
			return float.IsNaN(x) ? x : (x < y ? x : y);
		}

		return Unsafe.As<float, int>(ref x) < 0 ? x : y;
	}

	/// <summary>Rounds to the nearest integral value, ties to even.</summary>
	/// <param name="x">The value.</param>
	/// <returns>The rounded value.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static float Round(float x) => (float)Math.Round(x);

	/// <summary>Rounds to the nearest integral value with the given rounding of midpoints.</summary>
	/// <param name="x">The value.</param>
	/// <param name="mode">The rounding of midpoints.</param>
	/// <returns>The rounded value.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static float Round(float x, MidpointRounding mode) => (float)Math.Round(x, mode);

	/// <summary>Returns the sign: -1, 0 or 1.</summary>
	/// <param name="x">The value.</param>
	/// <returns>The sign.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static int Sign(float x) => Math.Sign(x);

	/// <summary>Returns the sine.</summary>
	/// <param name="x">The angle, in radians.</param>
	/// <returns>The sine.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static float Sin(float x) => (float)Math.Sin(x);

	/// <summary>Returns the square root.</summary>
	/// <param name="x">The value.</param>
	/// <returns>The square root.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static float Sqrt(float x) => (float)Math.Sqrt(x);
}
