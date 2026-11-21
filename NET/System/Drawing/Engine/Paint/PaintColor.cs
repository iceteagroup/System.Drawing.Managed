// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Paint;

/// <summary>
/// Colour helpers for the brushes. Brush colours are given as straight (non-premultiplied) ARGB
/// <c>0xAARRGGBB</c>; paint sources produce premultiplied ARGB.
/// </summary>
internal static class PaintColor
{
	/// <summary>The exponent of the gamma curve used by gamma-corrected gradients.</summary>
	/// <remarks>GDI+ parity: unverified (GDI+ GammaCorrection is documented without its curve; 2.2 assumed, check against sRGB).</remarks>
	public const double Gamma = 2.2;

	private const int FromLinearSize = 4096;

	private static readonly float[] ToLinearTable = CreateToLinear();
	private static readonly float[] FromLinearTable = CreateFromLinear();

	/// <summary>Multiplies two 0-255 values and divides by 255 with exact rounding.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint Mul255(uint c, uint a)
	{
		uint x = (c * a) + 128;
		return (x + (x >> 8)) >> 8;
	}

	/// <summary>Converts straight ARGB to premultiplied ARGB.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint Premultiply(uint argb)
	{
		uint a = argb >> 24;
		if (a == 255)
		{
			return argb;
		}

		if (a == 0)
		{
			return 0;
		}

		return (a << 24) | (Mul255((argb >> 16) & 0xFF, a) << 16) | (Mul255((argb >> 8) & 0xFF, a) << 8) | Mul255(argb & 0xFF, a);
	}

	/// <summary>Converts premultiplied ARGB back to straight ARGB (rounded).</summary>
	public static uint Unpremultiply(uint pargb)
	{
		uint a = pargb >> 24;
		if (a == 255 || a == 0)
		{
			return a == 0 ? 0 : pargb;
		}

		uint Div(uint c) => Math.Min(255u, ((c * 255) + (a / 2)) / a);
		return (a << 24) | (Div((pargb >> 16) & 0xFF) << 16) | (Div((pargb >> 8) & 0xFF) << 8) | Div(pargb & 0xFF);
	}

	/// <summary>
	/// Packs straight channels given as 0-255 floats (clamped, rounded) into premultiplied ARGB: the alpha is rounded
	/// first and the colour channels are premultiplied by the rounded alpha, as for a straight colour.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint PackPremultiplied(float a, float r, float g, float b)
	{
		uint ia = ToByte(a);
		uint ir = ToByte(r);
		uint ig = ToByte(g);
		uint ib = ToByte(b);
		if (ia == 255)
		{
			return 0xFF000000u | (ir << 16) | (ig << 8) | ib;
		}

		return (ia << 24) | (Mul255(ir, ia) << 16) | (Mul255(ig, ia) << 8) | Mul255(ib, ia);
	}

	/// <summary>Rounds and clamps a 0-255 float to a byte value (NaN gives 0).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint ToByte(float v)
	{
		if (!(v > 0))
		{
			return 0;
		}

		return v >= 255 ? 255u : (uint)(int)(v + 0.5f);
	}

	/// <summary>Converts a gamma encoded 0-255 channel to linear light on a 0-255 scale.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static float ToLinear(uint channel) => ToLinearTable[channel];

	/// <summary>Converts a linear 0-255 channel back to a gamma encoded 0-255 float.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static float FromLinear(float linear)
	{
		if (!(linear > 0))
		{
			return 0;
		}

		if (linear >= 255)
		{
			return 255;
		}

		if (linear < 2)
		{
			// The curve is too steep near black for the interpolated table.
			return (float)FromLinearExact(linear);
		}

		// Table lookup with linear interpolation: well within half a level of the exact curve elsewhere.
		float p = linear * ((FromLinearSize - 1) / 255f);
		int i = (int)p;
		float f = p - i;
		return i >= FromLinearSize - 1 ? FromLinearTable[FromLinearSize - 1] : FromLinearTable[i] + ((FromLinearTable[i + 1] - FromLinearTable[i]) * f);
	}

	/// <summary>Converts a linear 0-255 channel back to a gamma encoded 0-255 value, exactly.</summary>
	public static double FromLinearExact(double linear)
		=> linear <= 0 ? 0 : linear >= 255 ? 255 : 255 * Math.Pow(linear / 255, 1 / Gamma);

	private static float[] CreateToLinear()
	{
		float[] table = new float[256];
		for (int i = 0; i < 256; i++)
		{
			table[i] = (float)(255 * Math.Pow(i / 255.0, Gamma));
		}

		return table;
	}

	private static float[] CreateFromLinear()
	{
		float[] table = new float[FromLinearSize];
		for (int i = 0; i < FromLinearSize; i++)
		{
			table[i] = (float)FromLinearExact(i * 255.0 / (FromLinearSize - 1));
		}

		return table;
	}
}
