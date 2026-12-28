// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Pixels;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Intrinsics;
#endif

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

	private ulong[] rowChunks = Array.Empty<ulong>();
	private int[] downColumns = Array.Empty<int>();
	private int[] upColumns = Array.Empty<int>();
	private byte[] line = Array.Empty<byte>();

	/// <summary>Gets the number of elements of the scratch buffers this instance keeps (for pooling decisions).</summary>
	public int ScratchLength => this.line.Length + (this.rowChunks.Length * 2) + this.downColumns.Length + this.upColumns.Length;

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
			if (this.rowChunks.Length < stripe)
			{
				this.rowChunks = new ulong[stripe];
				this.downColumns = new int[stripe * SubRows];
				this.upColumns = new int[stripe * SubRows];
			}

			if (this.line.Length < width)
			{
				this.line = new byte[width];
			}

			for (long top = firstRow; top <= lastRow; top += stripe)
			{
				int rows = (int)Math.Min(stripe, lastRow - top + 1);
				var area = new Area(masks, this.rowChunks, this.downColumns, this.upColumns, left, (int)top, width, rows, pixelCenter);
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

	/// <summary>A stripe of rows: the sample masks of its pixels and the touched parts of each row.</summary>
	private ref struct Area
	{
		private readonly Span<uint> masks;
		private readonly Span<ulong> rowChunks;
		private readonly Span<int> downColumns;
		private readonly Span<int> upColumns;
		private readonly int left;
		private readonly int top;
		private readonly int width;
		private readonly int rows;
		private readonly float pixelCenter;
		private readonly double origin;
		private readonly double firstSample;
		private readonly long limit;
		private readonly int chunkShift;
		private int sign;

		public Area(uint[] masks, ulong[] rowChunks, int[] downColumns, int[] upColumns, int left, int top, int width, int rows, float pixelCenter)
		{
			this.masks = masks.AsSpan(0, width * rows);
			this.rowChunks = rowChunks.AsSpan(0, rows);
			this.downColumns = downColumns.AsSpan(0, rows * SubRows);
			this.upColumns = upColumns.AsSpan(0, rows * SubRows);
			this.left = left;
			this.top = top;
			this.width = width;
			this.rows = rows;
			this.pixelCenter = pixelCenter;
			this.origin = left + (double)pixelCenter - 0.5;
			this.firstSample = SampleY(top, 0, pixelCenter);
			this.limit = (long)width * SubColumns;
			this.sign = 0;

			// A row is 64 chunks at most (of 8 pixels or more): one bit each for the touched ones, so that the wide gap
			// between the sides of a rectangle is not searched for samples.
			this.chunkShift = 3;
			while ((width - 1) >> this.chunkShift >= 64)
			{
				this.chunkShift++;
			}
		}

		/// <summary>Marks every row untouched (the masks are clear: <see cref="Emit"/> and <see cref="Reset"/> leave them so).</summary>
		public void ClearRows() => this.rowChunks.Clear();

		/// <summary>Clears the masks of the touched pixels, without emitting them.</summary>
		public void Reset()
		{
			for (int row = 0; row < this.rows; row++)
			{
				ulong chunks = this.rowChunks[row];
				while (this.NextStretch(ref chunks, out int start, out int end))
				{
					this.masks.Slice((row * this.width) + start, end - start).Clear();
				}
			}
		}

		/// <summary>Takes the next stretch of adjacent touched chunks out of <paramref name="chunks"/>: the pixels from <paramref name="start"/> to <paramref name="end"/>.</summary>
		private readonly bool NextStretch(ref ulong chunks, out int start, out int end)
		{
			if (chunks == 0)
			{
				start = end = 0;
				return false;
			}

			int first = BitOperations.TrailingZeroCount(chunks);
			ulong gaps = ~(chunks >> first);
			int count = gaps == 0 ? 64 : BitOperations.TrailingZeroCount(gaps);
			start = first << this.chunkShift;
			end = Math.Min((first + count) << this.chunkShift, this.width);
			chunks = first + count >= 64 ? 0 : chunks & (ulong.MaxValue << (first + count));
			return true;
		}

		/// <summary>Sets the samples of every band; false when a band gives a sample a winding other than the common one.</summary>
		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		public bool Draw(Polylines bands)
		{
			for (int f = 0; f < bands.FigureCount; f++)
			{
				ReadOnlySpan<PointF> quad = bands.GetFigure(f);
				if (IsFinite(quad) && !(this.DrawTwoSided(quad, out bool consistent) ? consistent : this.DrawAny(quad)))
				{
					return false;
				}
			}

			return true;
		}

		/// <summary>
		/// Sets the samples of a band whose outline goes down once and up once (every band but nearly degenerate ones):
		/// each sample row it reaches has one crossing on either side, collected side by side as sample columns. Returns
		/// false, having set nothing, for other outlines; <paramref name="consistent"/> is false when the band gives a
		/// sample a winding other than the common one.
		/// </summary>
		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		private bool DrawTwoSided(ReadOnlySpan<PointF> quad, out bool consistent)
		{
			consistent = true;
			PointF a = quad[3];
			int turns = 0, last = 0, start = 0;
			for (int i = 0; i < 4; i++)
			{
				PointF b = quad[i];
				int direction = b.Y > a.Y ? 1 : b.Y < a.Y ? -1 : 0;
				if (direction != 0)
				{
					turns += last != 0 && direction != last ? 1 : 0;
					start = start == 0 ? direction : start;
					last = direction;
				}

				a = b;
			}

			if (turns + (last != start ? 1 : 0) > 2)
			{
				return false;
			}

			int sampleRows = this.rows * SubRows;
			int q0 = sampleRows, q1 = 0;
			int qa = SupersampleRasterizer.FirstSampleRow(a.Y, this.firstSample, sampleRows);
			ref int down = ref MemoryMarshal.GetReference(this.downColumns);
			ref int up = ref MemoryMarshal.GetReference(this.upColumns);
			bool upright = true;
			for (int i = 0; i < 4; i++)
			{
				PointF b = quad[i];
				int qb = SupersampleRasterizer.FirstSampleRow(b.Y, this.firstSample, sampleRows);
				q0 = Math.Min(q0, qb);
				q1 = Math.Max(q1, qb);
				if (qa < qb)
				{
					SupersampleRasterizer.CollectColumns(ref down, qa, qb, a, b, this.firstSample, this.origin, this.limit);
					upright &= a.X == b.X;
				}
				else if (qb < qa)
				{
					SupersampleRasterizer.CollectColumns(ref up, qb, qa, b, a, this.firstSample, this.origin, this.limit);
					upright &= a.X == b.X;
				}

				a = b;
				qa = qb;
			}

			if (q0 >= q1)
			{
				return true;
			}

			if (upright)
			{
				// Vertical sides: the same samples in every row.
				consistent = this.SetRectangle(q0, q1, Unsafe.Add(ref down, q0), Unsafe.Add(ref up, q0));
				return true;
			}

			ref uint rowMasks = ref MemoryMarshal.GetReference(this.masks);
			for (int q = q0; q < q1; q++)
			{
				int ga = Unsafe.Add(ref down, q), gb = Unsafe.Add(ref up, q);
				if (ga == gb)
				{
					continue;
				}

				int winding = 1;
				if (ga > gb)
				{
					(ga, gb) = (gb, ga);
					winding = -1;
				}

				if (winding != this.sign && !this.Accept(winding))
				{
					consistent = false;
					return true;
				}

				int row = q >> 2, shift = (q & 3) * SubColumns, pa = ga >> 3, pb = (gb - 1) >> 3;
				ref uint m = ref Unsafe.Add(ref rowMasks, (row * this.width) + pa);
				if (pb - pa <= 1)
				{
					// At most two pixels (the bands are one pixel wide): the samples as one 16-bit mask.
					uint bits = ((1u << (gb - ga)) - 1) << (ga & 7);
					m |= (bits & 0xFF) << shift;
					if (pb != pa)
					{
						Unsafe.Add(ref m, 1) |= (bits >> 8) << shift;
					}
				}
				else
				{
					m |= ((0xFFu << (ga & 7)) & 0xFFu) << shift;
					SetPixels(ref Unsafe.Add(ref m, 1), pb - pa - 1, 0xFFu << shift);
					Unsafe.Add(ref m, pb - pa) |= (0xFFu >> (7 - ((gb - 1) & 7))) << shift;
				}

				this.Touch(row, pa, pb);
			}

			return true;
		}

		/// <summary>Sets the samples of a band with vertical sides at two sample columns, in sample rows <paramref name="q0"/> to <paramref name="q1"/>.</summary>
		private bool SetRectangle(int q0, int q1, int down, int up)
		{
			int ga = Math.Min(down, up), gb = Math.Max(down, up);
			if (ga == gb)
			{
				return true;
			}

			int winding = down < up ? 1 : -1;
			if (winding != this.sign && !this.Accept(winding))
			{
				return false;
			}

			int pa = ga >> 3, pb = (gb - 1) >> 3;
			uint first = (0xFFu << (ga & 7)) & 0xFFu, last = 0xFFu >> (7 - ((gb - 1) & 7));
			if (pa == pb)
			{
				first &= last;
			}

			for (int row = q0 >> 2; row <= (q1 - 1) >> 2; row++)
			{
				// The sample rows of this pixel row that are inside, 8 bits each.
				uint inside = uint.MaxValue;
				if (q0 > row * SubRows)
				{
					inside <<= (q0 - (row * SubRows)) * SubColumns;
				}

				if (q1 < (row + 1) * SubRows)
				{
					inside &= uint.MaxValue >> ((((row + 1) * SubRows) - q1) * SubColumns);
				}

				Span<uint> pixels = this.masks.Slice((row * this.width) + pa, pb - pa + 1);
				pixels[0] |= first * 0x01010101u & inside;
				if (pb > pa)
				{
					if (pb - pa > 1)
					{
						SetPixels(ref pixels[1], pb - pa - 1, inside);
					}

					pixels[pb - pa] |= last * 0x01010101u & inside;
				}

				this.Touch(row, pa, pb);
			}

			return true;
		}

		/// <summary>Takes the first band's winding as the common one; false for another winding.</summary>
		private bool Accept(int winding)
		{
			if (this.sign != 0 || (winding != 1 && winding != -1))
			{
				return false;
			}

			this.sign = winding;
			return true;
		}

		/// <summary>Marks the pixels <paramref name="first"/> to <paramref name="last"/> of a row touched.</summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private void Touch(int row, int first, int last)
			=> this.rowChunks[row] |= (ulong.MaxValue << (first >> this.chunkShift)) & (ulong.MaxValue >> (63 - (last >> this.chunkShift)));

		/// <summary>Sets the samples <paramref name="samples"/> in <paramref name="count"/> pixels.</summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static void SetPixels(ref uint pixels, int count, uint samples)
		{
			int i = 0;
#if NET
			if (SimdMath.UseVector128Basic)
			{
				Vector128<uint> v = Vector128.Create(samples);
				for (; i <= count - 4; i += 4)
				{
					(Vector128.LoadUnsafe(ref pixels, (nuint)i) | v).StoreUnsafe(ref pixels, (nuint)i);
				}
			}
#endif

			for (; i < count; i++)
			{
				Unsafe.Add(ref pixels, i) |= samples;
			}
		}

		/// <summary>Sets the samples of one band, whatever its outline; false when it gives a sample a winding other than the common one.</summary>
		private bool DrawAny(ReadOnlySpan<PointF> quad)
		{
			Span<double> x0 = stackalloc double[4];
			Span<double> y0 = stackalloc double[4];
			Span<double> y1 = stackalloc double[4];
			Span<double> slope = stackalloc double[4];
			Span<int> winding = stackalloc int[4];
			Span<double> cx = stackalloc double[4];
			Span<int> cw = stackalloc int[4];
			cw[0] = 0;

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
				return true;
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

			if (winding != this.sign && !this.Accept(winding))
			{
				return false;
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

			this.Touch(row, pa, pb);
			return true;
		}

		/// <summary>Emits the rows: spans of the pixels with samples set (coverage of the count), and clears their masks.</summary>
		public void Emit<TSink>(byte[] line, ref TSink sink)
			where TSink : ICoverageSink
		{
			for (int row = 0; row < this.rows; row++)
			{
				ulong chunks = this.rowChunks[row];
				int y = this.top + row;
				while (this.NextStretch(ref chunks, out int from, out int to))
				{
					Span<uint> stretch = this.masks.Slice((row * this.width) + from, to - from);
#if NET
					if (typeof(TSink) == typeof(Compositor.SolidSink))
					{
						// A solid colour over premultiplied pixels: blended from the masks, without spans.
						ref Compositor.SolidSink solid = ref Unsafe.As<TSink, Compositor.SolidSink>(ref sink);
						SolidRow.BlendMasks(solid.Pixels(y, this.left + from, stretch.Length), stretch, solid.Color);
						continue;
					}
#endif

					int start = -1, length = 0;
					for (int p = 0; p < stretch.Length; p++)
					{
						uint m = stretch[p];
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
							start = from + p;
						}

						stretch[p] = 0;
						line[length++] = Coverage(BitOperations.PopCount(m));
					}

					if (length > 0)
					{
						Flush(y, this.left + start, line, length, ref sink);
					}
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
