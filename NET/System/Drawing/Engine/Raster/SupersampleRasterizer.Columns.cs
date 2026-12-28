// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Pixels;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;
#endif

namespace System.Drawing.Engine.Raster;

/// <content>
/// Shapes that cross every sample row a few times (rectangles, ellipses, strokes, most polygons): the crossings of each
/// sample row are collected edge by edge, without ordering the edges or keeping a list of active ones.
/// </content>
/// <remarks>
/// A crossing is kept as the first sample column at or right of it (computed as <see cref="AccumulateSubRow"/> does)
/// and the winding of its edge. Sorting those columns instead of the coordinates gives the same samples: crossings with
/// the same column have no sample between them, whatever their order.
/// </remarks>
internal sealed partial class SupersampleRasterizer
{
	/// <summary>The most crossings of a sample row; shapes with more are swept.</summary>
	private const int MaxColumns = 16;

	/// <summary>The most pixel rows collected at once.</summary>
	private const int MaxColumnRows = 1 << 12;

	// Crossing j of sample row q is crossings[(j * sampleRows) + q]: (column << 1) | (1 for an edge that goes up).
	private int[] crossings = Array.Empty<int>();
	private byte[] crossingCount = Array.Empty<byte>();

	/// <summary>
	/// Rasterizes the edges as <see cref="Sweep"/> does. Returns false, having emitted nothing, when a sample row has
	/// more than <see cref="MaxColumns"/> crossings or the shape is very tall.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private bool TrySweepColumns<TSink>(long firstRow, long lastRow, ref TSink sink)
		where TSink : ICoverageSink
	{
		if (lastRow - firstRow >= MaxColumnRows)
		{
			return false;
		}

		int rows = (int)(lastRow - firstRow) + 1;
		int sampleRows = rows * SubRows;
		if (this.crossingCount.Length < sampleRows)
		{
			this.crossingCount = new byte[Math.Max(sampleRows, 256)];
		}

		if (!this.CollectColumns(firstRow, sampleRows))
		{
			return false;
		}

		ref byte count = ref ArrayCompat.GetDataReference(this.crossingCount);
		for (int row = 0; row < rows; row++)
		{
			int q = row * SubRows;
			uint counts = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref count, q));
			if (counts == 0)
			{
				continue;
			}

			int minPixel = int.MaxValue, maxEnd = -1;
			if (!this.AccumulateColumns(q, sampleRows, counts, ref minPixel, ref maxEnd))
			{
				for (int k = 0; k < SubRows; k++)
				{
					this.AccumulateSubRowColumns(q + k, sampleRows, Unsafe.Add(ref count, q + k), ref minPixel, ref maxEnd);
				}
			}

			if (maxEnd >= 0)
			{
				this.EmitRow((int)(firstRow + row), minPixel, maxEnd, ref sink);
			}
		}

		return true;
	}

	/// <summary>Collects the crossings of the edges with the sample rows; false when a row has too many.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private bool CollectColumns(long firstRow, int sampleRows)
	{
		int capacity = Math.Min(this.crossings.Length / sampleRows, MaxColumns);
		if (capacity < 4)
		{
			this.crossings = new int[4 * sampleRows];
			capacity = 4;
		}

		Array.Clear(this.crossingCount, 0, sampleRows);
		ref byte count = ref ArrayCompat.GetDataReference(this.crossingCount);
		ref int columns = ref ArrayCompat.GetDataReference(this.crossings);

		// The sample rows are quarters of a pixel, exact: row q is at first + q / 4.
		double first = SampleY(firstRow, 0, (float)this.center);
		double origin = this.left + this.center - 0.5;
		double limit = (double)(this.right - this.left) * SubColumns;
		int n = this.edgeCount;
		ref Edge edges = ref ArrayCompat.GetDataReference(this.edges);
		for (int i = 0; i < n; i++)
		{
			ref Edge e = ref Unsafe.Add(ref edges, i);
			int q = FirstSampleRow(e.Y0, first, sampleRows), end = FirstSampleRow(e.Y1, first, sampleRows);
			if (q >= end)
			{
				continue;
			}

			double x0 = e.X0, y0 = e.Y0, slope = e.DxDy;
			int up = e.Winding < 0 ? 1 : 0;
			while (q < end)
			{
#if NET
				if (end - q >= SubRows && SimdMath.UseVector128 && (AdvSimd.Arm64.IsSupported || Sse41.IsSupported))
				{
					// Four sample rows at a time, where they have the same number of crossings so far.
					ref byte counts = ref Unsafe.Add(ref count, q);
					uint c4 = Unsafe.ReadUnaligned<uint>(ref counts), c = c4 & 0xFF;
					if (c4 == c * 0x01010101u && c < (uint)capacity)
					{
						Vector128<int> g4 = SampleColumns(first + (q * (1.0 / SubRows)), x0, y0, slope, origin, limit);
						(Vector128.ShiftLeft(g4, 1) | Vector128.Create(up)).StoreUnsafe(ref columns, (nuint)(((int)c * sampleRows) + q));
						Unsafe.WriteUnaligned(ref counts, c4 + 0x01010101u);
						q += SubRows;
						continue;
					}
				}
#endif

				double x = x0 + (((first + (q * (1.0 / SubRows))) - y0) * slope);
				double g = Math.Ceiling(((x - origin) * SubColumns) - SampleOffsetX);
				g = g > 0 ? g : 0;
				g = g < limit ? g : limit;
				int j = Unsafe.Add(ref count, q);
				if (j >= capacity)
				{
					if (capacity >= MaxColumns)
					{
						return false;
					}

					capacity = Math.Min(capacity * 2, MaxColumns);
					Array.Resize(ref this.crossings, capacity * sampleRows);
					columns = ref ArrayCompat.GetDataReference(this.crossings);
				}

				Unsafe.Add(ref columns, (j * sampleRows) + q) = ((int)g << 1) | up;
				Unsafe.Add(ref count, q) = (byte)(j + 1);
				q++;
			}
		}

		return true;
	}

	/// <summary>
	/// Writes the sample columns of the edge from <paramref name="a"/> down to <paramref name="b"/> in the sample rows
	/// <paramref name="q"/> to <paramref name="end"/>, computed as for the edges of a shape.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal static void CollectColumns(ref int columns, int q, int end, PointF a, PointF b, double first, double origin, double limit)
	{
		double x0 = a.X, y0 = a.Y, slope = ((double)b.X - x0) / ((double)b.Y - y0);
#if NET
		if (SimdMath.UseVector128 && (AdvSimd.Arm64.IsSupported || Sse41.IsSupported))
		{
			for (; q <= end - SubRows; q += SubRows)
			{
				SampleColumns(first + (q * (1.0 / SubRows)), x0, y0, slope, origin, limit).StoreUnsafe(ref columns, (nuint)q);
			}
		}
#endif

		for (; q < end; q++)
		{
			double x = x0 + (((first + (q * (1.0 / SubRows))) - y0) * slope);
			double g = Math.Ceiling(((x - origin) * SubColumns) - SampleOffsetX);
			g = g > 0 ? g : 0;
			Unsafe.Add(ref columns, q) = (int)(g < limit ? g : limit);
		}
	}

#if NET
	/// <summary>
	/// Computes the sample columns of an edge in the four sample rows from <paramref name="y"/> down, with the same
	/// operations as for one row (limiting to whole columns before or after rounding up is the same).
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector128<int> SampleColumns(double y, double x0, double y0, double slope, double origin, double limit)
	{
		if (Avx.IsSupported && SimdMath.UseNative)
		{
			Vector256<double> rows = Vector256.Create(y) + Vector256.Create(0, 1.0 / SubRows, 2.0 / SubRows, 3.0 / SubRows);
			Vector256<double> x = Vector256.Create(x0) + ((rows - Vector256.Create(y0)) * Vector256.Create(slope));
			Vector256<double> g = Avx.Ceiling(((x - Vector256.Create(origin)) * Vector256.Create((double)SubColumns)) - Vector256.Create(SampleOffsetX));
			return Avx.ConvertToVector128Int32WithTruncation(Avx.Min(Avx.Max(g, Vector256<double>.Zero), Vector256.Create(limit)));
		}

		Vector128<double> top = Vector128.Create(y) + Vector128.Create(0, 1.0 / SubRows);
		Vector128<double> bottom = Vector128.Create(y) + Vector128.Create(2.0 / SubRows, 3.0 / SubRows);
		Vector128<double> xt = Vector128.Create(x0) + ((top - Vector128.Create(y0)) * Vector128.Create(slope));
		Vector128<double> xb = Vector128.Create(x0) + ((bottom - Vector128.Create(y0)) * Vector128.Create(slope));
		Vector128<double> gt = ((xt - Vector128.Create(origin)) * Vector128.Create((double)SubColumns)) - Vector128.Create(SampleOffsetX);
		Vector128<double> gb = ((xb - Vector128.Create(origin)) * Vector128.Create((double)SubColumns)) - Vector128.Create(SampleOffsetX);
		if (AdvSimd.Arm64.IsSupported)
		{
			Vector128<double> max = Vector128.Create(limit);
			gt = AdvSimd.Arm64.Min(AdvSimd.Arm64.Max(gt, Vector128<double>.Zero), max);
			gb = AdvSimd.Arm64.Min(AdvSimd.Arm64.Max(gb, Vector128<double>.Zero), max);
			return AdvSimd.Arm64.UnzipEven(
				AdvSimd.Arm64.ConvertToInt64RoundToPositiveInfinity(gt).AsInt32(),
				AdvSimd.Arm64.ConvertToInt64RoundToPositiveInfinity(gb).AsInt32());
		}

		gt = Sse2.Min(Sse2.Max(Sse41.Ceiling(gt), Vector128<double>.Zero), Vector128.Create(limit));
		gb = Sse2.Min(Sse2.Max(Sse41.Ceiling(gb), Vector128<double>.Zero), Vector128.Create(limit));
		return Sse2.UnpackLow(Sse2.ConvertToVector128Int32WithTruncation(gt).AsInt64(), Sse2.ConvertToVector128Int32WithTruncation(gb).AsInt64()).AsInt32();
	}
#endif

	/// <summary>Gets the first sample row at or below <paramref name="y"/>, limited to 0 to <paramref name="sampleRows"/>.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal static int FirstSampleRow(double y, double first, int sampleRows)
	{
		double estimate = Math.Ceiling((y - first) * SubRows);
		if (!(estimate > 0))
		{
			// y - first can round to 0 for a y just below the first row.
			return y > first ? 1 : 0;
		}

		if (estimate >= sampleRows)
		{
			return sampleRows;
		}

		int q = (int)estimate;
		return first + (q * (1.0 / SubRows)) < y ? q + 1 : q;
	}

	/// <summary>
	/// Adds the samples of the four sub-rows of a pixel row together, when they have the same number of crossings, with
	/// the same windings from left to right; false, having added nothing, when they do not.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private bool AccumulateColumns(int q, int sampleRows, uint counts, ref int minPixel, ref int maxEnd)
	{
#if NET
		int n = (int)(counts & 0xFF);
		if (!SimdMath.UseVector128 || counts != (uint)n * 0x01010101u || n > 8)
		{
			return false;
		}

		ref int columns = ref Unsafe.Add(ref ArrayCompat.GetDataReference(this.crossings), q);
		if (n == 2)
		{
			// The two edges have opposite windings: the fill lies between them, whichever is on the left.
			Vector128<int> a = Vector128.LoadUnsafe(ref columns), b = Vector128.LoadUnsafe(ref columns, (nuint)sampleRows);
			this.AddColumns(Vector128.ShiftRightLogical(Vector128.Min(a, b), 1), 1, ref minPixel, ref maxEnd);
			this.AddColumns(Vector128.ShiftRightLogical(Vector128.Max(a, b), 1), -1, ref minPixel, ref maxEnd);
			return true;
		}

		// Sorts the four sub-rows side by side.
		Span<Vector128<int>> sorted = stackalloc Vector128<int>[8];
		ref Vector128<int> s = ref MemoryMarshal.GetReference(sorted);
		for (int j = 0; j < n; j++)
		{
			Vector128<int> v = Vector128.LoadUnsafe(ref columns, (nuint)(j * sampleRows));
			for (int i = 0; i < j; i++)
			{
				Vector128<int> w = Unsafe.Add(ref s, i);
				Unsafe.Add(ref s, i) = Vector128.Min(v, w);
				v = Vector128.Max(v, w);
			}

			Unsafe.Add(ref s, j) = v;
		}

		Vector128<int> one = Vector128<int>.One, differs = Vector128<int>.Zero;
		for (int j = 0; j < n; j++)
		{
			Vector128<int> v = Unsafe.Add(ref s, j) & one;
			differs |= v ^ Vector128.Create(v.ToScalar());
		}

		if (differs != Vector128<int>.Zero)
		{
			return false;
		}

		int windingMask = this.fillRule == FillRule.NonZero ? -1 : 1;
		int winding = 0;
		bool inside = false;
		for (int j = 0; j < n; j++)
		{
			Vector128<int> v = Unsafe.Add(ref s, j);
			winding += 1 - ((v.ToScalar() & 1) << 1);
			bool now = (winding & windingMask) != 0;
			if (now != inside)
			{
				inside = now;
				this.AddColumns(Vector128.ShiftRightLogical(v, 1), now ? 1 : -1, ref minPixel, ref maxEnd);
			}
		}

		return true;
#else
		return false;
#endif
	}

#if NET
	/// <summary>Starts (<paramref name="sign"/> 1) or ends (-1) the fill of the four sub-rows of a pixel row at four sample columns.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private void AddColumns(Vector128<int> columns, int sign, ref int minPixel, ref int maxEnd)
	{
		ref int acc = ref ArrayCompat.GetDataReference(this.accumulator);
		Vector128<int> pixels = Vector128.ShiftRightLogical(columns, 3);
		int p = pixels.ToScalar();
		if (pixels == Vector128.Create(p))
		{
			// One pixel holds the four of them (an edge steeper than the diagonal, mostly).
			int f = Vector128.Sum(columns & Vector128.Create(7));
			Unsafe.Add(ref acc, p) += sign * (Samples - f);
			Unsafe.Add(ref acc, p + 1) += sign * f;
			minPixel = Math.Min(minPixel, p);
			maxEnd = Math.Max(maxEnd, p + 1);
			return;
		}

		for (int k = 0; k < SubRows; k++)
		{
			this.AddColumn(columns.GetElement(k), sign, ref minPixel, ref maxEnd);
		}
	}
#endif

	/// <summary>Starts (<paramref name="sign"/> 1) or ends (-1) the fill of a sub-row at a sample column.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private void AddColumn(int column, int sign, ref int minPixel, ref int maxEnd)
	{
		ref int acc = ref ArrayCompat.GetDataReference(this.accumulator);
		int p = column >> 3, f = column & 7;
		Unsafe.Add(ref acc, p) += sign * (SubColumns - f);
		Unsafe.Add(ref acc, p + 1) += sign * f;
		minPixel = Math.Min(minPixel, p);
		maxEnd = Math.Max(maxEnd, p + 1);
	}

	/// <summary>Adds the samples of one sub-row with <paramref name="n"/> crossings.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void AccumulateSubRowColumns(int q, int sampleRows, int n, ref int minPixel, ref int maxEnd)
	{
		if (n < 2)
		{
			return;
		}

		Span<int> sorted = stackalloc int[MaxColumns];
		ref int columns = ref Unsafe.Add(ref ArrayCompat.GetDataReference(this.crossings), q);
		for (int j = 0; j < n; j++)
		{
			int v = Unsafe.Add(ref columns, j * sampleRows);
			int i = j - 1;
			while (i >= 0 && sorted[i] > v)
			{
				sorted[i + 1] = sorted[i];
				i--;
			}

			sorted[i + 1] = v;
		}

		int windingMask = this.fillRule == FillRule.NonZero ? -1 : 1;
		int winding = 0;
		bool inside = false;
		for (int j = 0; j < n; j++)
		{
			int v = sorted[j];
			winding += 1 - ((v & 1) << 1);
			bool now = (winding & windingMask) != 0;
			if (now != inside)
			{
				inside = now;
				this.AddColumn(v >> 1, now ? 1 : -1, ref minPixel, ref maxEnd);
			}
		}
	}
}
