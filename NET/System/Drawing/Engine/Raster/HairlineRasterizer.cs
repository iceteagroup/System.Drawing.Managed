// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Raster;

/// <summary>
/// Draws device-space polylines one pixel wide (GDI+ hairlines: pens of width 0 or thinner than a device pixel,
/// producing coverage for an <see cref="ICoverageSink"/>.
/// </summary>
/// <remarks>
/// <para>Each segment is walked along its major axis, one pixel per column (x-major) or row (y-major) whose centre lies
/// between the end points, both ends included. <b>Aliased</b>: the pixel whose centre is nearest the line on the minor
/// axis is set (ties round down, i.e. towards the smaller coordinate + 0.5). <b>Antialiased</b>: the line is a band one
/// pixel thick along the minor axis and the two pixels it overlaps get its overlap as coverage (total 1 per step).</para>
/// <para>Coverage is collected in a dense buffer over the polylines' bounds (clipped to the draw bounds) and combined
/// with the maximum, so pixels shared by joined segments and closed figures are drawn once. The buffer is kept between
/// calls; an instance is not thread-safe.</para>
/// <para>GDI+ parity: unverified (inclusion of the last pixel of open figures; tie rounding of aliased pixels; GDI+
/// antialiased hairline weights).</para>
/// </remarks>
internal sealed class HairlineRasterizer
{
	/// <summary>The largest buffer (pixels) a call allocates; larger areas are processed in horizontal stripes.</summary>
	private const int MaxBufferPixels = 1 << 22;

	// The coverage buffer of a stripe. Small ones are one buffer per thread, left all zero after each use; larger ones
	// (the outline of a window is a megabyte) come from the array pools and are cleared when taken.
	private const int MaxThreadBufferBytes = 1 << 16;

	[ThreadStatic]
	private static byte[]? threadBuffer;

	private int[] rowMin = Array.Empty<int>();
	private int[] rowMax = Array.Empty<int>();

	/// <summary>Gets the number of elements of the scratch buffers this instance keeps (for pooling decisions).</summary>
	public int ScratchLength => this.rowMin.Length + this.rowMax.Length;

	/// <summary>Rasterizes the figures of <paramref name="lines"/> as one-pixel-wide lines.</summary>
	/// <param name="lines">The polylines in device coordinates (closed figures connect their last point to the first).</param>
	/// <param name="bounds">The device pixels to produce.</param>
	/// <param name="antialias">Whether to antialias.</param>
	/// <param name="pixelCenter">The pixel centre offset, 0 or 0.5 (see <see cref="RasterSettings.PixelCenter"/>).</param>
	/// <param name="sink">Receives the coverage.</param>
	public void Rasterize<TSink>(Polylines lines, Rectangle bounds, bool antialias, float pixelCenter, ref TSink sink)
		where TSink : ICoverageSink
	{
		Arguments.ThrowIfNull(lines);
		if (lines.FigureCount == 0 || bounds.Width <= 0 || bounds.Height <= 0)
		{
			return;
		}

		// Extent of the finite points, one pixel of margin for the antialiased neighbour.
		float minX = float.PositiveInfinity, minY = float.PositiveInfinity, maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
		for (int f = 0; f < lines.FigureCount; f++)
		{
			foreach (PointF p in lines.GetFigure(f))
			{
				if (MathCompat.IsFinite(p.X) && MathCompat.IsFinite(p.Y))
				{
					minX = Math.Min(minX, p.X);
					minY = Math.Min(minY, p.Y);
					maxX = Math.Max(maxX, p.X);
					maxY = Math.Max(maxY, p.Y);
				}
			}
		}

		if (minX > maxX)
		{
			return;
		}

		long l = Math.Max(bounds.Left, (long)Math.Floor(Math.Max(minX, int.MinValue / 2) - 2));
		long t = Math.Max(bounds.Top, (long)Math.Floor(Math.Max(minY, int.MinValue / 2) - 2));
		long r = Math.Min((long)bounds.Left + bounds.Width, (long)Math.Ceiling(Math.Min(maxX, int.MaxValue / 2) + 3));
		long b = Math.Min((long)bounds.Top + bounds.Height, (long)Math.Ceiling(Math.Min(maxY, int.MaxValue / 2) + 3));
		if (l >= r || t >= b)
		{
			return;
		}

		int width = (int)(r - l);
		int stripe = (int)Math.Max(1, Math.Min(b - t, MaxBufferPixels / width));
		for (long top = t; top < b; top += stripe)
		{
			int rows = (int)Math.Min(stripe, b - top);
			this.RasterizeStripe(lines, (int)l, (int)top, width, rows, antialias, pixelCenter, ref sink);
		}
	}

	/// <summary>
	/// Converts polylines to one quadrilateral per segment, <paramref name="halfWidth"/> on each side (flat ends), to be
	/// filled with the non-zero rule: the antialiased form of a hairline, a band one device pixel wide, without the
	/// joins and caps of a full stroke (they are below a pixel).
	/// </summary>
	/// <param name="lines">The polylines in device coordinates.</param>
	/// <param name="output">Receives the quadrilaterals (cleared first).</param>
	/// <param name="halfWidth">Half the band width (0.5 for one pixel).</param>
	public static void ToBands(Polylines lines, Polylines output, double halfWidth)
	{
		Arguments.ThrowIfNull(lines);
		Arguments.ThrowIfNull(output);
		output.Clear();
		for (int f = 0; f < lines.FigureCount; f++)
		{
			ReadOnlySpan<PointF> figure = lines.GetFigure(f);
			int segments = lines.IsClosed(f) && figure.Length > 2 ? figure.Length : figure.Length - 1;
			if (figure.Length == 1)
			{
				AddBand(output, figure[0], figure[0], halfWidth);
			}

			for (int i = 0; i < segments; i++)
			{
				AddBand(output, figure[i], figure[(i + 1) % figure.Length], halfWidth);
			}
		}
	}

	/// <summary>
	/// Gets the pixels of a single aliased line that is horizontal or vertical: the same ones that <see cref="Rasterize"/>
	/// produces one by one, as one rectangle.
	/// </summary>
	/// <param name="lines">The polylines in device coordinates.</param>
	/// <param name="bounds">The device pixels to produce.</param>
	/// <param name="pixelCenter">The pixel centre offset, 0 or 0.5.</param>
	/// <param name="run">The pixels inside <paramref name="bounds"/>; it can be empty.</param>
	/// <returns><see langword="false"/> when the polylines are anything else.</returns>
	public static bool TryGetRun(Polylines lines, Rectangle bounds, float pixelCenter, out Rectangle run)
	{
		Arguments.ThrowIfNull(lines);
		run = default;
		if (lines.FigureCount != 1)
		{
			return false;
		}

		ReadOnlySpan<PointF> figure = lines.GetFigure(0);
		if (figure.Length != 2)
		{
			return false;
		}

		PointF a = figure[0], b = figure[1];
		bool horizontal = a.Y == b.Y;
		if ((!horizontal && a.X != b.X) || !MathCompat.IsFinite(a.X) || !MathCompat.IsFinite(a.Y) || !MathCompat.IsFinite(b.X) || !MathCompat.IsFinite(b.Y))
		{
			return false;
		}

		double c = pixelCenter;
		double start = horizontal ? Math.Min(a.X, b.X) : Math.Min(a.Y, b.Y), end = horizontal ? Math.Max(a.X, b.X) : Math.Max(a.Y, b.Y);
		long first = (long)Math.Ceiling(start - c - 1e-9);
		long last = (long)Math.Floor(end - c + 1e-9);
		if (last < first)
		{
			first = last = (long)Math.Floor(((start + end) * 0.5) - c + 0.5);
		}

		long minor = (long)Math.Ceiling((horizontal ? a.Y : a.X) - c - 0.5);
		long left = Math.Max(horizontal ? first : minor, bounds.Left), right = Math.Min(horizontal ? last : minor, (long)bounds.Left + bounds.Width - 1);
		long top = Math.Max(horizontal ? minor : first, bounds.Top), bottom = Math.Min(horizontal ? minor : last, (long)bounds.Top + bounds.Height - 1);
		if (left <= right && top <= bottom)
		{
			run = new Rectangle((int)left, (int)top, (int)(right - left + 1), (int)(bottom - top + 1));
		}

		return true;
	}

	private static void AddBand(Polylines output, PointF a, PointF b, double halfWidth)
	{
		double dx = b.X - a.X, dy = b.Y - a.Y;
		double length = Math.Sqrt((dx * dx) + (dy * dy));
		if (!MathCompat.IsFinite(length))
		{
			return;
		}

		double ux, uy;
		if (length < 1e-9)
		{
			// A dot: a square of the band width.
			ux = 1;
			uy = 0;
			a = new PointF((float)(a.X - halfWidth), a.Y);
			b = new PointF((float)(b.X + halfWidth), b.Y);
		}
		else
		{
			ux = dx / length;
			uy = dy / length;
		}

		float nx = (float)(-uy * halfWidth), ny = (float)(ux * halfWidth);
		output.BeginFigure();
		Span<PointF> quad = output.Append(4);
		quad[0] = new PointF(a.X + nx, a.Y + ny);
		quad[1] = new PointF(b.X + nx, b.Y + ny);
		quad[2] = new PointF(b.X - nx, b.Y - ny);
		quad[3] = new PointF(a.X - nx, a.Y - ny);
		output.EndFigure(true);
	}

	private void RasterizeStripe<TSink>(Polylines lines, int left, int top, int width, int rows, bool antialias, float pixelCenter, ref TSink sink)
		where TSink : ICoverageSink
	{
		int size = width * rows;
		byte[] buffer;
		bool rented = size > MaxThreadBufferBytes;
		if (rented)
		{
			buffer = Memory.ArrayBuffers<byte>.Rent(size);
			buffer.AsSpan(0, size).Clear();
		}
		else
		{
			// Taken out while in use: a sink that throws leaves it dirty, and it is then not put back.
			buffer = threadBuffer ?? Array.Empty<byte>();
			threadBuffer = null;
			if (buffer.Length < size)
			{
				buffer = new byte[Math.Max(size, 4096)];
			}
		}

		if (this.rowMin.Length < rows)
		{
			this.rowMin = new int[rows];
			this.rowMax = new int[rows];
		}

		ArrayCompat.Fill(this.rowMin, int.MaxValue, 0, rows);
		ArrayCompat.Fill(this.rowMax, -1, 0, rows);
		var area = new Area(buffer, this.rowMin, this.rowMax, left, top, width, rows, pixelCenter, antialias);
		for (int f = 0; f < lines.FigureCount; f++)
		{
			ReadOnlySpan<PointF> figure = lines.GetFigure(f);
			if (figure.Length == 1)
			{
				area.Segment(figure[0].X, figure[0].Y, figure[0].X, figure[0].Y);
				continue;
			}

			for (int i = 1; i < figure.Length; i++)
			{
				area.Segment(figure[i - 1].X, figure[i - 1].Y, figure[i].X, figure[i].Y);
			}

			if (lines.IsClosed(f) && figure.Length > 2)
			{
				area.Segment(figure[^1].X, figure[^1].Y, figure[0].X, figure[0].Y);
			}
		}

		for (int y = 0; y < rows; y++)
		{
			int min = this.rowMin[y], max = this.rowMax[y];
			if (max < 0)
			{
				continue;
			}

			Span<byte> row = buffer.AsSpan((y * width) + min, max - min + 1);
			int i = 0;
			while (i < row.Length)
			{
				if (row[i] == 0)
				{
					// The gap to the next covered pixel (a vectorized search: the inside of an outline is a long gap).
#if NET
					int gap = row.Slice(i).IndexOfAnyExcept((byte)0);
					i = gap < 0 ? row.Length : i + gap;
#else
					i++;
#endif
					continue;
				}

				// The run of covered pixels ends at the next 0 (a vectorized search: horizontal lines are long runs).
				int start = i;
				int end = row.Slice(i).IndexOf((byte)0);
				i = end < 0 ? row.Length : i + end;
				sink.Span(top + y, left + min + start, row.Slice(start, i - start));
			}

			row.Clear();
		}

		if (rented)
		{
			Memory.ArrayBuffers<byte>.Return(buffer);
		}
		else
		{
			threadBuffer = buffer;
		}
	}

	private readonly ref struct Area
	{
		private readonly Span<byte> data;
		private readonly Span<int> rowMin;
		private readonly Span<int> rowMax;
		private readonly int left;
		private readonly int top;
		private readonly int width;
		private readonly int rows;
		private readonly double c;
		private readonly bool antialias;

		public Area(byte[] data, int[] rowMin, int[] rowMax, int left, int top, int width, int rows, float pixelCenter, bool antialias)
		{
			this.data = data;
			this.rowMin = rowMin;
			this.rowMax = rowMax;
			this.left = left;
			this.top = top;
			this.width = width;
			this.rows = rows;
			this.c = pixelCenter;
			this.antialias = antialias;
		}

		public void Segment(double x0, double y0, double x1, double y1)
		{
			if (!MathCompat.IsFinite(x0) || !MathCompat.IsFinite(y0) || !MathCompat.IsFinite(x1) || !MathCompat.IsFinite(y1))
			{
				return;
			}

			double dx = x1 - x0, dy = y1 - y0;
			bool xMajor = Math.Abs(dx) >= Math.Abs(dy);
			if (xMajor)
			{
				if (x0 > x1)
				{
					(x0, y0, x1, y1) = (x1, y1, x0, y0);
				}

				// Columns whose centre lies in [x0, x1] (at least the nearest one for a dot), within the area.
				long first = (long)Math.Ceiling(x0 - this.c - 1e-9);
				long last = (long)Math.Floor(x1 - this.c + 1e-9);
				if (last < first)
				{
					first = last = (long)Math.Floor(((x0 + x1) * 0.5) - this.c + 0.5);
				}

				first = Math.Max(first, this.left);
				last = Math.Min(last, (long)this.left + this.width - 1);
				double slope = x1 == x0 ? 0 : (y1 - y0) / (x1 - x0);
				if (slope == 0 && !this.antialias)
				{
					// A horizontal aliased line: every step plots the same row with full coverage (the pixels of the
					// loop below, whose y is y0 at every x).
					this.HorizontalRun(first, last, y0);
					return;
				}

				for (long x = first; x <= last; x++)
				{
					double y = y0 + ((x + this.c - x0) * slope);
					this.Minor((int)x, y, true);
				}
			}
			else
			{
				if (y0 > y1)
				{
					(x0, y0, x1, y1) = (x1, y1, x0, y0);
				}

				long first = (long)Math.Ceiling(y0 - this.c - 1e-9);
				long last = (long)Math.Floor(y1 - this.c + 1e-9);
				if (last < first)
				{
					first = last = (long)Math.Floor(((y0 + y1) * 0.5) - this.c + 0.5);
				}

				first = Math.Max(first, this.top);
				last = Math.Min(last, (long)this.top + this.rows - 1);
				double slope = (x1 - x0) / (y1 - y0);
				for (long y = first; y <= last; y++)
				{
					double x = x0 + ((y + this.c - y0) * slope);
					this.Minor((int)y, x, false);
				}
			}
		}

		/// <summary>Plots columns <paramref name="first"/> to <paramref name="last"/> (inside the area) of the row of an
		/// aliased line at <paramref name="y"/> with full coverage: <see cref="Minor"/> of every column at once.</summary>
		private void HorizontalRun(long first, long last, double y)
		{
			long cy = (long)Math.Ceiling(y - this.c - 0.5) - this.top;
			if (first > last || (ulong)cy >= (ulong)this.rows)
			{
				return;
			}

			int row = (int)cy, a = (int)(first - this.left), b = (int)(last - this.left);
			this.data.Slice((row * this.width) + a, b - a + 1).Fill(255);
			if (a < this.rowMin[row])
			{
				this.rowMin[row] = a;
			}

			if (b > this.rowMax[row])
			{
				this.rowMax[row] = b;
			}
		}

		/// <summary>Plots the step at major coordinate <paramref name="major"/> with the line at minor coordinate
		/// <paramref name="position"/>.</summary>
		private void Minor(int major, double position, bool xMajor)
		{
			// The pixel whose centre is nearest: centre k + c.
			double v = position - this.c;
			if (!this.antialias)
			{
				// Ties (exactly between two centres) go to the smaller pixel.
				long k = (long)Math.Ceiling(v - 0.5);
				this.Plot(xMajor, major, k, 255);
				return;
			}

			// The band [v - 0.5, v + 0.5] overlaps the cells [k - 0.5, k + 0.5] of k = floor(v) by 1 - f and of
			// floor(v) + 1 by f, with f the fractional part of v.
			double lower = Math.Floor(v);
			int a1 = (int)Math.Round((v - lower) * 255);
			long k0 = (long)lower;
			this.Plot(xMajor, major, k0, (byte)(255 - a1));
			this.Plot(xMajor, major, k0 + 1, (byte)a1);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private void Plot(bool xMajor, long major, long minor, byte value)
		{
			if (value == 0)
			{
				return;
			}

			long x = xMajor ? major : minor;
			long y = xMajor ? minor : major;
			long cx = x - this.left, cy = y - this.top;
			if ((ulong)cx >= (ulong)this.width || (ulong)cy >= (ulong)this.rows)
			{
				return;
			}

			int ix = (int)cx, iy = (int)cy;
			ref byte cell = ref this.data[(iy * this.width) + ix];
			if (value > cell)
			{
				cell = value;
			}

			if (ix < this.rowMin[iy])
			{
				this.rowMin[iy] = ix;
			}

			if (ix > this.rowMax[iy])
			{
				this.rowMax[iy] = ix;
			}
		}
	}
}
