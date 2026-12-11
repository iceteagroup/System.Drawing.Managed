// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;

namespace System.Drawing.Engine.Raster;

/// <summary>
/// An immutable device-space region in scan-band form (the model GDI+ uses internally): a sequence of y-bands sorted
/// top to bottom, each holding sorted, disjoint, non-touching x-intervals. Every coordinate is an integer pixel edge;
/// intervals are half-open ([left, right) × [top, bottom)).
/// </summary>
/// <remarks>
/// <para>The form is canonical: bands are non-empty, and two vertically adjacent bands never have identical
/// intervals (they are coalesced). Equal regions therefore have equal data, which makes <see cref="Equals(ScanRegion?)"/>
/// exact and <see cref="GetRegionScans"/> deterministic.</para>
/// <para>The infinite region is the rectangle GDI+ reports for it: (-4194304, -4194304, 8388608, 8388608). All
/// coordinates are clamped to it, so set operations with the infinite region are exact.</para>
/// </remarks>
internal sealed class ScanRegion : IEquatable<ScanRegion>
{
	/// <summary>Half the side of the infinite region (GDI+ reports the infinite region as ±4194304).</summary>
	public const int InfiniteExtent = 4194304;

	/// <summary>The bounds of the infinite region.</summary>
	public static readonly Rectangle InfiniteBounds = new(-InfiniteExtent, -InfiniteExtent, 2 * InfiniteExtent, 2 * InfiniteExtent);

	// The band table of every region of one rectangle (never written to).
	private static readonly int[] SingleBandStart = { 0, 1 };

	// The builder and the interval scratch of Combine, kept between calls on a thread (clips are combined for every
	// control that paints).
	private const int MaxCachedBuilderInts = 1 << 14;

	[ThreadStatic]
	private static Builder? cachedBuilder;

	[ThreadStatic]
	private static int[]? cachedScratch;

	/// <summary>The empty region.</summary>
	public static readonly ScanRegion Empty = new(Array.Empty<int>(), new[] { 0 }, Array.Empty<int>());

	/// <summary>The infinite region.</summary>
	public static readonly ScanRegion Infinite = FromRectangle(InfiniteBounds);

	// Band i spans [bandY[2i], bandY[2i+1]); its intervals are the pairs xs[2k], xs[2k+1] for k in
	// [bandStart[i], bandStart[i+1]).
	private readonly int[] bandY;
	private readonly int[] bandStart;
	private readonly int[] xs;

	private ScanRegion(int[] bandY, int[] bandStart, int[] xs)
	{
		this.bandY = bandY;
		this.bandStart = bandStart;
		this.xs = xs;
	}

	/// <summary>Gets the number of bands.</summary>
	public int BandCount => this.bandY.Length / 2;

	/// <summary>Gets a value indicating whether the region is empty.</summary>
	public bool IsEmpty => this.bandY.Length == 0;

	/// <summary>Gets a value indicating whether the region is the infinite region.</summary>
	public bool IsInfinite => this.bandY.Length == 2 && this.xs.Length == 2
		&& this.bandY[0] == -InfiniteExtent && this.bandY[1] == InfiniteExtent
		&& this.xs[0] == -InfiniteExtent && this.xs[1] == InfiniteExtent;

	/// <summary>Gets a value indicating whether the region is a single rectangle (or empty).</summary>
	public bool IsRectangle => this.bandY.Length <= 2 && this.xs.Length <= 2;

	/// <summary>Creates a region from a device rectangle (clamped to the infinite region; empty when the width or height
	/// is not positive).</summary>
	public static ScanRegion FromRectangle(Rectangle rect)
	{
		long l = Math.Max(rect.Left, -InfiniteExtent), t = Math.Max(rect.Top, -InfiniteExtent);
		long r = Math.Min((long)rect.Left + rect.Width, InfiniteExtent), b = Math.Min((long)rect.Top + rect.Height, InfiniteExtent);
		if (rect.Width <= 0 || rect.Height <= 0 || l >= r || t >= b)
		{
			return Empty;
		}

		return new ScanRegion(new[] { (int)t, (int)b }, SingleBandStart, new[] { (int)l, (int)r });
	}

	/// <summary>
	/// Creates a region from a rectangle in device coordinates with the GDI+ aliased pixel inclusion rule: the pixels
	/// whose centres (x + <paramref name="pixelCenter"/>, y + <paramref name="pixelCenter"/>) lie in
	/// [left, right) × [top, bottom).
	/// </summary>
	public static ScanRegion FromRectangle(RectangleF rect, float pixelCenter)
	{
		// GDI+ parity: unverified (regions from rectangles with negative width or height: we treat them as empty).
		if (!(rect.Width > 0) || !(rect.Height > 0))
		{
			return Empty;
		}

		double c = pixelCenter;
		return FromLTRB(
			Math.Ceiling(rect.Left - c),
			Math.Ceiling(rect.Top - c),
			Math.Ceiling((double)rect.Left + rect.Width - c),
			Math.Ceiling((double)rect.Top + rect.Height - c));
	}

	/// <summary>Creates the union of device rectangles.</summary>
	public static ScanRegion FromRectangles(IEnumerable<Rectangle> rects)
	{
		Arguments.ThrowIfNull(rects);
		var list = new List<ScanRegion>();
		foreach (Rectangle r in rects)
		{
			list.Add(FromRectangle(r));
		}

		return UnionAll(list, 0, list.Count);
	}

	/// <summary>
	/// Creates a region from a polygon with the GDI+ aliased pixel inclusion rule (pixel centres inside; top and left
	/// edges inclusive), the polygon's fill rule, and pixel centre offset <paramref name="pixelCenter"/>.
	/// </summary>
	/// <param name="polygon">The polygon in device coordinates.</param>
	/// <param name="pixelCenter">0 or 0.5, see <see cref="RasterSettings.PixelCenter"/>.</param>
	/// <param name="rasterizer">Optional rasterizer whose scratch buffers to reuse.</param>
	/// <param name="bounds">Optional device rectangle the result is limited to (typically the device bounds when the
	/// region is used as a clip). The cost is proportional to the rows times the edge crossings inside the bounds, so
	/// an unbounded call with a polygon spanning the infinite region visits about 8.4 million rows.</param>
	public static ScanRegion FromPolygon(Polygon polygon, float pixelCenter, Rasterizer? rasterizer = null, Rectangle? bounds = null)
	{
		Arguments.ThrowIfNull(polygon);
		Rectangle box = bounds.HasValue ? FromRectangle(bounds.Value).GetBounds() : InfiniteBounds;
		if (box.IsEmpty)
		{
			return Empty;
		}

		// Rectangles (the common case for clip rectangles given as paths) skip the rasterizer.
		if (polygon.Contours.Count == 1 && TryGetAxisAlignedRectangle(polygon.Contours[0], out RectangleF r))
		{
			ScanRegion rect = FromRectangle(r, pixelCenter);
			return bounds.HasValue ? rect.Intersect(FromRectangle(box)) : rect;
		}

		var sink = new RegionRowSink(new Builder());
		if (rasterizer != null)
		{
			rasterizer.Rasterize(polygon, box, false, pixelCenter, ref sink);
		}
		else
		{
			Rasterizer shared = Rasterizer.TakeThreadInstance();
			shared.Rasterize(polygon, box, false, pixelCenter, ref sink);
			Rasterizer.ReturnThreadInstance(shared);
		}

		sink.Finish();
		return sink.Builder.Build();
	}

	/// <summary>Combines this region with <paramref name="other"/> (GDI+ <c>Region</c> semantics: Exclude is
	/// this minus other, Complement is other minus this, Replace returns other).</summary>
	public ScanRegion Combine(ScanRegion other, CombineMode mode)
	{
		Arguments.ThrowIfNull(other);
		switch (mode)
		{
			case CombineMode.Replace:
				return other;
			case CombineMode.Intersect:
			case CombineMode.Union:
			case CombineMode.Xor:
			case CombineMode.Exclude:
			case CombineMode.Complement:
				break;
			default:
				throw new ArgumentOutOfRangeException(nameof(mode));
		}

		// Shortcuts that keep the result identical to the full algorithm.
		if (other.IsEmpty)
		{
			return mode is CombineMode.Intersect or CombineMode.Complement ? Empty : this;
		}

		if (this.IsEmpty)
		{
			return mode is CombineMode.Intersect or CombineMode.Exclude ? Empty : other;
		}

		ScanRegion a = this, b = other;
		if (mode == CombineMode.Intersect && (a.IsRectangle || b.IsRectangle))
		{
			// The clip of nearly every drawing: a rectangle with a rectangle, or with a region it contains. The result
			// is one of the operands whenever it equals it (as the general path would produce, value for value).
			Rectangle ra = a.GetBounds(), rb = b.GetBounds();
			if (a.IsRectangle && b.IsRectangle)
			{
				int l = Math.Max(ra.Left, rb.Left), t = Math.Max(ra.Top, rb.Top), r = Math.Min(ra.Right, rb.Right), bottom = Math.Min(ra.Bottom, rb.Bottom);
				if (l >= r || t >= bottom)
				{
					return Empty;
				}

				Rectangle result = Rectangle.FromLTRB(l, t, r, bottom);
				return result == ra ? a : result == rb ? b : new ScanRegion(new[] { t, bottom }, SingleBandStart, new[] { l, r });
			}

			if (a.IsRectangle && ra.Contains(rb))
			{
				return b;
			}

			if (b.IsRectangle && rb.Contains(ra))
			{
				return a;
			}

			if (!ra.IntersectsWith(rb))
			{
				return Empty;
			}
		}

		int ia = 0, ib = 0, na = a.BandCount, nb = b.BandCount;
		Builder builder = cachedBuilder ?? new Builder();
		cachedBuilder = null;
		builder.Reset(na + nb, a.xs.Length + b.xs.Length);
		int[] scratch = cachedScratch ?? Array.Empty<int>();
		cachedScratch = null;

		// Outside the rows of the other operand a band either passes through unchanged or disappears.
		bool keepA = mode is CombineMode.Union or CombineMode.Xor or CombineMode.Exclude;
		bool keepB = mode is CombineMode.Union or CombineMode.Xor or CombineMode.Complement;
		int y = Math.Min(a.bandY[0], b.bandY[0]);
		while (true)
		{
			while (ia < na && a.bandY[(2 * ia) + 1] <= y)
			{
				ia++;
			}

			while (ib < nb && b.bandY[(2 * ib) + 1] <= y)
			{
				ib++;
			}

			if (ia >= na && ib >= nb)
			{
				break;
			}

			bool aActive = ia < na && a.bandY[2 * ia] <= y;
			bool bActive = ib < nb && b.bandY[2 * ib] <= y;

			// Whole bands of one operand that end before the next band of the other one starts are copied (or
			// skipped) in one go: the result is what the band by band path below produces for them.
			if (!bActive && ia < na && a.bandY[2 * ia] >= y)
			{
				int limit = ib < nb ? b.bandY[2 * ib] : int.MaxValue;
				int end = ia;
				while (end < na && a.bandY[(2 * end) + 1] <= limit)
				{
					end++;
				}

				if (end > ia)
				{
					if (keepA)
					{
						builder.AddBands(a, ia, end);
					}

					y = a.bandY[(2 * end) - 1];
					ia = end;
					continue;
				}
			}

			if (!aActive && ib < nb && b.bandY[2 * ib] >= y)
			{
				int limit = ia < na ? a.bandY[2 * ia] : int.MaxValue;
				int end = ib;
				while (end < nb && b.bandY[(2 * end) + 1] <= limit)
				{
					end++;
				}

				if (end > ib)
				{
					if (keepB)
					{
						builder.AddBands(b, ib, end);
					}

					y = b.bandY[(2 * end) - 1];
					ib = end;
					continue;
				}
			}

			int next = int.MaxValue;
			if (ia < na)
			{
				next = Math.Min(next, aActive ? a.bandY[(2 * ia) + 1] : a.bandY[2 * ia]);
			}

			if (ib < nb)
			{
				next = Math.Min(next, bActive ? b.bandY[(2 * ib) + 1] : b.bandY[2 * ib]);
			}

			if (aActive || bActive)
			{
				ReadOnlySpan<int> ra = aActive ? a.Intervals(ia) : default, rb = bActive ? b.Intervals(ib) : default;
				if (scratch.Length < ra.Length + rb.Length)
				{
					scratch = new int[Math.Max(ra.Length + rb.Length, 2 * scratch.Length)];
				}

				int count = CombineIntervals(ra, rb, mode, scratch);
				builder.AddBand(y, next, new ReadOnlySpan<int>(scratch, 0, count));
			}

			y = next;
		}

		ScanRegion combined = builder.Build();
		if (builder.Capacity <= MaxCachedBuilderInts)
		{
			cachedBuilder = builder;
		}

		if (scratch.Length <= MaxCachedBuilderInts)
		{
			cachedScratch = scratch;
		}

		return combined;
	}

	/// <summary>Gets this region intersected with a device rectangle (the same as intersecting with
	/// <see cref="FromRectangle(Rectangle)"/>, without making that region when this one is a rectangle inside it).</summary>
	public ScanRegion Intersect(Rectangle rect)
	{
		if (this.IsEmpty)
		{
			return this;
		}

		if (this.IsRectangle && rect.Width > 0 && rect.Height > 0)
		{
			Rectangle own = this.GetBounds();
			if (rect.Left <= own.Left && rect.Top <= own.Top && (long)rect.Left + rect.Width >= own.Right && (long)rect.Top + rect.Height >= own.Bottom)
			{
				return this;
			}
		}

		return this.Combine(FromRectangle(rect), CombineMode.Intersect);
	}

	/// <summary>Gets the union of this region and <paramref name="other"/>.</summary>
	public ScanRegion Union(ScanRegion other) => this.Combine(other, CombineMode.Union);

	/// <summary>Gets the intersection of this region and <paramref name="other"/>.</summary>
	public ScanRegion Intersect(ScanRegion other) => this.Combine(other, CombineMode.Intersect);

	/// <summary>Gets the symmetric difference of this region and <paramref name="other"/>.</summary>
	public ScanRegion Xor(ScanRegion other) => this.Combine(other, CombineMode.Xor);

	/// <summary>Gets this region minus <paramref name="other"/>.</summary>
	public ScanRegion Exclude(ScanRegion other) => this.Combine(other, CombineMode.Exclude);

	/// <summary>Gets <paramref name="other"/> minus this region (GDI+ <c>Region.Complement</c>).</summary>
	public ScanRegion Complement(ScanRegion other) => this.Combine(other, CombineMode.Complement);

	/// <summary>Gets the region moved by (<paramref name="dx"/>, <paramref name="dy"/>), clamped to the infinite
	/// region. The infinite region stays infinite.</summary>
	public ScanRegion Translate(int dx, int dy)
	{
		// GDI+ parity: unverified (that translating an infinite region leaves it infinite).
		if ((dx == 0 && dy == 0) || this.IsEmpty || this.IsInfinite)
		{
			return this;
		}

		var builder = new Builder();
		var scratch = new List<int>();
		for (int band = 0; band < this.BandCount; band++)
		{
			long t = MathCompat.Clamp((long)this.bandY[2 * band] + dy, -InfiniteExtent, InfiniteExtent);
			long b = MathCompat.Clamp((long)this.bandY[(2 * band) + 1] + dy, -InfiniteExtent, InfiniteExtent);
			if (t >= b)
			{
				continue;
			}

			scratch.Clear();
			ReadOnlySpan<int> intervals = this.Intervals(band);
			for (int i = 0; i < intervals.Length; i += 2)
			{
				long l = MathCompat.Clamp((long)intervals[i] + dx, -InfiniteExtent, InfiniteExtent);
				long r = MathCompat.Clamp((long)intervals[i + 1] + dx, -InfiniteExtent, InfiniteExtent);
				if (l < r)
				{
					if (scratch.Count > 0 && scratch[^1] >= l)
					{
						scratch[^1] = (int)Math.Max(scratch[^1], r);
					}
					else
					{
						scratch.Add((int)l);
						scratch.Add((int)r);
					}
				}
			}

			builder.AddBand((int)t, (int)b, scratch);
		}

		return builder.Build();
	}

	/// <summary>Gets the bounding rectangle, or <see cref="Rectangle.Empty"/> for the empty region.</summary>
	public Rectangle GetBounds()
	{
		if (this.IsEmpty)
		{
			return Rectangle.Empty;
		}

		int l = int.MaxValue, r = int.MinValue;
		for (int band = 0; band < this.BandCount; band++)
		{
			ReadOnlySpan<int> intervals = this.Intervals(band);
			l = Math.Min(l, intervals[0]);
			r = Math.Max(r, intervals[^1]);
		}

		return Rectangle.FromLTRB(l, this.bandY[0], r, this.bandY[^1]);
	}

	/// <summary>Gets whether pixel (<paramref name="x"/>, <paramref name="y"/>) is in the region.</summary>
	public bool IsVisible(int x, int y)
	{
		int band = this.FindBand(y);
		if (band < 0)
		{
			return false;
		}

		ReadOnlySpan<int> intervals = this.Intervals(band);

		// Binary search for the last interval starting at or before x.
		int lo = 0, hi = (intervals.Length / 2) - 1;
		while (lo <= hi)
		{
			int mid = (lo + hi) >> 1;
			if (intervals[2 * mid] <= x)
			{
				lo = mid + 1;
			}
			else
			{
				hi = mid - 1;
			}
		}

		return hi >= 0 && x < intervals[(2 * hi) + 1];
	}

	/// <summary>Gets whether any pixel of <paramref name="rect"/> is in the region.</summary>
	public bool IsVisible(Rectangle rect)
	{
		if (rect.Width <= 0 || rect.Height <= 0)
		{
			return false;
		}

		long rl = rect.Left, rr = (long)rect.Left + rect.Width, rt = rect.Top, rb = (long)rect.Top + rect.Height;
		for (int band = 0; band < this.BandCount; band++)
		{
			if (this.bandY[(2 * band) + 1] <= rt)
			{
				continue;
			}

			if (this.bandY[2 * band] >= rb)
			{
				break;
			}

			ReadOnlySpan<int> intervals = this.Intervals(band);
			for (int i = 0; i < intervals.Length; i += 2)
			{
				if (intervals[i] < rr && intervals[i + 1] > rl)
				{
					return true;
				}
			}
		}

		return false;
	}

	/// <summary>Gets the rectangles of the region in GDI+ scan order: bands top to bottom, intervals left to right.</summary>
	public Rectangle[] GetRegionScans()
	{
		// GDI+ parity: unverified (that GDI+ coalesces identical adjacent bands and merges touching intervals the same way).
		var result = new Rectangle[this.xs.Length / 2];
		int k = 0;
		for (int band = 0; band < this.BandCount; band++)
		{
			int t = this.bandY[2 * band], b = this.bandY[(2 * band) + 1];
			ReadOnlySpan<int> intervals = this.Intervals(band);
			for (int i = 0; i < intervals.Length; i += 2)
			{
				result[k++] = Rectangle.FromLTRB(intervals[i], t, intervals[i + 1], b);
			}
		}

		return result;
	}

	/// <summary>Gets the top (inclusive) of band <paramref name="band"/>.</summary>
	public int BandTop(int band) => this.bandY[2 * band];

	/// <summary>Gets the bottom (exclusive) of band <paramref name="band"/>.</summary>
	public int BandBottom(int band) => this.bandY[(2 * band) + 1];

	/// <summary>Gets the intervals of band <paramref name="band"/> as (left, right) pairs.</summary>
	public ReadOnlySpan<int> Intervals(int band)
	{
		int start = this.bandStart[band], end = this.bandStart[band + 1];
		return new ReadOnlySpan<int>(this.xs, 2 * start, 2 * (end - start));
	}

	/// <summary>Gets the index of the band containing row <paramref name="y"/>, or -1.</summary>
	public int FindBand(int y)
	{
		int lo = 0, hi = this.BandCount - 1;
		while (lo <= hi)
		{
			int mid = (lo + hi) >> 1;
			if (this.bandY[(2 * mid) + 1] <= y)
			{
				lo = mid + 1;
			}
			else if (this.bandY[2 * mid] > y)
			{
				hi = mid - 1;
			}
			else
			{
				return mid;
			}
		}

		return -1;
	}

	/// <summary>Gets the index of the band containing row <paramref name="y"/>, or -1, starting the search at
	/// <paramref name="hint"/> (fast when rows are visited in increasing order); updates the hint.</summary>
	public int FindBand(int y, ref int hint)
	{
		int n = this.BandCount;
		int i = MathCompat.Clamp(hint, 0, Math.Max(0, n - 1));
		if (n == 0 || this.bandY[2 * i] > y)
		{
			i = 0;
		}

		while (i < n && this.bandY[(2 * i) + 1] <= y)
		{
			i++;
		}

		hint = i;
		return i < n && this.bandY[2 * i] <= y ? i : -1;
	}

	/// <inheritdoc/>
	public bool Equals(ScanRegion? other)
	{
		return other is not null
			&& this.bandY.AsSpan().SequenceEqual(other.bandY)
			&& this.bandStart.AsSpan().SequenceEqual(other.bandStart)
			&& this.xs.AsSpan().SequenceEqual(other.xs);
	}

	/// <inheritdoc/>
	public override bool Equals(object? obj) => this.Equals(obj as ScanRegion);

	/// <inheritdoc/>
	public override int GetHashCode()
	{
		var hash = default(HashCode);
		hash.AddBytes(Runtime.InteropServices.MemoryMarshal.AsBytes(this.bandY.AsSpan()));
		hash.AddBytes(Runtime.InteropServices.MemoryMarshal.AsBytes(this.xs.AsSpan()));
		return hash.ToHashCode();
	}

	/// <inheritdoc/>
	public override string ToString() => this.IsEmpty ? "{Empty}" : this.IsInfinite ? "{Infinite}" : $"{{Bands={this.BandCount}, Rects={this.xs.Length / 2}, Bounds={this.GetBounds()}}}";

	private static ScanRegion FromLTRB(double l, double t, double r, double b)
	{
		const double e = InfiniteExtent;
		l = MathCompat.Clamp(l, -e, e);
		t = MathCompat.Clamp(t, -e, e);
		r = MathCompat.Clamp(r, -e, e);
		b = MathCompat.Clamp(b, -e, e);
		if (!(l < r) || !(t < b))
		{
			return Empty;
		}

		return new ScanRegion(new[] { (int)t, (int)b }, SingleBandStart, new[] { (int)l, (int)r });
	}

	private static ScanRegion UnionAll(List<ScanRegion> list, int start, int count)
	{
		if (count == 0)
		{
			return Empty;
		}

		if (count == 1)
		{
			return list[start];
		}

		int half = count / 2;
		return UnionAll(list, start, half).Union(UnionAll(list, start + half, count - half));
	}

	private static bool TryGetAxisAlignedRectangle(PointF[] c, out RectangleF rect)
	{
		rect = default;
		if (c.Length != 4)
		{
			return false;
		}

		foreach (PointF p in c)
		{
			if (!MathCompat.IsFinite(p.X) || !MathCompat.IsFinite(p.Y))
			{
				return false;
			}
		}

		bool horizontalFirst = c[0].Y == c[1].Y && c[1].X == c[2].X && c[2].Y == c[3].Y && c[3].X == c[0].X;
		bool verticalFirst = c[0].X == c[1].X && c[1].Y == c[2].Y && c[2].X == c[3].X && c[3].Y == c[0].Y;
		if (!horizontalFirst && !verticalFirst)
		{
			return false;
		}

		float l = Math.Min(c[0].X, c[2].X), r = Math.Max(c[0].X, c[2].X), t = Math.Min(c[0].Y, c[2].Y), b = Math.Max(c[0].Y, c[2].Y);
		rect = RectangleF.FromLTRB(l, t, r, b);
		return true;
	}

	private static int CombineIntervals(ReadOnlySpan<int> a, ReadOnlySpan<int> b, CombineMode mode, int[] output)
	{
		int ia = 0, ib = 0, count = 0;
		bool inA = false, inB = false, inResult = false;
		int start = 0;
		while (ia < a.Length || ib < b.Length)
		{
			int x = Math.Min(ia < a.Length ? a[ia] : int.MaxValue, ib < b.Length ? b[ib] : int.MaxValue);
			if (ia < a.Length && a[ia] == x)
			{
				inA = !inA;
				ia++;
			}

			if (ib < b.Length && b[ib] == x)
			{
				inB = !inB;
				ib++;
			}

			bool r = mode switch
			{
				CombineMode.Intersect => inA && inB,
				CombineMode.Union => inA || inB,
				CombineMode.Xor => inA != inB,
				CombineMode.Exclude => inA && !inB,
				_ => inB && !inA,
			};
			if (r != inResult)
			{
				if (r)
				{
					start = x;
				}
				else
				{
					output[count++] = start;
					output[count++] = x;
				}

				inResult = r;
			}
		}

		return count;
	}

	/// <summary>Turns aliased rasterizer output (rows of runs) into bands.</summary>
	private struct RegionRowSink : ICoverageSink
	{
		public readonly Builder Builder;
		private readonly List<int> row;
		private int rowY;

		public RegionRowSink(Builder builder)
		{
			this.Builder = builder;
			this.row = new List<int>();
			this.rowY = int.MinValue;
		}

		public void Span(int y, int x, ReadOnlySpan<byte> coverage)
		{
			for (int i = 0; i < coverage.Length; i++)
			{
				if (coverage[i] != 0)
				{
					this.Run(y, x + i, 1, coverage[i]);
				}
			}
		}

		public void Run(int y, int x, int length, byte coverage)
		{
			if (y != this.rowY)
			{
				this.Finish();
				this.rowY = y;
			}

			if (this.row.Count > 0 && this.row[^1] == x)
			{
				this.row[^1] = x + length;
			}
			else
			{
				this.row.Add(x);
				this.row.Add(x + length);
			}
		}

		public void Finish()
		{
			if (this.row.Count > 0)
			{
				this.Builder.AddBand(this.rowY, this.rowY + 1, this.row);
				this.row.Clear();
			}
		}
	}

	/// <summary>Builds a canonical region from bands added top to bottom.</summary>
	internal sealed class Builder
	{
		private int[] bandY;
		private int[] bandStart;
		private int[] xs;
		private int bandCount;
		private int xCount;

		/// <summary>Initializes a new instance of the <see cref="Builder"/> class.</summary>
		/// <param name="bandCapacity">The number of bands to make room for.</param>
		/// <param name="coordinateCapacity">The number of interval coordinates to make room for.</param>
		public Builder(int bandCapacity = 4, int coordinateCapacity = 16)
		{
			this.bandY = new int[2 * Math.Max(1, bandCapacity)];
			this.bandStart = new int[Math.Max(1, bandCapacity) + 1];
			this.xs = new int[Math.Max(2, coordinateCapacity)];
		}

		/// <summary>Gets the number of integers the buffers hold.</summary>
		public int Capacity => this.bandY.Length + this.bandStart.Length + this.xs.Length;

		/// <summary>Empties the builder for another region and makes room as the constructor does.</summary>
		public void Reset(int bandCapacity, int coordinateCapacity)
		{
			this.bandCount = 0;
			this.xCount = 0;
			this.bandStart[0] = 0;
			if (this.bandStart.Length < bandCapacity + 1)
			{
				this.bandY = new int[2 * bandCapacity];
				this.bandStart = new int[bandCapacity + 1];
			}

			if (this.xs.Length < coordinateCapacity)
			{
				this.xs = new int[coordinateCapacity];
			}
		}

		/// <summary>Adds band [<paramref name="top"/>, <paramref name="bottom"/>) with sorted, disjoint,
		/// non-touching intervals (pairs). Bands must be added in increasing, non-overlapping order; empty bands are
		/// ignored and a band identical to the band right above it extends that band.</summary>
		public void AddBand(int top, int bottom, List<int> intervals)
		{
			if (intervals.Count == 0 || top >= bottom)
			{
				return;
			}

			int count = this.bandCount;
			if (count > 0 && this.bandY[(2 * count) - 1] == top)
			{
				int s = this.bandStart[count - 1] * 2, e = this.xCount;
				if (e - s == intervals.Count)
				{
					bool same = true;
					for (int i = 0; i < intervals.Count && same; i++)
					{
						same = this.xs[s + i] == intervals[i];
					}

					if (same)
					{
						this.bandY[(2 * count) - 1] = bottom;
						return;
					}
				}
			}

			this.Reserve(1, intervals.Count);
			intervals.CopyTo(this.xs, this.xCount);
			this.Append(top, bottom, intervals.Count);
		}

		/// <summary>Adds a band, see <see cref="AddBand(int, int, List{int})"/>.</summary>
		public void AddBand(int top, int bottom, ReadOnlySpan<int> intervals)
		{
			if (intervals.Length == 0 || top >= bottom)
			{
				return;
			}

			int count = this.bandCount;
			if (count > 0 && this.bandY[(2 * count) - 1] == top)
			{
				int s = this.bandStart[count - 1] * 2;
				if (intervals.SequenceEqual(new ReadOnlySpan<int>(this.xs, s, this.xCount - s)))
				{
					this.bandY[(2 * count) - 1] = bottom;
					return;
				}
			}

			this.Reserve(1, intervals.Length);
			intervals.CopyTo(this.xs.AsSpan(this.xCount));
			this.Append(top, bottom, intervals.Length);
		}

		/// <summary>Adds bands [<paramref name="first"/>, <paramref name="end"/>) of <paramref name="source"/>
		/// unchanged: the same as adding them one by one.</summary>
		public void AddBands(ScanRegion source, int first, int end)
		{
			// The first one may extend the band above it; the others cannot, a region being canonical.
			this.AddBand(source.bandY[2 * first], source.bandY[(2 * first) + 1], source.Intervals(first));
			first++;
			if (first >= end)
			{
				return;
			}

			int bands = end - first, from = 2 * source.bandStart[first], length = (2 * source.bandStart[end]) - from;
			this.Reserve(bands, length);
			Array.Copy(source.bandY, 2 * first, this.bandY, 2 * this.bandCount, 2 * bands);
			Array.Copy(source.xs, from, this.xs, this.xCount, length);
			int shift = (this.xCount - from) / 2;
			for (int i = 1; i <= bands; i++)
			{
				this.bandStart[this.bandCount + i] = source.bandStart[first + i] + shift;
			}

			this.bandCount += bands;
			this.xCount += length;
		}

		/// <summary>Creates the region.</summary>
		public ScanRegion Build()
		{
			if (this.bandCount == 0)
			{
				return Empty;
			}

			return new ScanRegion(
				this.bandY.AsSpan(0, 2 * this.bandCount).ToArray(),
				this.bandCount == 1 && this.xCount == 2 ? SingleBandStart : this.bandStart.AsSpan(0, this.bandCount + 1).ToArray(),
				this.xs.AsSpan(0, this.xCount).ToArray());
		}

		private void Append(int top, int bottom, int length)
		{
			this.bandY[2 * this.bandCount] = top;
			this.bandY[(2 * this.bandCount) + 1] = bottom;
			this.xCount += length;
			this.bandCount++;
			this.bandStart[this.bandCount] = this.xCount / 2;
		}

		private void Reserve(int bands, int coordinates)
		{
			if (this.bandCount + bands + 1 > this.bandStart.Length)
			{
				int capacity = Math.Max(this.bandCount + bands, 2 * this.bandCount);
				Array.Resize(ref this.bandY, 2 * capacity);
				Array.Resize(ref this.bandStart, capacity + 1);
			}

			if (this.xCount + coordinates > this.xs.Length)
			{
				Array.Resize(ref this.xs, Math.Max(this.xCount + coordinates, 2 * this.xs.Length));
			}
		}
	}
}
