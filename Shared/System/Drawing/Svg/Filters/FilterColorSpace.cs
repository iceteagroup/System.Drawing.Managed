// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;

namespace System.Drawing.Svg.Filters;

/// <summary>
/// Conversions between sRGB and linearRGB for filter buffers (color-interpolation-filters).
/// </summary>
/// <remarks>
/// The transfer functions are the exact sRGB ones (IEC 61966-2-1). For speed they are tabulated with
/// <see cref="LutSize"/> segments and evaluated with linear interpolation; the error is below 2e-5 everywhere.
/// The tables are computed once and never written afterwards, so they are safe to share between threads.
/// </remarks>
internal static class FilterColorSpace
{
	/// <summary>The number of table segments over 0..1.</summary>
	public const int LutSize = 4096;

	private static readonly float[] ToLinearTable = BuildTable(toLinear: true);
	private static readonly float[] ToSrgbTable = BuildTable(toLinear: false);

	/// <summary>The exact sRGB to linear transfer function.</summary>
	public static double SrgbToLinearExact(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);

	/// <summary>The exact linear to sRGB transfer function.</summary>
	public static double LinearToSrgbExact(double c) => c <= 0.0031308 ? c * 12.92 : (1.055 * Math.Pow(c, 1.0 / 2.4)) - 0.055;

	/// <summary>Converts a straight (non-premultiplied) channel value from sRGB to linear (table based).</summary>
	public static float ToLinear(float c) => Lookup(ToLinearTable, c);

	/// <summary>Converts a straight (non-premultiplied) channel value from linear to sRGB (table based).</summary>
	public static float ToSrgb(float c) => Lookup(ToSrgbTable, c);

	/// <summary>Converts a straight color to the given space and returns premultiplied R, G, B, A.</summary>
	public static (float R, float G, float B, float A) Premultiplied(Color color, float opacity, bool linear)
	{
		float a = Clamp01(color.A / 255f * opacity);
		float r = color.R / 255f;
		float g = color.G / 255f;
		float b = color.B / 255f;
		if (linear)
		{
			r = ToLinear(r);
			g = ToLinear(g);
			b = ToLinear(b);
		}

		return (r * a, g * a, b * a, a);
	}

	/// <summary>
	/// Converts the premultiplied pixels of <paramref name="src"/> inside <paramref name="rect"/> into
	/// <paramref name="dst"/> (same size), from sRGB to linear or back. Pixels outside the rectangle are not written.
	/// </summary>
	public static void Convert(SvgPixelBuffer src, SvgPixelBuffer dst, Rectangle rect, bool toLinear)
	{
		float[] table = toLinear ? ToLinearTable : ToSrgbTable;
		float[] s = src.Data;
		float[] d = dst.Data;
		int width = src.Width;
		ParallelRows.For(rect.Top, rect.Bottom, rect.Width, y =>
		{
			int o = ((y * width) + rect.Left) * 4;
			int end = o + (rect.Width * 4);
			for (; o < end; o += 4)
			{
				float a = s[o + 3];
				if (a <= 0f)
				{
					d[o] = d[o + 1] = d[o + 2] = d[o + 3] = 0f;
					continue;
				}

				if (a > 1f)
				{
					a = 1f;
				}

				float inv = 1f / a;
				d[o] = Lookup(table, s[o] * inv) * a;
				d[o + 1] = Lookup(table, s[o + 1] * inv) * a;
				d[o + 2] = Lookup(table, s[o + 2] * inv) * a;
				d[o + 3] = a;
			}
		});
	}

	private static float Lookup(float[] table, float c)
	{
		if (!(c > 0f))
		{
			return 0f;
		}

		if (c >= 1f)
		{
			return 1f;
		}

		float f = c * LutSize;
		int i = (int)f;
		float t = f - i;
		return table[i] + ((table[i + 1] - table[i]) * t);
	}

	private static float[] BuildTable(bool toLinear)
	{
		var table = new float[LutSize + 2];
		for (int i = 0; i <= LutSize; i++)
		{
			double c = (double)i / LutSize;
			table[i] = (float)(toLinear ? SrgbToLinearExact(c) : LinearToSrgbExact(c));
		}

		table[LutSize + 1] = table[LutSize];
		return table;
	}

	private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
}
