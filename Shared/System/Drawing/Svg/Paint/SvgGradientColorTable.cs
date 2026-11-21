// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Paint;

/// <summary>
/// Maps a gradient parameter t (0..1, spread already applied) to a premultiplied sRGB color.
/// </summary>
/// <remarks>
/// Colors interpolate exactly between the two neighbouring stops (no lookup table, no dithering), in sRGB or, for
/// color-interpolation: linearRGB, in linear light with a conversion back to sRGB. Color and alpha interpolate
/// separately (non-premultiplied), which is what the W3C SVG 1.1 reference images show (pservers-grad-05: a stop
/// with stop-opacity 0 still pulls the hue towards its color); the result is premultiplied afterwards.
/// Equal offsets give a hard edge: at the shared offset the later stop wins.
/// </remarks>
internal sealed class SvgGradientColorTable
{
	private const int ToSrgbTableSize = 4096;

	/// <summary>Linear light → sRGB encoding, sampled with linear interpolation (immutable, shared).</summary>
	private static readonly float[] ToSrgb = BuildToSrgb();

	private readonly float[] offsets;
	private readonly float[] colors;
	private readonly bool linearRgb;
	private readonly float opacity;

	/// <summary>Initializes a new instance of the <see cref="SvgGradientColorTable"/> class.</summary>
	/// <param name="offsets">Non-decreasing stop offsets in 0..1, at least one.</param>
	/// <param name="stopColors">The stop colors (straight alpha).</param>
	/// <param name="linearRgb">Whether to interpolate in linearRGB.</param>
	/// <param name="opacity">Opacity multiplied into every color.</param>
	public SvgGradientColorTable(float[] offsets, Color[] stopColors, bool linearRgb, float opacity)
	{
		this.offsets = offsets;
		this.linearRgb = linearRgb;
		this.opacity = Math.Min(1f, Math.Max(0f, opacity));
		this.colors = new float[stopColors.Length * 4];
		for (int i = 0; i < stopColors.Length; i++)
		{
			Color c = stopColors[i];
			float a = c.A / 255f;
			float r = c.R / 255f;
			float g = c.G / 255f;
			float b = c.B / 255f;
			if (linearRgb)
			{
				r = SrgbToLinear(r);
				g = SrgbToLinear(g);
				b = SrgbToLinear(b);
			}

			this.colors[i * 4] = r;
			this.colors[(i * 4) + 1] = g;
			this.colors[(i * 4) + 2] = b;
			this.colors[(i * 4) + 3] = a;
		}
	}

	/// <summary>Converts an sRGB-encoded component (0..1) to linear light.</summary>
	public static float SrgbToLinear(float v) => v <= 0.04045f ? v / 12.92f : (float)Math.Pow((v + 0.055) / 1.055, 2.4);

	/// <summary>Converts a linear-light component (0..1) to sRGB encoding.</summary>
	public static float LinearToSrgb(float v) => v <= 0.0031308f ? v * 12.92f : (float)((1.055 * Math.Pow(v, 1.0 / 2.4)) - 0.055);

	/// <summary>Writes the premultiplied sRGB color for <paramref name="t"/> into <paramref name="dst"/> at <paramref name="o"/>.</summary>
	public void Write(double t, float[] dst, int o)
	{
		float[] off = this.offsets;
		float[] col = this.colors;
		int n = off.Length;
		int c0;
		int c1;
		float f;
		if (t >= off[n - 1])
		{
			c0 = c1 = (n - 1) * 4;
			f = 0f;
		}
		else if (!(t >= off[0]))
		{
			// Also catches NaN.
			c0 = c1 = 0;
			f = 0f;
		}
		else
		{
			// Last index with off[i] <= t (so equal offsets give a hard edge), then off[i] <= t < off[i + 1].
			int lo = 0;
			int hi = n - 1;
			while (hi - lo > 1)
			{
				int mid = (lo + hi) >> 1;
				if (off[mid] <= t)
				{
					lo = mid;
				}
				else
				{
					hi = mid;
				}
			}

			float span = off[lo + 1] - off[lo];
			f = span > 0f ? (float)((t - off[lo]) / span) : 1f;
			c0 = lo * 4;
			c1 = (lo + 1) * 4;
		}

		float r = col[c0] + ((col[c1] - col[c0]) * f);
		float g = col[c0 + 1] + ((col[c1 + 1] - col[c0 + 1]) * f);
		float b = col[c0 + 2] + ((col[c1 + 2] - col[c0 + 2]) * f);
		float a = col[c0 + 3] + ((col[c1 + 3] - col[c0 + 3]) * f);
		if (this.linearRgb)
		{
			r = Encode(r);
			g = Encode(g);
			b = Encode(b);
		}

		float k = a * this.opacity;
		dst[o] = r * k;
		dst[o + 1] = g * k;
		dst[o + 2] = b * k;
		dst[o + 3] = k;
	}

	private static float Encode(float v)
	{
		if (!(v > 0f))
		{
			return 0f;
		}

		if (v >= 1f)
		{
			return 1f;
		}

		float x = v * (ToSrgbTableSize - 1);
		int i = (int)x;
		float frac = x - i;
		return ToSrgb[i] + ((ToSrgb[i + 1] - ToSrgb[i]) * frac);
	}

	private static float[] BuildToSrgb()
	{
		var table = new float[ToSrgbTableSize + 1];
		for (int i = 0; i <= ToSrgbTableSize; i++)
		{
			table[i] = LinearToSrgb(Math.Min(1f, i / (float)(ToSrgbTableSize - 1)));
		}

		return table;
	}
}
