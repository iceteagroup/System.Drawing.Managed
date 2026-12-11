// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;

namespace System.Drawing.Engine.Raster;

/// <summary>
/// A dense 8-bit coverage mask over a device rectangle (0 outside, 255 inside), used as an antialiased clip.
/// Pixels outside <see cref="Bounds"/> have coverage 0.
/// </summary>
internal sealed class CoverageMask
{
	private readonly bool pooled;

	/// <summary>The largest number of pixels a mask may hold (256 MB).</summary>
	public const long MaxPixels = 1L << 28;

	/// <summary>Initializes a new instance of the <see cref="CoverageMask"/> class, all zero.</summary>
	public CoverageMask(Rectangle bounds)
		: this(bounds, pooled: false)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="CoverageMask"/> class, all zero.</summary>
	/// <param name="bounds">The device rectangle the mask covers.</param>
	/// <param name="pooled">Whether the coverage bytes come from the array pool: <see cref="Data"/> may then be longer
	/// than the mask, and the owner calls <see cref="Release"/> when no clip uses the mask any more.</param>
	public CoverageMask(Rectangle bounds, bool pooled)
	{
		if (bounds.Width < 0 || bounds.Height < 0 || (long)bounds.Width * bounds.Height > MaxPixels)
		{
			throw new ArgumentOutOfRangeException(nameof(bounds));
		}

		this.Bounds = bounds;
		this.pooled = pooled;
		int length = bounds.Width * bounds.Height;
		if (pooled && length > 0)
		{
			// Rented arrays are not cleared, and may be longer: only the mask's own bytes are used.
			this.Data = Memory.ArrayBuffers<byte>.Rent(length);
			Array.Clear(this.Data, 0, length);
		}
		else
		{
			this.Data = new byte[length];
		}
	}

	/// <summary>Gets the device rectangle the mask covers.</summary>
	public Rectangle Bounds { get; }

	/// <summary>Gets the coverage bytes, row-major, <see cref="Rectangle.Width"/> of <see cref="Bounds"/> per row.</summary>
	public byte[] Data { get; private set; }

	/// <summary>
	/// Gives the coverage bytes of a pooled mask back for the next mask; the mask is empty afterwards (a clip that
	/// still used it fails instead of reading another mask's coverage). Does nothing for a mask that is not pooled.
	/// </summary>
	public void Release()
	{
		if (this.pooled && this.Data.Length != 0)
		{
			byte[] data = this.Data;
			this.Data = Array.Empty<byte>();
			Memory.ArrayBuffers<byte>.Return(data);
		}
	}

	/// <summary>Gets the coverage of a pixel (0 outside the bounds).</summary>
	public byte this[int x, int y] => this.Bounds.Contains(x, y) ? this.Data[((y - this.Bounds.Y) * this.Bounds.Width) + (x - this.Bounds.X)] : (byte)0;

	/// <summary>
	/// Rasterizes a polygon into a new mask covering <paramref name="bounds"/> (shrunk to the polygon's extent).
	/// </summary>
	/// <param name="polygon">The clip polygon in device coordinates.</param>
	/// <param name="bounds">The device rectangle of interest (typically the target bounds).</param>
	/// <param name="antialias">Whether to compute exact-area coverage or aliased GDI+ inclusion.</param>
	/// <param name="pixelCenter">0 or 0.5, see <see cref="RasterSettings.PixelCenter"/>.</param>
	/// <param name="rasterizer">Optional rasterizer whose scratch buffers to reuse.</param>
	public static CoverageMask FromPolygon(Polygon polygon, Rectangle bounds, bool antialias, float pixelCenter, Rasterizer? rasterizer = null)
		=> FromPolygon(polygon, bounds, antialias, pixelCenter, rasterizer, pooled: false);

	/// <summary><see cref="FromPolygon(Polygon, Rectangle, bool, float, Rasterizer?)"/>, optionally with pooled
	/// coverage bytes (see <see cref="Release"/>).</summary>
	public static CoverageMask FromPolygon(Polygon polygon, Rectangle bounds, bool antialias, float pixelCenter, Rasterizer? rasterizer, bool pooled)
	{
		Arguments.ThrowIfNull(polygon);
		Rectangle extent = FiniteExtent(polygon);
		bounds = Rectangle.Intersect(bounds, extent);
		if (bounds.Width <= 0 || bounds.Height <= 0)
		{
			return new CoverageMask(Rectangle.Empty);
		}

		var mask = new CoverageMask(bounds, pooled);
		var sink = new MaskSink(mask);
		if (rasterizer != null)
		{
			rasterizer.Rasterize(polygon, bounds, antialias, pixelCenter, ref sink);
		}
		else
		{
			Rasterizer shared = Rasterizer.TakeThreadInstance();
			shared.Rasterize(polygon, bounds, antialias, pixelCenter, ref sink);
			Rasterizer.ReturnThreadInstance(shared);
		}

		return mask;
	}

	/// <summary>Gets the coverage of row <paramref name="y"/> for pixels [x, x + length), which must lie inside the
	/// bounds.</summary>
	public ReadOnlySpan<byte> Row(int y, int x, int length)
	{
		return new ReadOnlySpan<byte>(this.Data, ((y - this.Bounds.Y) * this.Bounds.Width) + (x - this.Bounds.X), length);
	}

	/// <summary>Sets the coverage outside <paramref name="region"/> to 0.</summary>
	public void Intersect(ScanRegion region)
	{
		Arguments.ThrowIfNull(region);
		Rectangle b = this.Bounds;
		int hint = 0;
		for (int y = b.Top; y < b.Bottom; y++)
		{
			Span<byte> row = this.Data.AsSpan((y - b.Y) * b.Width, b.Width);
			int band = region.FindBand(y, ref hint);
			if (band < 0)
			{
				row.Clear();
				continue;
			}

			ReadOnlySpan<int> intervals = region.Intervals(band);
			int x = b.Left;
			for (int i = 0; i < intervals.Length && x < b.Right; i += 2)
			{
				int l = MathCompat.Clamp(intervals[i], b.Left, b.Right);
				if (l > x)
				{
					row.Slice(x - b.X, l - x).Clear();
				}

				x = Math.Max(x, MathCompat.Clamp(intervals[i + 1], b.Left, b.Right));
			}

			if (x < b.Right)
			{
				row.Slice(x - b.X).Clear();
			}
		}
	}

	/// <summary>Multiplies the coverage by <paramref name="other"/>'s (0 outside its bounds).</summary>
	public void Intersect(CoverageMask other)
	{
		Arguments.ThrowIfNull(other);
		Rectangle b = this.Bounds;
		for (int y = b.Top; y < b.Bottom; y++)
		{
			Span<byte> row = this.Data.AsSpan((y - b.Y) * b.Width, b.Width);
			for (int x = b.Left; x < b.Right; x++)
			{
				ref byte v = ref row[x - b.X];
				if (v != 0)
				{
					v = (byte)PixelMath.Mul255(v, other[x, y]);
				}
			}
		}
	}

	private static Rectangle FiniteExtent(Polygon polygon)
	{
		float minX = float.PositiveInfinity, minY = float.PositiveInfinity, maxX = float.NegativeInfinity, maxY = float.NegativeInfinity;
		foreach (PointF[] contour in polygon.Contours)
		{
			if (contour == null)
			{
				continue;
			}

			foreach (PointF p in contour)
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
			return Rectangle.Empty;
		}

		// One pixel of margin for the pixel centre offset; clamp to the raster range.
		const double m = Rasterizer.MaxCoordinate;
		int l = (int)MathCompat.Clamp(Math.Floor(minX) - 1, -m, m), t = (int)MathCompat.Clamp(Math.Floor(minY) - 1, -m, m);
		int r = (int)MathCompat.Clamp(Math.Ceiling(maxX) + 2, -m, m), b = (int)MathCompat.Clamp(Math.Ceiling(maxY) + 2, -m, m);
		return Rectangle.FromLTRB(l, t, r, b);
	}

	private readonly struct MaskSink : ICoverageSink
	{
		private readonly CoverageMask mask;

		public MaskSink(CoverageMask mask)
		{
			this.mask = mask;
		}

		public void Span(int y, int x, ReadOnlySpan<byte> coverage)
		{
			Rectangle b = this.mask.Bounds;
			coverage.CopyTo(this.mask.Data.AsSpan(((y - b.Y) * b.Width) + (x - b.X)));
		}

		public void Run(int y, int x, int length, byte coverage)
		{
			Rectangle b = this.mask.Bounds;
			this.mask.Data.AsSpan(((y - b.Y) * b.Width) + (x - b.X), length).Fill(coverage);
		}
	}
}
