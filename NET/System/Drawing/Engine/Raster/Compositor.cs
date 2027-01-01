// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Paint;
using System.Drawing.Engine.Pixels;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Intrinsics;
#endif

namespace System.Drawing.Engine.Raster;

/// <summary>
/// Blends a source (a solid colour or an <see cref="IPaintSource"/>) through coverage into a <see cref="PixelBuffer"/>,
/// in place, honouring the compositing mode and quality and an optional <see cref="RasterClip"/>.
/// </summary>
/// <remarks>
/// <para>Arithmetic is 8-bit premultiplied ARGB with every product rounded to nearest (<see cref="PixelMath"/>).
/// SourceOver: <c>d = s·c + d·(1 - sa·c)</c>. SourceCopy: <c>d = s·c + d·(1 - c)</c> (lerp towards the source by the
/// coverage <c>c</c>; full coverage replaces, uncovered pixels are untouched). GammaCorrected and HighQuality blend in
/// linear light (<see cref="GammaMath"/>).</para>
/// <para>Layouts: 32bpp PArgb (in place), 32bpp Argb (premultiplied for blending, written back straight; pixels whose
/// premultiplied value does not change are not rewritten, so they keep their exact straight bytes), 32bpp Rgb and
/// 24bpp Rgb (opaque destinations), and 16bpp RGB 555/565, 48bpp RGB and 64bpp (P)ARGB through a span conversion to
/// 8-bit premultiplied ARGB (only the pixels whose converted value changes are written back, so untouched pixels keep
/// their full precision). Indexed layouts, 16bpp greyscale and 16bpp ARGB 1555 throw
/// <see cref="NotSupportedException"/> (GDI+ cannot draw on them).</para>
/// <para>Fast paths: an opaque solid source (or SourceCopy) over full coverage is a fill; span loops are vectorized.
/// An instance keeps scratch buffers; it is not thread-safe.</para>
/// </remarks>
internal sealed partial class Compositor
{
	// Compositors of disposed graphics, kept per thread: a graphics that is created, draws and is disposed (a paint
	// event, a thumbnail) then reuses the scratch buffers of the one before instead of allocating some 15 KB.
	private const int PoolSize = 2;
	private const int MaxPooledScratch = 1 << 18;

	[ThreadStatic]
	private static Compositor?[]? pool;

	private PixelBuffer target;
	private int originY;
	private int windowBottom;
	private readonly Rasterizer rasterizer = new();
	private HairlineRasterizer? hairlineRasterizer;
	private SupersampleRasterizer? supersampleRasterizer;
	private BandRasterizer? bandRasterizer;
	private uint[] sourceScratch = new uint[256];
	private uint[] destinationScratch = new uint[256];
	private uint[] originalScratch = new uint[256];
	private byte[] coverageScratch = new byte[256];

	private IPaintSource? paint;
	private uint solid;
	private uint solidStraight;
	private bool opaque;
	private bool copy;
	private bool gamma;
	private int bandHint;

	/// <summary>Initializes a new instance of the <see cref="Compositor"/> class drawing into
	/// <paramref name="target"/>.</summary>
	public Compositor(PixelBuffer target)
		: this(target, 0)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="Compositor"/> class drawing into <paramref name="target"/> as the
	/// rows <paramref name="originY"/> to <paramref name="originY"/> + <c>target.Height</c> of a taller device (a band of
	/// a page): device coordinates are those of the whole device, and only the rows of the band are drawn.
	/// </summary>
	/// <param name="target">The band.</param>
	/// <param name="originY">The device row of the first row of the band.</param>
	public Compositor(PixelBuffer target, int originY)
	{
		Arguments.ThrowIfNull(target);
		if (!SupportsLayout(target.Layout))
		{
			throw new NotSupportedException($"Pixel layout {target.Layout} is not supported by the compositor.");
		}

		this.target = target;
		this.originY = originY;
		this.windowBottom = originY + target.Height;
	}

	/// <summary>
	/// Returns a compositor drawing into <paramref name="target"/> (see the constructor): one that
	/// <see cref="Return"/> kept on this thread, or a new one.
	/// </summary>
	/// <param name="target">The buffer, or the band of a page.</param>
	/// <param name="originY">The device row of the first row of the band.</param>
	/// <returns>The compositor, with the default settings and no clip.</returns>
	public static Compositor Rent(PixelBuffer target, int originY)
	{
		Arguments.ThrowIfNull(target);
		if (!SupportsLayout(target.Layout))
		{
			throw new NotSupportedException($"Pixel layout {target.Layout} is not supported by the compositor.");
		}

		Compositor?[]? pooled = pool;
		if (pooled != null)
		{
			for (int i = 0; i < pooled.Length; i++)
			{
				if (pooled[i] is { } compositor)
				{
					pooled[i] = null;
					compositor.target = target;
					compositor.originY = originY;
					compositor.windowBottom = originY + target.Height;
					return compositor;
				}
			}
		}

		return new Compositor(target, originY);
	}

	/// <summary>
	/// Gives this compositor back for <see cref="Rent"/> on this thread. It must not be used afterwards: it no
	/// longer refers to its target, source or clip.
	/// </summary>
	public void Return()
	{
		this.target = null!;
		if (DrawingExtras.Used)
		{
			this.DropEffects();
			this.Canvas = null;
		}

		this.paint = null;
		this.Clip = null;
		this.CompositingMode = default;
		this.CompositingQuality = default;
		this.BoxFilter = false;
		this.bandHint = 0;
		this.solid = 0;
		this.solidStraight = 0;
		this.opaque = false;
		this.copy = false;
		this.gamma = false;

		// A compositor that drew something large keeps large buffers: those are left to the garbage collector.
		int scratch = this.sourceScratch.Length + this.destinationScratch.Length + this.coverageScratch.Length + this.rasterizer.ScratchLength
			+ (this.supersampleRasterizer?.ScratchLength ?? 0) + (this.hairlineRasterizer?.ScratchLength ?? 0) + (this.bandRasterizer?.ScratchLength ?? 0);
		if (scratch > MaxPooledScratch)
		{
			return;
		}

		Compositor?[] pooled = pool ??= new Compositor?[PoolSize];
		for (int i = 0; i < pooled.Length; i++)
		{
			if (pooled[i] == null)
			{
				pooled[i] = this;
				return;
			}
		}
	}

	/// <summary>Gets the target buffer.</summary>
	public PixelBuffer Target => this.target;

	/// <summary>Gets the device row of the first row of <see cref="Target"/> (0, except for a band of a page).</summary>
	public int OriginY => this.originY;

	/// <summary>Gets the device pixels the compositor draws: the rows of <see cref="Target"/> in device coordinates.</summary>
	public Rectangle Window => new(0, this.originY, this.target.Width, this.target.Height);

	/// <summary>Gets or sets the compositing mode.</summary>
	public CompositingMode CompositingMode { get; set; }

	/// <summary>Gets or sets the compositing quality.</summary>
	public CompositingQuality CompositingQuality { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether antialiased fills use the GDI+ 8 × 4 box filter
	/// (<see cref="SupersampleRasterizer"/>, 33 coverage levels) instead of the exact area coverage.
	/// </summary>
	public bool BoxFilter { get; set; }

	/// <summary>Gets or sets the clip (null: no clip besides the target bounds).</summary>
	public RasterClip? Clip { get; set; }

	/// <summary>Gets the rasterizer used by the fill methods (its scratch buffers can be shared with region and mask
	/// building).</summary>
	public Rasterizer Rasterizer => this.rasterizer;

	/// <summary>Gets whether the compositor can draw into buffers of <paramref name="layout"/>.</summary>
	public static bool SupportsLayout(PixelLayout layout) => layout is PixelLayout.Format32bppPArgb or PixelLayout.Format32bppArgb
		or PixelLayout.Format32bppRgb or PixelLayout.Format24bppRgb or PixelLayout.Format16bppRgb555 or PixelLayout.Format16bppRgb565
		or PixelLayout.Format48bppRgb or PixelLayout.Format64bppArgb or PixelLayout.Format64bppPArgb;

	/// <summary>Fills a polygon with a solid straight ARGB colour (0xAARRGGBB).</summary>
	/// <param name="polygon">The polygon in device coordinates.</param>
	/// <param name="argb">The colour.</param>
	/// <param name="antialias">Whether to antialias (GDI+ <c>SmoothingMode.AntiAlias</c>/<c>HighQuality</c>).</param>
	/// <param name="pixelCenter">0 or 0.5, see <see cref="RasterSettings.PixelCenter"/>.</param>
	public void FillPolygon(Polygon polygon, uint argb, bool antialias, float pixelCenter)
	{
		this.SetSource(argb);
		this.Rasterize(polygon, antialias, pixelCenter);
	}

	/// <summary>Fills a polygon with a paint source (brush).</summary>
	public void FillPolygon(Polygon polygon, IPaintSource paint, bool antialias, float pixelCenter)
	{
		this.SetSource(paint);
		this.Rasterize(polygon, antialias, pixelCenter);
	}

	/// <summary>Fills device-space figures (each implicitly closed) with the current source (see
	/// <see cref="SetSource(uint)"/>), without allocating.</summary>
	/// <param name="figures">The figures in device coordinates.</param>
	/// <param name="fillRule">The fill rule.</param>
	/// <param name="antialias">Whether to antialias.</param>
	/// <param name="pixelCenter">0 or 0.5, see <see cref="RasterSettings.PixelCenter"/>.</param>
	public void FillFigures(Polylines figures, FillRule fillRule, bool antialias, float pixelCenter)
	{
		Arguments.ThrowIfNull(figures);
		this.Prepare();
		Rectangle bounds = this.DrawBounds();
		if (bounds.Width <= 0 || bounds.Height <= 0)
		{
			return;
		}

		if (this.Canvas is { } canvas)
		{
			this.FillCanvas(canvas, figures, fillRule, bounds, antialias, pixelCenter);
			return;
		}

		if (antialias && this.BoxFilter && this.TryGetSolidSink(out SolidSink solidSink))
		{
			this.Supersampler().RasterizeApart(figures, fillRule, bounds, pixelCenter, ref solidSink);
			return;
		}

		var sink = new Sink(this);
		if (antialias && this.BoxFilter)
		{
			this.Supersampler().Rasterize(figures, fillRule, bounds, pixelCenter, ref sink);
			return;
		}

		this.rasterizer.Rasterize(figures, fillRule, bounds, antialias, pixelCenter, ref sink);
	}

	/// <summary>
	/// Fills the bands of antialiased hairlines (<see cref="HairlineRasterizer.ToBands"/>) with the current source and
	/// the box filter: the pixels of <see cref="FillFigures"/> with the non-zero rule, drawn band by band
	/// (<see cref="BandRasterizer"/>) when that gives the same calls' pixels.
	/// </summary>
	/// <param name="bands">The bands in device coordinates.</param>
	/// <param name="pixelCenter">0 or 0.5, see <see cref="RasterSettings.PixelCenter"/>.</param>
	public void FillBands(Polylines bands, float pixelCenter)
	{
		Arguments.ThrowIfNull(bands);
		if (this.Canvas is { } canvas)
		{
			if (!this.TryFillCanvasBands(canvas, bands, pixelCenter))
			{
				this.FillFigures(bands, FillRule.NonZero, true, pixelCenter);
			}

			return;
		}

		this.Prepare();
		Rectangle bounds = this.DrawBounds();
		if (bounds.Width <= 0 || bounds.Height <= 0)
		{
			return;
		}

		var sink = new Sink(this);
		SupersampleRasterizer sweep = this.Supersampler();
		if (!this.BoxFilter || sweep.EventSegments
			|| !(this.TryGetSolidSink(out SolidSink solidSink)
				? (this.bandRasterizer ??= new BandRasterizer()).Rasterize(bands, bounds, pixelCenter, sweep, ref solidSink)
				: (this.bandRasterizer ??= new BandRasterizer()).Rasterize(bands, bounds, pixelCenter, sweep, ref sink)))
		{
			this.FillFigures(bands, FillRule.NonZero, true, pixelCenter);
		}
	}

	/// <summary>Draws device-space polylines one pixel wide with the current source (GDI+ hairlines).</summary>
	/// <param name="lines">The polylines in device coordinates.</param>
	/// <param name="antialias">Whether to antialias.</param>
	/// <param name="pixelCenter">0 or 0.5, see <see cref="RasterSettings.PixelCenter"/>.</param>
	public void DrawHairlines(Polylines lines, bool antialias, float pixelCenter)
	{
		Arguments.ThrowIfNull(lines);
		this.Prepare();
		Rectangle bounds = this.DrawBounds();
		if (bounds.Width <= 0 || bounds.Height <= 0)
		{
			return;
		}

		if (this.Canvas is { } canvas)
		{
			this.BeginCanvas(canvas);
			if (!antialias && HairlineRasterizer.TryGetRun(lines, bounds, pixelCenter, out Rectangle run))
			{
				// A grid line: one rectangle instead of one for every pixel of a vertical line.
				this.CanvasFill(canvas, run.X, run.Y, run.Width, run.Height, 255);
				canvas.End();
				return;
			}

			var canvasSink = new CanvasSink(this, canvas);
			(this.hairlineRasterizer ??= new HairlineRasterizer()).Rasterize(lines, bounds, antialias, pixelCenter, ref canvasSink);
			canvas.End();
			return;
		}

		var sink = new Sink(this);
		(this.hairlineRasterizer ??= new HairlineRasterizer()).Rasterize(lines, bounds, antialias, pixelCenter, ref sink);
	}

	/// <summary>Blends the current source into a device rectangle (whole pixels) through the clip.</summary>
	public void FillRectangle(Rectangle rect)
	{
		this.Prepare();
		this.FillRectangleCore(rect);
	}

	/// <summary>Fills a device rectangle (whole pixels) with a solid straight ARGB colour.</summary>
	public void FillRectangle(Rectangle rect, uint argb)
	{
		this.SetSource(argb);
		this.FillRectangleCore(rect);
	}

	/// <summary>Fills a device rectangle (whole pixels) with a paint source.</summary>
	public void FillRectangle(Rectangle rect, IPaintSource paint)
	{
		this.SetSource(paint);
		this.FillRectangleCore(rect);
	}

	/// <summary>Replaces every pixel inside the clip with <paramref name="argb"/> (GDI+ <c>Graphics.Clear</c>: the
	/// compositing mode and quality do not apply).</summary>
	public void Clear(uint argb)
	{
		// GDI+ parity: unverified (that Clear ignores CompositingMode/Quality and writes the exact straight colour).
		CompositingMode mode = this.CompositingMode;
		CompositingQuality quality = this.CompositingQuality;
		try
		{
			this.CompositingMode = CompositingMode.SourceCopy;
			this.CompositingQuality = CompositingQuality.Default;
			this.FillRectangle(this.Window, argb);
		}
		finally
		{
			this.CompositingMode = mode;
			this.CompositingQuality = quality;
		}
	}

	/// <summary>Sets a solid straight ARGB colour as the source for <see cref="BlendRun"/>/<see cref="BlendSpan"/>.</summary>
	public void SetSource(uint argb)
	{
		this.paint = null;
		this.solidStraight = argb;
		this.solid = PixelMath.Premultiply(argb);
		this.opaque = (argb >> 24) == 255;
		this.Prepare();
	}

	/// <summary>Sets a paint source as the source for <see cref="BlendRun"/>/<see cref="BlendSpan"/>.</summary>
	public void SetSource(IPaintSource paint)
	{
		Arguments.ThrowIfNull(paint);
		this.paint = paint;
		this.opaque = paint.IsOpaque;
		this.Prepare();
	}

	/// <summary>Blends the current source into <paramref name="length"/> pixels from (<paramref name="x"/>,
	/// <paramref name="y"/>) with constant coverage, through the clip (for producers with their own coverage, such as a
	/// glyph cache).</summary>
	public void BlendRun(int y, int x, int length, byte coverage)
	{
		this.Prepare();
		if (this.Canvas is { } canvas)
		{
			this.BeginCanvas(canvas);
			this.CanvasRun(canvas, y, x, length, coverage);
			canvas.End();
			return;
		}

		this.ClipRun(y, x, length, coverage);
	}

	/// <summary>Blends the current source into pixels from (<paramref name="x"/>, <paramref name="y"/>) with per-pixel
	/// coverage, through the clip.</summary>
	public void BlendSpan(int y, int x, ReadOnlySpan<byte> coverage)
	{
		this.Prepare();
		if (this.Canvas is { } canvas)
		{
			this.BeginCanvas(canvas);
			this.CanvasSpan(canvas, y, x, coverage);
			canvas.End();
			return;
		}

		this.ClipSpan(y, x, coverage);
	}

	private void Prepare()
	{
		this.copy = this.CompositingMode == CompositingMode.SourceCopy;
		this.gamma = RasterSettings.IsGammaCorrected(this.CompositingQuality);
		this.bandHint = 0;
	}

	/// <summary>Returns the pixels of device row <paramref name="y"/> (a row of the window).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private Span<byte> TargetRow(int y) => this.target.Row(y - this.originY);

	private Rectangle DrawBounds()
	{
		Rectangle bounds = this.Canvas is { } canvas ? canvas.Bounds : this.Window;
		return this.Clip == null ? bounds : Rectangle.Intersect(bounds, this.Clip.Bounds);
	}

	/// <summary>Fills a polygon with the current source (see <see cref="SetSource(uint)"/>).</summary>
	/// <param name="polygon">The polygon in device coordinates.</param>
	/// <param name="antialias">Whether to antialias.</param>
	/// <param name="pixelCenter">0 or 0.5, see <see cref="RasterSettings.PixelCenter"/>.</param>
	public void FillPolygon(Polygon polygon, bool antialias, float pixelCenter)
	{
		this.Prepare();
		this.Rasterize(polygon, antialias, pixelCenter);
	}

	private void Rasterize(Polygon polygon, bool antialias, float pixelCenter)
	{
		if (this.Canvas is { } canvas)
		{
			this.FillCanvas(canvas, polygon, antialias, pixelCenter);
			return;
		}

		if (this.TryGetSolidSink(out SolidSink solidSink))
		{
			this.Rasterize(polygon, antialias, pixelCenter, ref solidSink);
			return;
		}

		var sink = new Sink(this);
		this.Rasterize(polygon, antialias, pixelCenter, ref sink);
	}

	private void Rasterize<TSink>(Polygon polygon, bool antialias, float pixelCenter, ref TSink sink)
		where TSink : struct, ICoverageSink
	{
		Arguments.ThrowIfNull(polygon);
		Rectangle bounds = this.DrawBounds();
		if (bounds.Width <= 0 || bounds.Height <= 0)
		{
			return;
		}

		if (antialias && this.BoxFilter)
		{
			this.Supersampler().Rasterize(polygon.Contours, polygon.FillRule, bounds, pixelCenter, ref sink);
			return;
		}

		this.rasterizer.Rasterize(polygon, bounds, antialias, pixelCenter, ref sink);
	}

	/// <summary>
	/// Returns the box-filter rasterizer, told whether this draw needs the event segmentation: a translucent solid
	/// colour copied onto straight ARGB, where a run of full coverage writes the straight colour and a span its
	/// premultiplied round trip (<see cref="SupersampleRasterizer.EventSegments"/>).
	/// </summary>
	private SupersampleRasterizer Supersampler()
	{
		SupersampleRasterizer rasterizer = this.supersampleRasterizer ??= new SupersampleRasterizer();
		rasterizer.EventSegments = this.target.Layout == PixelLayout.Format32bppArgb && this.copy && this.paint == null && !this.gamma && !this.opaque;
		return rasterizer;
	}

	private void FillRectangleCore(Rectangle rect)
	{
		if (rect.Width <= 0 || rect.Height <= 0)
		{
			return;
		}

		// Intersect in 64-bit so rectangles whose right or bottom overflow int are still clipped correctly.
		Rectangle d = this.DrawBounds();
		long l = Math.Max(rect.Left, d.Left), t = Math.Max(rect.Top, d.Top);
		long rr = Math.Min((long)rect.Left + rect.Width, d.Right), b = Math.Min((long)rect.Top + rect.Height, d.Bottom);
		if (l >= rr || t >= b)
		{
			return;
		}

		var r = Rectangle.FromLTRB((int)l, (int)t, (int)rr, (int)b);
		if (this.Canvas is { } canvas)
		{
			this.FillCanvas(canvas, r.X, r.Y, r.Width, r.Height);
			return;
		}

		this.RunRows(r.Top, r.Bottom, r.Left, r.Width, 255);
	}

	// ---------------------------------------------------------------------------------------------------------------
	// Clip
	private void ClipRun(int y, int x, int length, byte coverage)
	{
		if (coverage == 0 || y < this.originY || y >= this.windowBottom)
		{
			return;
		}

		int x0 = Math.Max(x, 0), x1 = (int)Math.Min((long)x + length, this.target.Width);
		if (x0 >= x1)
		{
			return;
		}

		RasterClip? clip = this.Clip;
		if (clip == null)
		{
			this.RunCore(y, x0, x1 - x0, coverage);
			return;
		}

		int band = clip.Region.FindBand(y, ref this.bandHint);
		if (band < 0)
		{
			return;
		}

		ReadOnlySpan<int> intervals = clip.Region.Intervals(band);
		for (int i = 0; i < intervals.Length; i += 2)
		{
			int a = Math.Max(x0, intervals[i]), b = Math.Min(x1, intervals[i + 1]);
			if (intervals[i] >= x1)
			{
				break;
			}

			if (a >= b)
			{
				continue;
			}

			if (clip.Mask == null)
			{
				this.RunCore(y, a, b - a, coverage);
			}
			else
			{
				Span<byte> c = this.Coverage(b - a);
				ReadOnlySpan<byte> m = clip.Mask.Row(y, a, b - a);
				for (int k = 0; k < c.Length; k++)
				{
					c[k] = (byte)PixelMath.Mul255(coverage, m[k]);
				}

				this.SpanCore(y, a, c);
			}
		}
	}

	private void ClipSpan(int y, int x, ReadOnlySpan<byte> coverage)
	{
		if (y < this.originY || y >= this.windowBottom)
		{
			return;
		}

		int x0 = Math.Max(x, 0), x1 = (int)Math.Min((long)x + coverage.Length, this.target.Width);
		if (x0 >= x1)
		{
			return;
		}

		coverage = coverage.Slice(x0 - x, x1 - x0);
		RasterClip? clip = this.Clip;
		if (clip == null)
		{
			this.SpanCore(y, x0, coverage);
			return;
		}

		int band = clip.Region.FindBand(y, ref this.bandHint);
		if (band < 0)
		{
			return;
		}

		ReadOnlySpan<int> intervals = clip.Region.Intervals(band);
		for (int i = 0; i < intervals.Length; i += 2)
		{
			int a = Math.Max(x0, intervals[i]), b = Math.Min(x1, intervals[i + 1]);
			if (intervals[i] >= x1)
			{
				break;
			}

			if (a >= b)
			{
				continue;
			}

			ReadOnlySpan<byte> part = coverage.Slice(a - x0, b - a);
			if (clip.Mask == null)
			{
				this.SpanCore(y, a, part);
			}
			else
			{
				Span<byte> c = this.Coverage(b - a);
				ReadOnlySpan<byte> m = clip.Mask.Row(y, a, b - a);
				for (int k = 0; k < c.Length; k++)
				{
					c[k] = (byte)PixelMath.Mul255(part[k], m[k]);
				}

				this.SpanCore(y, a, c);
			}
		}
	}

	// ---------------------------------------------------------------------------------------------------------------
	// Layout dispatch
	private void RunCore(int y, int x, int length, byte coverage)
	{
		Span<byte> row = this.TargetRow(y);
		PixelLayout layout = this.target.Layout;

		// An opaque source at full coverage replaces the pixel, gamma corrected or not (GammaMath round-trips every value).
		if (coverage == 255 && this.paint == null && (this.opaque || (this.copy && !this.gamma)) && HasSolidFill(layout))
		{
			this.FillSolid(row, layout, x, length);
			return;
		}

		if (layout == PixelLayout.Format32bppPArgb)
		{
			this.KernelRun(MemoryMarshal.Cast<byte, uint>(row).Slice(x, length), x, y, coverage);
			return;
		}

		if (layout == PixelLayout.Format32bppArgb && this.paint == null && !this.gamma && !this.copy)
		{
			SolidOverStraightRun(MemoryMarshal.Cast<byte, uint>(row).Slice(x, length), coverage == 255 ? this.solid : PixelMath.Scale(this.solid, coverage));
			return;
		}

		if (layout == PixelLayout.Format32bppArgb && this.paint != null && (!this.gamma || (this.opaque && coverage == 255)) && !this.copy)
		{
			// A paint source over straight pixels: opaque destinations (the common case) blend directly.
			Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(row).Slice(x, length);
			if (this.opaque && coverage == 255)
			{
				// Opaque colours are the same straight and premultiplied.
				this.paint.GetSpan(x, y, pixels);
				return;
			}

			bool overOpaque = AllOpaque(pixels);
			if (overOpaque && coverage == 255 && this.paint is IBlendingPaintSource blending && blending.TryBlend(x, y, pixels))
			{
				return;
			}

			Span<uint> src = this.Fetch(x, y, length);
			PixelMath.ScaleInPlace(src, coverage);
			if (overOpaque)
			{
				PixelMath.Over(pixels, src);
			}
			else
			{
				for (int i = 0; i < pixels.Length; i++)
				{
					pixels[i] = SolidOverStraight(pixels[i], src[i]);
				}
			}

			return;
		}

		Span<uint> d = this.Load(row, layout, x, length);
		this.KernelRun(d, x, y, coverage);
		this.Store(row, layout, x, d);
	}

	private void SpanCore(int y, int x, ReadOnlySpan<byte> coverage)
	{
		Span<byte> row = this.TargetRow(y);
		PixelLayout layout = this.target.Layout;
		if (layout == PixelLayout.Format32bppPArgb)
		{
			if (coverage.Length == 1 && this.paint == null && !this.gamma && !this.copy)
			{
				// One pixel of a solid colour (aliased hairlines emit one per row or column): what the blend
				// kernel does for it, without the calls on the way there.
				uint cv = coverage[0];
				if (cv != 0)
				{
					ref uint pixel = ref MemoryMarshal.Cast<byte, uint>(row)[x];
					pixel = cv == 255 && this.solid >= 0xFF000000u ? this.solid : PixelMath.Over(pixel, PixelMath.Scale(this.solid, cv));
				}

				return;
			}

			this.KernelSpan(MemoryMarshal.Cast<byte, uint>(row).Slice(x, coverage.Length), x, y, coverage);
			return;
		}

		if (layout == PixelLayout.Format32bppArgb && this.paint == null && !this.gamma && !this.copy)
		{
			Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(row).Slice(x, coverage.Length);
			for (int i = 0; i < pixels.Length; i++)
			{
				uint c = coverage[i];
				if (c != 0)
				{
					pixels[i] = SolidOverStraight(pixels[i], c == 255 ? this.solid : PixelMath.Scale(this.solid, c));
				}
			}

			return;
		}

		Span<uint> d = this.Load(row, layout, x, coverage.Length);
		this.KernelSpan(d, x, y, coverage);
		this.Store(row, layout, x, d);
	}

	/// <summary>
	/// Blends a premultiplied colour over straight ARGB pixels (SourceOver), with the same result as premultiplying the
	/// destination, blending and unpremultiplying the pixels that change; opaque destinations (the common case) are
	/// blended directly, eight (or four) at a time.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void SolidOverStraightRun(Span<uint> pixels, uint source)
	{
		if (source == 0)
		{
			return;
		}

		uint inv = 255 - (source >> 24);
		int i = 0;
#if NET
		if (SimdMath.UseVector256 && pixels.Length >= 8)
		{
			ref uint start = ref MemoryMarshal.GetReference(pixels);
			Vector256<uint> alpha = Vector256.Create(0xFF000000u);
			Vector256<ushort> factor = Vector256.Create((ushort)inv);
			Vector256<byte> add = Vector256.Create(source).AsByte();
			Vector256<ushort> half = Vector256.Create((ushort)128);
			for (; i <= pixels.Length - 8; i += 8)
			{
				Vector256<uint> v = Vector256.LoadUnsafe(ref start, (nuint)i);
				if (!Vector256.EqualsAll(v & alpha, alpha))
				{
					for (int k = i; k < i + 8; k++)
					{
						pixels[k] = SolidOverStraight(pixels[k], source);
					}

					continue;
				}

				(Vector256<ushort> lo, Vector256<ushort> hi) = Vector256.Widen(v.AsByte());
				lo = (lo * factor) + half;
				hi = (hi * factor) + half;
				lo = Vector256.ShiftRightLogical(lo + Vector256.ShiftRightLogical(lo, 8), 8);
				hi = Vector256.ShiftRightLogical(hi + Vector256.ShiftRightLogical(hi, 8), 8);
				(Vector256.Narrow(lo, hi) + add).AsUInt32().StoreUnsafe(ref start, (nuint)i);
			}
		}

		if (SimdMath.UseVector128 && pixels.Length - i >= 4)
		{
			ref uint start = ref MemoryMarshal.GetReference(pixels);
			Vector128<uint> alpha = Vector128.Create(0xFF000000u);
			Vector128<ushort> factor = Vector128.Create((ushort)inv);
			Vector128<byte> add = Vector128.Create(source).AsByte();
			Vector128<ushort> half = Vector128.Create((ushort)128);
			for (; i <= pixels.Length - 4; i += 4)
			{
				Vector128<uint> v = Vector128.LoadUnsafe(ref start, (nuint)i);
				if (!Vector128.EqualsAll(v & alpha, alpha))
				{
					for (int k = i; k < i + 4; k++)
					{
						pixels[k] = SolidOverStraight(pixels[k], source);
					}

					continue;
				}

				(Vector128<ushort> lo, Vector128<ushort> hi) = Vector128.Widen(v.AsByte());
				lo = (lo * factor) + half;
				hi = (hi * factor) + half;
				lo = Vector128.ShiftRightLogical(lo + Vector128.ShiftRightLogical(lo, 8), 8);
				hi = Vector128.ShiftRightLogical(hi + Vector128.ShiftRightLogical(hi, 8), 8);
				(Vector128.Narrow(lo, hi) + add).AsUInt32().StoreUnsafe(ref start, (nuint)i);
			}
		}
#endif

		for (; i < pixels.Length; i++)
		{
			pixels[i] = SolidOverStraight(pixels[i], source);
		}
	}

	private static bool AllOpaque(ReadOnlySpan<uint> pixels)
	{
		int i = 0;
#if NET
		if (SimdMath.UseVector256)
		{
			ref uint start = ref MemoryMarshal.GetReference(pixels);
			Vector256<uint> alpha = Vector256.Create(0xFF000000u);
			for (; i <= pixels.Length - 8; i += 8)
			{
				if (!Vector256.EqualsAll(Vector256.LoadUnsafe(ref start, (nuint)i) & alpha, alpha))
				{
					return false;
				}
			}
		}
		else if (SimdMath.UseVector128Basic)
		{
			ref uint start = ref MemoryMarshal.GetReference(pixels);
			Vector128<uint> alpha = Vector128.Create(0xFF000000u);
			for (; i <= pixels.Length - 4; i += 4)
			{
				if (!Vector128.EqualsAll(Vector128.LoadUnsafe(ref start, (nuint)i) & alpha, alpha))
				{
					return false;
				}
			}
		}
#endif

		for (; i < pixels.Length; i++)
		{
			if (pixels[i] < 0xFF000000u)
			{
				return false;
			}
		}

		return true;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static uint SolidOverStraight(uint destination, uint source)
	{
		uint da = destination >> 24;
		if (da == 255)
		{
			return source + PixelMath.Scale(destination, 255 - (source >> 24));
		}

		if (da == 0)
		{
			return source == 0 ? destination : PixelMath.Unpremultiply(source);
		}

		uint p = PixelMath.Premultiply(destination);
		uint r = source + PixelMath.Scale(p, 255 - (source >> 24));
		return r == p ? destination : PixelMath.Unpremultiply(r);
	}

	private void FillSolid(Span<byte> row, PixelLayout layout, int x, int length)
	{
		switch (layout)
		{
			case PixelLayout.Format32bppPArgb:
				MemoryMarshal.Cast<byte, uint>(row).Slice(x, length).Fill(this.solid);
				break;
			case PixelLayout.Format32bppArgb:
				// GDI+ parity: unverified (SourceCopy of a colour with alpha 0 keeps its RGB here, e.g. Color.Transparent).
				MemoryMarshal.Cast<byte, uint>(row).Slice(x, length).Fill(this.solidStraight);
				break;
			case PixelLayout.Format32bppRgb:
				// GDI+ parity: unverified (the value GDI+ writes into the unused byte of 32bpp RGB; we write 0xFF).
				// Layouts without alpha receive a translucent colour over black (GDI+ goldens, Clear on 24bpp).
				MemoryMarshal.Cast<byte, uint>(row).Slice(x, length).Fill(this.solid | 0xFF000000u);
				break;
			default:
				Fill24(row.Slice(x * 3, length * 3), this.solid);
				break;
		}
	}

	private static bool HasSolidFill(PixelLayout layout) => layout is PixelLayout.Format32bppPArgb or PixelLayout.Format32bppArgb
		or PixelLayout.Format32bppRgb or PixelLayout.Format24bppRgb;

	private static void Fill24(Span<byte> bytes, uint rgb)
	{
		if (bytes.Length < 3)
		{
			return;
		}

		bytes[0] = (byte)rgb;
		bytes[1] = (byte)(rgb >> 8);
		bytes[2] = (byte)(rgb >> 16);
		int filled = 3;
		while (filled < bytes.Length)
		{
			int n = Math.Min(filled, bytes.Length - filled);
			bytes.Slice(0, n).CopyTo(bytes.Slice(filled));
			filled += n;
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private Span<uint> Load(Span<byte> row, PixelLayout layout, int x, int length)
	{
		if (this.destinationScratch.Length < length)
		{
			int size = Math.Max(length, this.destinationScratch.Length * 2);
			this.destinationScratch = new uint[size];
			this.originalScratch = new uint[size];
		}

		Span<uint> d = this.destinationScratch.AsSpan(0, length);
		switch (layout)
		{
			case PixelLayout.Format32bppArgb:
			{
				ReadOnlySpan<uint> src = MemoryMarshal.Cast<byte, uint>(row).Slice(x, length);
				Span<uint> orig = this.originalScratch.AsSpan(0, length);
				for (int i = 0; i < d.Length; i++)
				{
					d[i] = orig[i] = PixelMath.Premultiply(src[i]);
				}

				break;
			}

			case PixelLayout.Format32bppRgb:
			case PixelLayout.Format24bppRgb:
				// Opaque colours (the unused byte of 32bpp RGB read as 0xFF), with the vector kernels of the converter.
				PixelConverter.ToArgb(layout, row, x, default, d);
				break;

			default:
			{
				Span<uint> orig = this.originalScratch.AsSpan(0, length);
				PixelConverter.ToPArgb(layout, row, x, default, d);
				d.CopyTo(orig);
				break;
			}
		}

		return d;
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void Store(Span<byte> row, PixelLayout layout, int x, Span<uint> d)
	{
		// Layouts without alpha receive a translucent result (SourceCopy) over black, i.e. the premultiplied colour
		// (GDI+ goldens: Clear and drawing on 24bpp bitmaps).
		switch (layout)
		{
			case PixelLayout.Format32bppArgb:
			{
				Span<uint> dst = MemoryMarshal.Cast<byte, uint>(row).Slice(x, d.Length);
				ReadOnlySpan<uint> orig = this.originalScratch.AsSpan(0, d.Length);
				for (int i = 0; i < d.Length; i++)
				{
					if (d[i] != orig[i])
					{
						dst[i] = PixelMath.Unpremultiply(d[i]);
					}
				}

				break;
			}

			case PixelLayout.Format32bppRgb:
			{
				Span<uint> dst = MemoryMarshal.Cast<byte, uint>(row).Slice(x, d.Length);
				for (int i = 0; i < d.Length; i++)
				{
					dst[i] = d[i] | 0xFF000000u;
				}

				break;
			}

			case PixelLayout.Format24bppRgb:
				PixelConverter.FromArgb(d, layout, row, x, null);
				break;

			default:
			{
				// Write back only the runs whose value changed, so untouched pixels keep their precision.
				ReadOnlySpan<uint> orig = this.originalScratch.AsSpan(0, d.Length);
				if (!PixelLayoutInfo.HasAlpha(layout))
				{
					for (int k = 0; k < d.Length; k++)
					{
						d[k] |= 0xFF000000u;
					}
				}

				int i = 0;
				while (i < d.Length)
				{
					if (d[i] == orig[i])
					{
						i++;
						continue;
					}

					int start = i;
					while (i < d.Length && d[i] != orig[i])
					{
						i++;
					}

					PixelConverter.FromPArgb(d.Slice(start, i - start), layout, row, x + start, null);
				}

				break;
			}
		}
	}

	// ---------------------------------------------------------------------------------------------------------------
	// Kernels on premultiplied destination pixels
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void KernelRun(Span<uint> d, int x, int y, byte coverage)
	{
		uint c = coverage;
		if (this.paint == null)
		{
			if (this.gamma && !(this.opaque && c == 255))
			{
				for (int i = 0; i < d.Length; i++)
				{
					d[i] = GammaMath.Blend(d[i], this.solid, c, this.copy);
				}
			}
			else if (this.copy)
			{
				if (c == 255)
				{
					d.Fill(this.solid);
				}
				else
				{
					PixelMath.AddScaled(d, PixelMath.Scale(this.solid, c), 255 - c);
				}
			}
			else
			{
				uint s = PixelMath.Scale(this.solid, c);
				uint a = s >> 24;
				if (a == 255)
				{
					d.Fill(s);
				}
				else if (s != 0)
				{
					PixelMath.AddScaled(d, s, 255 - a);
				}
			}

			return;
		}

		if (c == 255 && (this.opaque || (this.copy && !this.gamma)))
		{
			this.paint.GetSpan(x, y, d);
			return;
		}

		if (c == 255 && !this.gamma && !this.copy && this.paint is IBlendingPaintSource blending && blending.TryBlend(x, y, d))
		{
			return;
		}

		Span<uint> src = this.Fetch(x, y, d.Length);
		if (this.gamma)
		{
			for (int i = 0; i < d.Length; i++)
			{
				d[i] = GammaMath.Blend(d[i], src[i], c, this.copy);
			}
		}
		else if (this.copy)
		{
			PixelMath.ScaleInPlace(src, c);
			PixelMath.AddScaled(d, src, 255 - c);
		}
		else
		{
			PixelMath.ScaleInPlace(src, c);
			PixelMath.Over(d, src);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void KernelSpan(Span<uint> d, int x, int y, ReadOnlySpan<byte> coverage)
	{
		ReadOnlySpan<uint> src = this.paint == null ? default : this.Fetch(x, y, d.Length);
		if (!this.gamma)
		{
			PixelMath.BlendCoverage(d, src, this.solid, coverage, this.copy);
			return;
		}

		bool hasPaint = this.paint != null;
		uint solidColor = this.solid;
		for (int i = 0; i < d.Length; i++)
		{
			uint c = coverage[i];
			if (c == 0)
			{
				continue;
			}

			uint s = hasPaint ? src[i] : solidColor;
			if (this.gamma)
			{
				d[i] = c == 255 && s >= 0xFF000000u ? s : GammaMath.Blend(d[i], s, c, this.copy);
			}
			else if (this.copy)
			{
				d[i] = c == 255 ? s : PixelMath.Lerp(d[i], s, c);
			}
			else
			{
				d[i] = PixelMath.Over(d[i], PixelMath.Scale(s, c));
			}
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private Span<uint> Fetch(int x, int y, int length)
	{
		if (this.sourceScratch.Length < length)
		{
			this.sourceScratch = new uint[Math.Max(length, this.sourceScratch.Length * 2)];
		}

		Span<uint> src = this.sourceScratch.AsSpan(0, length);
		this.paint!.GetSpan(x, y, src);
		return src;
	}

	private Span<byte> Coverage(int length)
	{
		if (this.coverageScratch.Length < length)
		{
			this.coverageScratch = new byte[Math.Max(length, this.coverageScratch.Length * 2)];
		}

		return this.coverageScratch.AsSpan(0, length);
	}

	private readonly struct Sink : ICoverageSink
	{
		private readonly Compositor compositor;

		public Sink(Compositor compositor)
		{
			this.compositor = compositor;
		}

		public void Span(int y, int x, ReadOnlySpan<byte> coverage) => this.compositor.ClipSpan(y, x, coverage);

		public void Run(int y, int x, int length, byte coverage) => this.compositor.ClipRun(y, x, length, coverage);
	}
}
