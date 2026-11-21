// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Raster;

/// <summary>
/// Gamma-corrected blending (GDI+ <c>CompositingQuality.GammaCorrected</c>/<c>HighQuality</c>): colours are converted
/// from sRGB to linear light, blended with the alpha and coverage weights, and converted back. Alpha stays linear.
/// </summary>
/// <remarks>GDI+ parity: unverified (GDI+'s transfer curve, believed to be a 2.2-ish gamma; we use sRGB).</remarks>
internal static class GammaMath
{
	private const int EncodeSize = 16384;
	private static readonly float[] ToLinear = CreateToLinear();
	private static readonly byte[] FromLinear = CreateFromLinear();

	/// <summary>Blends premultiplied <paramref name="source"/> into premultiplied <paramref name="destination"/> with
	/// coverage <paramref name="coverage"/> (0..255): source over, or (<paramref name="copy"/>) the destination
	/// lerped towards the source.</summary>
	public static uint Blend(uint destination, uint source, uint coverage, bool copy)
	{
		if (coverage == 0)
		{
			return destination;
		}

		float k = (int)coverage / 255f;
		float sa = (int)(source >> 24) / 255f;
		float da = (int)(destination >> 24) / 255f;
		float ws = sa * k;
		float wd = copy ? da * (1 - k) : da * (1 - ws);
		if (!copy && ws == 0)
		{
			return destination;
		}

		float outA = ws + wd;
		if (outA <= 0)
		{
			return 0;
		}

		uint s = PixelMath.Unpremultiply(source);
		uint d = PixelMath.Unpremultiply(destination);
		float inv = 1 / outA;
		uint r = Encode(((ToLinear[(s >> 16) & 0xFF] * ws) + (ToLinear[(d >> 16) & 0xFF] * wd)) * inv);
		uint g = Encode(((ToLinear[(s >> 8) & 0xFF] * ws) + (ToLinear[(d >> 8) & 0xFF] * wd)) * inv);
		uint b = Encode(((ToLinear[s & 0xFF] * ws) + (ToLinear[d & 0xFF] * wd)) * inv);
		uint a = (uint)MathCompat.Clamp((int)((outA * 255) + 0.5f), 0, 255);
		return PixelMath.Premultiply((a << 24) | (r << 16) | (g << 8) | b);
	}

	/// <summary>Converts an sRGB-encoded channel value to linear light (0..1).</summary>
	public static float Linear(byte value) => ToLinear[value];

	/// <summary>Converts a linear-light value (0..1) to an sRGB-encoded channel value.</summary>
	public static uint Encode(float linear)
	{
		int index = (int)((linear * (EncodeSize - 1)) + 0.5f);
		return FromLinear[MathCompat.Clamp(index, 0, EncodeSize - 1)];
	}

	private static float[] CreateToLinear()
	{
		var table = new float[256];
		for (int i = 0; i < 256; i++)
		{
			double c = i / 255.0;
			table[i] = (float)(c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4));
		}

		return table;
	}

	private static byte[] CreateFromLinear()
	{
		var table = new byte[EncodeSize];
		for (int i = 0; i < EncodeSize; i++)
		{
			double l = i / (double)(EncodeSize - 1);
			double c = l <= 0.0031308 ? l * 12.92 : (1.055 * Math.Pow(l, 1 / 2.4)) - 0.055;
			table[i] = (byte)MathCompat.Clamp((int)Math.Round(c * 255), 0, 255);
		}

		return table;
	}
}
