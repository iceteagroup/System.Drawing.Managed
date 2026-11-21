// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Pixels;

/// <summary>
/// Scalar conversions and roundings that the hot loops use in place of the plain casts and <see cref="MathF"/> calls
/// that Mono (.NET for Android and iOS) compiles poorly. Each gives the same result as the expression it replaces.
/// </summary>
/// <remarks>
/// On x64 the Mono JIT converts a float or double to <see cref="uint"/> through a call into the runtime (there is no
/// such instruction), and neither Mono compiler inlines <see cref="MathF.Round(float)"/>; the conversion to
/// <see cref="int"/> and plain additions are single instructions everywhere.
/// </remarks>
internal static class ScalarMath
{
	/// <summary>Returns <c>(uint)value</c>, converting through <see cref="int"/> when the value is in its range.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint ToUInt32(double value) => value >= 0 && value < 2147483648.0 ? (uint)(int)value : (uint)value;

	/// <summary>Returns <c>(uint)value</c>, converting through <see cref="int"/> when the value is in its range.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint ToUInt32(float value) => value >= 0 && value < 2147483648f ? (uint)(int)value : (uint)value;

	/// <summary>
	/// Returns <see cref="MathF.Round(float)"/> (to nearest, ties to even) for values whose magnitude is below 2^22; for
	/// larger magnitudes the result may differ by one, with the same sign and a magnitude still above 2^21, so the
	/// value clamped to a pixel range is the same.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static float RoundToEven(float value)
	{
		if (!SimdMath.IsMono)
		{
			return MathF.Round(value);
		}

		// Adding 1.5 × 2^23 leaves no fraction bits: the rounding of the addition (to even) is the rounding wanted.
		// The casts make the sum single precision even where the arithmetic is evaluated wider.
		const float Magic = 12582912f;
		return (float)((float)(value + Magic) - Magic);
	}
}
