// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;

namespace System.Drawing.Svg.Filters;

/// <summary>
/// feTurbulence: Perlin noise as described normatively in Filter Effects 1 §9.21 (and SVG 1.1 §15.25).
/// </summary>
/// <remarks>
/// <para>
/// The random number generator is the Park–Miller minimal standard generator (a = 16807, m = 2³¹ − 1) the spec
/// describes. Lattice gradients are generated per color channel in the order R, G, B, A, then the lattice
/// permutation is shuffled. Each instance owns its tables, so instances are independent and thread-safe once built.
/// </para>
/// <para>
/// The current Filter Effects 1 text rejects random gradient vectors longer than 1 and draws again, while SVG 1.1
/// normalizes every vector. The two produce different textures. The SVG 1.1 generation is the default because it
/// matches the W3C reference renderings (checked against filters-turb-01-f: mean alpha error 0.5/255 with
/// noise sampled at the pixel corner mapped to user space, versus 34/255 for the rejecting variant).
/// <see cref="RejectLongGradients"/> selects the Filter Effects 1 text instead.
/// </para>
/// </remarks>
internal sealed class FilterTurbulence
{
	private const int BSize = 0x100;
	private const int BMask = 0xff;
	private const int PerlinN = 0x1000;
	private const long RandM = 2147483647;
	private const long RandA = 16807;
	private const long RandQ = 127773;
	private const long RandR = 2836;

	private readonly int[] lattice = new int[BSize + BSize + 2];

	// gradient[channel][index][component] flattened as ((channel * (2 * BSize + 2)) + index) * 2 + component.
	private readonly double[] gradient = new double[4 * (BSize + BSize + 2) * 2];

	/// <summary>Initializes the tables for a seed (already truncated toward zero).</summary>
	/// <param name="seed">The seed.</param>
	/// <param name="rejectLongGradients">True for the Filter Effects 1 text's generation (see the remarks).</param>
	public FilterTurbulence(long seed, bool rejectLongGradients = false)
	{
		this.RejectLongGradients = rejectLongGradients;
		this.Initialize(seed);
	}

	/// <summary>Gets a value indicating whether gradient vectors longer than 1 are drawn again.</summary>
	public bool RejectLongGradients { get; }

	/// <summary>Brings a seed into the generator range [1, m − 1].</summary>
	public static long SetupSeed(long seed)
	{
		if (seed <= 0)
		{
			seed = -(seed % (RandM - 1)) + 1;
		}

		if (seed > RandM - 1)
		{
			seed = RandM - 1;
		}

		return seed;
	}

	/// <summary>The next value of the Park–Miller generator (Schrage's method).</summary>
	public static long Random(long seed)
	{
		long result = (RandA * (seed % RandQ)) - (RandR * (seed / RandQ));
		if (result <= 0)
		{
			result += RandM;
		}

		return result;
	}

	/// <summary>
	/// Computes the turbulence function for one color channel at a point (in the filter's user space).
	/// </summary>
	/// <param name="channel">The channel (0 = R .. 3 = A).</param>
	/// <param name="x">The x coordinate.</param>
	/// <param name="y">The y coordinate.</param>
	/// <param name="settings">The frequencies, octaves, type and stitching values.</param>
	public double Turbulence(int channel, double x, double y, in TurbulenceSettings settings)
	{
		double sum = 0;
		double vx = x * settings.FrequencyX;
		double vy = y * settings.FrequencyY;
		double ratio = 1;
		bool stitching = settings.Stitch;
		int stitchWidth = settings.StitchWidth;
		int stitchHeight = settings.StitchHeight;
		int wrapX = settings.WrapX;
		int wrapY = settings.WrapY;
		for (int octave = 0; octave < settings.Octaves; octave++)
		{
			double n = this.Noise2(channel, vx, vy, stitching, stitchWidth, stitchHeight, wrapX, wrapY);
			sum += (settings.FractalNoise ? n : Math.Abs(n)) / ratio;
			vx *= 2;
			vy *= 2;
			ratio *= 2;
			if (stitching)
			{
				stitchWidth *= 2;
				wrapX = (2 * wrapX) - PerlinN;
				stitchHeight *= 2;
				wrapY = (2 * wrapY) - PerlinN;
			}
		}

		return sum;
	}

	/// <summary>
	/// Renders the noise into <paramref name="dst"/> inside <paramref name="rect"/>.
	/// </summary>
	/// <param name="dst">The output buffer.</param>
	/// <param name="rect">The output rectangle in pixels.</param>
	/// <param name="deviceToUser">Maps pixel coordinates to the user space in which the noise is defined.</param>
	/// <param name="settings">The noise settings.</param>
	public void Render(SvgPixelBuffer dst, Rectangle rect, Matrix3x2 deviceToUser, TurbulenceSettings settings)
	{
		float[] d = dst.Data;
		int width = dst.Width;
		ParallelRows.For(rect.Top, rect.Bottom, (long)rect.Width * settings.Octaves * 4, y =>
		{
			int o = ((y * width) + rect.Left) * 4;
			for (int x = rect.Left; x < rect.Right; x++, o += 4)
			{
				Vector2 p = Vector2.Transform(new Vector2(x, y), deviceToUser);
				double r = this.Turbulence(0, p.X, p.Y, settings);
				double g = this.Turbulence(1, p.X, p.Y, settings);
				double b = this.Turbulence(2, p.X, p.Y, settings);
				double a = this.Turbulence(3, p.X, p.Y, settings);
				if (settings.FractalNoise)
				{
					r = (r + 1) / 2;
					g = (g + 1) / 2;
					b = (b + 1) / 2;
					a = (a + 1) / 2;
				}

				float fa = FilterOps.Clamp01((float)a);
				d[o] = FilterOps.Clamp01((float)r) * fa;
				d[o + 1] = FilterOps.Clamp01((float)g) * fa;
				d[o + 2] = FilterOps.Clamp01((float)b) * fa;
				d[o + 3] = fa;
			}
		});
	}

	private static double SCurve(double t) => t * t * (3.0 - (2.0 * t));

	private static double Lerp(double t, double a, double b) => a + (t * (b - a));

	private void Initialize(long seed)
	{
		const int Stride = BSize + BSize + 2;
		seed = SetupSeed(seed);
		int i;
		for (int k = 0; k < 4; k++)
		{
			for (i = 0; i < BSize; i++)
			{
				this.lattice[i] = i;
				int g = ((k * Stride) + i) * 2;
				double gx;
				double gy;
				do
				{
					seed = Random(seed);
					gx = (double)((seed % (BSize + BSize)) - BSize) / BSize;
					seed = Random(seed);
					gy = (double)((seed % (BSize + BSize)) - BSize) / BSize;
				}
				while (this.RejectLongGradients && gx == 0 && gy == 0);

				double s = Math.Sqrt((gx * gx) + (gy * gy));
				if (this.RejectLongGradients && s > 1)
				{
					// Discard the vector and draw this entry again.
					i--;
					continue;
				}

				this.gradient[g] = s > 0 ? gx / s : gx;
				this.gradient[g + 1] = s > 0 ? gy / s : gy;
			}
		}

		// Shuffle the lattice selector, from the top entry down to index 1.
		for (i = BSize - 1; i > 0; i--)
		{
			int k = this.lattice[i];
			seed = Random(seed);
			int j = (int)(seed % BSize);
			this.lattice[i] = this.lattice[j];
			this.lattice[j] = k;
		}

		for (i = 0; i < BSize + 2; i++)
		{
			this.lattice[BSize + i] = this.lattice[i];
			for (int k = 0; k < 4; k++)
			{
				int from = ((k * Stride) + i) * 2;
				int to = ((k * Stride) + BSize + i) * 2;
				this.gradient[to] = this.gradient[from];
				this.gradient[to + 1] = this.gradient[from + 1];
			}
		}
	}

	private double Noise2(int channel, double vx, double vy, bool stitching, int stitchWidth, int stitchHeight, int wrapX, int wrapY)
	{
		const int Stride = BSize + BSize + 2;
		double t = vx + PerlinN;
		int bx0 = (int)t;
		int bx1 = bx0 + 1;
		double rx0 = t - (int)t;
		double rx1 = rx0 - 1.0;
		t = vy + PerlinN;
		int by0 = (int)t;
		int by1 = by0 + 1;
		double ry0 = t - (int)t;
		double ry1 = ry0 - 1.0;

		if (stitching)
		{
			if (bx0 >= wrapX)
			{
				bx0 -= stitchWidth;
			}

			if (bx1 >= wrapX)
			{
				bx1 -= stitchWidth;
			}

			if (by0 >= wrapY)
			{
				by0 -= stitchHeight;
			}

			if (by1 >= wrapY)
			{
				by1 -= stitchHeight;
			}
		}

		bx0 &= BMask;
		bx1 &= BMask;
		by0 &= BMask;
		by1 &= BMask;
		int i = this.lattice[bx0];
		int j = this.lattice[bx1];
		int b00 = this.lattice[i + by0];
		int b10 = this.lattice[j + by0];
		int b01 = this.lattice[i + by1];
		int b11 = this.lattice[j + by1];
		double sx = SCurve(rx0);
		double sy = SCurve(ry0);
		int baseIndex = channel * Stride;
		int q = (baseIndex + b00) * 2;
		double u = (rx0 * this.gradient[q]) + (ry0 * this.gradient[q + 1]);
		q = (baseIndex + b10) * 2;
		double v = (rx1 * this.gradient[q]) + (ry0 * this.gradient[q + 1]);
		double a = Lerp(sx, u, v);
		q = (baseIndex + b01) * 2;
		u = (rx0 * this.gradient[q]) + (ry1 * this.gradient[q + 1]);
		q = (baseIndex + b11) * 2;
		v = (rx1 * this.gradient[q]) + (ry1 * this.gradient[q + 1]);
		double b = Lerp(sx, u, v);
		return Lerp(sy, a, b);
	}
}

/// <summary>The parameters of one feTurbulence evaluation.</summary>
internal readonly struct TurbulenceSettings
{
	/// <summary>Initializes the settings, adjusting the frequencies for stitching as the spec describes.</summary>
	/// <param name="frequencyX">baseFrequency x.</param>
	/// <param name="frequencyY">baseFrequency y.</param>
	/// <param name="octaves">numOctaves.</param>
	/// <param name="fractalNoise">True for fractalNoise, false for turbulence.</param>
	/// <param name="stitch">True for stitchTiles="stitch".</param>
	/// <param name="tile">The tile (the primitive subregion) in user space, for stitching.</param>
	public TurbulenceSettings(double frequencyX, double frequencyY, int octaves, bool fractalNoise, bool stitch, RectangleF tile)
	{
		this.Octaves = octaves;
		this.FractalNoise = fractalNoise;
		this.Stitch = stitch && tile.Width > 0 && tile.Height > 0;
		this.StitchWidth = this.StitchHeight = this.WrapX = this.WrapY = 0;
		if (this.Stitch)
		{
			if (frequencyX != 0.0)
			{
				double lo = Math.Floor(tile.Width * frequencyX) / tile.Width;
				double hi = Math.Ceiling(tile.Width * frequencyX) / tile.Width;
				frequencyX = lo > 0 && frequencyX / lo < hi / frequencyX ? lo : hi;
			}

			if (frequencyY != 0.0)
			{
				double lo = Math.Floor(tile.Height * frequencyY) / tile.Height;
				double hi = Math.Ceiling(tile.Height * frequencyY) / tile.Height;
				frequencyY = lo > 0 && frequencyY / lo < hi / frequencyY ? lo : hi;
			}

			this.StitchWidth = (int)((tile.Width * frequencyX) + 0.5);
			this.WrapX = (int)((tile.X * frequencyX) + 0x1000 + this.StitchWidth);
			this.StitchHeight = (int)((tile.Height * frequencyY) + 0.5);
			this.WrapY = (int)((tile.Y * frequencyY) + 0x1000 + this.StitchHeight);
		}

		this.FrequencyX = frequencyX;
		this.FrequencyY = frequencyY;
	}

	public double FrequencyX { get; }

	public double FrequencyY { get; }

	public int Octaves { get; }

	public bool FractalNoise { get; }

	public bool Stitch { get; }

	public int StitchWidth { get; }

	public int StitchHeight { get; }

	public int WrapX { get; }

	public int WrapY { get; }
}
