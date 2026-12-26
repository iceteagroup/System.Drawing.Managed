// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.Drawing.Engine.Pixels;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>
/// The edge preserving filter: it averages each pixel with neighbors that look alike, more so in blocks that were
/// quantized coarsely (ISO/IEC 18181-1, J.3).
/// </summary>
internal sealed unsafe class JxlEdgePreservingFilter
{
	/// <summary>The numerator of the inverse filter strengths.</summary>
	public const float InverseSigmaNumerator = -1.1715728752538099024f;

	private const int BlockSize = 8;
	private const int StripHeight = 32;

	/// <summary>Blocks with inverse strengths below this one aren't filtered.</summary>
	private const float MinInverseSigma = -3.90524291751269967465540850526868f;

	/// <summary>The inverse strength of the pixels that aren't filtered: any difference turns the filter off.</summary>
	private const float Off = -1e30f;

	private readonly JxlFrameHeader header;
	private readonly float[]? inverseSigmas;

	/// <summary>Creates the filter of a frame.</summary>
	/// <param name="header">The frame header.</param>
	/// <param name="inverseSigmas">The inverse filter strength of each block; null for the one of the frame header.</param>
	public JxlEdgePreservingFilter(JxlFrameHeader header, float[]? inverseSigmas)
	{
		this.header = header;
		this.inverseSigmas = inverseSigmas;
	}

	/// <summary>
	/// Gets the relative positions of half of the neighbors, by columns (X) and rows (Y); the others are opposite. The second
	/// iteration uses the first two, the first one all.
	/// </summary>
	private static ReadOnlySpan<sbyte> Neighbors => new sbyte[] { 0, 1, 1, 0, 1, 1, -1, 1, 0, 2, 2, 0 };

	/// <summary>Filters the color planes.</summary>
	/// <param name="planes">The planes; the first three are replaced.</param>
	/// <param name="spare">Planes of the same size to write to, exchanged with the planes; null for new ones.</param>
	public void Apply(JxlPlane[] planes, JxlPlane?[] spare)
	{
		if (this.header.EpfIterations >= 3)
		{
			this.Apply(planes, spare, 0, this.header.EpfPass0Scale * 1.65f, 3);
		}

		if (this.header.EpfIterations >= 1)
		{
			this.Apply(planes, spare, 1, 1.65f, 2);
		}

		if (this.header.EpfIterations >= 2)
		{
			this.Apply(planes, spare, 2, this.header.EpfPass2Scale * 1.65f, 1);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector<float> Distance(float* a, float* b) => Vector.Abs(JxlPlane.Load(a) - JxlPlane.Load(b));

	private void Apply(JxlPlane[] planes, JxlPlane?[] spare, int stage, float strength, int border)
	{
		JxlPlane[] targets = new JxlPlane[3];
		int width = planes[0].Width;
		int height = planes[0].Height;
		for (int c = 0; c < 3; c++)
		{
			targets[c] = spare[c] ?? JxlPlane.CreateUninitialized(width, height);
			planes[c].ExtendRows(border);
		}

		int neighbors = stage == 0 ? 6 : stage == 1 ? 2 : 0;
		ParallelRows.For(
			0,
			(height + StripHeight - 1) / StripHeight,
			width * (stage == 0 ? 30L : 10L) * StripHeight,
			() => new Scratch(width, neighbors),
			(strip, scratch) =>
			{
				fixed (float* x = planes[0].Samples, y0 = planes[1].Samples, b = planes[2].Samples, factors = scratch.Factors)
				{
					fixed (float* targetX = targets[0].Samples, targetY = targets[1].Samples, targetB = targets[2].Samples, differences = scratch.Differences, sums = scratch.Sums)
					{
						// The rows y - 3 to y + 3 of each channel.
						float** rows = stackalloc float*[21];
						float** to = stackalloc float*[3];
						int first = strip * StripHeight;
						int end = Math.Min(first + StripHeight, height);
						Distances distances = new(differences, sums, scratch.Stride, neighbors);
						int warmUp = neighbors == 0 ? 0 : border;
						for (int y = first - warmUp - 1; y < end; y++)
						{
							for (int i = 0; i < 7; i++)
							{
								int row = y - 3 + i;
								rows[i] = x + planes[0].MirroredStart(row);
								rows[7 + i] = y0 + planes[1].MirroredStart(row);
								rows[14 + i] = b + planes[2].MirroredStart(row);
							}

							// The distances of a row need the differences of the next one.
							distances.AddRow(rows, y, width, this.header.EpfChannelScale, y >= first - warmUp + 1);
							if (y < first)
							{
								continue;
							}

							this.FillFactors(scratch.Factors, y, width, strength);
							to[0] = targetX + targets[0].Start(y);
							to[1] = targetY + targets[1].Start(y);
							to[2] = targetB + targets[2].Start(y);
							if (neighbors != 0)
							{
								FilterBlocks(rows, to, factors, distances, y, width);
							}
							else
							{
								this.FilterPixels(rows, to, factors, width);
							}
						}
					}
				}
			});
		for (int c = 0; c < 3; c++)
		{
			spare[c] = planes[c];
			planes[c] = targets[c];
		}
	}

	/// <summary>Sets the factor of the differences for each pixel of a row.</summary>
	private void FillFactors(float[] factors, int y, int width, float strength)
	{
		float borderStrength = strength * this.header.EpfBorderScale;
		float innerStrength = y % BlockSize is 0 or BlockSize - 1 ? borderStrength : strength;
		float inverseSigma = InverseSigmaNumerator / this.header.EpfModularSigma;
		for (int x = 0; x < factors.Length; x += BlockSize)
		{
			if (this.inverseSigmas is not null && x < width)
			{
				inverseSigma = this.inverseSigmas[(y / BlockSize * this.header.BlockWidth) + (x / BlockSize)];
			}

			Span<float> block = factors.AsSpan(x, Math.Min(BlockSize, factors.Length - x));
			if (inverseSigma < MinInverseSigma)
			{
				block.Fill(Off);
				continue;
			}

			block.Fill(inverseSigma * innerStrength);
			block[0] = inverseSigma * borderStrength;
			if (block.Length == BlockSize)
			{
				block[BlockSize - 1] = inverseSigma * borderStrength;
			}
		}
	}

	/// <summary>Averages pixels by the distances between the pixels around them.</summary>
	private static void FilterBlocks(float** rows, float** to, float* factors, in Distances distances, int y, int width)
	{
		Vector<float> off = new(Off * 0.5f);
		for (int x = 0; x < width; x += Vector<float>.Count)
		{
			Vector<float> factor = JxlPlane.Load(factors + x);
			if (Vector.LessThanAll(factor, off))
			{
				Copy(rows, to, x);
				continue;
			}

			Accumulator sum = new(rows, x);
			for (int i = 0; i < distances.Neighbors; i++)
			{
				int dx = Neighbors[2 * i];
				int dy = Neighbors[(2 * i) + 1];
				sum.Add(rows, dy, x + dx, JxlPlane.Load(distances.GetSums(i, y) + x), factor);

				// The distance to the opposite neighbor is the one from there to the pixel.
				sum.Add(rows, -dy, x - dx, JxlPlane.Load(distances.GetSums(i, y - dy) + x - dx), factor);
			}

			sum.Store(to, x);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void Copy(float** rows, float** to, int x)
	{
		JxlPlane.Store(to[0] + x, JxlPlane.Load(rows[3] + x));
		JxlPlane.Store(to[1] + x, JxlPlane.Load(rows[10] + x));
		JxlPlane.Store(to[2] + x, JxlPlane.Load(rows[17] + x));
	}

	private void FilterPixels(float** rows, float** to, float* factors, int width)
	{
		Vector<float> off = new(Off * 0.5f);
		for (int x = 0; x < width; x += Vector<float>.Count)
		{
			Vector<float> factor = JxlPlane.Load(factors + x);
			if (Vector.LessThanAll(factor, off))
			{
				Copy(rows, to, x);
				continue;
			}

			Accumulator sum = new(rows, x);
			sum.Add(rows, -1, x, this.PixelDistance(rows, x, -1, x), factor);
			sum.Add(rows, 0, x - 1, this.PixelDistance(rows, x, 0, x - 1), factor);
			sum.Add(rows, 0, x + 1, this.PixelDistance(rows, x, 0, x + 1), factor);
			sum.Add(rows, 1, x, this.PixelDistance(rows, x, 1, x), factor);
			sum.Store(to, x);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private Vector<float> PixelDistance(float** rows, int x, int dy, int neighborX) =>
		(Distance(rows[3] + x, rows[3 + dy] + neighborX) * this.header.EpfChannelScale[0])
		+ (Distance(rows[10] + x, rows[10 + dy] + neighborX) * this.header.EpfChannelScale[1])
		+ (Distance(rows[17] + x, rows[17 + dy] + neighborX) * this.header.EpfChannelScale[2]);

	/// <summary>
	/// The distances between pixels and their neighbors for the last rows: the sums of the differences of a pixel, the one
	/// above, below, on the left and on the right to those next to the neighbor.
	/// </summary>
	private readonly struct Distances
	{
		private const int RowMask = Scratch.Rows - 1;
		private const int Border = 3;

		private readonly float* differences;
		private readonly float* sums;
		private readonly int stride;

		/// <summary>Initializes a new instance of the <see cref="Distances"/> struct.</summary>
		/// <param name="differences">The memory for the differences of single pixels.</param>
		/// <param name="sums">The memory for the distances.</param>
		/// <param name="stride">The number of samples of a row.</param>
		/// <param name="neighbors">The number of neighbors.</param>
		public Distances(float* differences, float* sums, int stride, int neighbors)
		{
			this.differences = differences;
			this.sums = sums;
			this.stride = stride;
			this.Neighbors = neighbors;
		}

		/// <summary>Gets the number of neighbors.</summary>
		public int Neighbors { get; }

		/// <summary>Returns the distances of a row to a neighbor.</summary>
		/// <param name="neighbor">The index of the neighbor.</param>
		/// <param name="y">The row, one of the last four.</param>
		/// <returns>The distance of the first pixel.</returns>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public float* GetSums(int neighbor, int y) => this.GetRow(this.sums, neighbor, y);

		/// <summary>Computes the differences of the next row, and the distances of a row.</summary>
		/// <param name="rows">The rows around the row.</param>
		/// <param name="y">The row.</param>
		/// <param name="width">The width.</param>
		/// <param name="scales">The weights of the channels.</param>
		/// <param name="hasSums">Whether the differences of the rows y - 1 to y + 1 are there, so that distances can be computed.</param>
		public void AddRow(float** rows, int y, int width, float[] scales, bool hasSums)
		{
			Vector<float> scaleX = new(scales[0]);
			Vector<float> scaleY = new(scales[1]);
			Vector<float> scaleB = new(scales[2]);
			for (int i = 0; i < this.Neighbors; i++)
			{
				int dx = JxlEdgePreservingFilter.Neighbors[2 * i];
				int dy = JxlEdgePreservingFilter.Neighbors[(2 * i) + 1];
				float* next = this.GetRow(this.differences, i, y + 1);
				float** near = rows + 4;
				float** far = near + dy;
				for (int x = -Border; x <= width + 1; x += Vector<float>.Count)
				{
					Vector<float> total = Distance(near[0] + x, far[0] + x + dx) * scaleX;
					total += Distance(near[7] + x, far[7] + x + dx) * scaleY;
					total += Distance(near[14] + x, far[14] + x + dx) * scaleB;
					JxlPlane.Store(next + x, total);
				}

				if (!hasSums)
				{
					continue;
				}

				float* above = this.GetRow(this.differences, i, y - 1);
				float* middle = this.GetRow(this.differences, i, y);
				float* sum = this.GetSums(i, y);
				for (int x = 1 - Border; x <= width; x += Vector<float>.Count)
				{
					Vector<float> total = JxlPlane.Load(middle + x) + JxlPlane.Load(above + x) + JxlPlane.Load(next + x);
					JxlPlane.Store(sum + x, total + JxlPlane.Load(middle + x - 1) + JxlPlane.Load(middle + x + 1));
				}
			}
		}

		private float* GetRow(float* memory, int neighbor, int y) => memory + (((neighbor * Scratch.Rows) + (y & RowMask)) * this.stride) + JxlPlane.Margin;
	}

	/// <summary>The weighted sum of a vector of pixels and their neighbors.</summary>
	private struct Accumulator
	{
		private Vector<float> x;
		private Vector<float> y;
		private Vector<float> b;
		private Vector<float> weight;

		/// <summary>Starts with the pixels themselves.</summary>
		/// <param name="rows">The rows around the pixels.</param>
		/// <param name="position">The first pixel.</param>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public Accumulator(float** rows, int position)
		{
			this.x = JxlPlane.Load(rows[3] + position);
			this.y = JxlPlane.Load(rows[10] + position);
			this.b = JxlPlane.Load(rows[17] + position);
			this.weight = Vector<float>.One;
		}

		/// <summary>Adds neighbors.</summary>
		/// <param name="rows">The rows around the pixels.</param>
		/// <param name="dy">The relative row of the neighbors.</param>
		/// <param name="position">The first neighbor.</param>
		/// <param name="distance">How different the neighbors are.</param>
		/// <param name="factor">The factor of the differences.</param>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Add(float** rows, int dy, int position, Vector<float> distance, Vector<float> factor)
		{
			Vector<float> w = Vector.Max(Vector<float>.Zero, (distance * factor) + Vector<float>.One);
			this.weight += w;
			this.x += w * JxlPlane.Load(rows[3 + dy] + position);
			this.y += w * JxlPlane.Load(rows[10 + dy] + position);
			this.b += w * JxlPlane.Load(rows[17 + dy] + position);
		}

		/// <summary>Writes the averages.</summary>
		/// <param name="to">The target rows.</param>
		/// <param name="position">The first pixel.</param>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public readonly void Store(float** to, int position)
		{
			Vector<float> scale = Vector<float>.One / this.weight;
			JxlPlane.Store(to[0] + position, this.x * scale);
			JxlPlane.Store(to[1] + position, this.y * scale);
			JxlPlane.Store(to[2] + position, this.b * scale);
		}
	}

	/// <summary>The memory of one thread.</summary>
	private sealed class Scratch
	{
		/// <summary>The number of rows kept for each neighbor.</summary>
		public const int Rows = 4;

		/// <summary>Initializes a new instance of the <see cref="Scratch"/> class.</summary>
		/// <param name="width">The width of the planes.</param>
		/// <param name="neighbors">The number of neighbors.</param>
		public Scratch(int width, int neighbors)
		{
			this.Stride = width + (2 * JxlPlane.Margin);
			this.Factors = new float[this.Stride];
			this.Differences = new float[neighbors * Rows * this.Stride];
			this.Sums = new float[neighbors * Rows * this.Stride];
		}

		/// <summary>Gets the number of samples of a row.</summary>
		public int Stride { get; }

		/// <summary>Gets the factors of the distances of a row.</summary>
		public float[] Factors { get; }

		/// <summary>Gets the differences between pixels and their neighbors.</summary>
		public float[] Differences { get; }

		/// <summary>Gets the distances between pixels and their neighbors.</summary>
		public float[] Sums { get; }
	}
}
