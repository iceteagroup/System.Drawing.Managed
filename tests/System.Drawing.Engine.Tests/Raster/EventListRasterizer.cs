// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Runtime.CompilerServices;

using System.Drawing.Engine.Raster;

namespace System.Drawing.Engine.Tests.Raster;

/// <summary>
/// The box-filter rasterizer as it was before the difference-array accumulation (an event list per row), kept as the
/// reference of <see cref="SupersampleRasterizer"/>: same coverage, and with <see cref="SupersampleRasterizer.EventSegments"/>
/// the same runs and spans.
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
/// <para>Per sub-row, the crossings of the active edges are sorted and the inside intervals are counted into a per
/// pixel sample buffer (full pixels through a difference array), so the cost is proportional to the sub-rows times
/// the crossings plus the touched width. An instance keeps its buffers; it is not thread-safe.</para>
/// </remarks>
internal sealed class EventListRasterizer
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
	private double[] tops = new double[64];
	private int[] active = new int[64];
	private double[] crossX = new double[64];
	private int[] crossW = new int[64];
	private double[] newX = new double[64];
	private int[] newIndex = new int[64];
	private int[] counts = Array.Empty<int>();
	private int[] full = Array.Empty<int>();
	private byte[] line = Array.Empty<byte>();
	private int[] events = new int[64];
	private int eventCount;

	private int left;
	private int right;
	private double center;
	private FillRule fillRule;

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
		ArgumentNullException.ThrowIfNull(figures);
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
		ArgumentNullException.ThrowIfNull(contours);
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
			if (!float.IsFinite(p.X) || !float.IsFinite(p.Y))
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

		// Edges sorted by their top; the rows they touch are clipped to the bounds.
		double minY = double.MaxValue, maxY = double.MinValue;
		if (this.order.Length < n)
		{
			this.order = new int[n];
			this.active = new int[n];
			this.tops = new double[n];
		}

		for (int i = 0; i < n; i++)
		{
			this.order[i] = i;
			this.tops[i] = this.edges[i].Y0;
			minY = Math.Min(minY, this.edges[i].Y0);
			maxY = Math.Max(maxY, this.edges[i].Y1);
		}

		Edge[] es = this.edges;
		Array.Sort(this.tops, this.order, 0, n);

		// Pixel rows whose samples can be inside: sample rows lie in [y + c - 0.5, y + c + 0.5).
		long firstRow = Math.Max(t, (long)Math.Floor(minY - pixelCenter + 0.5) - 1);
		long lastRow = Math.Min(b - 1, (long)Math.Ceiling(maxY - pixelCenter + 0.5) + 1);
		if (firstRow > lastRow)
		{
			return;
		}

		int width = this.right - this.left;
		if (this.counts.Length < width + 2)
		{
			this.counts = new int[width + 2];
			this.full = new int[width + 2];
			this.line = new byte[width + 2];
		}

		int next = 0;
		int activeCount = 0;
		for (long row = firstRow; row <= lastRow; row++)
		{
			int minPixel = int.MaxValue, maxPixel = -1;
			for (int k = 0; k < SubRows; k++)
			{
				double sy = row + pixelCenter - 0.5 + ((k + SampleOffsetY) / SubRows);

				// Activate edges starting at or above the sample row; drop finished ones.
				int previousCount = activeCount;
				while (next < n && es[this.order[next]].Y0 <= sy)
				{
					this.active[activeCount++] = this.order[next++];
				}

				if (this.crossX.Length < activeCount)
				{
					this.crossX = new double[Math.Max(activeCount, this.crossX.Length * 2)];
					this.crossW = new int[this.crossX.Length];
				}

				// The edges active on the previous sub-row keep their order, so sorting them by their crossing is
				// nearly linear (insertion sort of an almost sorted list). The edges that start here (a whole row of
				// glyphs, or the many small quads of hairline bands) are sorted on their own and merged in: inserting
				// them one by one would be quadratic. Crossings at the same x enclose nothing, so the order of ties
				// does not change the samples.
				int kept = 0;
				for (int i = 0; i < previousCount; i++)
				{
					int index = this.active[i];
					ref Edge e = ref es[index];
					if (e.Y1 <= sy)
					{
						continue;
					}

					double x = e.X0 + ((sy - e.Y0) * e.DxDy);
					int j = kept - 1;
					while (j >= 0 && this.crossX[j] > x)
					{
						this.crossX[j + 1] = this.crossX[j];
						this.active[j + 1] = this.active[j];
						j--;
					}

					this.crossX[j + 1] = x;
					this.active[j + 1] = index;
					kept++;
				}

				int added = 0;
				if (this.newX.Length < activeCount - previousCount)
				{
					this.newX = new double[Math.Max(activeCount - previousCount, this.newX.Length * 2)];
					this.newIndex = new int[this.newX.Length];
				}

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

				if (added > 0)
				{
					if (added > 1)
					{
						Array.Sort(this.newX, this.newIndex, 0, added);
					}

					// Merge from the back: the old crossings occupy the front of the arrays.
					int oi = kept - 1, ni = added - 1;
					for (int w = kept + added - 1; ni >= 0; w--)
					{
						if (oi >= 0 && this.crossX[oi] > this.newX[ni])
						{
							this.crossX[w] = this.crossX[oi];
							this.active[w] = this.active[oi];
							oi--;
						}
						else
						{
							this.crossX[w] = this.newX[ni];
							this.active[w] = this.newIndex[ni];
							ni--;
						}
					}

					kept += added;
				}

				for (int i = 0; i < kept; i++)
				{
					this.crossW[i] = es[this.active[i]].Winding;
				}

				activeCount = kept;
				int crossings = kept;
				if (crossings < 2)
				{
					continue;
				}

				this.AccumulateSubRow(crossings, ref minPixel, ref maxPixel);
			}

			if (maxPixel >= 0)
			{
				this.EmitRow((int)row, minPixel, maxPixel, ref sink);
			}

			if (next >= n && activeCount == 0)
			{
				break;
			}
		}
	}

	/// <summary>Counts the samples of one sub-row inside the fill into the per-pixel buffers.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void AccumulateSubRow(int crossings, ref int minPixel, ref int maxPixel)
	{
		int winding = 0;
		double origin = this.left + this.center - 0.5;
		long limit = (long)(this.right - this.left) * SubColumns;
		for (int i = 0; i < crossings - 1; i++)
		{
			winding += this.crossW[i];
			bool inside = this.fillRule == FillRule.NonZero ? winding != 0 : (winding & 1) != 0;
			if (!inside)
			{
				continue;
			}

			// Samples g (relative to the bounds) at origin + (g + SampleOffsetX) / SubColumns inside [xa, xb).
			double xa = (this.crossX[i] - origin) * SubColumns;
			double xb = (this.crossX[i + 1] - origin) * SubColumns;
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

			int pa = (int)(ga / SubColumns), pb = (int)((gb - 1) / SubColumns);
			if (pa == pb)
			{
				this.AddCount(pa, (int)(gb - ga));
			}
			else
			{
				this.AddCount(pa, (int)(((long)(pa + 1) * SubColumns) - ga));
				this.AddCount(pb, (int)(gb - ((long)pb * SubColumns)));
				if (pb > pa + 1)
				{
					this.AddFull(pa + 1, SubColumns);
					this.AddFull(pb, -SubColumns);
				}
			}

			minPixel = Math.Min(minPixel, pa);
			maxPixel = Math.Max(maxPixel, pb);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private void AddCount(int pixel, int samples)
	{
		if (this.counts[pixel] == 0 && this.full[pixel] == 0)
		{
			this.AddEvent(pixel);
		}

		this.counts[pixel] += samples;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private void AddFull(int pixel, int delta)
	{
		if (this.counts[pixel] == 0 && this.full[pixel] == 0)
		{
			this.AddEvent(pixel);
		}

		this.full[pixel] += delta;
	}

	private void AddEvent(int pixel)
	{
		if (this.eventCount == this.events.Length)
		{
			Array.Resize(ref this.events, this.events.Length * 2);
		}

		this.events[this.eventCount++] = pixel;
	}

	/// <summary>
	/// Emits one row: the pixels where a sample count or a full-pixel range changes are the events; between two
	/// events the coverage is constant (the full ranges only), so it is emitted as one run without visiting its pixels.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void EmitRow<TSink>(int y, int minPixel, int maxPixel, ref TSink sink)
		where TSink : ICoverageSink
	{
		int n = this.eventCount;
		this.eventCount = 0;
		if (n > 16)
		{
			Array.Sort(this.events, 0, n);
		}
		else
		{
			int[] ev = this.events;
			for (int i = 1; i < n; i++)
			{
				int v = ev[i];
				int j = i - 1;
				while (j >= 0 && ev[j] > v)
				{
					ev[j + 1] = ev[j];
					j--;
				}

				ev[j + 1] = v;
			}
		}

		byte[] values = this.line;
		int spanStart = -1, spanLength = 0;
		int run = 0;
		int previous = -1;
		for (int k = 0; k < n; k++)
		{
			int e = this.events[k];
			if (e == previous)
			{
				continue;
			}

			if (previous >= 0 && e > previous + 1 && run > 0)
			{
				// The gap between two events has the constant coverage of the full ranges.
				if (spanLength > 0)
				{
					EmitSpan(y, spanStart, spanLength, values, ref sink, this.left);
					spanLength = 0;
				}

				sink.Run(y, this.left + previous + 1, e - previous - 1, Coverage(run));
			}

			run += this.full[e];
			int c = this.counts[e] + run;
			this.counts[e] = 0;
			this.full[e] = 0;
			byte v = Coverage(c);
			if (v == 0 || (spanLength > 0 && spanStart + spanLength != e))
			{
				if (spanLength > 0)
				{
					EmitSpan(y, spanStart, spanLength, values, ref sink, this.left);
					spanLength = 0;
				}
			}

			if (v != 0)
			{
				if (spanLength == 0)
				{
					spanStart = e;
				}

				values[spanLength++] = v;
			}

			previous = e;
		}

		if (spanLength > 0)
		{
			EmitSpan(y, spanStart, spanLength, values, ref sink, this.left);
		}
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
