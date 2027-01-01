// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Numerics;

namespace System.Drawing.Barcodes;

/// <summary>
/// A picture in shades of gray, or the same picture less the limit between dark and light at each place: then values below
/// 128 are dark.
/// </summary>
/// <remarks>
/// The distance from the limit is kept, not only dark or light, so that the edges of bars are found between two pixels.
/// Positions are continuous: the center of the first pixel is at 0.5.
/// </remarks>
internal sealed class LevelImage
{
	private readonly byte[] values;

	private LevelImage(int width, int height, byte[] values)
	{
		this.Width = width;
		this.Height = height;
		this.values = values;
	}

	/// <summary>Gets the width in pixels.</summary>
	public int Width { get; }

	/// <summary>Gets the height in pixels.</summary>
	public int Height { get; }

	/// <summary>Converts a picture to shades of gray, on white where it is transparent.</summary>
	/// <param name="source">The picture.</param>
	/// <returns>The gray picture.</returns>
	public static LevelImage Create(PixelBuffer source)
	{
		byte[] values = new byte[checked(source.Width * source.Height)];
		uint[] row = new uint[source.Width];
		for (int y = 0; y < source.Height; y++)
		{
			PixelConverter.ToPArgb(source.Layout, source.Row(y), 0, source.PaletteSpan, row);
			Span<byte> target = values.AsSpan(y * source.Width, source.Width);
			for (int x = 0; x < target.Length; x++)
			{
				uint p = row[x];
				uint gray = (((p >> 16) & 0xFF) * 77) + (((p >> 8) & 0xFF) * 151) + ((p & 0xFF) * 28) + 128;
				target[x] = (byte)((gray >> 8) + 255 - (p >> 24));
			}
		}

		return new LevelImage(source.Width, source.Height, values);
	}

	/// <summary>Returns the picture with dark and light exchanged.</summary>
	/// <returns>The new picture.</returns>
	public LevelImage Invert()
	{
		byte[] result = new byte[this.values.Length];
		for (int i = 0; i < result.Length; i++)
		{
			result[i] = (byte)~this.values[i];
		}

		return new LevelImage(this.Width, this.Height, result);
	}

	/// <summary>Returns the picture at half the size, each pixel the mean of four.</summary>
	/// <returns>The new picture.</returns>
	public LevelImage Halve()
	{
		int width = this.Width / 2, height = this.Height / 2;
		byte[] result = new byte[width * height];
		for (int y = 0; y < height; y++)
		{
			ReadOnlySpan<byte> first = this.Row(2 * y), second = this.Row((2 * y) + 1);
			Span<byte> target = result.AsSpan(y * width, width);
			for (int x = 0; x < target.Length; x++)
			{
				target[x] = (byte)((first[2 * x] + first[(2 * x) + 1] + second[2 * x] + second[(2 * x) + 1] + 2) >> 2);
			}
		}

		return new LevelImage(width, height, result);
	}

	/// <summary>Returns the picture with stronger edges, which brings back narrow bars that blur has closed (unsharp masking).</summary>
	/// <returns>The new picture.</returns>
	public LevelImage Sharpen()
	{
		const int Reach = 3;
		const int Strength = 3;
		int width = this.Width, height = this.Height;
		byte[] result = new byte[this.values.Length];
		int[] columns = new int[width];
		for (int y = -Reach; y < Reach; y++)
		{
			ReadOnlySpan<byte> row = this.Row(Math.Min(height - 1, Math.Max(0, y)));
			for (int x = 0; x < width; x++)
			{
				columns[x] += row[x];
			}
		}

		for (int y = 0; y < height; y++)
		{
			// The sums of the columns of a square around each pixel, and then of the square.
			ReadOnlySpan<byte> enter = this.Row(Math.Min(height - 1, y + Reach)), leave = this.Row(Math.Max(0, y - Reach)), row = this.Row(y);
			for (int x = 0; x < width; x++)
			{
				columns[x] += enter[x];
			}

			int sum = 0;
			for (int x = -Reach; x < Reach; x++)
			{
				sum += columns[Math.Min(width - 1, Math.Max(0, x))];
			}

			Span<byte> target = result.AsSpan(y * width, width);
			const int Area = ((2 * Reach) + 1) * ((2 * Reach) + 1);
			for (int x = 0; x < width; x++)
			{
				sum += columns[Math.Min(width - 1, x + Reach)];
				target[x] = (byte)Math.Min(255, Math.Max(0, row[x] + (Strength * (row[x] - (sum / Area)))));
				sum -= columns[Math.Max(0, x - Reach)];
			}

			for (int x = 0; x < width; x++)
			{
				columns[x] -= leave[x];
			}
		}

		return new LevelImage(width, height, result);
	}

	/// <summary>Returns a row.</summary>
	/// <param name="y">The row, from 0.</param>
	/// <returns>Its values.</returns>
	public ReadOnlySpan<byte> Row(int y) => this.values.AsSpan(y * this.Width, this.Width);

	/// <summary>Returns a value indicating whether a pixel is dark. Everything outside the picture is light.</summary>
	/// <param name="x">The column.</param>
	/// <param name="y">The row.</param>
	/// <returns>Whether it is dark.</returns>
	public bool IsDark(int x, int y) => (uint)x < (uint)this.Width && (uint)y < (uint)this.Height && this.values[(y * this.Width) + x] < 128;

	/// <summary>Returns the value at a position, interpolated between the four pixels around it.</summary>
	/// <param name="position">The position.</param>
	/// <returns>The value: 255 outside the picture.</returns>
	public float Sample(Vector2 position)
	{
		float x = position.X - 0.5F, y = position.Y - 0.5F;
		if (!(x > -1 && y > -1 && x < this.Width && y < this.Height))
		{
			return 255;
		}

		int left = (int)(x + 1) - 1, top = (int)(y + 1) - 1;
		float fx = x - left, fy = y - top;
		if (left >= 0 && top >= 0 && left + 1 < this.Width && top + 1 < this.Height)
		{
			int i = (top * this.Width) + left;
			byte[] v = this.values;
			float upper = v[i] + (fx * (v[i + 1] - v[i]));
			float lower = v[i + this.Width] + (fx * (v[i + this.Width + 1] - v[i + this.Width]));
			return upper + (fy * (lower - upper));
		}

		float a = this.Value(left, top), b = this.Value(left + 1, top), c = this.Value(left, top + 1), d = this.Value(left + 1, top + 1);
		a += fx * (b - a);
		c += fx * (d - c);
		return a + (fy * (c - a));
	}

	/// <summary>Gets the values along a line in the picture, one pixel apart.</summary>
	/// <param name="from">The first position, in the picture.</param>
	/// <param name="direction">The step.</param>
	/// <param name="samples">Gets the values. Those at the edge are the values of the last whole pixels.</param>
	public void Sample(Vector2 from, Vector2 direction, Span<float> samples)
	{
		int width = this.Width, lastX = (width - 1) << 8, lastY = (this.Height - 1) << 8;
		byte[] v = this.values;
		float startX = (from.X - 0.5F) * 256, startY = (from.Y - 0.5F) * 256, stepX = direction.X * 256, stepY = direction.Y * 256;
		for (int i = 0; i < samples.Length; i++)
		{
			int x = Math.Min(lastX, Math.Max(0, (int)(startX + (i * stepX)))), y = Math.Min(lastY, Math.Max(0, (int)(startY + (i * stepY))));
			int index = ((y >> 8) * width) + (x >> 8);
			int fx = x & 0xFF, fy = y & 0xFF;
			int right = fx == 0 ? 0 : 1, below = fy == 0 ? 0 : width;
			int upper = (v[index] * (256 - fx)) + (v[index + right] * fx), lower = (v[index + below] * (256 - fx)) + (v[index + below + right] * fx);
			samples[i] = ((upper * (256 - fy)) + (lower * fy)) * (1F / 65536);
		}
	}

	/// <summary>
	/// Finds the limit that divides all pixels best into dark and light ones: that with the largest variance between the two
	/// (Otsu, 1979).
	/// </summary>
	/// <param name="contrast">The difference of the means of the dark and the light pixels.</param>
	/// <returns>The limit: lower values are dark.</returns>
	public int FindLimit(out int contrast)
	{
		long[] counts = new long[256];
		foreach (byte value in this.values)
		{
			counts[value]++;
		}

		double all = 0;
		for (int i = 0; i < 256; i++)
		{
			all += (double)i * counts[i];
		}

		double best = -1, sum = 0;
		long below = 0;
		int first = 128, last = 128;
		contrast = 0;
		for (int i = 1; i < 256; i++)
		{
			below += counts[i - 1];
			sum += (double)(i - 1) * counts[i - 1];
			long above = this.values.Length - below;
			if (below == 0 || above == 0)
			{
				continue;
			}

			double difference = ((all - sum) / above) - (sum / below);
			double variance = difference * difference * below * above;
			if (variance > best * (1 + 1e-9))
			{
				best = variance;
				first = last = i;
				contrast = (int)difference;
			}
			else if (variance >= best * (1 - 1e-9))
			{
				last = i;
			}
		}

		// Without any pixel between the dark and the light ones, the middle is best for the edges.
		return (first + last + 1) / 2;
	}

	/// <summary>Returns the picture less one limit for all pixels.</summary>
	/// <param name="limit">The limit.</param>
	/// <returns>The new picture, in which values below 128 are dark.</returns>
	public LevelImage ApplyLimit(int limit)
	{
		byte[] table = new byte[256];
		for (int i = 0; i < table.Length; i++)
		{
			table[i] = (byte)Math.Min(255, Math.Max(0, i + 128 - limit));
		}

		byte[] result = new byte[this.values.Length];
		for (int i = 0; i < result.Length; i++)
		{
			result[i] = table[this.values[i]];
		}

		return new LevelImage(this.Width, this.Height, result);
	}

	/// <summary>
	/// Returns the picture less the limit of each neighbourhood, halfway between its darkest and its lightest place. That reads
	/// pictures with shadows and uneven light.
	/// </summary>
	/// <returns>The new picture, in which values below 128 are dark.</returns>
	public LevelImage ApplyLocalLimits()
	{
		const int Reach = 2;
		int size = Math.Max(4, Math.Min(this.Width, this.Height) / 40);
		int columns = (this.Width + size - 1) / size, rows = (this.Height + size - 1) / size;
		int leastContrast = Math.Max(24, 10 * this.FindNoise());
		byte[] low = new byte[columns * rows], high = new byte[columns * rows];
		for (int row = 0; row < rows; row++)
		{
			Span<byte> lows = low.AsSpan(row * columns, columns), highs = high.AsSpan(row * columns, columns);
			lows.Fill(255);
			for (int y = row * size; y < Math.Min(this.Height, (row + 1) * size); y++)
			{
				ReadOnlySpan<byte> line = this.Row(y);
				for (int column = 0; column < columns; column++)
				{
					int start = column * size;
					byte least = lows[column], most = highs[column];
					foreach (byte value in line.Slice(start, Math.Min(size, line.Length - start)))
					{
						least = Math.Min(least, value);
						most = Math.Max(most, value);
					}

					lows[column] = least;
					highs[column] = most;
				}
			}
		}

		float[] limits = new float[columns * rows];
		for (int row = 0; row < rows; row++)
		{
			for (int column = 0; column < columns; column++)
			{
				int least = 255, most = 0;
				for (int y = Math.Max(0, row - Reach); y <= Math.Min(rows - 1, row + Reach); y++)
				{
					for (int x = Math.Max(0, column - Reach); x <= Math.Min(columns - 1, column + Reach); x++)
					{
						least = Math.Min(least, low[(y * columns) + x]);
						most = Math.Max(most, high[(y * columns) + x]);
					}
				}

				// A place without contrast is paper, not ink.
				limits[(row * columns) + column] = most - least >= leastContrast ? (least + most + 1) / 2F : least / 2F;
			}
		}

		byte[] result = new byte[this.values.Length];
		float[] across = new float[columns];
		for (int y = 0; y < this.Height; y++)
		{
			float v = ((y + 0.5F) / size) - 0.5F;
			int upper = Math.Min(rows - 1, Math.Max(0, (int)v)), lower = Math.Min(rows - 1, upper + 1);
			float down = Math.Min(1, Math.Max(0, v - upper));
			for (int column = 0; column < columns; column++)
			{
				float a = limits[(upper * columns) + column];
				across[column] = a + (down * (limits[(lower * columns) + column] - a));
			}

			ReadOnlySpan<byte> source = this.Row(y);
			Span<byte> target = result.AsSpan(y * this.Width, this.Width);
			float step = 1F / size;
			for (int x = 0; x < target.Length; x++)
			{
				float h = ((x + 0.5F) * step) - 0.5F;
				int left = Math.Min(columns - 1, Math.Max(0, (int)h)), right = Math.Min(columns - 1, left + 1);
				float part = Math.Min(1, Math.Max(0, h - left));
				float limit = across[left] + (part * (across[right] - across[left]));
				target[x] = (byte)Math.Min(255, Math.Max(0, source[x] + 128 - (int)(limit + 0.5F)));
			}
		}

		return new LevelImage(this.Width, this.Height, result);
	}

	/// <summary>Returns the difference between two neighbours that a third of the pixels do not have: 0 in drawings, more in photos.</summary>
	private int FindNoise()
	{
		int[] counts = new int[256];
		int all = 0;
		for (int y = 0; y < this.Height; y += 4)
		{
			ReadOnlySpan<byte> row = this.Row(y);
			for (int x = 1; x < row.Length; x++)
			{
				counts[Math.Abs(row[x] - row[x - 1])]++;
			}

			all += row.Length - 1;
		}

		int noise = 0;
		for (int sum = counts[0]; sum < all / 3 && noise < 255; sum += counts[noise])
		{
			noise++;
		}

		return noise;
	}

	private byte Value(int x, int y) => (uint)x < (uint)this.Width && (uint)y < (uint)this.Height ? this.values[(y * this.Width) + x] : (byte)255;
}
