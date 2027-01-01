// Copyright (c) Ice Tea Group LLC.

#if NET
using System.Runtime.Intrinsics;

#endif
namespace System.Drawing.Engine.Paint;

/// <summary>
/// The colour of a gradient as a function of the relative position t in [0, 1]: piecewise linear colour stops.
/// </summary>
/// <remarks>
/// <para>
/// Colours are interpolated premultiplied, as GDI+ does (goldens: brushes/linear-alpha-colors, where a gradient from
/// transparent red to opaque blue shows no red at all): halfway between transparent red and opaque blue is
/// (0, 0, 127) premultiplied with alpha 127.
/// </para>
/// <para>
/// With gamma correction the colour channels are interpolated in linear light (gamma <see cref="PaintColor.Gamma"/>)
/// and alpha linearly.
/// </para>
/// <para>
/// A <see cref="GradientBlend"/> with colours c1 and c2 becomes stops at the blend positions with the colours
/// <c>c1 + (c2 - c1) * factor</c>: the factor is linear between positions, so the result is the same as interpolating
/// the factor first. Factors outside [0, 1] extrapolate and the channels are clamped at the end.
/// </para>
/// </remarks>
internal sealed class GradientRamp
{
	private readonly float[] positions;
	private readonly float[] channels; // a, r, g, b per stop, in interpolation space
	private readonly bool gamma;

	private GradientRamp(float[] positions, float[] channels, bool gamma)
	{
		this.positions = positions;
		this.channels = channels;
		this.gamma = gamma;
		bool opaque = true;
		for (int i = 0; i < channels.Length; i += 4)
		{
			opaque &= channels[i] >= 254.5f;
		}

		this.IsOpaque = opaque;
	}

	/// <summary>Gets a value indicating whether every colour of the ramp is opaque.</summary>
	public bool IsOpaque { get; }

	/// <summary>Creates the ramp of two colours and an optional blend (the default blend is linear: 0 to 1).</summary>
	public static GradientRamp FromColors(uint color1, uint color2, GradientBlend? blend, bool gamma)
	{
		float[] factors = blend?.Factors ?? [0f, 1f];
		float[] positions = blend?.Positions ?? [0f, 1f];
		Span<float> c1 = stackalloc float[4];
		Span<float> c2 = stackalloc float[4];
		ToChannels(color1, gamma, c1);
		ToChannels(color2, gamma, c2);
		float[] channels = new float[factors.Length * 4];
		for (int i = 0; i < factors.Length; i++)
		{
			for (int c = 0; c < 4; c++)
			{
				channels[(i * 4) + c] = c1[c] + ((c2[c] - c1[c]) * factors[i]);
			}
		}

		return new GradientRamp((float[])positions.Clone(), channels, gamma);
	}

	/// <summary>Creates the ramp of interpolation colours.</summary>
	public static GradientRamp FromColorBlend(GradientColorBlend colorBlend, bool gamma)
	{
		float[] channels = new float[colorBlend.Colors.Length * 4];
		for (int i = 0; i < colorBlend.Colors.Length; i++)
		{
			ToChannels(colorBlend.Colors[i], gamma, channels.AsSpan(i * 4, 4));
		}

		return new GradientRamp((float[])colorBlend.Positions.Clone(), channels, gamma);
	}

	/// <summary>Writes premultiplied channels (a, r, g, b; 0-255) in interpolation space.</summary>
	public static void ToChannels(uint argb, bool gamma, Span<float> channels)
	{
		float a = argb >> 24;
		uint r = (argb >> 16) & 0xFF;
		uint g = (argb >> 8) & 0xFF;
		uint b = argb & 0xFF;
		float k = a / 255f;
		channels[0] = a;
		channels[1] = (gamma ? PaintColor.ToLinear(r) : r) * k;
		channels[2] = (gamma ? PaintColor.ToLinear(g) : g) * k;
		channels[3] = (gamma ? PaintColor.ToLinear(b) : b) * k;
	}

	/// <summary>Packs premultiplied channels in interpolation space into a premultiplied colour.</summary>
	public static uint Pack(float a, float r, float g, float b, bool gamma)
	{
		if (!(a > 0.5f))
		{
			return 0;
		}

		float k = 255f / a;
		r *= k;
		g *= k;
		b *= k;
		return gamma
			? PaintColor.PackPremultiplied(a, PaintColor.FromLinear(r), PaintColor.FromLinear(g), PaintColor.FromLinear(b))
			: PaintColor.PackPremultiplied(a, r, g, b);
	}

	/// <summary>Evaluates the premultiplied colour at <paramref name="t"/> (clamped to [0, 1]).</summary>
	public uint Evaluate(float t)
	{
		Span<uint> one = stackalloc uint[1];
		this.Fill(one, t, 0);
		return one[0];
	}

	/// <summary>
	/// Fills <paramref name="lut"/> with the premultiplied colours at <c>t0 + i * dt</c> (<paramref name="dt"/> >= 0).
	/// </summary>
	public void Fill(Span<uint> lut, float t0, float dt)
	{
		float[] p = this.positions;
		float[] ch = this.channels;
		int seg = 1;
		for (int i = 0; i < lut.Length; i++)
		{
			float t = t0 + (i * dt);
			t = t < 0 ? 0 : t > 1 ? 1 : t;
			while (seg < p.Length - 1 && t > p[seg])
			{
				seg++;
			}

#if NET
			if (Vector128.IsHardwareAccelerated && !this.gamma && i + 4 <= lut.Length)
			{
				i = this.FillOpaqueRun(lut, i, seg, t0, dt);
				if (i >= lut.Length)
				{
					return;
				}

				t = t0 + (i * dt);
				t = t < 0 ? 0 : t > 1 ? 1 : t;
				while (seg < p.Length - 1 && t > p[seg])
				{
					seg++;
				}
			}

#endif
			// Stops with equal positions make a hard step: the later stop wins at and after the position.
			float p0 = p[seg - 1];
			float span = p[seg] - p0;
			float f = span > 0 ? (t - p0) / span : 1;
			f = f < 0 ? 0 : f > 1 ? 1 : f;
			int a = (seg - 1) * 4;
			int b = seg * 4;
			lut[i] = Pack(
				ch[a] + ((ch[b] - ch[a]) * f),
				ch[a + 1] + ((ch[b + 1] - ch[a + 1]) * f),
				ch[a + 2] + ((ch[b + 2] - ch[a + 2]) * f),
				ch[a + 3] + ((ch[b + 3] - ch[a + 3]) * f),
				this.gamma);
		}
	}

#if NET
	/// <summary>
	/// Writes entries from <paramref name="index"/> on, four at once, as long as they lie between the stops
	/// <paramref name="seg"/> - 1 and <paramref name="seg"/> and both are opaque: the same colours as one by one.
	/// </summary>
	/// <returns>The index of the first entry that is not written.</returns>
	private int FillOpaqueRun(Span<uint> lut, int index, int seg, float t0, float dt)
	{
		float[] p = this.positions;
		ReadOnlySpan<float> a = this.channels.AsSpan((seg - 1) * 4, 4), b = this.channels.AsSpan(seg * 4, 4);
		float p0 = p[seg - 1], span = p[seg] - p0;
		if (a[0] != 255 || b[0] != 255 || !(span > 0))
		{
			return index;
		}

		float end = seg < p.Length - 1 ? p[seg] : float.PositiveInfinity;
		Vector128<float> one = Vector128.Create(1f), start = Vector128.Create(t0), step = Vector128.Create(dt), from = Vector128.Create(p0), width = Vector128.Create(span);
		Vector128<float> r0 = Vector128.Create(a[1]), g0 = Vector128.Create(a[2]), b0 = Vector128.Create(a[3]);
		Vector128<float> dr = Vector128.Create(b[1] - a[1]), dg = Vector128.Create(b[2] - a[2]), db = Vector128.Create(b[3] - a[3]);
		while (index + 4 <= lut.Length)
		{
			float last = t0 + ((index + 3) * dt);
			if (last > end)
			{
				break;
			}

			Vector128<float> i = Vector128.ConvertToSingle(Vector128.Create(index) + Vector128.Create(0, 1, 2, 3));
			Vector128<float> t = Vector128.Min(Vector128.Max(start + (i * step), Vector128<float>.Zero), one);
			Vector128<float> f = Vector128.Min(Vector128.Max((t - from) / width, Vector128<float>.Zero), one);
			Vector128<int> red = ToBytes(r0 + (dr * f)), green = ToBytes(g0 + (dg * f)), blue = ToBytes(b0 + (db * f));
			(Vector128.Create(0xFF000000u) | (red << 16).AsUInt32() | (green << 8).AsUInt32() | blue.AsUInt32()).CopyTo(lut.Slice(index));
			index += 4;
		}

		return index;
	}

	// PaintColor.ToByte of four channels.
	private static Vector128<int> ToBytes(Vector128<float> v)
		=> Vector128.ConvertToInt32(Vector128.Min(Vector128.Max(v, Vector128<float>.Zero), Vector128.Create(255f)) + Vector128.Create(0.5f));
#endif
}
