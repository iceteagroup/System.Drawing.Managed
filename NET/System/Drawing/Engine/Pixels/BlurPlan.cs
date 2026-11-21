// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Pixels;

/// <summary>
/// The separable passes of a Gaussian blur along one axis, for one standard deviation: three box blurs of size
/// d = floor(s · 3 · sqrt(2π) / 4 + 0.5) (with the off-centre boxes for an even d) from a deviation of 2 on, as
/// Filter Effects 1 (§9.14) specifies for feGaussianBlur and CSS blur(); below 2, a sampled Gaussian kernel of radius
/// ceil(3s) in integer weights.
/// </summary>
internal sealed class BlurPlan
{
	/// <summary>The sum of the integer kernel weights.</summary>
	public const int KernelOne = 4096;

	/// <summary>The largest box size (deviations above about 2178 blur like 2178).</summary>
	public const int MaxBox = 4096;

	private static readonly BlurPlan None = new(null, Array.Empty<(int, int)>(), 0);

	private BlurPlan(int[]? kernel, (int Left, int Right)[] boxes, int reach)
	{
		this.Kernel = kernel;
		this.Boxes = boxes;
		this.Reach = reach;
	}

	/// <summary>Gets the integer kernel (2r + 1 weights that sum to <see cref="KernelOne"/>), or null for boxes.</summary>
	public int[]? Kernel { get; }

	/// <summary>Gets the box blurs in order: the pixels each one sums on the left and on the right.</summary>
	public (int Left, int Right)[] Boxes { get; }

	/// <summary>Gets how far (in pixels) an input pixel can influence the output.</summary>
	public int Reach { get; }

	/// <summary>Gets a value indicating whether the plan changes the line at all.</summary>
	public bool IsActive => this.Kernel != null || this.Boxes.Length > 0;

	/// <summary>Creates the passes for standard deviation <paramref name="deviation"/> in pixels (0 or less: none).</summary>
	public static BlurPlan Create(float deviation)
	{
		if (!(deviation > 0f))
		{
			return None;
		}

		if (deviation < 2f)
		{
			int r = (int)Math.Ceiling(3f * deviation);
			double[] w = new double[(2 * r) + 1];
			double sum = 0;
			for (int i = -r; i <= r; i++)
			{
				w[i + r] = Math.Exp(-(i * i) / (2.0 * deviation * deviation));
				sum += w[i + r];
			}

			// Integer weights that sum to KernelOne exactly: the rounding remainder goes to the centre tap.
			int[] k = new int[w.Length];
			int total = 0;
			for (int i = 0; i < k.Length; i++)
			{
				k[i] = (int)Math.Round(w[i] / sum * KernelOne);
				total += k[i];
			}

			k[r] += KernelOne - total;
			return new BlurPlan(k, Array.Empty<(int, int)>(), r);
		}

		return FromBoxSize((int)Math.Min(MaxBox, Math.Floor((deviation * 3.0 * Math.Sqrt(2.0 * Math.PI) / 4.0) + 0.5)));
	}

	/// <summary>The three boxes of size <paramref name="d"/> (Filter Effects 1, feGaussianBlur).</summary>
	public static BlurPlan FromBoxSize(int d)
	{
		(int, int)[] boxes;
		if ((d & 1) == 1)
		{
			int h = (d - 1) / 2;
			boxes = new[] { (h, h), (h, h), (h, h) };
		}
		else
		{
			int h = d / 2;
			boxes = new[] { (h, h - 1), (h - 1, h), (h, h) };
		}

		int reach = 0;
		foreach ((int l, int r) in boxes)
		{
			reach += Math.Max(l, r);
		}

		return new BlurPlan(null, boxes, reach + 1);
	}
}
