// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Paint;

/// <summary>
/// A gradient blend (GDI+ <c>Blend</c>): blend factors at relative positions along the gradient. The colour at position
/// t is <c>color1 + (color2 - color1) * factor(t)</c>, with factor(t) interpolated linearly between the given positions.
/// </summary>
/// <remarks>
/// For a linear gradient position 0 is the start colour side; for a path gradient position 0 is the boundary and 1 the
/// centre (factor 0 is the surround colour, 1 the centre colour), as documented for <c>PathGradientBrush.Blend</c>.
/// </remarks>
internal sealed class GradientBlend
{
	/// <summary>Initializes a new instance of the <see cref="GradientBlend"/> class and validates it like GDI+.</summary>
	/// <exception cref="ArgumentException">
	/// The arrays differ in length, have fewer than 2 entries, the first position is not 0 or the last is not 1, or a
	/// value is not finite (GDI+ InvalidParameter).
	/// </exception>
	public GradientBlend(float[] factors, float[] positions)
	{
		Arguments.ThrowIfNull(factors);
		Arguments.ThrowIfNull(positions);
		ValidatePositions(positions, factors.Length);
		foreach (float f in factors)
		{
			if (!MathCompat.IsFinite(f))
			{
				throw new ArgumentException("Parameter is not valid.", nameof(factors));
			}
		}

		this.Factors = (float[])factors.Clone();
		this.Positions = (float[])positions.Clone();
	}

	/// <summary>Gets the blend factors.</summary>
	public float[] Factors { get; }

	/// <summary>Gets the relative positions (0 to 1).</summary>
	public float[] Positions { get; }

	/// <summary>
	/// Creates the blend of GDI+ <c>SetBlendTriangularShape(focus, scale)</c>: the factor rises linearly from 0 at
	/// position 0 to <paramref name="scale"/> at <paramref name="focus"/> and falls back to 0 at position 1.
	/// </summary>
	/// <remarks>
	/// GDI+ parity: unverified (the number of points GDI+ stores when focus is 0 or 1: two points are used here,
	/// three otherwise; read Blend.Factors/Positions back from GDI+).
	/// </remarks>
	/// <exception cref="ArgumentException">focus or scale is outside [0, 1] (GDI+ InvalidParameter).</exception>
	public static GradientBlend Triangular(float focus, float scale)
	{
		ValidateShape(focus, scale);
		if (focus == 0)
		{
			return new GradientBlend([scale, 0], [0, 1]);
		}

		if (focus == 1)
		{
			return new GradientBlend([0, scale], [0, 1]);
		}

		return new GradientBlend([0, scale, 0], [0, focus, 1]);
	}

	/// <summary>
	/// Creates the blend of GDI+ <c>SetSigmaBellShape(focus, scale)</c>: a bell curve built from the cumulative normal
	/// distribution, rising from 0 at position 0 to <paramref name="scale"/> at <paramref name="focus"/> and falling
	/// back to 0 at position 1.
	/// </summary>
	/// <remarks>
	/// Each side of the focus is an S-curve of 256 samples (the focus shared: 511 points, or 256 when the focus is 0 or 1,
	/// the sizes GDI+ reports for Blend.Factors) following the normal CDF over ±2 standard deviations, rescaled to run
	/// exactly from 0 to 1. GDI+ parity: unverified (the exact spread of the bell; compare Blend.Factors read back from
	/// GDI+ after SetSigmaBellShape(0.5f) and (0.3f, 0.7f)).
	/// </remarks>
	/// <exception cref="ArgumentException">focus or scale is outside [0, 1] (GDI+ InvalidParameter).</exception>
	public static GradientBlend SigmaBell(float focus, float scale)
	{
		ValidateShape(focus, scale);
		const int Half = 256;
		bool rising = focus > 0;
		bool falling = focus < 1;
		int count = (rising ? Half : 1) + (falling ? Half - 1 : 0);
		float[] factors = new float[count];
		float[] positions = new float[count];
		int n = 0;
		if (rising)
		{
			for (int i = 0; i < Half; i++)
			{
				double u = i / (double)(Half - 1);
				positions[n] = (float)(u * focus);
				factors[n++] = (float)(SCurve(u) * scale);
			}
		}
		else
		{
			positions[n] = 0;
			factors[n++] = scale;
		}

		if (falling)
		{
			for (int i = 1; i < Half; i++)
			{
				double u = i / (double)(Half - 1);
				positions[n] = (float)(focus + (u * (1 - focus)));
				factors[n++] = (float)(SCurve(1 - u) * scale);
			}
		}

		positions[0] = 0;
		positions[count - 1] = 1;
		return new GradientBlend(factors, positions);
	}

	/// <summary>Evaluates the blend factor at a relative position (clamped to the first and last factors).</summary>
	public float Evaluate(float t)
	{
		float[] p = this.Positions;
		float[] f = this.Factors;
		if (!(t > p[0]))
		{
			return f[0];
		}

		for (int i = 1; i < p.Length; i++)
		{
			if (t <= p[i])
			{
				float span = p[i] - p[i - 1];
				return span > 0 ? f[i - 1] + ((f[i] - f[i - 1]) * ((t - p[i - 1]) / span)) : f[i];
			}
		}

		return f[^1];
	}

	/// <summary>Validates relative positions as GDI+ does for Blend and ColorBlend.</summary>
	internal static void ValidatePositions(float[] positions, int count)
	{
		if (positions.Length != count || count < 2 || positions[0] != 0 || positions[^1] != 1)
		{
			throw new ArgumentException("Parameter is not valid.", nameof(positions));
		}

		foreach (float p in positions)
		{
			// GDI+ parity: unverified (whether GDI+ rejects positions outside [0, 1] or not ascending; here they are
			// rejected when outside [0, 1] and tolerated when not ascending).
			if (!(p >= 0 && p <= 1))
			{
				throw new ArgumentException("Parameter is not valid.", nameof(positions));
			}
		}
	}

	private static void ValidateShape(float focus, float scale)
	{
		if (!(focus >= 0 && focus <= 1))
		{
			throw new ArgumentException("Parameter is not valid.", nameof(focus));
		}

		if (!(scale >= 0 && scale <= 1))
		{
			throw new ArgumentException("Parameter is not valid.", nameof(scale));
		}
	}

	// The normal CDF over [-2 sigma, +2 sigma] rescaled to run from 0 at u = 0 to 1 at u = 1.
	private static double SCurve(double u)
	{
		const double Spread = 2.0;
		double lo = NormalCdf(-Spread);
		double hi = NormalCdf(Spread);
		return (NormalCdf((u * 2 * Spread) - Spread) - lo) / (hi - lo);
	}

	// Standard normal CDF via the error function: Phi(x) = (1 + erf(x / sqrt 2)) / 2.
	private static double NormalCdf(double x) => 0.5 * (1 + Erf(x / Math.Sqrt(2)));

	// erf by its Maclaurin series (|x| <= 1.5 here, so 40 terms are far beyond double precision).
	private static double Erf(double x)
	{
		double sum = 0;
		double term = x;
		for (int n = 0; n < 60; n++)
		{
			double add = term / ((2 * n) + 1);
			sum += add;
			if (Math.Abs(add) < 1e-17)
			{
				break;
			}

			term *= -x * x / (n + 1);
		}

		return sum * 2 / Math.Sqrt(Math.PI);
	}
}

/// <summary>
/// Gradient interpolation colours (GDI+ <c>ColorBlend</c>, the <c>InterpolationColors</c> property): straight ARGB
/// colours at relative positions. When set it replaces the two gradient colours and the <see cref="GradientBlend"/>.
/// </summary>
internal sealed class GradientColorBlend
{
	/// <summary>Initializes a new instance of the <see cref="GradientColorBlend"/> class and validates it like GDI+.</summary>
	/// <exception cref="ArgumentException">
	/// The arrays differ in length, have fewer than 2 entries, or the first position is not 0 or the last is not 1.
	/// </exception>
	public GradientColorBlend(uint[] colors, float[] positions)
	{
		Arguments.ThrowIfNull(colors);
		Arguments.ThrowIfNull(positions);
		GradientBlend.ValidatePositions(positions, colors.Length);
		this.Colors = (uint[])colors.Clone();
		this.Positions = (float[])positions.Clone();
	}

	/// <summary>Gets the straight ARGB colours.</summary>
	public uint[] Colors { get; }

	/// <summary>Gets the relative positions (0 to 1).</summary>
	public float[] Positions { get; }
}
