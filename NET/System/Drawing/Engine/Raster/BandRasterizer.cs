// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Memory;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Raster;

/// <summary>
/// The 8 × 4 box filter of <see cref="SupersampleRasterizer"/> for the bands of antialiased hairlines
/// (<see cref="HairlineRasterizer.ToBands"/>: one quadrilateral per segment, filled with the non-zero rule), one band at
/// a time: each band sets the samples it covers in a 32-bit mask per pixel (one bit per sample), and a pixel's coverage
/// is the number of samples set.
/// </summary>
/// <remarks>
/// <para>The non-zero winding of a sample is the sum of the windings the bands give it, because a sample's winding is
/// the sum of the crossings at or left of it whatever band they belong to. Each band is convex with the same
/// orientation as every other, so it gives 0 or the same ±1 to every sample, and the sum is non-zero exactly when one
/// band covers the sample: the union the masks hold. The crossings, sample columns and rows are computed exactly as the
/// sweep computes them (same edges, same arithmetic), so the samples are the same.</para>
/// <para>Rounding can still make a nearly degenerate band give a sample the opposite winding. The bands are checked
/// as they are drawn: a stripe of rows where any band gives a sample a winding other than the common one is drawn by
/// the sweep instead (<see cref="SupersampleRasterizer"/> limited to those rows gives the same rows as a full sweep).
/// Nothing of a stripe is emitted before it is checked.</para>
/// <para>Unlike the sweep, the cost does not grow with the number of bands crossing a row (whole lines of outlined
/// text): each band costs its own sub-rows. An instance keeps no large buffers between calls; it is not thread-safe.</para>
/// </remarks>
internal sealed class BandRasterizer
{
	/// <summary>The most mask pixels a stripe holds (rows are processed in stripes of at most this many pixels).</summary>
	private const int MaxStripePixels = 1 << 20;

	/// <summary>The fewest mask pixels of a stripe (32 KB of masks).</summary>
	private const int MinStripePixels = 1 << 13;

	/// <summary>The mask pixels of a stripe per band, between <see cref="MinStripePixels"/> and <see cref="MaxStripePixels"/>.</summary>
	private const int PixelsPerBand = 1 << 11;

	private const int SubColumns = SupersampleRasterizer.SubColumns;
	private const int SubRows = SupersampleRasterizer.SubRows;

	private int[] rowMin = Array.Empty<int>();
	private int[] rowMax = Array.Empty<int>();
	private byte[] line = Array.Empty<byte>();

	/// <summary>Gets the number of elements of the scratch buffers this instance keeps (for pooling decisions).</summary>
	public int ScratchLength => this.line.Length + this.rowMin.Length + this.rowMax.Length;

	/// <summary>
	/// Rasterizes the bands of <paramref name="bands"/> (figures of four points) into <paramref name="sink"/>, with the
	/// pixels <see cref="SupersampleRasterizer"/> gives them as non-zero figures. Returns false, having emitted nothing,
	/// when a figure is not a band of four points: the caller then fills the figures with the sweep.
	/// </summary>
	/// <param name="bands">The bands in device coordinates.</param>
	/// <param name="bounds">The device pixels to produce.</param>
	/// <param name="pixelCenter">The pixel centre offset, 0 or 0.5.</param>
	/// <param name="fallback">The sweep for stripes whose bands do not all have the common orientation.</param>
	/// <param name="sink">Receives the coverage.</param>
	/// <returns>Whether the bands were drawn.</returns>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public bool Rasterize<TSink>(Polylines bands, Rectangle bounds, float pixelCenter, SupersampleRasterizer fallback, ref TSink sink)
		where TSink : ICoverageSink
	{
		Arguments.ThrowIfNull(bands);
		Arguments.ThrowIfNull(fallback);
		float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
		float minX = float.PositiveInfinity, maxX = float.NegativeInfinity;
		for (int f = 0; f < bands.FigureCount; f++)
		{
			ReadOnlySpan<PointF> quad = bands.GetFigure(f);
			if (quad.Length != 4)
			{
				return false;
			}

			if (!IsFinite(quad))
			{
				continue;
			}

			for (int i = 0; i < 4; i++)
			{
				minY = Math.Min(minY, quad[i].Y);
				maxY = Math.Max(maxY, quad[i].Y);
				minX = Math.Min(minX, quad[i].X);
				maxX = Math.Max(maxX, quad[i].X);
			}
		}

		long l = Math.Max(bounds.Left, -Rasterizer.MaxCoordinate), t = Math.Max(bounds.Top, -Rasterizer.MaxCoordinate);
		long r = Math.Min((long)bounds.Left + bounds.Width, Rasterizer.MaxCoordinate), b = Math.Min((long)bounds.Top + bounds.Height, Rasterizer.MaxCoordinate);
		if (minY > maxY || l >= r || t >= b)
		{
			return true;
		}

		long firstRow = Math.Max(t, (long)Math.Floor(minY - pixelCenter + 0.5) - 1);
		long lastRow = Math.Min(b - 1, (long)Math.Ceiling(maxY - pixelCenter + 0.5) + 1);
		if (firstRow > lastRow)
		{
			return true;
		}

		// The masks hold only the columns the bands can touch (a pixel of margin on each side), so a short or steep
		// line does not clear and scan the whole width of the target for each of its rows. The sample columns are
		// computed from pixel boundaries (exact differences), so they do not depend on the first column.
		int fullLeft = (int)l, fullWidth = (int)(r - l);
		l = Math.Max(l, (long)Math.Floor(minX - pixelCenter + 0.5) - 1);
		r = Math.Min(r, (long)Math.Ceiling(maxX - pixelCenter + 0.5) + 2);
		if (l >= r)
		{
			return true;
		}

		// A few bands (a line, a rectangle) are drawn in stripes of a few rows, whose masks stay in the processor
		// cache; many bands in tall stripes, since every stripe visits every band.
		int left = (int)l, width = (int)(r - l);
		int stripePixels = (int)MathCompat.Clamp((long)bands.FigureCount * PixelsPerBand, MinStripePixels, MaxStripePixels);
		int stripe = (int)MathCompat.Clamp(stripePixels / width, 1, lastRow - firstRow + 1);
		uint[] masks = ArrayBuffers<uint>.Rent(width * stripe);
		try
		{
			// The masks are cleared once: each stripe clears the pixels it touched (Area.Emit, Area.Reset).
			masks.AsSpan(0, width * stripe).Clear();
			if (this.rowMin.Length < stripe)
			{
				this.rowMin = new int[stripe];
				this.rowMax = new int[stripe];
			}

			if (this.line.Length < width)
			{
				this.line = new byte[width];
			}

			for (long top = firstRow; top <= lastRow; top += stripe)
			{
				int rows = (int)Math.Min(stripe, lastRow - top + 1);
				var area = new Area(masks, this.rowMin, this.rowMax, left, (int)top, width, rows, pixelCenter);
				area.ClearRows();
				if (area.Draw(bands))
				{
					area.Emit(this.line, ref sink);
				}
				else
				{
					area.Reset();
					fallback.EventSegments = false;
					fallback.Rasterize(bands, FillRule.NonZero, new Rectangle(fullLeft, (int)top, fullWidth, rows), pixelCenter, ref sink);
				}
			}
		}
		finally
		{
			ArrayBuffers<uint>.Return(masks);
		}

		return true;
	}

	private static bool IsFinite(ReadOnlySpan<PointF> points)
	{
		foreach (PointF p in points)
		{
			if (!MathCompat.IsFinite(p.X) || !MathCompat.IsFinite(p.Y))
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>A stripe of rows: the sample masks of its pixels and the touched columns of each row.</summary>
	private ref struct Area
	{
		private readonly Span<uint> masks;
		private readonly Span<int> rowMin;
		private readonly Span<int> rowMax;
		private readonly int left;
		private readonly int top;
		private readonly int width;
		private readonly int rows;
		private readonly float pixelCenter;
		private readonly double origin;
		private readonly long limit;
		private int sign;

		public Area(uint[] masks, int[] rowMin, int[] rowMax, int left, int top, int width, int rows, float pixelCenter)
		{
			this.masks = masks.AsSpan(0, width * rows);
			this.rowMin = rowMin.AsSpan(0, rows);
			this.rowMax = rowMax.AsSpan(0, rows);
			this.left = left;
			this.top = top;
			this.width = width;
			this.rows = rows;
			this.pixelCenter = pixelCenter;
			this.origin = left + (double)pixelCenter - 0.5;
			this.limit = (long)width * SubColumns;
			this.sign = 0;
		}

		/// <summary>Marks every row untouched (the masks are clear: <see cref="Emit"/> and <see cref="Reset"/> leave them so).</summary>
		public void ClearRows()
		{
			this.rowMin.Fill(int.MaxValue);
			this.rowMax.Fill(-1);
		}

		/// <summary>Clears the masks of the touched pixels, without emitting them.</summary>
		public void Reset()
		{
			for (int row = 0; row < this.rows; row++)
			{
				int lo = this.rowMin[row], hi = this.rowMax[row];
				if (hi >= lo)
				{
					this.masks.Slice((row * this.width) + lo, hi - lo + 1).Clear();
				}
			}
		}

		/// <summary>Sets the samples of every band; false when a band gives a sample a winding other than the common one.</summary>
		public bool Draw(Polylines bands)
		{
			Span<double> x0 = stackalloc double[4];
			Span<double> y0 = stackalloc double[4];
			Span<double> y1 = stackalloc double[4];
			Span<double> slope = stackalloc double[4];
			Span<int> winding = stackalloc int[4];
			Span<double> cx = stackalloc double[4];
			Span<int> cw = stackalloc int[4];
			cw[0] = 0;
			for (int f = 0; f < bands.FigureCount; f++)
			{
				ReadOnlySpan<PointF> quad = bands.GetFigure(f);
				if (!IsFinite(quad))
				{
					continue;
				}

				// The edges as the sweep builds them (SupersampleRasterizer.AddContour).
				int edges = 0;
				double minY = double.MaxValue, maxY = double.MinValue;
				PointF prev = quad[3];
				for (int i = 0; i < 4; i++)
				{
					PointF p = quad[i];
					if (prev.Y != p.Y)
					{
						double ax, ay, bx, by;
						if (prev.Y < p.Y)
						{
							(ax, ay, bx, by) = (prev.X, prev.Y, p.X, p.Y);
							winding[edges] = 1;
						}
						else
						{
							(ax, ay, bx, by) = (p.X, p.Y, prev.X, prev.Y);
							winding[edges] = -1;
						}

						x0[edges] = ax;
						y0[edges] = ay;
						y1[edges] = by;
						slope[edges] = (bx - ax) / (by - ay);
						minY = Math.Min(minY, ay);
						maxY = Math.Max(maxY, by);
						edges++;
					}

					prev = p;
				}

				if (edges < 2)
				{
					continue;
				}

				// The sample rows where an edge is active (y0 <= sy < y1): from the first at or below the top to the
				// first at or below the bottom, limited to the stripe. Sample row q is (q >> 2, q & 3).
				long q0 = Math.Max(4L * this.top, this.FirstSampleRow(minY));
				long q1 = Math.Min(4L * (this.top + this.rows), this.FirstSampleRow(maxY));
				for (long q = q0; q < q1; q++)
				{
					double sy = SampleY(q >> 2, (int)(q & 3), this.pixelCenter);
					int n = 0;
					for (int e = 0; e < edges; e++)
					{
						if (y0[e] <= sy && sy < y1[e])
						{
							double x = x0[e] + ((sy - y0[e]) * slope[e]);
							int j = n - 1;
							while (j >= 0 && cx[j] > x)
							{
								cx[j + 1] = cx[j];
								cw[j + 1] = cw[j];
								j--;
							}

							cx[j + 1] = x;
							cw[j + 1] = winding[e];
							n++;
						}
					}

					int row = (int)((q >> 2) - this.top), shift = (int)(q & 3) * SubColumns;
					if (n == 2)
					{
						if (cw[0] != 0 && !this.Interval(row, shift, cx[0], cx[1], cw[0]))
						{
							return false;
						}
					}
					else if (n > 2)
					{
						int w = 0;
						for (int i = 0; i < n - 1; i++)
						{
							w += cw[i];
							if (w != 0 && !this.Interval(row, shift, cx[i], cx[i + 1], w))
							{
								return false;
							}
						}
					}
				}
			}

			return true;
		}

		/// <summary>The y of sample row <paramref name="k"/> of pixel row <paramref name="row"/>, as the sweep computes it.</summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static double SampleY(long row, int k, float pixelCenter) => row + pixelCenter - 0.5 + ((k + 0.0) / SubRows);

		/// <summary>Returns the first sample row q (pixel row q >> 2, sample row q &amp; 3) whose y is at or below <paramref name="y"/>.</summary>
		private long FirstSampleRow(double y)
		{
			// Exact for the coordinate range (quarter pixels of integers below 2^23), checked against the sample rows.
			double estimate = Math.Ceiling((y - this.pixelCenter + 0.5) * SubRows);
			long q = (long)MathCompat.Clamp(estimate, (4L * this.top) - 4, (4L * (this.top + this.rows)) + 4);
			while (SampleY((q - 1) >> 2, (int)((q - 1) & 3), this.pixelCenter) >= y && q > (4L * this.top) - 4)
			{
				q--;
			}

			while (SampleY(q >> 2, (int)(q & 3), this.pixelCenter) < y && q < (4L * (this.top + this.rows)) + 4)
			{
				q++;
			}

			return q;
		}

		/// <summary>
		/// Sets the samples of one sub-row (bits <paramref name="shift"/> to + 7 of each mask) in the interval of a band
		/// between two crossings, where the band's winding is <paramref name="winding"/> (not 0).
		/// </summary>
		private bool Interval(int row, int shift, double xa, double xb, int winding)
		{
			// Samples as SupersampleRasterizer.AccumulateSubRow counts them.
			long ga = (long)Math.Ceiling((xa - this.origin) * SubColumns);
			long gb = (long)Math.Ceiling((xb - this.origin) * SubColumns);
			if (ga < 0)
			{
				ga = 0;
			}

			if (gb > this.limit)
			{
				gb = this.limit;
			}

			if (ga >= gb)
			{
				return true;
			}

			if (winding != this.sign)
			{
				if (this.sign != 0 || (winding != 1 && winding != -1))
				{
					return false;
				}

				this.sign = winding;
			}

			int pa = (int)(ga >> 3), pb = (int)((gb - 1) >> 3);
			ref uint rowMasks = ref this.masks[row * this.width];
			if (pa == pb)
			{
				Unsafe.Add(ref rowMasks, pa) |= ((1u << (int)(gb - ga)) - 1) << ((int)(ga & 7) + shift);
			}
			else
			{
				Unsafe.Add(ref rowMasks, pa) |= ((0xFFu << (int)(ga & 7)) & 0xFFu) << shift;
				for (int p = pa + 1; p < pb; p++)
				{
					Unsafe.Add(ref rowMasks, p) |= 0xFFu << shift;
				}

				Unsafe.Add(ref rowMasks, pb) |= (0xFFu >> (7 - (int)((gb - 1) & 7))) << shift;
			}

			ref int lo = ref this.rowMin[row];
			ref int hi = ref this.rowMax[row];
			lo = Math.Min(lo, pa);
			hi = Math.Max(hi, pb);
			return true;
		}

		/// <summary>Emits the rows: spans of the pixels with samples set (coverage of the count), and clears their masks.</summary>
		public void Emit<TSink>(byte[] line, ref TSink sink)
			where TSink : ICoverageSink
		{
			for (int row = 0; row < this.rows; row++)
			{
				int lo = this.rowMin[row], hi = this.rowMax[row];
				if (hi < lo)
				{
					continue;
				}

				int y = this.top + row;
				Span<uint> rowMasks = this.masks.Slice(row * this.width, this.width);
				int start = -1, length = 0;
				for (int p = lo; p <= hi; p++)
				{
					uint m = rowMasks[p];
					if (m == 0)
					{
						if (length > 0)
						{
							Flush(y, this.left + start, line, length, ref sink);
							length = 0;
						}

						continue;
					}

					if (length == 0)
					{
						start = p;
					}

					rowMasks[p] = 0;
					line[length++] = Coverage(BitOperations.PopCount(m));
				}

				if (length > 0)
				{
					Flush(y, this.left + start, line, length, ref sink);
				}
			}
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static byte Coverage(int samples) => (byte)(((samples * 255) + 16) / 32);

		private static void Flush<TSink>(int y, int x, byte[] line, int length, ref TSink sink)
			where TSink : ICoverageSink
		{
			if (length == 1)
			{
				sink.Run(y, x, 1, line[0]);
			}
			else
			{
				sink.Span(y, x, new ReadOnlySpan<byte>(line, 0, length));
			}
		}
	}
}
