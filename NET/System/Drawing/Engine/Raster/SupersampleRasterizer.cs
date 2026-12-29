// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Pixels;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Intrinsics;
#endif

namespace System.Drawing.Engine.Raster;

/// <summary>
/// Antialiased polygon rasterizer with the GDI+ box filter: each pixel is point-sampled on a regular grid of
/// <see cref="SubColumns"/> × <see cref="SubRows"/> sub-pixels (GDI+ <c>SmoothingMode.AntiAlias</c> is documented as
/// an 8 × 4 box filter) and its coverage is the fraction of samples inside, so coverage has 33 levels.
/// </summary>
/// <remarks>
/// <para>Sample (j, k) of pixel (x, y) lies at (x + c - 0.5 + j / 8, y + c - 0.5 + k / 4), with c the pixel centre
/// offset (<see cref="RasterSettings.PixelCenter"/>): the top-left corners of the sub-pixels, which the goldens
/// favour over their centres. A sample is inside when the fill rule holds
/// for the winding at that point; samples exactly on an edge follow the half-open rule (left/top inclusive).</para>
/// <para>The goldens confirm the 8 × 4 grid (edge pixels take multiples of 1/32 of the colour, and sloped edges
/// show the 4 sub-rows). GDI+ parity: unverified (the exact sub-sample offsets inside the pixel).</para>
/// <para>Edges are activated by the sample row at or below their top (a counting sort). Per sub-row, the crossings of
/// the active edges are sorted and the inside intervals are added to a difference array of per-pixel sample counts
/// (four entries per interval), so the cost is proportional to the sub-rows times the crossings plus the touched width;
/// a row is emitted from the prefix sum, stretches without a change as runs. An instance keeps its buffers; it is not
/// thread-safe.</para>
/// </remarks>
internal sealed partial class SupersampleRasterizer
{
	/// <summary>The horizontal samples per pixel.</summary>
	public const int SubColumns = 8;

	/// <summary>The vertical samples per pixel.</summary>
	public const int SubRows = 4;

	private const int Samples = SubColumns * SubRows;

	// The position of the samples inside their sub-pixel cell: at the top-left corner, which matches the goldens
	// best (sweep of offsets 0, 0.25, 0.5 and 1 over the fills, strokes and paths cases: 83/133/147 matches at 0,
	// 72/120/139 with centred samples).
	private const double SampleOffsetX = 0;
	private const double SampleOffsetY = 0;

	private Edge[] edges = new Edge[64];
	private int edgeCount;
	private int[] order = new int[64];
	private int[] activeAt = new int[64];
	private int[] keys = new int[64];
	private int[] bucketStart = Array.Empty<int>();
	private int[] active = new int[64];
	private double[] crossX = new double[64];
	private double[] newX = new double[64];
	private int[] newIndex = new int[64];
	private int[] accumulator = Array.Empty<int>();
	private byte[] line = Array.Empty<byte>();
	private byte[] marks = Array.Empty<byte>();

	/// <summary>Gets the number of elements of the scratch buffers this instance keeps (for pooling decisions).</summary>
	public int ScratchLength => this.edges.Length + this.bucketStart.Length + this.accumulator.Length + this.line.Length + this.marks.Length + this.crossings.Length + (this.contourBoxes.Length * 8);

	private int left;
	private int right;
	private double center;
	private FillRule fillRule;

	/// <summary>
	/// Gets or sets a value indicating whether rows are cut into <see cref="ICoverageSink.Span"/> and
	/// <see cref="ICoverageSink.Run"/> calls as by the event list of earlier versions: the pixels where an interval of
	/// samples starts or ends (and the first full pixel after a start) go to spans when two or more of them are
	/// adjacent, every other pixel to runs. Only sinks whose runs and spans of full coverage differ need it (the
	/// compositor drawing a translucent colour with SourceCopy on straight ARGB, whose runs write the straight colour
	/// and spans its premultiplied round trip); otherwise rows are cut for speed.
	/// </summary>
	public bool EventSegments { get; set; }

	/// <summary>Rasterizes figures (each implicitly closed) into <paramref name="sink"/>.</summary>
	/// <param name="figures">The figures in device coordinates.</param>
	/// <param name="fillRule">The fill rule.</param>
	/// <param name="bounds">The device pixels to produce.</param>
	/// <param name="pixelCenter">The pixel centre offset, 0 or 0.5.</param>
	/// <param name="sink">Receives the coverage.</param>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public void Rasterize<TSink>(Polylines figures, FillRule fillRule, Rectangle bounds, float pixelCenter, ref TSink sink)
		where TSink : ICoverageSink
	{
		Arguments.ThrowIfNull(figures);
		this.edgeCount = 0;
		for (int i = 0; i < figures.FigureCount; i++)
		{
			this.AddContour(figures.GetFigure(i));
		}

		this.Sweep(fillRule, bounds, pixelCenter, ref sink);
	}

	/// <summary>Rasterizes closed contours into <paramref name="sink"/>.</summary>
	/// <param name="contours">The contours in device coordinates.</param>
	/// <param name="fillRule">The fill rule.</param>
	/// <param name="bounds">The device pixels to produce.</param>
	/// <param name="pixelCenter">The pixel centre offset, 0 or 0.5.</param>
	/// <param name="sink">Receives the coverage.</param>
	public void Rasterize<TSink>(IReadOnlyList<PointF[]> contours, FillRule fillRule, Rectangle bounds, float pixelCenter, ref TSink sink)
		where TSink : ICoverageSink
	{
		Arguments.ThrowIfNull(contours);
		this.edgeCount = 0;
		for (int i = 0; i < contours.Count; i++)
		{
			if (contours[i] != null)
			{
				this.AddContour(contours[i]);
			}
		}

		this.Sweep(fillRule, bounds, pixelCenter, ref sink);
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void AddContour(ReadOnlySpan<PointF> contour)
	{
		if (contour.Length < 3)
		{
			return;
		}

		foreach (PointF p in contour)
		{
			if (!MathCompat.IsFinite(p.X) || !MathCompat.IsFinite(p.Y))
			{
				return;
			}
		}

		PointF prev = contour[^1];
		foreach (PointF p in contour)
		{
			if (prev.Y != p.Y)
			{
				if (this.edgeCount == this.edges.Length)
				{
					Array.Resize(ref this.edges, checked(this.edges.Length * 2));
				}

				ref Edge e = ref this.edges[this.edgeCount++];
				if (prev.Y < p.Y)
				{
					e = new Edge(prev.X, prev.Y, p.X, p.Y, 1);
				}
				else
				{
					e = new Edge(p.X, p.Y, prev.X, prev.Y, -1);
				}
			}

			prev = p;
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void Sweep<TSink>(FillRule rule, Rectangle bounds, float pixelCenter, ref TSink sink)
		where TSink : ICoverageSink
	{
		int n = this.edgeCount;
		if (n == 0)
		{
			return;
		}

		long l = Math.Max(bounds.Left, -Rasterizer.MaxCoordinate), t = Math.Max(bounds.Top, -Rasterizer.MaxCoordinate);
		long r = Math.Min((long)bounds.Left + bounds.Width, Rasterizer.MaxCoordinate), b = Math.Min((long)bounds.Top + bounds.Height, Rasterizer.MaxCoordinate);
		if (l >= r || t >= b)
		{
			return;
		}

		this.left = (int)l;
		this.right = (int)r;
		this.center = pixelCenter;
		this.fillRule = rule;

		Edge[] es = this.edges;
		double minY = double.MaxValue, maxY = double.MinValue;
		for (int i = 0; i < n; i++)
		{
			minY = Math.Min(minY, es[i].Y0);
			maxY = Math.Max(maxY, es[i].Y1);
		}

		// Pixel rows whose samples can be inside: sample rows lie in [y + c - 0.5, y + c + 0.5).
		long firstRow = Math.Max(t, (long)Math.Floor(minY - pixelCenter + 0.5) - 1);
		long lastRow = Math.Min(b - 1, (long)Math.Ceiling(maxY - pixelCenter + 0.5) + 1);
		if (firstRow > lastRow)
		{
			return;
		}

		int width = this.right - this.left;
		if (this.accumulator.Length < width + 2)
		{
			this.accumulator = new int[width + 2];
			this.line = new byte[width + 2];
		}

		if (this.EventSegments && this.marks.Length < width + 2)
		{
			this.marks = new byte[width + 2];
		}

		if (!this.EventSegments && this.TrySweepColumns(firstRow, lastRow, ref sink))
		{
			return;
		}

		int activations = this.OrderByActivation(firstRow, lastRow, pixelCenter);
		int[] order = this.order;
		int[] activeAt = this.activeAt;
		int next = 0;
		int activeCount = 0;
		int subRow = 0;
		for (long row = firstRow; row <= lastRow; row++)
		{
			int minPixel = int.MaxValue, maxEnd = -1;
			for (int k = 0; k < SubRows; k++, subRow++)
			{
				double sy = SampleY(row, k, pixelCenter);

				// Activate the edges whose first sample row is this one (they come grouped by it); drop finished ones.
				int previousCount = activeCount;
				if (next < activations && activeAt[next] == subRow)
				{
					if (this.active.Length < activeCount + activations - next)
					{
						Array.Resize(ref this.active, Math.Max(activeCount + activations - next, this.active.Length * 2));
					}

					while (next < activations && activeAt[next] == subRow)
					{
						this.active[activeCount++] = order[next++];
					}
				}

				if (this.crossX.Length < activeCount)
				{
					this.crossX = new double[Math.Max(activeCount, this.crossX.Length * 2)];
				}

				// The edges active on the previous sub-row keep their order, so sorting them by their crossing is
				// nearly linear (insertion sort of an almost sorted list). The edges that start here (a whole row of
				// glyphs, or the many small quads of hairline bands) are sorted on their own and merged in: inserting
				// them one by one would be quadratic. Crossings at the same x enclose nothing, so the order of ties
				// does not change the samples.
				int[] act = this.active;
				double[] cx = this.crossX;
				int kept = 0;
				for (int i = 0; i < previousCount; i++)
				{
					int index = act[i];
					ref Edge e = ref es[index];
					if (e.Y1 <= sy)
					{
						continue;
					}

					double x = e.X0 + ((sy - e.Y0) * e.DxDy);
					int j = kept - 1;
					while (j >= 0 && cx[j] > x)
					{
						cx[j + 1] = cx[j];
						act[j + 1] = act[j];
						j--;
					}

					cx[j + 1] = x;
					act[j + 1] = index;
					kept++;
				}

				if (activeCount > previousCount)
				{
					kept = this.MergeNewEdges(previousCount, activeCount, kept, sy);
				}

				activeCount = kept;
				if (kept < 2)
				{
					continue;
				}

				this.AccumulateSubRow(kept, ref minPixel, ref maxEnd);
				if (this.EventSegments)
				{
					this.MarkEvents(kept);
				}
			}

			if (maxEnd >= 0)
			{
				if (this.EventSegments)
				{
					this.EmitRowByEvents((int)row, minPixel, maxEnd, ref sink);
				}
				else
				{
					this.EmitRow((int)row, minPixel, maxEnd, ref sink);
				}
			}

			if (next >= activations && activeCount == 0)
			{
				break;
			}
		}
	}

	/// <summary>Gets the y of the sample row <paramref name="k"/> of pixel row <paramref name="row"/>.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static double SampleY(long row, int k, float pixelCenter) => row + pixelCenter - 0.5 + ((k + SampleOffsetY) / SubRows);

	/// <summary>
	/// Orders the edges by the first sample row at or below their top (counted from the first sample row of
	/// <paramref name="firstRow"/>), with a counting sort: <see cref="order"/> lists the edges that become active,
	/// <see cref="activeAt"/> the sample row of each. Edges below the last sample row are left out. Returns their count.
	/// </summary>
	private int OrderByActivation(long firstRow, long lastRow, float pixelCenter)
	{
		int n = this.edgeCount;
		Edge[] es = this.edges;
		long subRows = (lastRow - firstRow + 1) * SubRows;
		if (this.order.Length < n)
		{
			this.order = new int[n];
			this.activeAt = new int[n];
			this.keys = new int[n];
		}

		// The sample rows are exact (quarter pixels of integers well below 2^50), so the first one at or below Y0
		// follows from a division, corrected by comparing with the sample rows themselves.
		double first = SampleY(firstRow, 0, pixelCenter);
		int[] keys = this.keys;
		for (int i = 0; i < n; i++)
		{
			double y0 = es[i].Y0;
			long key;
			if (y0 <= first)
			{
				key = 0;
			}
			else
			{
				double estimate = Math.Ceiling((y0 - first) * SubRows);
				key = estimate >= subRows ? subRows : (long)estimate;
				while (key > 0 && SubRowY(firstRow, key - 1, pixelCenter) >= y0)
				{
					key--;
				}

				while (key < subRows && SubRowY(firstRow, key, pixelCenter) < y0)
				{
					key++;
				}
			}

			keys[i] = (int)Math.Min(key, int.MaxValue);
		}

		int[] order = this.order;
		int[] activeAt = this.activeAt;
		int count = 0;
		if (subRows <= Math.Max(4096, 4L * n))
		{
			// Counting sort.
			int buckets = (int)subRows;
			if (this.bucketStart.Length < buckets + 1)
			{
				this.bucketStart = new int[buckets + 1];
			}

			int[] start = this.bucketStart;
			Array.Clear(start, 0, buckets + 1);
			for (int i = 0; i < n; i++)
			{
				if (keys[i] < buckets)
				{
					start[keys[i] + 1]++;
				}
			}

			for (int k = 0; k < buckets; k++)
			{
				start[k + 1] += start[k];
			}

			count = start[buckets];
			for (int i = 0; i < n; i++)
			{
				int key = keys[i];
				if (key < buckets)
				{
					int slot = start[key]++;
					order[slot] = i;
					activeAt[slot] = key;
				}
			}
		}
		else
		{
			for (int i = 0; i < n; i++)
			{
				if (keys[i] < subRows)
				{
					order[count] = i;
					activeAt[count] = keys[i];
					count++;
				}
			}

			Array.Sort(activeAt, order, 0, count);
		}

		return count;
	}

	/// <summary>Gets the y of the sample row <paramref name="subRow"/> counted from the first one of <paramref name="firstRow"/>.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static double SubRowY(long firstRow, long subRow, float pixelCenter)
		=> SampleY(firstRow + (subRow / SubRows), (int)(subRow % SubRows), pixelCenter);

	/// <summary>
	/// Sorts the crossings of the edges activated on this sub-row (<see cref="active"/> from
	/// <paramref name="previousCount"/> to <paramref name="activeCount"/>) and merges them after the
	/// <paramref name="kept"/> sorted ones; returns the new number of crossings.
	/// </summary>
	private int MergeNewEdges(int previousCount, int activeCount, int kept, double sy)
	{
		Edge[] es = this.edges;
		if (this.newX.Length < activeCount - previousCount)
		{
			this.newX = new double[Math.Max(activeCount - previousCount, this.newX.Length * 2)];
			this.newIndex = new int[this.newX.Length];
		}

		int added = 0;
		for (int i = previousCount; i < activeCount; i++)
		{
			int index = this.active[i];
			ref Edge e = ref es[index];
			if (e.Y1 <= sy)
			{
				continue;
			}

			this.newX[added] = e.X0 + ((sy - e.Y0) * e.DxDy);
			this.newIndex[added] = index;
			added++;
		}

		if (added == 0)
		{
			return kept;
		}

		if (added > 1)
		{
			Array.Sort(this.newX, this.newIndex, 0, added);
		}

		// Merge from the back: the old crossings occupy the front of the arrays.
		double[] cx = this.crossX;
		int[] act = this.active;
		int oi = kept - 1, ni = added - 1;
		for (int w = kept + added - 1; ni >= 0; w--)
		{
			if (oi >= 0 && cx[oi] > this.newX[ni])
			{
				cx[w] = cx[oi];
				act[w] = act[oi];
				oi--;
			}
			else
			{
				cx[w] = this.newX[ni];
				act[w] = this.newIndex[ni];
				ni--;
			}
		}

		return kept + added;
	}

	/// <summary>
	/// Counts the samples of one sub-row inside the fill into the row's accumulator, a difference array of the
	/// per-pixel sample counts: an interval of samples [ga, gb) adds 8 - ga % 8 at pixel ga / 8 and ga % 8 at the next,
	/// and subtracts the same for gb, so the prefix sum of the accumulator is the number of samples inside each pixel.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void AccumulateSubRow(int crossings, ref int minPixel, ref int maxEnd)
	{
		int winding = 0;
		double origin = this.left + this.center - 0.5;
		long limit = (long)(this.right - this.left) * SubColumns;
		Edge[] es = this.edges;
		int[] act = this.active;
		double[] cx = this.crossX;
		ref int acc = ref ArrayCompat.GetDataReference(this.accumulator);
		bool nonZero = this.fillRule == FillRule.NonZero;
		int lo = minPixel, hi = maxEnd;
		for (int i = 0; i < crossings - 1; i++)
		{
			winding += es[act[i]].Winding;
			if (nonZero ? winding == 0 : (winding & 1) == 0)
			{
				continue;
			}

			// Samples g (relative to the bounds) at origin + (g + SampleOffsetX) / SubColumns inside [xa, xb).
			double xa = (cx[i] - origin) * SubColumns;
			double xb = (cx[i + 1] - origin) * SubColumns;
			long ga = (long)Math.Ceiling(xa - SampleOffsetX);
			long gb = (long)Math.Ceiling(xb - SampleOffsetX);
			if (ga < 0)
			{
				ga = 0;
			}

			if (gb > limit)
			{
				gb = limit;
			}

			if (ga >= gb)
			{
				continue;
			}

			int pa = (int)(ga >> 3), fa = (int)ga & 7;
			int pb = (int)(gb >> 3), fb = (int)gb & 7;
			Unsafe.Add(ref acc, pa) += SubColumns - fa;
			Unsafe.Add(ref acc, pa + 1) += fa;
			Unsafe.Add(ref acc, pb) += fb - SubColumns;
			Unsafe.Add(ref acc, pb + 1) -= fb;
			lo = Math.Min(lo, pa);
			hi = Math.Max(hi, pb + 1);
		}

		minPixel = lo;
		maxEnd = hi;
	}

	/// <summary>
	/// Emits one row from the accumulator entries <paramref name="minPixel"/> to <paramref name="maxEnd"/> (and clears
	/// them): the prefix sum is the sample count of each pixel. Stretches without a change have constant coverage and
	/// are emitted as runs (found a vector at a time) without visiting their pixels one by one.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void EmitRow<TSink>(int y, int minPixel, int maxEnd, ref TSink sink)
		where TSink : ICoverageSink
	{
#if NET
		if (typeof(TSink) == typeof(Compositor.SolidSink))
		{
			// A solid colour over premultiplied pixels: blended from the accumulator, without spans.
			ref Compositor.SolidSink solid = ref Unsafe.As<TSink, Compositor.SolidSink>(ref sink);
			SolidRow.BlendDifferences(solid.Pixels(y, this.left, this.right - this.left), this.accumulator, minPixel, maxEnd, solid.Color);
			return;
		}
#endif

		const int MinRun = 8;
		int[] accumulator = this.accumulator;
		ref int acc = ref ArrayCompat.GetDataReference(accumulator);
		ref byte values = ref ArrayCompat.GetDataReference(this.line);
		int width = this.right - this.left;
		int end = Math.Min(maxEnd + 1, width);
		int spanStart = 0, spanLength = 0;
		int sum = 0;
		int p = minPixel;
		while (p < end)
		{
			int d = Unsafe.Add(ref acc, p);
			if (d == 0)
			{
				int q = NextNonZero(accumulator, p + 1, end);
				if (sum == 0)
				{
					if (spanLength > 0)
					{
						EmitSpan(y, spanStart, spanLength, this.line, ref sink, this.left);
						spanLength = 0;
					}
				}
				else if (q - p >= MinRun)
				{
					if (spanLength > 0)
					{
						EmitSpan(y, spanStart, spanLength, this.line, ref sink, this.left);
						spanLength = 0;
					}

					sink.Run(y, this.left + p, q - p, Coverage(sum));
				}
				else
				{
					if (spanLength == 0)
					{
						spanStart = p;
					}

					Unsafe.InitBlockUnaligned(ref Unsafe.Add(ref values, spanLength), Coverage(sum), (uint)(q - p));
					spanLength += q - p;
				}

				p = q;
				continue;
			}

			Unsafe.Add(ref acc, p) = 0;
			sum += d;
			if (sum == 0)
			{
				if (spanLength > 0)
				{
					EmitSpan(y, spanStart, spanLength, this.line, ref sink, this.left);
					spanLength = 0;
				}
			}
			else
			{
				if (spanLength == 0)
				{
					spanStart = p;
				}

				Unsafe.Add(ref values, spanLength++) = Coverage(sum);
			}

			p++;
		}

		if (spanLength > 0)
		{
			EmitSpan(y, spanStart, spanLength, this.line, ref sink, this.left);
		}

		// The entries past the last pixel (an interval ending at the right edge).
		for (int k = Math.Max(end, minPixel); k <= maxEnd; k++)
		{
			Unsafe.Add(ref acc, k) = 0;
		}
	}

	/// <summary>Marks the event pixels of one sub-row for <see cref="EventSegments"/> (same intervals as <see cref="AccumulateSubRow"/>).</summary>
	private void MarkEvents(int crossings)
	{
		int winding = 0;
		double origin = this.left + this.center - 0.5;
		long limit = (long)(this.right - this.left) * SubColumns;
		bool nonZero = this.fillRule == FillRule.NonZero;
		for (int i = 0; i < crossings - 1; i++)
		{
			winding += this.edges[this.active[i]].Winding;
			if (nonZero ? winding == 0 : (winding & 1) == 0)
			{
				continue;
			}

			long ga = Math.Max(0, (long)Math.Ceiling(((this.crossX[i] - origin) * SubColumns) - SampleOffsetX));
			long gb = Math.Min(limit, (long)Math.Ceiling(((this.crossX[i + 1] - origin) * SubColumns) - SampleOffsetX));
			if (ga >= gb)
			{
				continue;
			}

			// The pixels of the first and the last sample, and the first full pixel between them.
			int pa = (int)(ga / SubColumns), pb = (int)((gb - 1) / SubColumns);
			this.marks[pa] = 1;
			this.marks[pb] = 1;
			if (pb > pa + 1)
			{
				this.marks[pa + 1] = 1;
			}
		}
	}

	/// <summary>
	/// <see cref="EmitRow"/> with the segmentation of <see cref="EventSegments"/>: marked pixels with coverage go to
	/// spans (a lone one to a run), the others to runs.
	/// </summary>
	private void EmitRowByEvents<TSink>(int y, int minPixel, int maxEnd, ref TSink sink)
		where TSink : ICoverageSink
	{
		int[] acc = this.accumulator;
		byte[] values = this.line;
		int width = this.right - this.left;
		int end = Math.Min(maxEnd + 1, width);
		int spanStart = 0, spanLength = 0;
		int runStart = 0, runLength = 0;
		byte runValue = 0;
		int sum = 0;
		for (int p = minPixel; p < end; p++)
		{
			sum += acc[p];
			acc[p] = 0;
			bool marked = this.marks[p] != 0;
			this.marks[p] = 0;
			byte v = Coverage(sum);
			if (runLength > 0 && (marked || v != runValue))
			{
				sink.Run(y, this.left + runStart, runLength, runValue);
				runLength = 0;
			}

			if (!marked || v == 0)
			{
				if (spanLength > 0)
				{
					EmitSpan(y, spanStart, spanLength, values, ref sink, this.left);
					spanLength = 0;
				}

				if (!marked && v != 0)
				{
					if (runLength == 0)
					{
						runStart = p;
						runValue = v;
					}

					runLength++;
				}

				continue;
			}

			if (spanLength == 0)
			{
				spanStart = p;
			}

			values[spanLength++] = v;
		}

		if (runLength > 0)
		{
			sink.Run(y, this.left + runStart, runLength, runValue);
		}

		if (spanLength > 0)
		{
			EmitSpan(y, spanStart, spanLength, values, ref sink, this.left);
		}

		for (int k = Math.Max(end, minPixel); k <= maxEnd; k++)
		{
			acc[k] = 0;
			this.marks[k] = 0;
		}
	}

	/// <summary>Returns the first index from <paramref name="start"/> below <paramref name="end"/> whose value is not 0, or <paramref name="end"/>.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int NextNonZero(int[] values, int start, int end)
	{
		int i = start;
		ref int v = ref ArrayCompat.GetDataReference(values);
#if NET
		if (SimdMath.UseVector256)
		{
			for (; i <= end - 32; i += 32)
			{
				if ((Vector256.LoadUnsafe(ref v, (nuint)i) | Vector256.LoadUnsafe(ref v, (nuint)i + 8)
					| Vector256.LoadUnsafe(ref v, (nuint)i + 16) | Vector256.LoadUnsafe(ref v, (nuint)i + 24)) != Vector256<int>.Zero)
				{
					break;
				}
			}

			for (; i <= end - 8; i += 8)
			{
				if (Vector256.LoadUnsafe(ref v, (nuint)i) != Vector256<int>.Zero)
				{
					break;
				}
			}
		}
		else if (SimdMath.UseVector128Basic)
		{
			// Four vectors per test: one horizontal reduction per 16 entries (the reduction is the slow part on ARM64).
			for (; i <= end - 16; i += 16)
			{
				if ((Vector128.LoadUnsafe(ref v, (nuint)i) | Vector128.LoadUnsafe(ref v, (nuint)i + 4)
					| Vector128.LoadUnsafe(ref v, (nuint)i + 8) | Vector128.LoadUnsafe(ref v, (nuint)i + 12)) != Vector128<int>.Zero)
				{
					break;
				}
			}

			for (; i <= end - 4; i += 4)
			{
				if (Vector128.LoadUnsafe(ref v, (nuint)i) != Vector128<int>.Zero)
				{
					break;
				}
			}
		}
#endif

		while (i < end && Unsafe.Add(ref v, i) == 0)
		{
			i++;
		}

		return i;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static byte Coverage(int samples) => (byte)(((samples * 255) + (Samples / 2)) / Samples);

	private static void EmitSpan<TSink>(int y, int start, int length, byte[] values, ref TSink sink, int left)
		where TSink : ICoverageSink
	{
		if (length == 1)
		{
			sink.Run(y, left + start, 1, values[0]);
		}
		else
		{
			sink.Span(y, left + start, new ReadOnlySpan<byte>(values, 0, length));
		}
	}

	private readonly struct Edge
	{
		public readonly double X0;
		public readonly double Y0;
		public readonly double Y1;
		public readonly double DxDy;
		public readonly int Winding;

		public Edge(double x0, double y0, double x1, double y1, int winding)
		{
			this.X0 = x0;
			this.Y0 = y0;
			this.Y1 = y1;
			this.DxDy = (x1 - x0) / (y1 - y0);
			this.Winding = winding;
		}
	}
}
