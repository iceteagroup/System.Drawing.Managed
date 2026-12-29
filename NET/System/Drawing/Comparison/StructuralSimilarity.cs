// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Numerics;
using System.Threading;

namespace System.Drawing.Comparison;

/// <summary>
/// The mean SSIM index of two images of the same size (see <see cref="ImageComparer.GetStructuralSimilarity"/>).
/// </summary>
/// <remarks>
/// The five means of a window (of a, b, a², b² and ab) come from a vertical and a horizontal pass of the Gaussian, in
/// single precision. The vector loops do the operations of the scalar ones in the same order, and the rows are added
/// up in order, so the result depends neither on the machine's vectors nor on its cores.
/// </remarks>
internal static class StructuralSimilarity
{
	/// <summary>The width and height of the window (section III.B of the paper).</summary>
	private const int WindowSize = 11;

	private const double Sigma = 1.5;

	/// <summary>(K1 L)² and (K2 L)² with K1 = 0.01, K2 = 0.03 and L = 255.</summary>
	private const float C1 = 6.5025f;

	private const float C2 = 58.5225f;

	/// <summary>The rows of windows one parallel step computes.</summary>
	private const int BandHeight = 64;

	/// <summary>The number of means of a window.</summary>
	private const int Planes = 5;

	private static readonly float[] Red = CreateWeights(0.299);

	private static readonly float[] Green = CreateWeights(0.587);

	private static readonly float[] Blue = CreateWeights(0.114);

	public static double Compute(PixelBuffer a, PixelBuffer b)
	{
		double onBlack = Compute(a, b, white: false, out bool transparent);
		return transparent ? Math.Min(onBlack, Compute(a, b, white: true, out _)) : onBlack;
	}

	private static double Compute(PixelBuffer a, PixelBuffer b, bool white, out bool transparent)
	{
		float[] horizontal = CreateGaussian(Math.Min(WindowSize, a.Width)), vertical = CreateGaussian(Math.Min(WindowSize, a.Height));
		int columns = a.Width - horizontal.Length + 1, rows = a.Height - vertical.Length + 1;
		bool sameStorage = ImageComparer.HasSameStorage(a, b);
		double[] sums = new double[rows];
		int seen = 0;
		ParallelRows.For(
			0,
			(rows + BandHeight - 1) / BandHeight,
			(long)a.Width * BandHeight * 16,
			() => new Worker(a, b, white, sameStorage, horizontal, vertical),
			(band, worker) =>
			{
				int from = band * BandHeight;
				worker.Load(from, Math.Min(rows, from + BandHeight) + vertical.Length - 1);
				for (int y = from; y < Math.Min(rows, from + BandHeight); y++)
				{
					sums[y] = worker.SumRow(y);
				}

				if (worker.Transparent)
				{
					Volatile.Write(ref seen, 1);
				}
			});

		transparent = seen != 0;
		double total = 0;
		foreach (double sum in sums)
		{
			total += sum;
		}

		return total / ((double)columns * rows);
	}

	/// <summary>The weights of a window of <paramref name="size"/> pixels: symmetrical, with the sum 1.</summary>
	private static float[] CreateGaussian(int size)
	{
		double[] weights = new double[size];
		double sum = 0;
		for (int i = 0; i < size; i++)
		{
			double d = i - ((size - 1) / 2.0);
			weights[i] = Math.Exp(-(d * d) / (2 * Sigma * Sigma));
			sum += weights[i];
		}

		return Array.ConvertAll(weights, w => (float)(w / sum));
	}

	private static float[] CreateWeights(double weight)
	{
		float[] values = new float[256];
		for (int i = 0; i < values.Length; i++)
		{
			values[i] = (float)(i * weight);
		}

		return values;
	}

	private sealed class Worker
	{
		private readonly PixelBuffer a;
		private readonly PixelBuffer b;
		private readonly bool white;
		private readonly bool sameStorage;
		private readonly float[] horizontal;
		private readonly float[] vertical;
		private readonly int width;
		private readonly uint[] pixels;

		/// <summary>The planes a, b, a², b² and ab of each loaded row, one after the other.</summary>
		private readonly float[]?[] rows;

		/// <summary>The first and last pixel in which the images differ in each loaded row (first over last: none).</summary>
		private readonly (int First, int Last)[] changes;

		/// <summary>The planes after the vertical pass.</summary>
		private readonly float[] columns;

		private readonly float[] indices;
		private int firstRow;

		public Worker(PixelBuffer a, PixelBuffer b, bool white, bool sameStorage, float[] horizontal, float[] vertical)
		{
			this.a = a;
			this.b = b;
			this.white = white;
			this.sameStorage = sameStorage;
			this.horizontal = horizontal;
			this.vertical = vertical;
			this.width = a.Width;
			this.pixels = new uint[a.Width];
			this.rows = new float[]?[BandHeight + vertical.Length - 1];
			this.changes = new (int First, int Last)[this.rows.Length];
			this.columns = new float[Planes * a.Width];
			this.indices = new float[a.Width];
		}

		/// <summary>Gets a value indicating whether a pixel that is not opaque was seen where the images differ.</summary>
		public bool Transparent { get; private set; }

		public void Load(int from, int to)
		{
			this.firstRow = from;
			bool changed = false;
			for (int y = from; y < to; y++)
			{
				int index = y - from;
				this.changes[index] = (int.MaxValue, -1);
				if (!this.sameStorage || !ImageComparer.RowBytes(this.a, y, this.width).SequenceEqual(ImageComparer.RowBytes(this.b, y, this.width)))
				{
					changed = true;
					this.LoadRow(index, y);
				}
			}

			// Equal rows matter only in the windows of those that differ.
			for (int y = from; y < to && changed; y++)
			{
				int index = y - from;
				bool near = false;
				for (int i = Math.Max(0, index - this.vertical.Length + 1); i < Math.Min(to - from, index + this.vertical.Length) && !near; i++)
				{
					near = this.changes[i].Last >= 0;
				}

				if (near && this.changes[index].Last < 0)
				{
					this.LoadRow(index, y);
				}
			}
		}

		/// <summary>Returns the sum of the SSIM indices of the windows whose first row is <paramref name="y"/>.</summary>
		public double SumRow(int y)
		{
			int top = y - this.firstRow, count = this.width - this.horizontal.Length + 1;
			int first = int.MaxValue, last = -1;
			for (int i = top; i < top + this.vertical.Length; i++)
			{
				first = Math.Min(first, this.changes[i].First);
				last = Math.Max(last, this.changes[i].Last);
			}

			// A window in which the images are equal has the index 1.
			if (last < 0)
			{
				return count;
			}

			first = Math.Max(0, first - this.horizontal.Length + 1);
			last = Math.Min(count - 1, last);
			for (int plane = 0; plane < Planes; plane++)
			{
				this.FilterVertically(top, (plane * this.width) + first, last - first + this.horizontal.Length);
			}

			this.ComputeIndices(first, last + 1);
			double sum = count - (last - first + 1);
			for (int x = first; x <= last; x++)
			{
				sum += this.indices[x];
			}

			return sum;
		}

		/// <summary>Adds the two pixels at the same distance from the middle of the window, then multiplies: half the multiplications.</summary>
		private static Vector<float> FilterHorizontally(float[] source, int at, float[] weights)
		{
			int i = 0, j = weights.Length - 1;
			Vector<float> sum = Vector<float>.Zero;
			for (; i < j; i++, j--)
			{
				sum += (new Vector<float>(source, at + i) + new Vector<float>(source, at + j)) * new Vector<float>(weights[i]);
			}

			return i == j ? sum + (new Vector<float>(source, at + i) * new Vector<float>(weights[i])) : sum;
		}

		private static float FilterHorizontallyScalar(float[] source, int at, float[] weights)
		{
			int i = 0, j = weights.Length - 1;
			float sum = 0;
			for (; i < j; i++, j--)
			{
				sum += (source[at + i] + source[at + j]) * weights[i];
			}

			return i == j ? sum + (source[at + i] * weights[i]) : sum;
		}

		private void LoadRow(int index, int y)
		{
			float[] row = this.rows[index] ??= new float[Planes * this.width];
			bool transparent = this.LoadLuma(this.a, y, row.AsSpan(0, this.width));
			transparent |= this.LoadLuma(this.b, y, row.AsSpan(this.width, this.width));

			ReadOnlySpan<float> p = row.AsSpan(0, this.width), q = row.AsSpan(this.width, this.width);
			int first = 0, last = this.width - 1;
			while (first <= last && p[first] == q[first])
			{
				first++;
			}

			while (last > first && p[last] == q[last])
			{
				last--;
			}

			this.changes[index] = first <= last ? (first, last) : (int.MaxValue, -1);
			this.Transparent |= transparent;

			int aa = 2 * this.width, bb = 3 * this.width, ab = 4 * this.width;
			for (int x = 0; x < p.Length; x++)
			{
				float s = p[x], t = q[x];
				row[aa + x] = s * s;
				row[bb + x] = t * t;
				row[ab + x] = s * t;
			}
		}

		/// <summary>Reads the luma of a row on the background, and returns whether a pixel is not opaque.</summary>
		private bool LoadLuma(PixelBuffer buffer, int y, Span<float> luma)
		{
			PixelConverter.ToPArgb(buffer.Layout, buffer.Row(y), 0, buffer.PaletteSpan, this.pixels);
			uint[] pixels = this.pixels;
			uint opaque = 0xFF000000;
			for (int x = 0; x < luma.Length; x++)
			{
				uint c = pixels[x];
				opaque &= c;
				if (this.white)
				{
					// Premultiplied pixels: no channel is over the alpha, so nothing carries into the next channel.
					c += (255 - (c >> 24)) * 0x00010101;
				}

				luma[x] = Red[(c >> 16) & 0xFF] + Green[(c >> 8) & 0xFF] + Blue[c & 0xFF];
			}

			return opaque != 0xFF000000;
		}

		private void FilterVertically(int top, int from, int count)
		{
			float[] target = this.columns, weights = this.vertical;
			int x = from, end = from + count;
			int middle = weights.Length / 2;
			bool odd = (weights.Length & 1) != 0;
			Array.Clear(target, from, count);
			for (int i = 0; i < middle; i++)
			{
				float[] upper = this.rows[top + i]!, lower = this.rows[top + weights.Length - 1 - i]!;
				float weight = weights[i];
				x = from;
				if (SimdMath.UseVectorBasic)
				{
					Vector<float> w = new(weight);
					for (; x <= end - Vector<float>.Count; x += Vector<float>.Count)
					{
						(new Vector<float>(target, x) + ((new Vector<float>(upper, x) + new Vector<float>(lower, x)) * w)).CopyTo(target, x);
					}
				}

				for (; x < end; x++)
				{
					target[x] += (upper[x] + lower[x]) * weight;
				}
			}

			if (odd)
			{
				float[] row = this.rows[top + middle]!;
				float weight = weights[middle];
				x = from;
				if (SimdMath.UseVectorBasic)
				{
					Vector<float> w = new(weight);
					for (; x <= end - Vector<float>.Count; x += Vector<float>.Count)
					{
						(new Vector<float>(target, x) + (new Vector<float>(row, x) * w)).CopyTo(target, x);
					}
				}

				for (; x < end; x++)
				{
					target[x] += row[x] * weight;
				}
			}
		}

		/// <summary>The SSIM index (equation 13 of the paper) of the windows from <paramref name="from"/> to <paramref name="to"/> (exclusive).</summary>
		private void ComputeIndices(int from, int to)
		{
			float[] source = this.columns, weights = this.horizontal, target = this.indices;
			int b = this.width, aa = 2 * b, bb = 3 * b, ab = 4 * b;
			int x = from;
			if (SimdMath.UseVectorBasic)
			{
				Vector<float> c1 = new(C1), c2 = new(C2), two = new(2f);
				for (; x <= to - Vector<float>.Count; x += Vector<float>.Count)
				{
					Vector<float> meanA = FilterHorizontally(source, x, weights), meanB = FilterHorizontally(source, b + x, weights);
					Vector<float> squareA = meanA * meanA, squareB = meanB * meanB, product = meanA * meanB;
					Vector<float> varianceA = FilterHorizontally(source, aa + x, weights) - squareA;
					Vector<float> varianceB = FilterHorizontally(source, bb + x, weights) - squareB;
					Vector<float> covariance = FilterHorizontally(source, ab + x, weights) - product;
					(((product * two) + c1) * ((covariance * two) + c2) / ((squareA + squareB + c1) * (varianceA + varianceB + c2))).CopyTo(target, x);
				}
			}

			for (; x < to; x++)
			{
				float meanA = FilterHorizontallyScalar(source, x, weights), meanB = FilterHorizontallyScalar(source, b + x, weights);
				float squareA = meanA * meanA, squareB = meanB * meanB, product = meanA * meanB;
				float varianceA = FilterHorizontallyScalar(source, aa + x, weights) - squareA;
				float varianceB = FilterHorizontallyScalar(source, bb + x, weights) - squareB;
				float covariance = FilterHorizontallyScalar(source, ab + x, weights) - product;
				target[x] = ((product * 2f) + C1) * ((covariance * 2f) + C2) / ((squareA + squareB + C1) * (varianceA + varianceB + C2));
			}
		}
	}
}
