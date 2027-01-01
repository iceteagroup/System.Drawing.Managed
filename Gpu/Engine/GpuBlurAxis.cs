// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Gpu;

/// <summary>
/// One axis of a blur on a reduced picture. It gives the pixels of the three boxes of <see cref="BlurPlan"/> to about a
/// level, also near the edges, where every box sees the edges of the result before it.
/// </summary>
internal sealed class GpuBlurAxis
{
	private const int MaxKept = 32;
	private static readonly Dictionary<(int, int, int, bool), GpuBlurAxis> Kept = new();

	private readonly int size;
	private readonly int reduction;
	private readonly bool repeat;
	private readonly Box[] boxes;
	private readonly Box[] exact;
	private readonly int reach;

	private GpuBlurAxis(int size, int box, int reduction, bool repeat)
	{
		this.size = size;
		this.reduction = reduction;
		this.repeat = repeat;
		this.Texels = (size + reduction - 1) / reduction;
		this.Padding = reduction == 1 ? 0 : 1;
		int last = (box & 1) == 0 ? box + 1 : box;

		// The second box of an even size lies one pixel further.
		double shift = (box & 1) == 0 ? 0.5 : 0;
		this.exact = this.boxes = new[] { new Box(box, -shift), new Box(box, shift), new Box(last, 0) };
		if (reduction > 1)
		{
			// The variances of filters in a row add up: the means of the reduction and the lines between the texels blur too.
			double square = reduction * (double)reduction, whole = ((2.0 * ((box * (double)box) - 1)) + ((last * (double)last) - 1)) / 12;
			double size1 = Width((whole - ((square - 1) / 12) - (square / 6)) / 3);
			this.boxes = new[] { new Box(size1, -shift), new Box(size1, shift), new Box(size1, 0) };
		}

		foreach (Box b in this.exact)
		{
			this.reach += Math.Max(b.Before, b.After) + 1;
		}

		// The weights of the texels far from the edges, on one side.
		int side = reduction == 1 ? this.reach : ((this.reach + (reduction / 2)) + reduction - 1) / reduction;
		bool all = this.Texels < (2 * side) + 6;
		this.Near = all ? this.Texels + this.Padding : side;
		this.Far = all ? int.MaxValue : (size / reduction) - side;
		this.Columns = (all ? this.Texels : (2 * side) + 2) + (2 * this.Padding);
		this.Pairs = (side + 1) / 2;
		this.Table = 1 + (2 * this.Pairs);
		int before0 = this.Near + this.Padding, rows = all ? before0 : before0 + this.Texels + this.Padding - this.Far;
		this.Numbers = new float[this.Table + (rows * this.Columns)];
		if (!all)
		{
			double[] middle = new double[this.Columns + 1];
			this.AddRow(side + 1, 1, middle, 1);
			this.Numbers[0] = (float)middle[side];
			for (int i = 0; i < this.Pairs; i++)
			{
				int near = (2 * i) + 1;
				double a = middle[side + near], b = near + 1 <= side ? middle[side + near + 1] : 0;
				this.Numbers[near] = (float)(near + (a + b > 0 ? b / (a + b) : 0));
				this.Numbers[near + 1] = (float)(a + b);
			}
		}

		double[] weights = new double[this.Columns];
		for (int row = 0; row < rows; row++)
		{
			Array.Clear(weights, 0, weights.Length);
			bool end = row >= before0;
			int texel = end ? this.Far + row - before0 : row - this.Padding, first = end ? this.Texels + this.Padding - this.Columns : -this.Padding;
			double place = texel + 0.5, low = 0.5 / reduction, high = (size - 0.5) / reduction;
			if ((place >= low && place <= high) || size < 3)
			{
				this.AddRow(Math.Min(Math.Max(place, low), high) - 0.5, 1, weights, first);
			}
			else
			{
				// Outside the area the result continues as a parabola: the pixels at the edge lie between two texels.
				double step = Math.Min(1, (high - low) / 2), at = place < low ? (low - place) / step : (place - high) / step;
				double edge = (place < low ? low : high) - 0.5;
				step = place < low ? step : -step;
				this.AddRow(edge, (at + 1) * (at + 2) / 2, weights, first);
				this.AddRow(edge + step, -at * (at + 2), weights, first);
				this.AddRow(edge + (2 * step), at * (at + 1) / 2, weights, first);
			}

			for (int column = 0; column < weights.Length; column++)
			{
				this.Numbers[this.Table + (row * this.Columns) + column] = (float)weights[column];
			}
		}
	}

	/// <summary>Gets the texels of the area.</summary>
	public int Texels { get; }

	/// <summary>Gets the texels of the result on both sides of the area.</summary>
	public int Padding { get; }

	/// <summary>Gets the pairs of weights of the texels far from the edges.</summary>
	public int Pairs { get; }

	/// <summary>Gets the first of these texels.</summary>
	public int Near { get; }

	/// <summary>Gets the texel after them.</summary>
	public int Far { get; }

	/// <summary>Gets the weights of every other texel.</summary>
	public int Columns { get; }

	/// <summary>Gets where these weights begin.</summary>
	public int Table { get; }

	/// <summary>Gets all weights.</summary>
	public float[] Numbers { get; }

	/// <summary>Returns the pixels per texel that leave a box some texels wide.</summary>
	public static int Reduction(int box)
	{
		int reduction = box < 8 ? 1 : 2;
		while (reduction * 11 <= box)
		{
			reduction *= 2;
		}

		return reduction;
	}

	/// <summary>Returns the weights for an axis. The caller holds the device.</summary>
	/// <param name="size">The pixels of the area.</param>
	/// <param name="box">The size of the first two boxes.</param>
	/// <param name="reduction">The result of <see cref="Reduction"/>.</param>
	/// <param name="repeat">Whether the edges repeat outside the area.</param>
	public static GpuBlurAxis Get(int size, int box, int reduction, bool repeat)
	{
		if (!Kept.TryGetValue((size, box, reduction, repeat), out GpuBlurAxis? known))
		{
			if (Kept.Count >= MaxKept)
			{
				Kept.Clear();
			}

			known = new GpuBlurAxis(size, box, reduction, repeat);
			Kept.Add((size, box, reduction, repeat), known);
		}

		return known;
	}

	/// <summary>Returns the size of a box of a variance whose ends are parts of pixels.</summary>
	private static double Width(double variance)
	{
		// The variance of 2h + 1 pixels is h (h + 1) / 3.
		int half = (int)((Math.Sqrt(1 + (12 * variance)) - 1) / 2);
		double full = half * (half + 1.0) * ((2 * half) + 1) / 3, end = half + 1;
		return (2 * half) + 1 + (((variance * ((2 * half) + 1)) - full) / ((end * end) - variance));
	}

	/// <summary>Adds the weights of the texels for the result in the middle of a texel, or between two.</summary>
	private void AddRow(double texel, double factor, double[] weights, int firstColumn)
	{
		// The middle is between two pixels, or one pixel without a reduction.
		double place = ((texel + 0.5) * this.reduction) - 0.5;
		int low = Math.Min(Math.Max((int)Math.Floor(place), 0), this.size - 1), high = Math.Min(low + 1, this.size - 1);
		int from = Math.Max(0, low - this.reach - 1), count = Math.Min(this.size, high + this.reach + 2) - from;
		double[] line = this.Spread(this.boxes, place, low, high, from, count);
		if (this.Padding > 0 && !this.repeat)
		{
			// The reduced boxes lose less at the edges.
			double sum = 0, right = 0;
			foreach (double w in line)
			{
				sum += w;
			}

			foreach (double w in this.Spread(this.exact, place, low, high, from, count))
			{
				right += w;
			}

			factor *= sum > 0 ? right / sum : 1;
		}

		// The weight of the pixels at the edges is mostly that of those outside: they have texels of their own.
		if (this.repeat && this.Padding > 0 && this.size > 1)
		{
			if (from == 0 && count > 1)
			{
				Add(-1, line[0] - line[1]);
				line[0] = line[1];
			}

			if (from + count == this.size && count > 1)
			{
				Add(this.Texels, line[count - 1] - line[count - 2]);
				line[count - 1] = line[count - 2];
			}
		}

		// Any other texel is the sum of its pixels, divided by the number of a whole one.
		for (int i = 0; i < count;)
		{
			int cell = (from + i) / this.reduction, pixels = Math.Min((cell + 1) * this.reduction, this.size) - (cell * this.reduction), stop = Math.Min((cell * this.reduction) + pixels - from, count);
			double sum = 0;
			for (; i < stop; i++)
			{
				sum += line[i];
			}

			Add(cell, sum * this.reduction / pixels);
		}

		void Add(int cell, double weight)
		{
			if (cell >= firstColumn && cell - firstColumn < weights.Length)
			{
				weights[cell - firstColumn] += factor * weight;
			}
		}
	}

	/// <summary>Returns what every pixel gives to a result, from the last box to the first.</summary>
	private double[] Spread(Box[] all, double place, int low, int high, int from, int count)
	{
		double[] line = new double[count + 1], next = new double[count + 1];
		line[low - from] = 1 - (place - low);
		line[high - from] += place - low;
		for (int b = all.Length - 1; b >= 0; b--)
		{
			Box box = all[b];
			Array.Clear(next, 0, next.Length);
			double atFirst = 0, atLast = 0;
			for (int i = 0; i < count; i++)
			{
				double w = line[i] / box.Size;
				if (w < 1e-12)
				{
					// What the sums leave behind a box is not exactly zero.
					continue;
				}

				int x = from + i, start = x - box.Before, stop = x + box.After;
				atFirst += w * (Math.Max(0, -start) + (start < 1 ? box.First : 0));
				atLast += w * (Math.Max(0, stop - this.size + 1) + (stop + 1 >= this.size ? box.Last : 0));
				if (start > 0 && box.First > 0)
				{
					next[start - 1 - from] += w * box.First;
					next[start - from] -= w * box.First;
				}

				if (stop + 1 < this.size && box.Last > 0)
				{
					next[stop + 1 - from] += w * box.Last;
					next[stop + 2 - from] -= w * box.Last;
				}

				next[Math.Max(start, 0) - from] += w;
				next[Math.Min(stop, this.size - 1) + 1 - from] -= w;
			}

			for (int i = 1; i <= count; i++)
			{
				next[i] += next[i - 1];
			}

			// Transparent pixels outside give nothing.
			if (this.repeat && atFirst > 0)
			{
				next[0] += atFirst;
			}

			if (this.repeat && atLast > 0)
			{
				next[count - 1] += atLast;
			}

			next[count] = 0;
			(line, next) = (next, line);
		}

		return line;
	}

	/// <summary>A mean of pixels: the whole ones before and after the pixel, and the parts of the next ones.</summary>
	private readonly struct Box
	{
		public Box(double size, double shift)
		{
			double before = ((size - 1) / 2) - shift, after = ((size - 1) / 2) + shift;
			this.Size = size;
			this.Before = (int)Math.Floor(before);
			this.After = (int)Math.Floor(after);
			this.First = before - this.Before;
			this.Last = after - this.After;
		}

		public double Size { get; }

		public int Before { get; }

		public int After { get; }

		public double First { get; }

		public double Last { get; }
	}
}
