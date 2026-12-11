// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Raster;

/// <summary>
/// Scanline polygon rasterizer producing per-pixel coverage, in two modes:
/// <list type="bullet">
/// <item><b>Antialiased</b>: the exact area of each pixel covered by the polygon (signed-area accumulation per cell,
/// then the fill rule applied to the accumulated winding), so half-pixel edges give exactly 50%.</item>
/// <item><b>Aliased</b>: GDI+ pixel inclusion. A pixel is filled when its centre is inside; a centre exactly on an
/// edge is inside for top and left edges and outside for bottom and right edges (half-open sampling).</item>
/// </list>
/// The geometry is clipped to the bounds first (in double precision), so huge coordinates cost no more than the
/// bounds; contours with NaN or infinite coordinates are ignored.
/// </summary>
/// <remarks>
/// <para>Pixel centres: with pixel centre <c>c</c> (0 for PixelOffsetMode None, 0.5 for Half, see
/// <see cref="RasterSettings.PixelCenter"/>), pixel (x, y) is the square [x + c - 0.5, x + c + 0.5) × [y + c - 0.5,
/// y + c + 0.5). In antialiased mode this is a shift of the geometry by 0.5 - c.</para>
/// <para>GDI+ parity: unverified (aliased tie rule for centres exactly on an edge: top/left inclusive,
/// bottom/right exclusive; and AA coverage rounding, 50% = 128).</para>
/// <para>Work is done in bands of rows so memory stays proportional to the edge crossings of one band. An instance
/// keeps scratch buffers between calls; it is not thread-safe.</para>
/// <para>GDI+ parity: unverified (GDI+ antialiasing is documented as an 8x4 box filter, i.e. coverage quantized to 32
/// levels; we compute the exact area, which differs by at most 1/64 per pixel on straight edges).</para>
/// </remarks>
internal sealed class Rasterizer
{
	/// <summary>The largest absolute device coordinate of the raster bounds (2^23, twice the GDI+ infinite region).</summary>
	public const int MaxCoordinate = 1 << 23;

	private const int BandHeight = 32;

	// Bands whose cells outnumber an eighth of their pixels switch from sparse cells to a dense accumulation buffer
	// (no sorting; cost proportional to the touched row extents). Only for bounds up to this width.
	private const int MaxDenseWidth = 8192;

	// The fixed point of covers and areas: 1/16384 pixel (60 times finer than a coverage level). Rows are summed in 32
	// bits, so up to 131071 overlapping windings (far beyond any real path) accumulate without overflow.
	private const int One = 1 << 14;
	private const float InverseOne = 1F / One;

	private readonly int[] rowMin = new int[BandHeight];
	private readonly int[] rowMax = new int[BandHeight];
	private Edge[] edges = new Edge[64];
	private int[] edgeTops = new int[64];
	private int edgeCount;
	private int[] active = new int[64];
	private int activeCount;

	private long[] cellKeys = new long[256];
	private Cell[] cells = new Cell[256];
	private long[] sortKeys = Array.Empty<long>();
	private Cell[] sortCells = Array.Empty<Cell>();
	private int cellCount;
	private long lastKey = -1;
	private int denseLimit;
	private bool dense;
	private int denseStride;
	private int[] denseCover = Array.Empty<int>();
	private int[] denseArea = Array.Empty<int>();
	private byte[] lineBuffer = Array.Empty<byte>();

	private byte[] spanBuffer = new byte[256];

	/// <summary>Gets the number of elements of the scratch buffers this instance keeps (for pooling decisions).</summary>
	public int ScratchLength => this.edges.Length + this.cells.Length + this.sortCells.Length + this.denseCover.Length + this.denseArea.Length + this.lineBuffer.Length + this.spanBuffer.Length;

	private int left;
	private int top;
	private int right;
	private int bottom;
	private int bandTop;
	private double center;
	private bool antialias;
	private FillRule fillRule;

	// Row emitter state.
	private int pendingKind; // 0 none, 1 span, 2 run
	private int spanStart;
	private int spanLength;
	private int runStart;
	private int runLength;
	private byte runValue;

	// A rasterizer per thread for callers that have none of their own (a clip mask, the scans of a region): making one
	// allocates its edge and cell buffers. It is taken out while in use and not put back after a large shape.
	private const long MaxThreadRasterizerBytes = 256 * 1024;

	[ThreadStatic]
	private static Rasterizer? threadRasterizer;

	/// <summary>Takes this thread's spare rasterizer (or a new one); give it back with <see cref="ReturnThreadInstance"/>.</summary>
	internal static Rasterizer TakeThreadInstance()
	{
		Rasterizer rasterizer = threadRasterizer ?? new Rasterizer();
		threadRasterizer = null;
		return rasterizer;
	}

	/// <summary>Gives back a rasterizer taken with <see cref="TakeThreadInstance"/>, after a completed call.</summary>
	internal static void ReturnThreadInstance(Rasterizer rasterizer)
	{
		if (rasterizer.RetainedBytes <= MaxThreadRasterizerBytes)
		{
			threadRasterizer = rasterizer;
		}
	}

	/// <summary>Gets an estimate of the bytes the work buffers keep between calls (they only grow).</summary>
	internal long RetainedBytes
		=> ((long)this.edges.Length * Unsafe.SizeOf<Edge>()) + ((long)this.edgeTops.Length * sizeof(int)) + ((long)this.active.Length * sizeof(int))
			+ ((long)(this.cellKeys.Length + this.sortKeys.Length) * sizeof(long)) + ((long)(this.cells.Length + this.sortCells.Length) * Unsafe.SizeOf<Cell>())
			+ ((long)(this.denseCover.Length + this.denseArea.Length) * sizeof(int)) + this.lineBuffer.Length + this.spanBuffer.Length;

	/// <summary>Gets or sets a value indicating whether bands always use sparse cells (for tests).</summary>
	internal bool DisableDenseBands { get; set; }

	/// <summary>Rasterizes <paramref name="polygon"/> into <paramref name="sink"/>.</summary>
	/// <param name="polygon">The polygon in device coordinates.</param>
	/// <param name="bounds">The device pixels to produce (typically the target bounds intersected with the clip
	/// bounds). Nothing outside is reported.</param>
	/// <param name="antialias">Whether to compute exact-area coverage (true) or GDI+ aliased inclusion (false).</param>
	/// <param name="pixelCenter">The pixel centre offset, 0 or 0.5 (see <see cref="RasterSettings.PixelCenter"/>).</param>
	/// <param name="sink">Receives the coverage.</param>
	public void Rasterize<TSink>(Polygon polygon, Rectangle bounds, bool antialias, float pixelCenter, ref TSink sink)
		where TSink : ICoverageSink
	{
		Arguments.ThrowIfNull(polygon);
		this.Rasterize(polygon.Contours, polygon.FillRule, bounds, antialias, pixelCenter, ref sink);
	}

	/// <summary>Rasterizes closed contours into <paramref name="sink"/> (see the <see cref="Polygon"/> overload).</summary>
	public void Rasterize<TSink>(IReadOnlyList<PointF[]> contours, FillRule fillRule, Rectangle bounds, bool antialias, float pixelCenter, ref TSink sink)
		where TSink : ICoverageSink
	{
		Arguments.ThrowIfNull(contours);
		if (!this.Begin(fillRule, bounds, antialias, pixelCenter))
		{
			return;
		}

		for (int i = 0; i < contours.Count; i++)
		{
			PointF[]? contour = contours[i];
			if (contour != null)
			{
				this.AddContour(contour);
			}
		}

		if (this.edgeCount > 0)
		{
			this.Sweep(ref sink);
		}
	}

	/// <summary>
	/// Rasterizes the figures of <paramref name="figures"/> (each implicitly closed, open or not; figures with fewer
	/// than three points enclose no area and are skipped) into <paramref name="sink"/>, without allocating.
	/// </summary>
	/// <param name="figures">The figures in device coordinates.</param>
	/// <param name="fillRule">The fill rule.</param>
	/// <param name="bounds">The device pixels to produce.</param>
	/// <param name="antialias">Whether to compute exact-area coverage.</param>
	/// <param name="pixelCenter">The pixel centre offset, 0 or 0.5.</param>
	/// <param name="sink">Receives the coverage.</param>
	public void Rasterize<TSink>(Polylines figures, FillRule fillRule, Rectangle bounds, bool antialias, float pixelCenter, ref TSink sink)
		where TSink : ICoverageSink
	{
		Arguments.ThrowIfNull(figures);
		if (!this.Begin(fillRule, bounds, antialias, pixelCenter))
		{
			return;
		}

		for (int i = 0; i < figures.FigureCount; i++)
		{
			this.AddContour(figures.GetFigure(i));
		}

		if (this.edgeCount > 0)
		{
			this.Sweep(ref sink);
		}
	}

	private bool Begin(FillRule fillRule, Rectangle bounds, bool antialias, float pixelCenter)
	{
		if (!MathCompat.IsFinite(pixelCenter) || pixelCenter < -1 || pixelCenter > 1)
		{
			throw new ArgumentOutOfRangeException(nameof(pixelCenter));
		}

		long l = Math.Max(bounds.Left, -MaxCoordinate);
		long t = Math.Max(bounds.Top, -MaxCoordinate);
		long r = Math.Min((long)bounds.Left + bounds.Width, MaxCoordinate);
		long b = Math.Min((long)bounds.Top + bounds.Height, MaxCoordinate);
		if (l >= r || t >= b)
		{
			return false;
		}

		this.left = (int)l;
		this.top = (int)t;
		this.right = (int)r;
		this.bottom = (int)b;
		this.center = pixelCenter;
		this.antialias = antialias;
		this.fillRule = fillRule;
		this.edgeCount = 0;
		return true;
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void AddContour(ReadOnlySpan<PointF> contour)
	{
		if (contour.Length < 3 || !AllFinite(contour))
		{
			return;
		}

		double shift = this.antialias ? 0.5 - this.center : 0;
		PointF prev = contour[^1];
		for (int j = 0; j < contour.Length; j++)
		{
			PointF p = contour[j];
			if (this.antialias)
			{
				this.AddAreaSegment(prev.X + shift, prev.Y + shift, p.X + shift, p.Y + shift);
			}
			else
			{
				this.AddSampledSegment(prev.X, prev.Y, p.X, p.Y);
			}

			prev = p;
		}
	}

	private static bool AllFinite(ReadOnlySpan<PointF> contour)
	{
		foreach (PointF p in contour)
		{
			if (!MathCompat.IsFinite(p.X) || !MathCompat.IsFinite(p.Y))
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>Adds a segment for exact-area coverage: clipped to the bounds in y, split at the left and right bounds;
	/// parts left of the bounds become vertical at the left bound (they still change the winding of every pixel to
	/// their right), parts right of the bounds are dropped (they affect no pixel inside).</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void AddAreaSegment(double x0, double y0, double x1, double y1)
	{
		if (y0 == y1)
		{
			return;
		}

		float sign = 1;
		if (y0 > y1)
		{
			(x0, y0, x1, y1) = (x1, y1, x0, y0);
			sign = -1;
		}

		double t = this.top, b = this.bottom, l = this.left, r = this.right;
		if (y1 <= t || y0 >= b)
		{
			return;
		}

		double ox0 = x0, oy0 = y0, ox1 = x1, oy1 = y1;
		double dxdy = (ox1 - ox0) / (oy1 - oy0);
		if (y0 < t)
		{
			x0 = ClampBetween(ox0 + ((t - oy0) * dxdy), ox0, ox1);
			y0 = t;
		}

		if (y1 > b)
		{
			x1 = ClampBetween(ox0 + ((b - oy0) * dxdy), ox0, ox1);
			y1 = b;
		}

		if (!(y0 < y1))
		{
			return;
		}

		if (x0 >= r && x1 >= r)
		{
			return;
		}

		if (x0 <= l && x1 <= l)
		{
			this.PushEdge(l, y0, l, y1, sign);
			return;
		}

		// Split at x = left and x = right where the segment crosses them.
		Span<double> xs = stackalloc double[4];
		Span<double> ys = stackalloc double[4];
		int n = 0;
		xs[n] = x0;
		ys[n++] = y0;
		double dydx = (y1 - y0) / (x1 - x0);
		bool crossesLeft = (x0 < l && x1 > l) || (x0 > l && x1 < l);
		bool crossesRight = (x0 < r && x1 > r) || (x0 > r && x1 < r);
		if (crossesLeft && crossesRight && x0 > x1)
		{
			// Going left: the right crossing comes first.
			xs[n] = r;
			ys[n++] = ClampBetween(y0 + ((r - x0) * dydx), y0, y1);
			xs[n] = l;
			ys[n++] = ClampBetween(y0 + ((l - x0) * dydx), y0, y1);
		}
		else
		{
			if (crossesLeft)
			{
				xs[n] = l;
				ys[n++] = ClampBetween(y0 + ((l - x0) * dydx), y0, y1);
			}

			if (crossesRight)
			{
				xs[n] = r;
				ys[n++] = ClampBetween(y0 + ((r - x0) * dydx), y0, y1);
			}
		}

		xs[n] = x1;
		ys[n++] = y1;
		for (int i = 0; i + 1 < n; i++)
		{
			double xa = xs[i], xb = xs[i + 1], ya = ys[i], yb = ys[i + 1];
			if (!(ya < yb))
			{
				continue;
			}

			double mid = (xa + xb) * 0.5;
			if (mid >= r)
			{
				continue;
			}

			if (mid <= l)
			{
				this.PushEdge(l, ya, l, yb, sign);
			}
			else
			{
				this.PushEdge(MathCompat.Clamp(xa, l, r), ya, MathCompat.Clamp(xb, l, r), yb, sign);
			}
		}
	}

	/// <summary>Adds a segment for aliased sampling (no clipping: crossings are computed from the original endpoints
	/// so ties at pixel centres are decided exactly).</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void AddSampledSegment(double x0, double y0, double x1, double y1)
	{
		if (y0 == y1)
		{
			return;
		}

		float sign = 1;
		if (y0 > y1)
		{
			(x0, y0, x1, y1) = (x1, y1, x0, y0);
			sign = -1;
		}

		// Rows whose sample line y + c lies in [y0, y1).
		double firstRow = Math.Ceiling(y0 - this.center);
		double lastRow = Math.Ceiling(y1 - this.center) - 1;
		if (firstRow < this.top)
		{
			firstRow = this.top;
		}

		if (lastRow > this.bottom - 1)
		{
			lastRow = this.bottom - 1;
		}

		if (firstRow > lastRow)
		{
			return;
		}

		this.EnsureEdgeCapacity();
		ref Edge e = ref this.edges[this.edgeCount];
		e.X0 = x0;
		e.Y0 = y0;
		e.X1 = x1;
		e.Y1 = y1;
		e.DxDy = 0;
		e.Sign = sign;
		e.Top = (int)firstRow;
		e.Bottom = (int)lastRow + 1;
		this.edgeTops[this.edgeCount] = e.Top;
		this.edgeCount++;
	}

	private void PushEdge(double x0, double y0, double x1, double y1, float sign)
	{
		this.EnsureEdgeCapacity();
		ref Edge e = ref this.edges[this.edgeCount];
		e.X0 = x0;
		e.Y0 = y0;
		e.X1 = x1;
		e.Y1 = y1;
		e.DxDy = (x1 - x0) / (y1 - y0);
		e.Sign = sign;
		e.Top = (int)Math.Floor(y0);
		e.Bottom = (int)Math.Ceiling(y1);
		this.edgeTops[this.edgeCount] = e.Top;
		this.edgeCount++;
	}

	private void EnsureEdgeCapacity()
	{
		if (this.edgeCount == this.edges.Length)
		{
			int size = checked(this.edges.Length * 2);
			Array.Resize(ref this.edges, size);
			Array.Resize(ref this.edgeTops, size);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static double ClampBetween(double v, double a, double b)
	{
		return a <= b ? MathCompat.Clamp(v, a, b) : MathCompat.Clamp(v, b, a);
	}

	// ---------------------------------------------------------------------------------------------------------------
	// Band sweep
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void Sweep<TSink>(ref TSink sink)
		where TSink : ICoverageSink
	{
		Array.Sort(this.edgeTops, this.edges, 0, this.edgeCount);
		if (this.active.Length < this.edgeCount)
		{
			this.active = new int[this.edgeCount];
		}

		this.activeCount = 0;
		int next = 0;
		int maxBottom = int.MinValue;
		for (int i = 0; i < this.edgeCount; i++)
		{
			maxBottom = Math.Max(maxBottom, this.edges[i].Bottom);
		}

		int bt = this.edges[0].Top;
		while (bt < maxBottom)
		{
			// Drop finished edges, skip empty rows, add new edges.
			int kept = 0;
			for (int i = 0; i < this.activeCount; i++)
			{
				int idx = this.active[i];
				if (this.edges[idx].Bottom > bt)
				{
					this.active[kept++] = idx;
				}
			}

			this.activeCount = kept;
			if (this.activeCount == 0)
			{
				if (next >= this.edgeCount)
				{
					break;
				}

				bt = Math.Max(bt, this.edges[next].Top);
			}

			int bb = (int)Math.Min((long)bt + BandHeight, maxBottom);
			while (next < this.edgeCount && this.edges[next].Top < bb)
			{
				this.active[this.activeCount++] = next++;
			}

			this.cellCount = 0;
			this.lastKey = -1;
			this.bandTop = bt;
			this.dense = false;
			int width = this.right - this.left;
			this.denseLimit = width <= MaxDenseWidth && !this.DisableDenseBands ? Math.Max(256, (bb - bt) * width / 8) : int.MaxValue;
			for (int i = 0; i < this.activeCount; i++)
			{
				ref Edge e = ref this.edges[this.active[i]];
				if (this.antialias)
				{
					this.WalkAreaEdge(ref e, bt, bb);
				}
				else
				{
					this.WalkSampledEdge(ref e, bt, bb);
				}
			}

			if (this.dense)
			{
				this.EmitDenseBand(bb - bt, ref sink);
			}
			else if (this.cellCount > 0)
			{
				this.EmitBand(ref sink);
			}

			bt = bb;
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void WalkAreaEdge(ref Edge e, int bt, int bb)
	{
		if (e.Y1 <= bt || e.Y0 >= bb)
		{
			return;
		}

		double ya = e.Y0, xa = e.X0;
		if (ya < bt)
		{
			ya = bt;
			xa = this.XAt(ref e, ya);
		}

		double yb = e.Y1, xb = e.X1;
		if (yb > bb)
		{
			yb = bb;
			xb = this.XAt(ref e, yb);
		}

		int row = (int)Math.Floor(ya);
		double y = ya, x = xa;
		while (true)
		{
			double rowEnd = row + 1;
			double yEnd, xEnd;
			if (yb <= rowEnd)
			{
				yEnd = yb;
				xEnd = xb;
			}
			else
			{
				yEnd = rowEnd;
				xEnd = this.XAt(ref e, yEnd);
			}

			if (yEnd > y)
			{
				this.RowSegment(row, x, y, xEnd, yEnd, e.Sign);
			}

			if (yEnd >= yb)
			{
				break;
			}

			row++;
			x = xEnd;
			y = yEnd;
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private double XAt(ref Edge e, double y)
	{
		if (e.X0 == e.X1)
		{
			return e.X0;
		}

		return ClampBetween(e.X0 + ((y - e.Y0) * e.DxDy), e.X0, e.X1);
	}

	/// <summary>Accumulates the part of an edge inside one pixel row (y0 &lt; y1 within [row, row + 1]).</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void RowSegment(int row, double x0, double y0, double x1, double y1, float sign)
	{
		int s = sign < 0 ? -1 : 1;
		if (x0 == x1)
		{
			double col = Math.Floor(x0);
			int cover = (int)(Fixed(y1) - Fixed(y0)) * s;
			this.AddCell((int)col, row, cover, Area(cover, 1 - (x0 - col)));
			return;
		}

		double dydx = (y1 - y0) / (x1 - x0);
		if (x0 < x1)
		{
			int col = (int)Math.Floor(x0);
			double xs = x0;
			long fys = Fixed(y0);
			while (true)
			{
				double boundary = col + 1;
				double xe, ye;
				if (x1 <= boundary)
				{
					xe = x1;
					ye = y1;
				}
				else
				{
					xe = boundary;
					ye = Math.Min(y0 + ((boundary - x0) * dydx), y1);
				}

				long fye = Fixed(ye);
				int cover = (int)(fye - fys) * s;
				this.AddCell(col, row, cover, Area(cover, boundary - ((xs + xe) * 0.5)));
				if (xe >= x1)
				{
					return;
				}

				xs = xe;
				fys = fye;
				col++;
			}
		}
		else
		{
			int col = (int)Math.Ceiling(x0) - 1;
			double xs = x0;
			long fys = Fixed(y0);
			while (true)
			{
				double boundary = col;
				double xe, ye;
				if (x1 >= boundary)
				{
					xe = x1;
					ye = y1;
				}
				else
				{
					xe = boundary;
					ye = Math.Min(y0 + ((boundary - x0) * dydx), y1);
				}

				long fye = Fixed(ye);
				int cover = (int)(fye - fys) * s;
				this.AddCell(col, row, cover, Area(cover, col + 1 - ((xs + xe) * 0.5)));
				if (xe <= x1)
				{
					return;
				}

				xs = xe;
				fys = fye;
				col--;
			}
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void WalkSampledEdge(ref Edge e, int bt, int bb)
	{
		int r0 = Math.Max(e.Top, bt);
		int r1 = Math.Min(e.Bottom, bb);
		if (r0 >= r1)
		{
			return;
		}

		double c = this.center;
		double dx = e.X1 - e.X0, dy = e.Y1 - e.Y0;
		double l = this.left, rLimit = this.right - 1;
		for (int row = r0; row < r1; row++)
		{
			// Multiply before dividing, so crossings that are exactly representable are computed exactly.
			double x = e.X0 + (((row + c) - e.Y0) * dx / dy);
			double v = x - c;
			int col;
			if (v <= l)
			{
				col = this.left;
			}
			else if (v > rLimit)
			{
				continue;
			}
			else
			{
				col = (int)Math.Ceiling(v);
			}

			int winding = e.Sign < 0 ? -One : One;
			this.AddCell(col, row, winding, winding);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private void AddCell(int col, int row, int cover, int area)
	{
		if (col >= this.right)
		{
			return;
		}

		if (col < this.left)
		{
			col = this.left;
		}

		if (this.dense)
		{
			int r = row - this.bandTop, c = col - this.left;
			int index = (r * this.denseStride) + c;
			this.denseCover[index] += cover;
			this.denseArea[index] += area;
			if (c < this.rowMin[r])
			{
				this.rowMin[r] = c;
			}

			if (c > this.rowMax[r])
			{
				this.rowMax[r] = c;
			}

			return;
		}

		long key = ((long)(row - this.bandTop) << 32) | (uint)(col - this.left);
		if (key == this.lastKey)
		{
			ref Cell last = ref this.cells[this.cellCount - 1];
			last.Cover += cover;
			last.Area += area;
			return;
		}

		if (this.cellCount >= this.denseLimit)
		{
			this.SwitchToDense();
			this.AddCell(col, row, cover, area);
			return;
		}

		if (this.cellCount == this.cells.Length)
		{
			int size = checked(this.cells.Length * 2);
			Array.Resize(ref this.cells, size);
			Array.Resize(ref this.cellKeys, size);
		}

		this.cellKeys[this.cellCount] = key;
		ref Cell cell = ref this.cells[this.cellCount++];
		cell.Cover = cover;
		cell.Area = area;
		this.lastKey = key;
	}

	/// <summary>Moves the band's sparse cells into the dense accumulation buffer and continues densely.</summary>
	private void SwitchToDense()
	{
		this.denseStride = this.right - this.left;
		int size = BandHeight * this.denseStride;
		if (this.denseCover.Length < size)
		{
			// The buffers are kept all-zero between bands (the dense sweep clears what it reads).
			this.denseCover = new int[size];
			this.denseArea = new int[size];
		}

		ArrayCompat.Fill(this.rowMin, int.MaxValue);
		ArrayCompat.Fill(this.rowMax, -1);
		this.dense = true;
		for (int i = 0; i < this.cellCount; i++)
		{
			long key = this.cellKeys[i];
			this.AddCell(this.left + (int)(uint)key, this.bandTop + (int)(key >> 32), this.cells[i].Cover, this.cells[i].Area);
		}

		this.cellCount = 0;
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void EmitDenseBand<TSink>(int rows, ref TSink sink)
		where TSink : ICoverageSink
	{
		if (this.lineBuffer.Length < this.denseStride)
		{
			this.lineBuffer = new byte[this.denseStride];
		}

		byte[] line = this.lineBuffer;
		int[] coverArray = this.denseCover, areaArray = this.denseArea;
		for (int r = 0; r < rows; r++)
		{
			int min = this.rowMin[r], max = this.rowMax[r];
			if (max < 0)
			{
				continue;
			}

			int y = this.bandTop + r;
			int rowStart = r * this.denseStride;
			int acc = 0;
			for (int c = min; c <= max; c++)
			{
				int index = rowStart + c;
				int v = acc + areaArray[index];
				acc += coverArray[index];
				areaArray[index] = 0;
				coverArray[index] = 0;
				line[c] = this.Coverage(v);
			}

			this.pendingKind = 0;
			int i = min;
			while (i <= max)
			{
				byte value = line[i];
				int j = i + 1;
				while (j <= max && line[j] == value)
				{
					j++;
				}

				if (j - i >= 4 || value == 0)
				{
					this.RunOut(y, this.left + i, j - i, value, ref sink);
				}
				else
				{
					for (int k = i; k < j; k++)
					{
						this.Pixel(y, this.left + k, value, ref sink);
					}
				}

				i = j;
			}

			if (max + 1 < this.denseStride)
			{
				this.RunOut(y, this.left + max + 1, this.denseStride - max - 1, this.Coverage(acc), ref sink);
			}

			this.Flush(y, ref sink);
		}

		this.dense = false;
	}

	// ---------------------------------------------------------------------------------------------------------------
	// Coverage output
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void EmitBand<TSink>(ref TSink sink)
		where TSink : ICoverageSink
	{
		int n = this.cellCount;
		this.SortCells(n);
		long[] keys = this.cellKeys;
		Cell[] cs = this.cells;
		int i = 0;
		while (i < n)
		{
			int rowKey = (int)(keys[i] >> 32);
			int y = this.bandTop + rowKey;
			int acc = 0;
			this.pendingKind = 0;
			while (i < n && (int)(keys[i] >> 32) == rowKey)
			{
				int col = (int)(uint)keys[i];
				int area = 0, cover = 0;
				do
				{
					area += cs[i].Area;
					cover += cs[i].Cover;
					i++;
				}
				while (i < n && keys[i] == keys[i - 1]);

				int x = this.left + col;
				this.Pixel(y, x, this.Coverage(acc + area), ref sink);
				acc += cover;
				int nextX = (i < n && (int)(keys[i] >> 32) == rowKey) ? this.left + (int)(uint)keys[i] : this.right;
				if (nextX > x + 1)
				{
					this.RunOut(y, x + 1, nextX - x - 1, this.Coverage(acc), ref sink);
				}
			}

			this.Flush(y, ref sink);
		}
	}

	/// <summary>Sorts the cells of the band by (row, column): insertion sort for a few cells, otherwise an LSD radix
	/// sort on the significant key bits (row in the band, column), which is linear in the number of cells.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void SortCells(int n)
	{
		if (n > 32 && n < 4096)
		{
			this.SortCellsByRow(n);
			return;
		}

		if (n <= 32)
		{
			long[] k = this.cellKeys;
			Cell[] c = this.cells;
			for (int i = 1; i < n; i++)
			{
				long key = k[i];
				Cell cell = c[i];
				int j = i - 1;
				while (j >= 0 && k[j] > key)
				{
					k[j + 1] = k[j];
					c[j + 1] = c[j];
					j--;
				}

				k[j + 1] = key;
				c[j + 1] = cell;
			}

			return;
		}

		int colBits = 64 - BitOperations.LeadingZeroCount((ulong)(uint)(this.right - this.left));
		int rowBits = 64 - BitOperations.LeadingZeroCount((ulong)BandHeight);
		int bits = colBits + rowBits;
		if (this.sortKeys.Length < n)
		{
			this.sortKeys = new long[this.cellKeys.Length];
			this.sortCells = new Cell[this.cellKeys.Length];
		}

		// Compact keys: row << colBits | column.
		long[] src = this.cellKeys;
		for (int i = 0; i < n; i++)
		{
			long key = src[i];
			src[i] = ((key >> 32) << colBits) | (uint)key;
		}

		const int DigitBits = 11;
		Span<int> counts = stackalloc int[1 << DigitBits];
		Cell[] cellsSrc = this.cells;
		long[] dst = this.sortKeys;
		Cell[] cellsDst = this.sortCells;
		for (int shift = 0; shift < bits; shift += DigitBits)
		{
			counts.Clear();
			for (int i = 0; i < n; i++)
			{
				counts[(int)(src[i] >> shift) & ((1 << DigitBits) - 1)]++;
			}

			int sum = 0;
			for (int d = 0; d < counts.Length; d++)
			{
				int c = counts[d];
				counts[d] = sum;
				sum += c;
			}

			for (int i = 0; i < n; i++)
			{
				int pos = counts[(int)(src[i] >> shift) & ((1 << DigitBits) - 1)]++;
				dst[pos] = src[i];
				cellsDst[pos] = cellsSrc[i];
			}

			(src, dst) = (dst, src);
			(cellsSrc, cellsDst) = (cellsDst, cellsSrc);
		}

		// Expand the keys back to row << 32 | column, into the cell arrays.
		long mask = (1L << colBits) - 1;
		for (int i = 0; i < n; i++)
		{
			long key = src[i];
			src[i] = ((key >> colBits) << 32) | (key & mask);
		}

		if (!ReferenceEquals(src, this.cellKeys))
		{
			(this.cellKeys, this.sortKeys) = (this.sortKeys, this.cellKeys);
			(this.cells, this.sortCells) = (this.sortCells, this.cells);
		}
	}

	/// <summary>Counting sort of the cells by row (stable), then an insertion sort of each row by column (rows hold a
	/// few cells each for typical shapes; long rows use <see cref="Array.Sort{TKey, TValue}(TKey[], TValue[], int, int)"/>).</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void SortCellsByRow(int n)
	{
		if (this.sortKeys.Length < n)
		{
			this.sortKeys = new long[this.cellKeys.Length];
			this.sortCells = new Cell[this.cellKeys.Length];
		}

		Span<int> starts = stackalloc int[BandHeight + 1];
		starts.Clear();
		long[] keys = this.cellKeys;
		Cell[] cells = this.cells;
		for (int i = 0; i < n; i++)
		{
			starts[(int)(keys[i] >> 32) + 1]++;
		}

		for (int r = 1; r <= BandHeight; r++)
		{
			starts[r] += starts[r - 1];
		}

		Span<int> fill = stackalloc int[BandHeight];
		starts.Slice(0, BandHeight).CopyTo(fill);
		long[] k = this.sortKeys;
		Cell[] c = this.sortCells;
		for (int i = 0; i < n; i++)
		{
			int pos = fill[(int)(keys[i] >> 32)]++;
			k[pos] = keys[i];
			c[pos] = cells[i];
		}

		for (int r = 0; r < BandHeight; r++)
		{
			int start = starts[r], end = starts[r + 1];
			if (end - start > 48)
			{
				Array.Sort(k, c, start, end - start);
				continue;
			}

			for (int i = start + 1; i < end; i++)
			{
				long key = k[i];
				if (k[i - 1] <= key)
				{
					continue;
				}

				Cell cell = c[i];
				int j = i - 1;
				while (j >= start && k[j] > key)
				{
					k[j + 1] = k[j];
					c[j + 1] = c[j];
					j--;
				}

				k[j + 1] = key;
				c[j + 1] = cell;
			}
		}

		(this.cellKeys, this.sortKeys) = (this.sortKeys, this.cellKeys);
		(this.cells, this.sortCells) = (this.sortCells, this.cells);
	}

	/// <summary>Returns a y coordinate in the fixed point of the covers (1/<see cref="One"/> pixel, truncated).</summary>
	/// <remarks>
	/// Covers are differences of fixed-point y values, so the covers of the pieces of an edge add up exactly to the cover
	/// of the whole edge, wherever it is cut: an edge folded at the left bound (one vertical piece) gives the same
	/// coverage to the pixels on its right as the same edge accumulated column by column with wider bounds (WPF NT,
	/// docs/sdm-issues/rasterizer-left-fold.md: partial redraws must equal whole ones).
	/// </remarks>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static long Fixed(double y) => (long)(y * One);

	/// <summary>Returns the area term of a cell: <paramref name="cover"/> times the covered fraction of its width (truncated).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int Area(int cover, double fraction) => (int)(cover * fraction);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private byte Coverage(int fixedWinding)
	{
		float a = MathF.Abs(fixedWinding * InverseOne);
		if (!this.antialias)
		{
			// Integral windings.
			int w = (int)(a + 0.5f);
			return (this.fillRule == FillRule.NonZero ? w != 0 : (w & 1) != 0) ? (byte)255 : (byte)0;
		}

		if (this.fillRule == FillRule.EvenOdd)
		{
			a -= 2 * MathF.Floor(a * 0.5f);
			if (a > 1)
			{
				a = 2 - a;
			}
		}
		else if (a > 1)
		{
			a = 1;
		}

		return (byte)(int)((a * 255f) + 0.5f);
	}

	private void Pixel<TSink>(int y, int x, byte value, ref TSink sink)
		where TSink : ICoverageSink
	{
		if (value == 0)
		{
			this.Flush(y, ref sink);
			return;
		}

		if (this.pendingKind == 2 && this.runStart + this.runLength == x && this.runValue == value)
		{
			this.runLength++;
			return;
		}

		if (this.pendingKind == 1 && this.spanStart + this.spanLength == x)
		{
			if (this.spanLength == this.spanBuffer.Length)
			{
				Array.Resize(ref this.spanBuffer, checked(this.spanBuffer.Length * 2));
			}

			this.spanBuffer[this.spanLength++] = value;
			return;
		}

		this.Flush(y, ref sink);
		this.pendingKind = 1;
		this.spanStart = x;
		this.spanBuffer[0] = value;
		this.spanLength = 1;
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void RunOut<TSink>(int y, int x, int length, byte value, ref TSink sink)
		where TSink : ICoverageSink
	{
		if (value == 0)
		{
			this.Flush(y, ref sink);
			return;
		}

		if (this.pendingKind == 2 && this.runStart + this.runLength == x && this.runValue == value)
		{
			this.runLength += length;
			return;
		}

		int start = x;
		if (this.pendingKind == 1 && this.spanStart + this.spanLength == x)
		{
			// Move trailing span pixels equal to the run value into the run.
			while (this.spanLength > 0 && this.spanBuffer[this.spanLength - 1] == value)
			{
				this.spanLength--;
				start--;
			}

			if (this.spanLength == 0)
			{
				this.pendingKind = 0;
			}
		}

		this.Flush(y, ref sink);
		this.pendingKind = 2;
		this.runStart = start;
		this.runLength = x + length - start;
		this.runValue = value;
	}

	private void Flush<TSink>(int y, ref TSink sink)
		where TSink : ICoverageSink
	{
		if (this.pendingKind == 1)
		{
			if (this.spanLength == 1)
			{
				sink.Run(y, this.spanStart, 1, this.spanBuffer[0]);
			}
			else
			{
				sink.Span(y, this.spanStart, new ReadOnlySpan<byte>(this.spanBuffer, 0, this.spanLength));
			}
		}
		else if (this.pendingKind == 2)
		{
			sink.Run(y, this.runStart, this.runLength, this.runValue);
		}

		this.pendingKind = 0;
	}

	private struct Edge
	{
		public double X0;
		public double Y0;
		public double X1;
		public double Y1;
		public double DxDy;
		public int Top;
		public int Bottom;
		public float Sign;
	}

	private struct Cell
	{
		// In 1/One of a pixel (fixed point).
		public int Cover;
		public int Area;
	}
}
