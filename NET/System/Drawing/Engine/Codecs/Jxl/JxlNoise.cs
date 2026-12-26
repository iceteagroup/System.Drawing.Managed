// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.Drawing.Engine.Pixels;
using System.Numerics;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>The synthetic film grain of a frame (ISO/IEC 18181-1, K.5).</summary>
internal sealed unsafe class JxlNoise
{
	private const int StrengthCount = 8;
	private const int Generators = 8;
	private const int BatchSize = Generators * 2;

	private readonly float[] strengths = new float[StrengthCount];

	private JxlNoise()
	{
	}

	/// <summary>Reads the noise parameters of a frame.</summary>
	/// <param name="reader">The reader.</param>
	/// <returns>The parameters.</returns>
	public static JxlNoise Read(JxlBitReader reader)
	{
		JxlNoise noise = new();
		for (int i = 0; i < StrengthCount; i++)
		{
			noise.strengths[i] = reader.ReadBits(10) / 1024f;
		}

		return noise;
	}

	/// <summary>Adds the noise to the color planes.</summary>
	/// <param name="planes">The planes: X, Y and B.</param>
	/// <param name="groupSize">The size of the tiles the random numbers are generated in.</param>
	/// <param name="visibleFrame">The number of shown frames up to this one.</param>
	/// <param name="hiddenFrame">The number of hidden frames since the last shown one.</param>
	/// <param name="yToX">The share of Y in X.</param>
	/// <param name="yToB">The share of Y in B.</param>
	public void Add(JxlPlane[] planes, int groupSize, uint visibleFrame, uint hiddenFrame, float yToX, float yToB)
	{
		if (Array.TrueForAll(this.strengths, s => Math.Abs(s) <= 1e-3f))
		{
			return;
		}

		int width = planes[0].Width;
		int height = planes[0].Height;
		JxlPlane[] random = { new(width, height), new(width, height), new(width, height) };
		int columns = (width + groupSize - 1) / groupSize;
		int rows = (height + groupSize - 1) / groupSize;
		ParallelRows.For(0, columns * rows, (long)groupSize * groupSize, tile =>
		{
			int x = (tile % columns) * groupSize;
			int y = (tile / columns) * groupSize;
			RandomGenerator generator = new(visibleFrame, hiddenFrame, (uint)x, (uint)y);
			Rectangle area = new(x, y, Math.Min(groupSize, width - x), Math.Min(groupSize, height - y));
			foreach (JxlPlane plane in random)
			{
				generator.Fill(plane, area);
			}
		});

		for (int c = 0; c < 3; c++)
		{
			random[c] = Sharpen(random[c]);
		}

		ParallelRows.For(0, height, width * 4L, y => this.AddRow(planes, random, y, yToX, yToB));
	}

	/// <summary>Subtracts the average of the neighbors, which leaves the high frequencies.</summary>
	private static JxlPlane Sharpen(JxlPlane source)
	{
		JxlPlane target = new(source.Width, source.Height);
		source.ExtendRows(2);
		ParallelRows.For(0, source.Height, source.Width * 6L, y =>
		{
			fixed (float* sourceSamples = source.Samples, targetSamples = target.Samples)
			{
				float** rows = stackalloc float*[5];
				for (int i = 0; i < 5; i++)
				{
					rows[i] = sourceSamples + source.MirroredStart(y - 2 + i) - 2;
				}

				float* to = targetSamples + target.Start(y);
				for (int x = 0; x < source.Width; x += Vector<float>.Count)
				{
					Vector<float> sum = Vector<float>.Zero;
					for (int i = 0; i < 25; i++)
					{
						if (i != 12)
						{
							sum += JxlPlane.Load(rows[i / 5] + x + (i % 5));
						}
					}

					JxlPlane.Store(to + x, (sum * 0.16f) - (JxlPlane.Load(rows[2] + x + 2) * 3.84f));
				}
			}
		});
		return target;
	}

	private float Strength(float intensity)
	{
		float position = Math.Max(0, intensity * (StrengthCount - 2));
		int index = position >= StrengthCount - 1 ? StrengthCount - 2 : (int)position;
		float fraction = position >= StrengthCount - 1 ? 1 : position - index;
		float strength = ((this.strengths[index + 1] - this.strengths[index]) * fraction) + this.strengths[index];
		return Math.Max(0, Math.Min(1, strength));
	}

	private void AddRow(JxlPlane[] planes, JxlPlane[] random, int y, float yToX, float yToB)
	{
		const float Scale = 0.22f;
		const float OwnShare = 1f / 128;
		const float CommonShare = 127f / 128;
		Span<float> rowX = planes[0].Row(y);
		Span<float> rowY = planes[1].Row(y);
		Span<float> rowB = planes[2].Row(y);
		ReadOnlySpan<float> randomRed = random[0].Row(y);
		ReadOnlySpan<float> randomGreen = random[1].Row(y);
		ReadOnlySpan<float> randomCommon = random[2].Row(y);
		for (int x = 0; x < rowX.Length; x++)
		{
			float common = randomCommon[x] * Scale * CommonShare;
			float red = this.Strength((rowY[x] + rowX[x]) * 0.5f) * ((OwnShare * (randomRed[x] * Scale)) + common);
			float green = this.Strength((rowY[x] - rowX[x]) * 0.5f) * ((OwnShare * (randomGreen[x] * Scale)) + common);
			rowX[x] += (yToX * (red + green)) + (red - green);
			rowY[x] += red + green;
			rowB[x] += yToB * (red + green);
		}
	}

	/// <summary>Eight xorshift128+ generators side by side.</summary>
	private struct RandomGenerator
	{
		private const ulong SeedOffset = 0x9E3779B97F4A7C15;

		private readonly ulong[] state0 = new ulong[Generators];
		private readonly ulong[] state1 = new ulong[Generators];

		public RandomGenerator(uint seed1, uint seed2, uint seed3, uint seed4)
		{
			this.state0[0] = SplitMix((((ulong)seed1 << 32) + seed2) + SeedOffset);
			this.state1[0] = SplitMix((((ulong)seed3 << 32) + seed4) + SeedOffset);
			for (int i = 1; i < Generators; i++)
			{
				this.state0[i] = SplitMix(this.state0[i - 1]);
				this.state1[i] = SplitMix(this.state1[i - 1]);
			}
		}

		/// <summary>Fills an area with random numbers of 1 to 2.</summary>
		/// <param name="plane">The plane.</param>
		/// <param name="area">The area.</param>
		public readonly void Fill(JxlPlane plane, Rectangle area)
		{
			Span<uint> batch = stackalloc uint[BatchSize];
			for (int y = area.Top; y < area.Bottom; y++)
			{
				Span<float> row = plane.Row(y).Slice(area.X, area.Width);
				for (int x = 0; x < row.Length; x += BatchSize)
				{
					this.Next(batch);
					for (int i = 0; i < BatchSize && x + i < row.Length; i++)
					{
						uint bits = (batch[i] >> 9) | 0x3F800000;
						row[x + i] = *(float*)&bits;
					}
				}
			}
		}

		private static ulong SplitMix(ulong z)
		{
			z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9;
			z = (z ^ (z >> 27)) * 0x94D049BB133111EB;
			return z ^ (z >> 31);
		}

		private readonly void Next(Span<uint> batch)
		{
			for (int i = 0; i < Generators; i++)
			{
				ulong s1 = this.state0[i];
				ulong s0 = this.state1[i];
				ulong bits = s1 + s0;
				this.state0[i] = s0;
				s1 ^= s1 << 23;
				this.state1[i] = s1 ^ s0 ^ (s1 >> 18) ^ (s0 >> 5);
				batch[2 * i] = (uint)bits;
				batch[(2 * i) + 1] = (uint)(bits >> 32);
			}
		}
	}
}
