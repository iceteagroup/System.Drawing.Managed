// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Text;

/// <summary>Single-precision math helpers available on every target (MathF is not public on .NET Framework).</summary>
internal static class SvgTextMath
{
	public const float PI = (float)Math.PI;

	public static float Min(float a, float b) => a < b ? a : b;

	public static float Max(float a, float b) => a > b ? a : b;

	public static float Abs(float a) => a < 0 ? -a : a;

	public static float Sqrt(float a) => (float)Math.Sqrt(a);

	public static float Ceiling(float a) => (float)Math.Ceiling(a);

	public static float Atan2(float y, float x) => (float)Math.Atan2(y, x);
}
