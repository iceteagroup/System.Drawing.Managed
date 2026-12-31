// Copyright (c) Ice Tea Group LLC.

using System.Buffers;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Paint;
using System.Drawing.Engine.Raster;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
#endif

namespace System.Drawing.Engine.Pixels;

/// <summary>The GDI+ <c>InterpolationMode</c> values (same numeric values; Invalid = -1 is not accepted).</summary>
internal enum InterpolationKind
{
	/// <summary>Default: bilinear.</summary>
	Default = 0,

	/// <summary>Low quality: bilinear.</summary>
	LowQuality = 1,

	/// <summary>High quality: high-quality bicubic.</summary>
	HighQuality = 2,

	/// <summary>Bilinear without prefiltering (aliases below 50 % scale).</summary>
	Bilinear = 3,

	/// <summary>Bicubic without prefiltering (aliases below 25 % scale).</summary>
	Bicubic = 4,

	/// <summary>Nearest neighbour.</summary>
	NearestNeighbor = 5,

	/// <summary>Bilinear with prefiltering when shrinking.</summary>
	HighQualityBilinear = 6,

	/// <summary>Bicubic with prefiltering when shrinking.</summary>
	HighQualityBicubic = 7,
}

/// <summary>The GDI+ <c>WrapMode</c> values (same numeric values).</summary>
internal enum WrapModeKind
{
	/// <summary>Tiles the image.</summary>
	Tile = 0,

	/// <summary>Tiles, mirroring every other column of tiles.</summary>
	TileFlipX = 1,

	/// <summary>Tiles, mirroring every other row of tiles.</summary>
	TileFlipY = 2,

	/// <summary>Tiles, mirroring in both directions (DrawImage edge pixels then replicate the image's edge).</summary>
	TileFlipXY = 3,

	/// <summary>No tiling: outside the source the border colour (transparent by default) is sampled.</summary>
	Clamp = 4,
}

/// <summary>
/// Resamples a source image for DrawImage and texture brushes: produces premultiplied ARGB spans of device pixels
/// for the compositor, with GDI+ interpolation modes, pixel-offset modes and edge handling.
/// </summary>
/// <remarks>
/// <para>Coordinates: <c>deviceToSource</c> maps device space to source space (System.Numerics row-vector convention,
/// <c>s = Vector2.Transform(p, m)</c>). Device pixel (x, y) is sampled at (x + o, y + o) and the source texel (i, j)
/// has its centre at (i + o, j + o), where o is the pixel offset (0 for PixelOffsetMode None/Default/HighSpeed,
/// 0.5 for Half/HighQuality). The same o on both sides makes an unscaled draw an exact copy in both modes.</para>
/// <para>Only the texels of <c>sourceRect</c> (widened to whole texels, clipped to the image) are sampled; taps
/// outside them are resolved by the wrap mode: <see cref="WrapModeKind.Clamp"/> (the GDI+ DrawImage default) reads
/// the border colour, so a scaled image fades at its edges, and <see cref="WrapModeKind.TileFlipXY"/> mirrors, so the
/// edges stay solid.</para>
/// <para>Kernels: nearest neighbour; bilinear (8-bit fixed point); bicubic (Keys, a = -0.5); the high-quality modes
/// use the same kernels when enlarging and widen them by the reduction factor when shrinking (a prefiltered tent
/// or cubic, normalized), which averages the covered area.</para>
/// <para>GDI+ parity: unverified (Keys a = -0.5 for Bicubic and HighQualityBicubic; tent widening for
/// HighQualityBilinear, GDI+ may use a box filter; nearest-neighbour rounding at exact .5; widening of a
/// fractional source rectangle to whole texels).</para>
/// <para>An instance is not thread-safe (it caches per-column weights); create one per draw call and dispose it to
/// return its pooled buffers. Sampling allocates nothing per row once the buffers have grown to the span width.
/// Workers of a parallel draw sample with instances of their own that share the texels (<see cref="Fork"/>).</para>
/// </remarks>
internal sealed partial class ImageSampler : IPaintSource, IDisposable
{
	/// <summary>The largest reduction factor the prefilter widens to (bounds the taps per axis to about 4 × 256).</summary>
	public const float MaxPrefilterScale = 256f;

	/// <summary>The most taps along one axis.</summary>
	private const int MaxTaps = (4 * (int)MaxPrefilterScale) + 5;

	private const int Coordinate = 1 << 30;

	private readonly int texOrigin;
	private readonly int texPitch;
	private readonly int texWidth;
	private readonly int texHeight;
	private readonly int originX;
	private readonly int originY;
	private readonly Matrix3x2 matrix;
	private readonly float offset;
	private readonly Filter filter;
	private readonly WrapModeKind wrap;
	private readonly uint border;
	private readonly float scaleX;
	private readonly float scaleY;
	private readonly bool axisAligned;

	// Bytes per texel when the nearest/bilinear paths of a rotated or skewed draw read an opaque 24 or 32 bpp source
	// in place (texOrigin and texPitch are then in bytes); 0 when they read PArgb texels.
	private readonly int directBytes;
	private readonly List<int> rowIdx = new List<int>();
	private readonly List<int> tapIdx = new List<int>();
	private readonly List<float> tapWts = new List<float>();
	private readonly List<float> rowWts = new List<float>();

	// Axis-aligned nearest/bilinear draw of a source that needs converting: rows are converted when read (TexRow),
	// two at a time, instead of copying the whole source first (see LazyRow).
	private readonly bool lazyRows;

	// The source whose memory is read while drawing (null when the texels are a copy), and the sampler this one was
	// forked from.
	private readonly PixelBuffer? liveSource;
	private readonly ImageSampler? parent;

	// The texels (a pooled copy when texRented; the source's own memory or nothing otherwise).
	private byte[] texData;
	private bool texRented;
	private uint[] lazyRowA = Array.Empty<uint>();
	private uint[] lazyRowB = Array.Empty<uint>();
	private int lazyKeyA = -1;
	private int lazyKeyB = -1;
	private bool lazyLastA;

	// Column taps cached for the last requested span (axis-aligned kernel path).
	private int cachedX0 = int.MinValue;
	private int cachedCount = -1;
	private bool cacheValid;
	private int[] colStart = Array.Empty<int>();
	private int[] colIndex = Array.Empty<int>();
	private float[] colWeight = Array.Empty<float>();

	// Column tables of the nearest/bilinear row paths for the last span: texel indices (texWidth = border slot) and
	// 8-bit fractions; the range of real texels they touch.
	private bool spanValid;
	private int spanX0;
	private int spanCount;
	private int[] colA = Array.Empty<int>();
	private int[] colB = Array.Empty<int>();
	private uint[] colF = Array.Empty<uint>();
	private int colMin;
	private int colMax;
	private bool colBorder;
	private uint[] vrow = Array.Empty<uint>();
	private uint[] borderRow = Array.Empty<uint>();
	private bool disposed;

	/// <summary>Initializes a new instance of the <see cref="ImageSampler"/> class.</summary>
	/// <param name="source">The source image.</param>
	/// <param name="sourceRect">The part of the source to draw, in source pixels (may be fractional).</param>
	/// <param name="deviceToSource">Maps device coordinates to source coordinates.</param>
	/// <param name="interpolation">The GDI+ interpolation mode.</param>
	/// <param name="halfPixelOffset">True for PixelOffsetMode Half/HighQuality (sample at pixel centres + 0.5).</param>
	/// <param name="wrap">The wrap mode for taps outside the source rectangle (DrawImage default: Clamp).</param>
	/// <param name="borderColor">The straight ARGB colour read outside the source in Clamp mode (default transparent).</param>
	/// <param name="adjust">An optional colour transform (ImageAttributes) applied to the source texels first.</param>
	/// <param name="snapshot">
	/// True to copy the source texels when the sampler is created (the source is the drawing target); false lets the
	/// separable kernel path read and convert source rows as they are needed.
	/// </param>
	/// <param name="remote">
	/// True when the draw goes to a <see cref="PictureCanvas"/>, which can sample a source whose pixels are on the GPU
	/// where they are (<see cref="RemoteSource"/>).
	/// </param>
	public ImageSampler(
		PixelBuffer source,
		RectangleF sourceRect,
		Matrix3x2 deviceToSource,
		InterpolationKind interpolation,
		bool halfPixelOffset = false,
		WrapModeKind wrap = WrapModeKind.Clamp,
		uint borderColor = 0,
		ColorTransform? adjust = null,
		bool snapshot = false,
		bool remote = false)
	{
		Arguments.ThrowIfNull(source);
		if (!IsFinite(deviceToSource))
		{
			throw new ArgumentException("The transform is not finite.", nameof(deviceToSource));
		}

		if (!MathCompat.IsFinite(sourceRect.X) || !MathCompat.IsFinite(sourceRect.Y) || !MathCompat.IsFinite(sourceRect.Width) || !MathCompat.IsFinite(sourceRect.Height))
		{
			throw new ArgumentException("The source rectangle is not finite.", nameof(sourceRect));
		}

		if ((uint)wrap > (uint)WrapModeKind.Clamp)
		{
			throw new ArgumentOutOfRangeException(nameof(wrap));
		}

		this.filter = interpolation switch
		{
			InterpolationKind.Default or InterpolationKind.LowQuality or InterpolationKind.Bilinear => Filter.Bilinear,
			InterpolationKind.Bicubic => Filter.Bicubic,
			InterpolationKind.NearestNeighbor => Filter.Nearest,
			InterpolationKind.HighQualityBilinear => Filter.HighQualityBilinear,
			InterpolationKind.HighQuality or InterpolationKind.HighQualityBicubic => Filter.HighQualityBicubic,
			_ => throw new ArgumentOutOfRangeException(nameof(interpolation)),
		};

		this.matrix = deviceToSource;
		this.offset = halfPixelOffset ? 0.5f : 0f;
		this.wrap = wrap;
		this.border = ColorMath.Premultiply(borderColor);
		this.axisAligned = deviceToSource.M12 == 0 && deviceToSource.M21 == 0;

		// Source texels per device pixel along each source axis.
		this.scaleX = MathCompat.Clamp(MathF.Sqrt((deviceToSource.M11 * deviceToSource.M11) + (deviceToSource.M21 * deviceToSource.M21)), 0, MaxPrefilterScale);
		this.scaleY = MathCompat.Clamp(MathF.Sqrt((deviceToSource.M12 * deviceToSource.M12) + (deviceToSource.M22 * deviceToSource.M22)), 0, MaxPrefilterScale);
		if (this.filter == Filter.HighQualityBilinear && this.scaleX <= 1 && this.scaleY <= 1)
		{
			this.filter = Filter.Bilinear;
		}

		this.separable = this.axisAligned && this.filter is Filter.Bicubic or Filter.HighQualityBilinear or Filter.HighQualityBicubic;

		// Valid texels: the source rectangle widened to whole texels, clipped to the image.
		RectangleF r = sourceRect;
		if (r.Width < 0)
		{
			r = new RectangleF(r.Right, r.Y, -r.Width, r.Height);
		}

		if (r.Height < 0)
		{
			r = new RectangleF(r.X, r.Bottom, r.Width, -r.Height);
		}

		int x0 = (int)MathCompat.Clamp(Math.Floor((double)r.X), 0, source.Width);
		int y0 = (int)MathCompat.Clamp(Math.Floor((double)r.Y), 0, source.Height);
		int x1 = (int)MathCompat.Clamp(Math.Ceiling((double)r.X + r.Width), 0, source.Width);
		int y1 = (int)MathCompat.Clamp(Math.Ceiling((double)r.Y + r.Height), 0, source.Height);
		this.originX = x0;
		this.originY = y0;
		this.texWidth = Math.Max(0, x1 - x0);
		this.texHeight = Math.Max(0, y1 - y0);

		if (this.separable && this.texWidth > 0 && this.texHeight > 0)
		{
			// Area-averaging boxes for large reductions; the ring of prepared rows spans the vertical support.
			bool prefilter = this.filter != Filter.Bicubic;
			if (prefilter && this.scaleX >= 2 * BoxDivisor)
			{
				this.boxX = Math.Min(this.texWidth, (int)(this.scaleX / BoxDivisor));
			}

			if (prefilter && this.scaleY >= 2 * BoxDivisor)
			{
				this.boxY = Math.Min(this.texHeight, (int)(this.scaleY / BoxDivisor));
			}

			this.prepW = ((this.texWidth - 1) / this.boxX) + 1;
			this.prepH = ((this.texHeight - 1) / this.boxY) + 1;
			float radius = (this.filter == Filter.HighQualityBilinear ? 1 : 2) * (prefilter && this.scaleY > 1 ? this.scaleY : 1);
			this.ringCap = Math.Min(this.prepH, (int)MathF.Ceiling(2 * radius / this.boxY) + 3);
		}

		if (this.texWidth == 0 || this.texHeight == 0)
		{
			this.texData = Array.Empty<byte>();
		}
		else if (remote && adjust == null && source.Remote is PictureCanvas && this.TryDescribeCanvas(out _))
		{
			this.texData = Array.Empty<byte>();
			this.RemoteSource = source;
		}
		else if (source.Layout == PixelLayout.Format32bppPArgb && adjust == null && !source.IsExternal)
		{
			// Zero copy: sample the buffer itself.
			this.texData = source.Data;
			this.texPitch = source.Stride / 4;
			this.texOrigin = (y0 * this.texPitch) + x0;
		}
		else if (this.separable && !snapshot)
		{
			// The separable path converts the rows it reads, when it reads them.
			this.texData = Array.Empty<byte>();
			this.lazySource = source;
			this.lazyAdjust = adjust;
		}
		else if (this.axisAligned && !snapshot && this.filter is Filter.Nearest or Filter.Bilinear)
		{
			// The row paths of an unrotated nearest or bilinear draw read at most two source rows per destination row:
			// those rows are converted when read (LazyRow), with the same conversion as the copy below, so a scaled
			// draw of a large 24 bpp photo (a thumbnail) no longer copies the whole image to 32 bpp first.
			this.texData = Array.Empty<byte>();
			this.texPitch = this.texWidth;
			this.lazySource = source;
			this.lazyAdjust = adjust;
			this.lazyRows = true;
		}
		else if (!this.axisAligned && !snapshot && adjust == null && !source.IsExternal
			&& this.filter is Filter.Nearest or Filter.Bilinear
			&& source.Layout is PixelLayout.Format24bppRgb or PixelLayout.Format32bppRgb)
		{
			// Rotated or skewed nearest/bilinear draw of an opaque source: the texels are read in place (an opaque
			// texel is its own premultiplied value), without converting a copy of the whole source first.
			this.directBytes = source.Layout == PixelLayout.Format24bppRgb ? 3 : 4;
			this.texData = source.Data;
			this.texPitch = source.Stride;
			this.texOrigin = (y0 * source.Stride) + (x0 * this.directBytes);
		}
		else
		{
			this.texData = CopyTexels(source, adjust, x0, y0, this.texWidth, this.texHeight);
			this.texRented = true;
			this.texPitch = this.texWidth;
		}

		this.liveSource = this.texRented ? null : source;
	}

	/// <summary>Initializes a new instance of the <see cref="ImageSampler"/> class for <see cref="Fork"/>.</summary>
	private ImageSampler(ImageSampler parent)
	{
		this.parent = parent;
		this.liveSource = parent.liveSource;
		this.texOrigin = parent.texOrigin;
		this.texPitch = parent.texPitch;
		this.texWidth = parent.texWidth;
		this.texHeight = parent.texHeight;
		this.originX = parent.originX;
		this.originY = parent.originY;
		this.matrix = parent.matrix;
		this.offset = parent.offset;
		this.filter = parent.filter;
		this.wrap = parent.wrap;
		this.border = parent.border;
		this.scaleX = parent.scaleX;
		this.scaleY = parent.scaleY;
		this.axisAligned = parent.axisAligned;
		this.directBytes = parent.directBytes;
		this.texData = parent.texData;
		this.lazyRows = parent.lazyRows;
		this.separable = parent.separable;
		this.lazySource = parent.lazySource;
		this.lazyAdjust = parent.lazyAdjust;
		this.boxX = parent.boxX;
		this.boxY = parent.boxY;
		this.prepW = parent.prepW;
		this.prepH = parent.prepH;
		this.ringCap = parent.ringCap;
	}

	private enum Filter
	{
		Nearest,
		Bilinear,
		Bicubic,
		HighQualityBilinear,
		HighQualityBicubic,
	}

	/// <inheritdoc/>
	public bool IsOpaque => false;

	/// <summary>
	/// Gets the approximate time (see <see cref="PixelCost"/>) of a pixel of a rotated or skewed bicubic draw that does
	/// not reduce the image.
	/// </summary>
	internal static int RotatedBicubicCost
#if NET
		=> SimdMath.UseVector128 ? 26 : RotatedKernelCost(4 * 4);
#else
		=> RotatedKernelCost(4 * 4);
#endif

	/// <summary>
	/// Gets the approximate time to sample one pixel, in nanoseconds on one core of a server (measured for
	/// 1920 × 1080 draws): decides whether a draw is worth several threads.
	/// </summary>
	internal int PixelCost
	{
		get
		{
			switch (this.filter)
			{
				case Filter.Nearest:
				case Filter.Bilinear:
					return this.axisAligned ? 3 : 9;
			}

			bool prefilter = this.filter != Filter.Bicubic;
			float sx = prefilter ? Math.Max(1, this.scaleX) : 1;
			float sy = prefilter ? Math.Max(1, this.scaleY) : 1;
			int kernel = this.filter == Filter.HighQualityBilinear ? 2 : 4;

			// Unrotated: two short passes, and every source texel is converted once.
			if (this.axisAligned)
			{
				return 8 + (int)Math.Min(sx * sy, 1 << 16);
			}

			// Rotated: the kernel of every pixel. A reduction widens it: the more, the fewer pixels have the 4 × 4 taps of
			// SampleCubicInside.
			int general = RotatedKernelCost(kernel * kernel * sx * sy);
			float wider = Math.Min(4 * (sx + sy - 2), 1);
			return kernel == 4 ? (int)(RotatedBicubicCost + ((general - RotatedBicubicCost) * wider)) : general;
		}
	}

	/// <summary>
	/// Gets the number of device rows whose source rows the kernel of one row spans: a run of rows that starts in the
	/// middle of a draw prepares about that many again.
	/// </summary>
	internal int RowOverlap => this.separable && this.ringCap > 0 ? Math.Max(1, (int)Math.Min(this.ringCap * this.boxY / Math.Max(this.scaleY, 1e-3f), 1 << 20)) : 0;

	/// <summary>
	/// Convenience form: samples one span with a temporary sampler (use an instance for repeated rows).
	/// </summary>
	public static void Sample(PixelBuffer source, RectangleF sourceRect, Matrix3x2 deviceToSource, InterpolationKind interpolation, int y, int x0, Span<uint> destination, bool halfPixelOffset = false, WrapModeKind wrap = WrapModeKind.Clamp)
	{
		using ImageSampler s = new ImageSampler(source, sourceRect, deviceToSource, interpolation, halfPixelOffset, wrap);
		s.Sample(y, x0, destination);
	}

	/// <summary>
	/// Returns a sampler of the same draw for another thread: it reads the same texels, with caches of its own, and
	/// gives the same pixels. This sampler must not be disposed before it.
	/// </summary>
	/// <returns>The sampler; dispose it.</returns>
	internal ImageSampler Fork()
	{
		Arguments.ThrowIfDisposed(this.disposed, this);
		return new ImageSampler(this);
	}

	/// <summary>
	/// Returns whether sampling reads memory that drawing into <paramref name="target"/> writes (an image drawn onto
	/// itself without a copy of its texels): the result then depends on the order of the rows.
	/// </summary>
	/// <param name="target">The drawing target.</param>
	/// <returns><see langword="true"/> when they share memory.</returns>
	internal bool ReadsFrom(PixelBuffer target)
		=> this.liveSource is { } source && ((ReadOnlySpan<byte>)source.Span).Overlaps(target.Span);

	/// <summary>Returns the pooled buffers; the sampler cannot be used afterwards.</summary>
	public void Dispose()
	{
		if (this.disposed)
		{
			return;
		}

		this.disposed = true;
		if (this.texRented)
		{
			ArrayBuffers<byte>.Return(this.texData);
			this.texData = Array.Empty<byte>();
		}

		ReturnTo(ref this.lazyRowA);
		ReturnTo(ref this.lazyRowB);

		ReturnTo(ref this.colA);
		ReturnTo(ref this.colB);
		ReturnTo(ref this.colF);
		ReturnTo(ref this.vrow);
		ReturnTo(ref this.borderRow);
		ReturnTo(ref this.colStart);
		ReturnTo(ref this.colIndex);
		ReturnTo(ref this.colWeight);
		this.DisposeSeparable();
	}

	/// <inheritdoc/>
	public void GetSpan(int x, int y, Span<uint> destination) => this.Sample(y, x, destination);

	/// <summary>Writes the premultiplied colours of device pixels (x0 + i, y) into <paramref name="destination"/>.</summary>
	public void Sample(int y, int x0, Span<uint> destination)
	{
		Arguments.ThrowIfDisposed(this.disposed, this);
		if (destination.IsEmpty)
		{
			return;
		}

		if (this.texWidth == 0 || this.texHeight == 0)
		{
			destination.Fill(this.wrap == WrapModeKind.Clamp ? this.border : 0);
			return;
		}

		// Texel coordinates (u, v) of the first pixel and their steps per device pixel. Texel i's centre is u = i.
		double px = x0 + (double)this.offset;
		double py = y + (double)this.offset;
		Matrix3x2 m = this.matrix;
		double u = (px * m.M11) + (py * m.M21) + m.M31 - this.offset - this.originX;
		double v = (px * m.M12) + (py * m.M22) + m.M32 - this.offset - this.originY;
		double du = m.M11;
		double dv = m.M12;

		switch (this.filter)
		{
			case Filter.Nearest:
				if (!this.axisAligned || !this.SampleNearestAxisAligned(x0, u, v, du, destination))
				{
					this.EnsureTexels();
					this.SampleNearest(u, v, du, dv, destination);
				}

				break;

			case Filter.Bilinear:
				if (!this.axisAligned || !this.SampleBilinearAxisAligned(x0, u, v, du, destination))
				{
					this.EnsureTexels();
					this.SampleBilinear(u, v, du, dv, destination);
				}

				break;

			default:
				if (this.axisAligned)
				{
					this.SampleKernelAxisAligned(x0, u, v, du, destination);
				}
				else
				{
					this.SampleKernel(u, v, du, dv, destination);
				}

				break;
		}
	}

	private static int RotatedKernelCost(float taps) => 60 + (int)Math.Min(1.5f * taps, 1 << 24);

	/// <summary>The Keys cubic convolution kernel with a = -0.5.</summary>
	internal static float Cubic(float t)
	{
		t = MathF.Abs(t);
		if (t < 1)
		{
			return (((1.5f * t) - 2.5f) * t * t) + 1;
		}

		if (t < 2)
		{
			return (((((-0.5f * t) + 2.5f) * t) - 4) * t) + 2;
		}

		return 0;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int FloorToInt(double d)
	{
		if (d < -Coordinate)
		{
			return -Coordinate;
		}

		if (d > Coordinate)
		{
			return Coordinate;
		}

		return (int)Math.Floor(d);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static uint Lerp(uint a, uint b, uint f)
	{
		uint g = 256 - f;
		uint rb = ((((a & 0x00FF00FF) * g) + ((b & 0x00FF00FF) * f) + 0x00800080) >> 8) & 0x00FF00FF;
		uint ag = ((((a >> 8) & 0x00FF00FF) * g) + (((b >> 8) & 0x00FF00FF) * f) + 0x00800080) & 0xFF00FF00;
		return rb | ag;
	}

	private static bool IsFinite(Matrix3x2 m) =>
		MathCompat.IsFinite(m.M11) && MathCompat.IsFinite(m.M12) && MathCompat.IsFinite(m.M21) && MathCompat.IsFinite(m.M22) && MathCompat.IsFinite(m.M31) && MathCompat.IsFinite(m.M32);

	/// <summary>Maps a texel coordinate along an axis to a valid index, or -1 for the border colour.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int Wrap(int i, int size, bool tile, bool flip)
	{
		if ((uint)i < (uint)size)
		{
			return i;
		}

		if (!tile)
		{
			return -1;
		}

		if (!flip)
		{
			int m = i % size;
			return m < 0 ? m + size : m;
		}

		long period = 2L * size;
		long p = i % period;
		if (p < 0)
		{
			p += period;
		}

		return (int)(p < size ? p : period - 1 - p);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private int WrapX(int i) => Wrap(i, this.texWidth, this.wrap != WrapModeKind.Clamp, this.wrap == WrapModeKind.TileFlipX || this.wrap == WrapModeKind.TileFlipXY);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private int WrapY(int j) => Wrap(j, this.texHeight, this.wrap != WrapModeKind.Clamp, this.wrap == WrapModeKind.TileFlipY || this.wrap == WrapModeKind.TileFlipXY);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private uint Fetch(ReadOnlySpan<uint> tex, int i, int j)
	{
		if (i < 0 || j < 0)
		{
			return this.border;
		}

		return tex[this.texOrigin + (j * this.texPitch) + i];
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private uint FetchDirect(byte[] data, int i, int j)
	{
		if (i < 0 || j < 0)
		{
			return this.border;
		}

		int o = this.texOrigin + (j * this.texPitch) + (i * this.directBytes);
		return 0xFF000000u | data[o] | ((uint)data[o + 1] << 8) | ((uint)data[o + 2] << 16);
	}

	private void SampleNearest(double u, double v, double du, double dv, Span<uint> destination)
	{
		if (this.directBytes != 0)
		{
			byte[] data = this.texData;
			for (int k = 0; k < destination.Length; k++)
			{
				int i = this.WrapX(FloorToInt(u + 0.5));
				int j = this.WrapY(FloorToInt(v + 0.5));
				destination[k] = this.FetchDirect(data, i, j);
				u += du;
				v += dv;
			}

			return;
		}

		ReadOnlySpan<uint> tex = MemoryMarshal.Cast<byte, uint>(this.texData.AsSpan());
		for (int k = 0; k < destination.Length; k++)
		{
			int i = this.WrapX(FloorToInt(u + 0.5));
			int j = this.WrapY(FloorToInt(v + 0.5));
			destination[k] = this.Fetch(tex, i, j);
			u += du;
			v += dv;
		}
	}

	[SkipLocalsInit]
	private void SampleBilinear(double u, double v, double du, double dv, Span<uint> destination)
	{
		// Blocks of pixels: the texel coordinates step through the span one pixel after the other (the same sums as a
		// plain loop), the four texels and the weights of each pixel are gathered, then the lerps run a vector at a time.
		const int Block = 64;
		Span<uint> c00 = stackalloc uint[Block];
		Span<uint> c10 = stackalloc uint[Block];
		Span<uint> c01 = stackalloc uint[Block];
		Span<uint> c11 = stackalloc uint[Block];
		Span<ulong> fxs = stackalloc ulong[Block];
		Span<ulong> fys = stackalloc ulong[Block];
		for (int k0 = 0; k0 < destination.Length; k0 += Block)
		{
			int m = Math.Min(Block, destination.Length - k0);
			if (this.directBytes != 0)
			{
				this.GatherBilinearDirect(ref u, ref v, du, dv, m, c00, c10, c01, c11, fxs, fys);
			}
			else
			{
				this.GatherBilinear(ref u, ref v, du, dv, m, c00, c10, c01, c11, fxs, fys);
			}

			BilinearBlend(c00.Slice(0, m), c10.Slice(0, m), c01.Slice(0, m), c11.Slice(0, m), fxs.Slice(0, m), fys.Slice(0, m), destination.Slice(k0, m));
		}
	}

	/// <summary>
	/// Gathers the texels and weights of the next <paramref name="count"/> pixels from the 32bpp texels, advancing
	/// (<paramref name="u"/>, <paramref name="v"/>). Pixels whose weights are not in 0..256 (coordinates clamped far
	/// outside) get their result as all four texels and the weights 0, so the blend gives it back unchanged.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void GatherBilinear(ref double uRef, ref double vRef, double du, double dv, int count, Span<uint> c00, Span<uint> c10, Span<uint> c01, Span<uint> c11, Span<ulong> fxs, Span<ulong> fys)
	{
		// The coordinates in locals (registers): through the references every step would be a load and a store.
		double u = uRef, v = vRef;
		ReadOnlySpan<uint> tex = MemoryMarshal.Cast<byte, uint>(this.texData.AsSpan());
		int w = this.texWidth;
		int h = this.texHeight;

		// Inside [0, w - 1) × [0, h - 1) the texel indices are the truncations (the floors of non-negative values) and
		// the four texels exist (the last one checked once).
		double wm1 = w - 1, hm1 = h - 1;
		int pitch = this.texPitch;
		bool inside = w > 1 && h > 1 && this.texOrigin + ((long)(h - 1) * pitch) + w <= tex.Length;
		ref uint origin = ref Unsafe.Add(ref MemoryMarshal.GetReference(tex), inside ? this.texOrigin : 0);
		for (int k = 0; k < count; k++)
		{
			if (inside && u >= 0 && u < wm1 && v >= 0 && v < hm1)
			{
				int ui = (int)u, vi = (int)v;
				ref uint texel = ref Unsafe.Add(ref origin, (vi * pitch) + ui);
				Unsafe.Add(ref MemoryMarshal.GetReference(c00), k) = texel;
				Unsafe.Add(ref MemoryMarshal.GetReference(c10), k) = Unsafe.Add(ref texel, 1);
				Unsafe.Add(ref MemoryMarshal.GetReference(c01), k) = Unsafe.Add(ref texel, pitch);
				Unsafe.Add(ref MemoryMarshal.GetReference(c11), k) = Unsafe.Add(ref texel, pitch + 1);
				Unsafe.Add(ref MemoryMarshal.GetReference(fxs), k) = (uint)(int)Math.Round((u - ui) * 256) * 0x0001000100010001UL;
				Unsafe.Add(ref MemoryMarshal.GetReference(fys), k) = (uint)(int)Math.Round((v - vi) * 256) * 0x0001000100010001UL;
				u += du;
				v += dv;
				continue;
			}

			int i0 = FloorToInt(u);
			int j0 = FloorToInt(v);
			uint fx = ScalarMath.ToUInt32(Math.Round((u - i0) * 256));
			uint fy = ScalarMath.ToUInt32(Math.Round((v - j0) * 256));
			uint a, b, c, d;
			if (i0 >= 0 && j0 >= 0 && i0 + 1 < w && j0 + 1 < h)
			{
				int o = this.texOrigin + (j0 * this.texPitch) + i0;
				a = tex[o];
				b = tex[o + 1];
				c = tex[o + this.texPitch];
				d = tex[o + this.texPitch + 1];
			}
			else
			{
				int ia = this.WrapX(i0);
				int ib = this.WrapX(i0 + 1);
				int ja = this.WrapY(j0);
				int jb = this.WrapY(j0 + 1);
				a = this.Fetch(tex, ia, ja);
				b = this.Fetch(tex, ib, ja);
				c = this.Fetch(tex, ia, jb);
				d = this.Fetch(tex, ib, jb);
			}

			SetTaps(k, a, b, c, d, fx, fy, c00, c10, c01, c11, fxs, fys);
			u += du;
			v += dv;
		}

		uRef = u;
		vRef = v;
	}

	/// <summary><see cref="GatherBilinear"/> over an opaque 24 or 32 bpp source read in place.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void GatherBilinearDirect(ref double uRef, ref double vRef, double du, double dv, int count, Span<uint> c00, Span<uint> c10, Span<uint> c01, Span<uint> c11, Span<ulong> fxs, Span<ulong> fys)
	{
		// The coordinates in locals (registers): through the references every step would be a load and a store.
		double u = uRef, v = vRef;
		byte[] data = this.texData;
		int w = this.texWidth;
		int h = this.texHeight;
		int bpp = this.directBytes;
		int pitch = this.texPitch;

		// Inside [0, w - 1) × [0, h - 1) the texel indices are the truncations (the floors of non-negative values), the
		// four texels exist, and when the last whole 32-bit read of the source is in range so are all of them. A 24 bpp
		// source without row padding ends with its last texel: there the whole reads stop one row earlier (the read
		// of the last texel of a row then ends in the next row), and the last row takes the general path below.
		double wm1 = w - 1, hm1 = h - 1;
		long lastRow = this.texOrigin + ((long)(h - 1) * pitch);
		if (lastRow + ((long)(w - 1) * bpp) + 4 > data.Length)
		{
			hm1 = pitch >= bpp && lastRow + bpp <= data.Length ? hm1 - 1 : -1;
		}

		ref byte origin = ref Unsafe.Add(ref ArrayCompat.GetDataReference(data), this.texOrigin);
		for (int k = 0; k < count; k++)
		{
			if (u >= 0 && u < wm1 && v >= 0 && v < hm1)
			{
				int ui = (int)u, vi = (int)v;
				ref byte texel = ref Unsafe.Add(ref origin, (vi * pitch) + (ui * bpp));
				Unsafe.Add(ref MemoryMarshal.GetReference(c00), k) = 0xFF000000u | Unsafe.ReadUnaligned<uint>(ref texel);
				Unsafe.Add(ref MemoryMarshal.GetReference(c10), k) = 0xFF000000u | Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref texel, bpp));
				Unsafe.Add(ref MemoryMarshal.GetReference(c01), k) = 0xFF000000u | Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref texel, pitch));
				Unsafe.Add(ref MemoryMarshal.GetReference(c11), k) = 0xFF000000u | Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref texel, pitch + bpp));
				Unsafe.Add(ref MemoryMarshal.GetReference(fxs), k) = (uint)(int)Math.Round((u - ui) * 256) * 0x0001000100010001UL;
				Unsafe.Add(ref MemoryMarshal.GetReference(fys), k) = (uint)(int)Math.Round((v - vi) * 256) * 0x0001000100010001UL;
				u += du;
				v += dv;
				continue;
			}

			int i0 = FloorToInt(u);
			int j0 = FloorToInt(v);
			uint fx = ScalarMath.ToUInt32(Math.Round((u - i0) * 256));
			uint fy = ScalarMath.ToUInt32(Math.Round((v - j0) * 256));
			uint a, b, c, d;
			if (i0 >= 0 && j0 >= 0 && i0 + 1 < w && j0 + 1 < h)
			{
				int o = this.texOrigin + (j0 * pitch) + (i0 * bpp);
				if (o + pitch + bpp + 4 <= data.Length)
				{
					// Whole 32-bit reads (the fourth byte, alpha or the next texel's blue, is replaced by opaque alpha).
					ref byte first = ref data[o];
					a = 0xFF000000u | Unsafe.ReadUnaligned<uint>(ref first);
					b = 0xFF000000u | Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref first, bpp));
					c = 0xFF000000u | Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref first, pitch));
					d = 0xFF000000u | Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref first, pitch + bpp));
				}
				else
				{
					a = 0xFF000000u | data[o] | ((uint)data[o + 1] << 8) | ((uint)data[o + 2] << 16);
					b = 0xFF000000u | data[o + bpp] | ((uint)data[o + bpp + 1] << 8) | ((uint)data[o + bpp + 2] << 16);
					o += pitch;
					c = 0xFF000000u | data[o] | ((uint)data[o + 1] << 8) | ((uint)data[o + 2] << 16);
					d = 0xFF000000u | data[o + bpp] | ((uint)data[o + bpp + 1] << 8) | ((uint)data[o + bpp + 2] << 16);
				}
			}
			else
			{
				int ia = this.WrapX(i0);
				int ib = this.WrapX(i0 + 1);
				int ja = this.WrapY(j0);
				int jb = this.WrapY(j0 + 1);
				a = this.FetchDirect(data, ia, ja);
				b = this.FetchDirect(data, ib, ja);
				c = this.FetchDirect(data, ia, jb);
				d = this.FetchDirect(data, ib, jb);
			}

			SetTaps(k, a, b, c, d, fx, fy, c00, c10, c01, c11, fxs, fys);
			u += du;
			v += dv;
		}

		uRef = u;
		vRef = v;
	}

	/// <summary>Stores the taps of pixel <paramref name="k"/> (or its result, for weights outside 0..256).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void SetTaps(int k, uint a, uint b, uint c, uint d, uint fx, uint fy, Span<uint> c00, Span<uint> c10, Span<uint> c01, Span<uint> c11, Span<ulong> fxs, Span<ulong> fys)
	{
		if (fx > 256 || fy > 256)
		{
			// Weights of coordinates clamped far outside: the plain arithmetic, kept as the result.
			a = Lerp(Lerp(a, b, fx), Lerp(c, d, fx), fy);
			b = c = d = a;
			fx = fy = 0;
		}

		c00[k] = a;
		c10[k] = b;
		c01[k] = c;
		c11[k] = d;
		fxs[k] = fx * 0x0001000100010001UL;
		fys[k] = fy * 0x0001000100010001UL;
	}

	/// <summary>
	/// <c>destination[k] = Lerp(Lerp(c00, c10, fx), Lerp(c01, c11, fx), fy)</c> for every pixel, a vector of pixels at
	/// a time; the weights (0..256) are repeated in the four 16-bit lanes of <paramref name="fx"/> and
	/// <paramref name="fy"/>.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	internal static void BilinearBlend(ReadOnlySpan<uint> c00, ReadOnlySpan<uint> c10, ReadOnlySpan<uint> c01, ReadOnlySpan<uint> c11, ReadOnlySpan<ulong> fx, ReadOnlySpan<ulong> fy, Span<uint> destination)
	{
		int n = destination.Length;
		int k = 0;
		ref uint a = ref MemoryMarshal.GetReference(c00);
		ref uint b = ref MemoryMarshal.GetReference(c10);
		ref uint c = ref MemoryMarshal.GetReference(c01);
		ref uint d = ref MemoryMarshal.GetReference(c11);
		ref ulong x = ref MemoryMarshal.GetReference(fx);
		ref ulong y = ref MemoryMarshal.GetReference(fy);
		ref uint o = ref MemoryMarshal.GetReference(destination);
#if NET
		if (SimdMath.UseVector256 && n >= 8)
		{
			Vector256<ushort> full = Vector256.Create((ushort)256);
			Vector256<ushort> half = Vector256.Create((ushort)128);
			for (; k <= n - 8; k += 8)
			{
				(Vector256<ushort> a0, Vector256<ushort> a1) = Vector256.Widen(Vector256.LoadUnsafe(ref a, (nuint)k).AsByte());
				(Vector256<ushort> b0, Vector256<ushort> b1) = Vector256.Widen(Vector256.LoadUnsafe(ref b, (nuint)k).AsByte());
				(Vector256<ushort> c0, Vector256<ushort> c1) = Vector256.Widen(Vector256.LoadUnsafe(ref c, (nuint)k).AsByte());
				(Vector256<ushort> d0, Vector256<ushort> d1) = Vector256.Widen(Vector256.LoadUnsafe(ref d, (nuint)k).AsByte());

				// The widened halves hold pixels 0 to 3 and 4 to 7.
				Vector256<ushort> fx0 = Vector256.LoadUnsafe(ref x, (nuint)k).AsUInt16(), fx1 = Vector256.LoadUnsafe(ref x, (nuint)k + 4).AsUInt16();
				Vector256<ushort> fy0 = Vector256.LoadUnsafe(ref y, (nuint)k).AsUInt16(), fy1 = Vector256.LoadUnsafe(ref y, (nuint)k + 4).AsUInt16();
				Vector256<ushort> r0 = Lerp16(Lerp16(a0, b0, fx0, full - fx0, half), Lerp16(c0, d0, fx0, full - fx0, half), fy0, full - fy0, half);
				Vector256<ushort> r1 = Lerp16(Lerp16(a1, b1, fx1, full - fx1, half), Lerp16(c1, d1, fx1, full - fx1, half), fy1, full - fy1, half);
				Vector256.Narrow(r0, r1).AsUInt32().StoreUnsafe(ref o, (nuint)k);
			}
		}

		if (SimdMath.UseVector128 && n - k >= 4)
		{
			Vector128<ushort> full = Vector128.Create((ushort)256);
			Vector128<ushort> half = Vector128.Create((ushort)128);
			for (; k <= n - 4; k += 4)
			{
				(Vector128<ushort> a0, Vector128<ushort> a1) = Vector128.Widen(Vector128.LoadUnsafe(ref a, (nuint)k).AsByte());
				(Vector128<ushort> b0, Vector128<ushort> b1) = Vector128.Widen(Vector128.LoadUnsafe(ref b, (nuint)k).AsByte());
				(Vector128<ushort> c0, Vector128<ushort> c1) = Vector128.Widen(Vector128.LoadUnsafe(ref c, (nuint)k).AsByte());
				(Vector128<ushort> d0, Vector128<ushort> d1) = Vector128.Widen(Vector128.LoadUnsafe(ref d, (nuint)k).AsByte());
				Vector128<ushort> fx0 = Vector128.LoadUnsafe(ref x, (nuint)k).AsUInt16(), fx1 = Vector128.LoadUnsafe(ref x, (nuint)k + 2).AsUInt16();
				Vector128<ushort> fy0 = Vector128.LoadUnsafe(ref y, (nuint)k).AsUInt16(), fy1 = Vector128.LoadUnsafe(ref y, (nuint)k + 2).AsUInt16();
				Vector128<ushort> r0 = Lerp16(Lerp16(a0, b0, fx0, full - fx0, half), Lerp16(c0, d0, fx0, full - fx0, half), fy0, full - fy0, half);
				Vector128<ushort> r1 = Lerp16(Lerp16(a1, b1, fx1, full - fx1, half), Lerp16(c1, d1, fx1, full - fx1, half), fy1, full - fy1, half);
				Vector128.Narrow(r0, r1).AsUInt32().StoreUnsafe(ref o, (nuint)k);
			}
		}
#endif

		for (; k < n; k++)
		{
			uint wx = (uint)Unsafe.Add(ref x, k) & 0xFFFF, wy = (uint)Unsafe.Add(ref y, k) & 0xFFFF;
			Unsafe.Add(ref o, k) = Lerp(Lerp(Unsafe.Add(ref a, k), Unsafe.Add(ref b, k), wx), Lerp(Unsafe.Add(ref c, k), Unsafe.Add(ref d, k), wx), wy);
		}
	}

#if NET
	/// <summary>(a·g + b·f + 128) / 256 per 16-bit lane, with f + g = 256 (exact: at most 255·256 + 128).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector256<ushort> Lerp16(Vector256<ushort> a, Vector256<ushort> b, Vector256<ushort> f, Vector256<ushort> g, Vector256<ushort> half)
		=> Vector256.ShiftRightLogical((a * g) + (b * f) + half, 8);

	/// <summary>(a·g + b·f + 128) / 256 per 16-bit lane, with f + g = 256 (exact: at most 255·256 + 128).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector128<ushort> Lerp16(Vector128<ushort> a, Vector128<ushort> b, Vector128<ushort> f, Vector128<ushort> g, Vector128<ushort> half)
		=> Vector128.ShiftRightLogical((a * g) + (b * f) + half, 8);
#endif

	/// <summary>Converts the u range of a span to 32.32 fixed point; false when it does not fit.</summary>
	private static bool ToFixed(double u, double du, int n, out long uf, out long duf)
	{
		double end = u + (du * (n - 1));
		const double Limit = 1 << 29;
		if (Math.Abs(u) >= Limit || Math.Abs(end) >= Limit || Math.Abs(du) >= Limit)
		{
			uf = duf = 0;
			return false;
		}

		uf = (long)Math.Round(u * 4294967296.0);
		duf = (long)Math.Round(du * 4294967296.0);
		return true;
	}

	/// <summary>Grows a pooled array to at least <paramref name="length"/> elements (contents not kept).</summary>
	private static void Grow<T>(ref T[] array, int length)
		where T : unmanaged
	{
		if (array.Length < length)
		{
			ReturnTo(ref array);
			array = ArrayBuffers<T>.Rent(length);
		}
	}

	private static void ReturnTo<T>(ref T[] array)
		where T : unmanaged
	{
		if (array.Length != 0)
		{
			ArrayBuffers<T>.Return(array);
			array = Array.Empty<T>();
		}
	}

	/// <summary>
	/// Builds the column tables of a span (nearest: <see cref="colA"/>; bilinear: both indices and the fraction);
	/// false when the coordinates are too large for fixed point.
	/// </summary>
	private bool EnsureColumns(int x0, double u, double du, int n, bool nearest)
	{
		if (this.spanValid && this.spanX0 == x0 && this.spanCount == n)
		{
			return true;
		}

		if (!ToFixed(nearest ? u + 0.5 : u, du, n, out long uf, out long duf))
		{
			return false;
		}

		Grow(ref this.colA, n);
		Grow(ref this.colB, n);
		Grow(ref this.colF, n);
		int w = this.texWidth;
		int min = int.MaxValue;
		int max = -1;
		bool border = false;
		for (int k = 0; k < n; k++, uf += duf)
		{
			int i0 = (int)(uf >> 32);
			uint f = nearest ? 0 : (uint)(((uf & 0xFFFFFFFFL) + (1L << 23)) >> 24);
			if (f == 256)
			{
				i0++;
				f = 0;
			}

			int a = this.WrapX(i0);
			int b = f == 0 ? a : this.WrapX(i0 + 1);
			if (a < 0)
			{
				a = w;
				border = true;
			}
			else
			{
				min = Math.Min(min, a);
				max = Math.Max(max, a);
			}

			if (b < 0)
			{
				b = w;
				border = true;
			}
			else
			{
				min = Math.Min(min, b);
				max = Math.Max(max, b);
			}

			this.colA[k] = a;
			this.colB[k] = b;
			this.colF[k] = f;
		}

		this.colMin = min;
		this.colMax = max;
		this.colBorder = border;
		this.spanX0 = x0;
		this.spanCount = n;
		this.spanValid = true;
		return true;
	}

	/// <summary>
	/// Copies texels <paramref name="width"/> × <paramref name="height"/> from (<paramref name="x0"/>,
	/// <paramref name="y0"/>) of <paramref name="source"/> as premultiplied ARGB, colour-adjusted first, into a pooled
	/// array (give it back with <see cref="ArrayBuffers{T}.Return"/>).
	/// </summary>
	private static byte[] CopyTexels(PixelBuffer source, ColorTransform? adjust, int x0, int y0, int width, int height)
	{
		byte[] texels = ArrayBuffers<byte>.Rent(checked(width * height * 4));
		Span<uint> all = MemoryMarshal.Cast<byte, uint>(texels.AsSpan());
		for (int y = 0; y < height; y++)
		{
			ConvertRow(source, adjust, y0 + y, x0, all.Slice(y * width, width));
		}

		return texels;
	}

	/// <summary>Converts a source row from <paramref name="x0"/> to premultiplied ARGB, colour-adjusted first.</summary>
	private static void ConvertRow(PixelBuffer source, ColorTransform? adjust, int y, int x0, Span<uint> row)
	{
		if (adjust == null)
		{
			PixelConverter.ToPArgb(source.Layout, source.Row(y), x0, source.PaletteSpan, row);
		}
		else
		{
			PixelConverter.ToArgb(source.Layout, source.Row(y), x0, source.PaletteSpan, row);
			adjust.Apply(row);
			PixelConverter.PremultiplyInPlace(row);
		}
	}

	/// <summary>
	/// Copies the whole source when the rows are converted on demand (<see cref="lazyRows"/>) and a path that reads
	/// <see cref="texData"/> needs it (spans whose coordinates do not fit the fixed-point row paths).
	/// </summary>
	private void EnsureTexels()
	{
		if (this.lazyRows && this.texData.Length == 0 && this.lazySource is PixelBuffer source)
		{
			if (this.parent is { } owner)
			{
				// One copy for all the workers of the draw.
				lock (owner)
				{
					owner.EnsureTexels();
				}

				this.texData = owner.texData;
				return;
			}

			this.texData = CopyTexels(source, this.lazyAdjust, this.originX, this.originY, this.texWidth, this.texHeight);
			this.texRented = true;
		}
	}

	/// <summary>
	/// Gets texel row <paramref name="j"/> of a source converted on demand: the last two rows read are kept, and a new
	/// row replaces the one not read last, so the two rows a bilinear span blends are never the same buffer.
	/// </summary>
	private ReadOnlySpan<uint> LazyRow(int j)
	{
		int w = this.texWidth;
		if (j == this.lazyKeyA)
		{
			this.lazyLastA = true;
			return this.lazyRowA.AsSpan(0, w);
		}

		if (j == this.lazyKeyB)
		{
			this.lazyLastA = false;
			return this.lazyRowB.AsSpan(0, w);
		}

		bool useA = !this.lazyLastA;
		ref uint[] buffer = ref useA ? ref this.lazyRowA : ref this.lazyRowB;
		Grow(ref buffer, w);
		Span<uint> row = buffer.AsSpan(0, w);
		ConvertRow(this.lazySource!, this.lazyAdjust, this.originY + j, this.originX, row);
		if (useA)
		{
			this.lazyKeyA = j;
		}
		else
		{
			this.lazyKeyB = j;
		}

		this.lazyLastA = useA;
		return row;
	}

	/// <summary>Gets texel row <paramref name="j"/>, or a row of the border colour for -1.</summary>
	private ReadOnlySpan<uint> TexRow(int j)
	{
		if (j >= 0)
		{
			return this.lazyRows && this.texData.Length == 0
				? this.LazyRow(j)
				: MemoryMarshal.Cast<byte, uint>(this.texData.AsSpan()).Slice(this.texOrigin + (j * this.texPitch), this.texWidth);
		}

		if (this.borderRow.Length < this.texWidth)
		{
			Grow(ref this.borderRow, this.texWidth);
			this.borderRow.AsSpan(0, this.texWidth).Fill(this.border);
		}

		return this.borderRow.AsSpan(0, this.texWidth);
	}

	/// <summary>Nearest neighbour along one row (no rotation): cached column indices, one source row.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private bool SampleNearestAxisAligned(int x0, double u, double v, double du, Span<uint> destination)
	{
		int n = destination.Length;
		if (!this.EnsureColumns(x0, u, du, n, true))
		{
			return false;
		}

		int j = this.WrapY(FloorToInt(v + 0.5));
		if (j < 0)
		{
			destination.Fill(this.border);
			return true;
		}

		ReadOnlySpan<uint> row = this.TexRow(j);
		ReadOnlySpan<int> col = this.colA.AsSpan(0, n);
		ref uint d = ref MemoryMarshal.GetReference(destination);
		if (!this.colBorder)
		{
			ref uint r = ref MemoryMarshal.GetReference(row);
			for (int k = 0; k < col.Length; k++)
			{
				Unsafe.Add(ref d, k) = Unsafe.Add(ref r, col[k]);
			}

			return true;
		}

		uint border = this.border;
		for (int k = 0; k < col.Length; k++)
		{
			int i = col[k];
			Unsafe.Add(ref d, k) = (uint)i < (uint)row.Length ? row[i] : border;
		}

		return true;
	}

	/// <summary>
	/// Bilinear along one row (no rotation): the two source rows are blended vertically over the columns the span
	/// touches (vectorized), then each pixel blends two of those columns with its cached fraction.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private bool SampleBilinearAxisAligned(int x0, double u, double v, double du, Span<uint> destination)
	{
		int n = destination.Length;
		if (!this.EnsureColumns(x0, u, du, n, false))
		{
			return false;
		}

		int j0 = FloorToInt(v);
		uint fy = ScalarMath.ToUInt32(Math.Round((v - j0) * 256));
		if (fy == 256)
		{
			j0++;
			fy = 0;
		}

		int w = this.texWidth;
		ReadOnlySpan<uint> rowA = this.TexRow(this.WrapY(j0));
		ReadOnlySpan<uint> src = rowA;
		if (fy != 0 || this.colBorder)
		{
			Grow(ref this.vrow, w + 1);
			Span<uint> vr = this.vrow.AsSpan(0, w + 1);
			vr[w] = this.border;
			if (this.colMax >= this.colMin)
			{
				int len = this.colMax - this.colMin + 1;
				if (fy == 0)
				{
					rowA.Slice(this.colMin, len).CopyTo(vr.Slice(this.colMin, len));
				}
				else
				{
					ReadOnlySpan<uint> rowB = this.TexRow(this.WrapY(j0 + 1));
					LerpRows(rowA.Slice(this.colMin, len), rowB.Slice(this.colMin, len), fy, vr.Slice(this.colMin, len));
				}
			}

			src = vr;
		}

		ref uint s = ref MemoryMarshal.GetReference(src);
		ref uint d = ref MemoryMarshal.GetReference(destination);
		int[] ca = this.colA;
		int[] cb = this.colB;
		uint[] cf = this.colF;
		for (int k = 0; k < n; k++)
		{
			uint f = cf[k];
			uint a = Unsafe.Add(ref s, ca[k]);
			Unsafe.Add(ref d, k) = f == 0 ? a : Lerp(a, Unsafe.Add(ref s, cb[k]), f);
		}

		return true;
	}

	/// <summary>Blends two rows: (a × (256 - f) + b × f + 128) &gt;&gt; 8 per channel, f in 1..255.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void LerpRows(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, uint f, Span<uint> destination)
	{
		int n = a.Length;
		int i = 0;
#if NET
		if (SimdMath.UseVector256)
		{
			ref byte pa = ref MemoryMarshal.GetReference(MemoryMarshal.AsBytes(a));
			ref byte pb = ref MemoryMarshal.GetReference(MemoryMarshal.AsBytes(b));
			ref byte pd = ref MemoryMarshal.GetReference(MemoryMarshal.AsBytes(destination));
			Vector256<ushort> wf = Vector256.Create((ushort)f);
			Vector256<ushort> wg = Vector256.Create((ushort)(256 - f));
			Vector256<ushort> half = Vector256.Create((ushort)128);
			for (; i + 8 <= n; i += 8)
			{
				(Vector256<ushort> al, Vector256<ushort> ah) = Vector256.Widen(Vector256.LoadUnsafe(ref pa, (nuint)(i * 4)));
				(Vector256<ushort> bl, Vector256<ushort> bh) = Vector256.Widen(Vector256.LoadUnsafe(ref pb, (nuint)(i * 4)));
				Vector256<ushort> lo = Vector256.ShiftRightLogical((al * wg) + (bl * wf) + half, 8);
				Vector256<ushort> hi = Vector256.ShiftRightLogical((ah * wg) + (bh * wf) + half, 8);
				Vector256.Narrow(lo, hi).StoreUnsafe(ref pd, (nuint)(i * 4));
			}
		}
		else if (SimdMath.UseVector128)
		{
			ref byte pa = ref MemoryMarshal.GetReference(MemoryMarshal.AsBytes(a));
			ref byte pb = ref MemoryMarshal.GetReference(MemoryMarshal.AsBytes(b));
			ref byte pd = ref MemoryMarshal.GetReference(MemoryMarshal.AsBytes(destination));
			Vector128<ushort> wf = Vector128.Create((ushort)f);
			Vector128<ushort> wg = Vector128.Create((ushort)(256 - f));
			Vector128<ushort> half = Vector128.Create((ushort)128);
			for (; i + 4 <= n; i += 4)
			{
				(Vector128<ushort> al, Vector128<ushort> ah) = Vector128.Widen(Vector128.LoadUnsafe(ref pa, (nuint)(i * 4)));
				(Vector128<ushort> bl, Vector128<ushort> bh) = Vector128.Widen(Vector128.LoadUnsafe(ref pb, (nuint)(i * 4)));
				Vector128<ushort> lo = Vector128.ShiftRightLogical((al * wg) + (bl * wf) + half, 8);
				Vector128<ushort> hi = Vector128.ShiftRightLogical((ah * wg) + (bh * wf) + half, 8);
				Vector128.Narrow(lo, hi).StoreUnsafe(ref pd, (nuint)(i * 4));
			}
		}
#endif

		for (; i < n; i++)
		{
			destination[i] = Lerp(a[i], b[i], f);
		}
	}

	/// <summary>Appends the taps of one axis to the lists; returns the tap count.</summary>
	[SkipLocalsInit]
	private int BuildTaps(double u, float scale, bool xAxis, List<int> indices, List<float> weights)
	{
		Span<int> index = stackalloc int[MaxTaps];
		Span<float> weight = stackalloc float[MaxTaps];
		int count = this.BuildTaps(u, scale, xAxis, index, weight);
		for (int k = 0; k < count; k++)
		{
			indices.Add(index[k]);
			weights.Add(weight[k]);
		}

		return count;
	}

	/// <summary>
	/// Builds the taps of one axis: indices (-1 = border) and normalized weights, at most <see cref="MaxTaps"/>; returns
	/// the tap count.
	/// </summary>
	private int BuildTaps(double u, float scale, bool xAxis, Span<int> indices, Span<float> weights)
	{
		bool prefilter = (this.filter == Filter.HighQualityBilinear || this.filter == Filter.HighQualityBicubic) && scale > 1;
		float s = prefilter ? scale : 1;
		float radius = (this.filter == Filter.HighQualityBilinear ? 1 : 2) * s;
		int first = FloorToInt(u - radius) + 1;
		int last = FloorToInt(u + radius);
		if (last - first > (4 * MaxPrefilterScale) + 4)
		{
			last = first + (int)(4 * MaxPrefilterScale) + 4;
		}

		int count = 0;
		float sum = 0;
		for (int i = first; i <= last; i++)
		{
			float t = (float)((i - u) / s);
			float wgt = this.filter == Filter.HighQualityBilinear ? MathF.Max(0, 1 - MathF.Abs(t)) : Cubic(t);
			if (wgt == 0)
			{
				continue;
			}

			indices[count] = xAxis ? this.WrapX(i) : this.WrapY(i);
			weights[count++] = wgt;
			sum += wgt;
		}

		if (prefilter && sum != 0)
		{
			for (int k = 0; k < count; k++)
			{
				weights[k] /= sum;
			}
		}

		return count;
	}

	/// <summary>The kernel filters of a rotated or skewed draw: the taps of every pixel, row by row.</summary>
	[SkipLocalsInit]
	private void SampleKernel(double u, double v, double du, double dv, Span<uint> destination)
	{
		ReadOnlySpan<uint> tex = MemoryMarshal.Cast<byte, uint>(this.texData.AsSpan());
		Span<int> xi = stackalloc int[MaxTaps];
		Span<float> xw = stackalloc float[MaxTaps];
		Span<int> yi = stackalloc int[MaxTaps];
		Span<float> yw = stackalloc float[MaxTaps];
		Vector4 borderV = Unpack(this.border);
		for (int k = 0; k < destination.Length; k++)
		{
#if NET
			if (SimdMath.UseVector128 && this.filter != Filter.HighQualityBilinear)
			{
				k += this.SampleCubicInside(ref u, ref v, du, dv, destination.Slice(k));
				if (k == destination.Length)
				{
					break;
				}
			}
#endif

			int columns = this.BuildTaps(u, this.scaleX, true, xi, xw);
			int rows = this.BuildTaps(v, this.scaleY, false, yi, yw);
			Vector4 acc = Vector4.Zero;
			for (int r = 0; r < rows; r++)
			{
				int j = yi[r];
				Vector4 racc = Vector4.Zero;
				for (int c = 0; c < columns; c++)
				{
					int i = xi[c];
					racc += (i < 0 || j < 0 ? borderV : Unpack(tex[this.texOrigin + (j * this.texPitch) + i])) * xw[c];
				}

				acc += racc * yw[r];
			}

			destination[k] = Pack(acc);
			u += du;
			v += dv;
		}
	}

#if NET
	/// <summary>
	/// The bicubic pixels from the first one on whose taps are 4 × 4 texels inside the texture, up to the first other
	/// pixel: returns their number, with (<paramref name="u"/>, <paramref name="v"/>) moved past them. The same
	/// operations in the same order as the general form, on the four rows of taps at once.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private unsafe int SampleCubicInside(ref double u, ref double v, double du, double dv, Span<uint> destination)
	{
		bool prefilter = this.filter == Filter.HighQualityBicubic;
		bool normalizeX = prefilter && this.scaleX > 1;
		bool normalizeY = prefilter && this.scaleY > 1;
		float sx = normalizeX ? this.scaleX : 1;
		float sy = normalizeY ? this.scaleY : 1;
		double radiusX = 2 * sx;
		double radiusY = 2 * sy;
		double maxU = this.texWidth - 2;
		double maxV = this.texHeight - 2;
		int pitch = this.texPitch;
		bool avx2 = SimdMath.UseAvx2;
		double x = u;
		double y = v;
		int k = 0;
		fixed (byte* data = this.texData)
		{
			uint* tex = (uint*)data + this.texOrigin;
			for (; k < destination.Length; k++, x += du, y += dv)
			{
				if (!(x >= 1 && x < maxU && y >= 1 && y < maxV))
				{
					break;
				}

				// The first of four taps: a filter widened by a reduction may have more.
				int i = (int)x - 1;
				int j = (int)y - 1;
				if ((normalizeX || normalizeY) && !(x - radiusX < i && x - radiusX >= i - 1 && x + radiusX >= i + 3 && x + radiusX < i + 4
					&& y - radiusY < j && y - radiusY >= j - 1 && y + radiusY >= j + 3 && y + radiusY < j + 4))
				{
					break;
				}

				Vector128<float> xw;
				Vector128<float> yw;
				if (avx2)
				{
					Vector256<double> taps = Vector256.Create(0.0, 1, 2, 3);
					Vector256<double> tx = Vector256.Create((double)i) + taps - Vector256.Create(x);
					Vector256<double> ty = Vector256.Create((double)j) + taps - Vector256.Create(y);
					if (normalizeX)
					{
						tx /= Vector256.Create((double)sx);
					}

					if (normalizeY)
					{
						ty /= Vector256.Create((double)sy);
					}

					Vector256<float> weights = Cubic(Vector256.Create(Avx.ConvertToVector128Single(tx), Avx.ConvertToVector128Single(ty)));
					xw = weights.GetLower();
					yw = weights.GetUpper();
				}
				else
				{
					xw = Cubic(Distances(i, x, sx));
					yw = Cubic(Distances(j, y, sy));
				}

				if (normalizeX)
				{
					xw = Normalize(xw);
				}

				if (normalizeY)
				{
					yw = Normalize(yw);
				}

				// The 4 × 4 texels turned so that a vector holds a column.
				uint* row = tex + ((nint)j * pitch) + i;
				Vector128<uint> r0 = Vector128.Load(row);
				Vector128<uint> r1 = Vector128.Load(row + pitch);
				Vector128<uint> r2 = Vector128.Load(row + (2 * (nint)pitch));
				Vector128<uint> r3 = Vector128.Load(row + (3 * (nint)pitch));
				Vector128<float> c0 = r0.AsSingle();
				Vector128<float> c1 = r1.AsSingle();
				Vector128<float> c2 = r2.AsSingle();
				Vector128<float> c3 = r3.AsSingle();
				SimdMath.Transpose(ref c0, ref c1, ref c2, ref c3);

				// The sum of each row, then the sum of the rows.
				Vector128<float> s0, s1, s2, s3;
				if (avx2)
				{
					Vector256<float> w = Vector256.Create(xw, xw);
					Vector256<float> w0 = Avx.Permute(w, 0b00_00_00_00);
					Vector256<float> w1 = Avx.Permute(w, 0b01_01_01_01);
					Vector256<float> w2 = Avx.Permute(w, 0b10_10_10_10);
					Vector256<float> w3 = Avx.Permute(w, 0b11_11_11_11);
					Vector256<float> top = (Channels256(c0) * w0) + (Channels256(c1) * w1) + (Channels256(c2) * w2) + (Channels256(c3) * w3);
					c0 = Vector128.Shuffle(c0, Vector128.Create(2, 3, 2, 3));
					c1 = Vector128.Shuffle(c1, Vector128.Create(2, 3, 2, 3));
					c2 = Vector128.Shuffle(c2, Vector128.Create(2, 3, 2, 3));
					c3 = Vector128.Shuffle(c3, Vector128.Create(2, 3, 2, 3));
					Vector256<float> bottom = (Channels256(c0) * w0) + (Channels256(c1) * w1) + (Channels256(c2) * w2) + (Channels256(c3) * w3);
					s0 = top.GetLower();
					s1 = top.GetUpper();
					s2 = bottom.GetLower();
					s3 = bottom.GetUpper();
				}
				else
				{
					s0 = RowSum(r0, xw);
					s1 = RowSum(r1, xw);
					s2 = RowSum(r2, xw);
					s3 = RowSum(r3, xw);
				}

				Vector128<float> sum = (s0 * Splat(yw, 0)) + (s1 * Splat(yw, 1)) + (s2 * Splat(yw, 2)) + (s3 * Splat(yw, 3));
				destination[k] = PackVector(sum);
			}
		}

		u = x;
		v = y;
		return k;

		// The first two pixels of a vector, a float per channel.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static Vector256<float> Channels256(Vector128<float> pixels) => Avx.ConvertToVector256Single(Avx2.ConvertToVector256Int32(pixels.AsByte()));

		// Four times element i (a constant).
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static Vector128<float> Splat(Vector128<float> v, int i) => i switch
		{
			0 => Vector128.Shuffle(v, Vector128.Create(0, 0, 0, 0)),
			1 => Vector128.Shuffle(v, Vector128.Create(1, 1, 1, 1)),
			2 => Vector128.Shuffle(v, Vector128.Create(2, 2, 2, 2)),
			_ => Vector128.Shuffle(v, Vector128.Create(3, 3, 3, 3)),
		};

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static Vector128<float> RowSum(Vector128<uint> pixels, Vector128<float> weights)
		{
			(Vector128<ushort> low, Vector128<ushort> high) = Vector128.Widen(pixels.AsByte());
			(Vector128<uint> p0, Vector128<uint> p1) = Vector128.Widen(low);
			(Vector128<uint> p2, Vector128<uint> p3) = Vector128.Widen(high);
			return (SimdMath.ToSingle(p0) * Splat(weights, 0)) + (SimdMath.ToSingle(p1) * Splat(weights, 1))
				+ (SimdMath.ToSingle(p2) * Splat(weights, 2)) + (SimdMath.ToSingle(p3) * Splat(weights, 3));
		}

		// The distances of four texels from the sample point, in filter units.
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static Vector128<float> Distances(int first, double position, float scale)
		{
			Vector128<double> start = Vector128.Create((double)first);
			Vector128<double> a = start + Vector128.Create(0.0, 1) - Vector128.Create(position);
			Vector128<double> b = start + Vector128.Create(2.0, 3) - Vector128.Create(position);
			if (scale != 1)
			{
				a /= Vector128.Create((double)scale);
				b /= Vector128.Create((double)scale);
			}

			return Vector128.Narrow(a, b);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static Vector128<float> Normalize(Vector128<float> weights)
		{
			float sum = weights.ToScalar() + weights.GetElement(1) + weights.GetElement(2) + weights.GetElement(3);
			return weights / Vector128.Create(sum);
		}
	}

	/// <summary><see cref="Pack"/> without branches or element moves (vector operations beyond the basic ones).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static uint PackVector(Vector128<float> acc)
	{
		// Rounded half away from zero from the truncation, as in RoundChannel: the alpha first, which limits the colours.
		// None of the values is NaN.
		Vector128<float> c = Sse.IsSupported ? Sse.Max(acc, Vector128<float>.Zero) : Vector128.Max(acc, Vector128<float>.Zero);
		Vector128<float> a = Min(Vector128.Shuffle(c, Vector128.Create(3, 3, 3, 3)), Vector128.Create(255f));
		Vector128<int> alpha = Round(a);
		Vector128<byte> rounded = Round(Min(c, Vector128.ConvertToSingle(alpha))).AsByte();
		if (SimdMath.HasShuffle)
		{
			return SimdMath.Shuffle(rounded, Vector128.Create((byte)0, 4, 8, 12, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)).AsUInt32().ToScalar();
		}

		Vector128<ushort> narrow = Vector128.Narrow(rounded.AsUInt32(), rounded.AsUInt32());
		return Vector128.Narrow(narrow, narrow).AsUInt32().ToScalar();

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static Vector128<float> Min(Vector128<float> a, Vector128<float> b) => Sse.IsSupported ? Sse.Min(a, b) : Vector128.Min(a, b);

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static Vector128<int> Round(Vector128<float> value)
		{
			Vector128<int> whole = SimdMath.ToUInt32Truncate(value).AsInt32();

			// The comparison is -1 where it holds.
			return whole - Vector128.GreaterThanOrEqual(value - Vector128.ConvertToSingle(whole), Vector128.Create(0.5f)).AsInt32();
		}
	}

	/// <summary><see cref="Cubic(float)"/> of four values.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector128<float> Cubic(Vector128<float> t)
	{
		t = Vector128.Abs(t);
		Vector128<float> near = (((Vector128.Create(1.5f) * t) - Vector128.Create(2.5f)) * t * t) + Vector128<float>.One;
		Vector128<float> far = (((((Vector128.Create(-0.5f) * t) + Vector128.Create(2.5f)) * t) - Vector128.Create(4f)) * t) + Vector128.Create(2f);
		return Vector128.ConditionalSelect(Vector128.LessThan(t, Vector128<float>.One), near, far & Vector128.LessThan(t, Vector128.Create(2f)));
	}

	/// <summary><see cref="Cubic(float)"/> of eight values.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector256<float> Cubic(Vector256<float> t)
	{
		t = Vector256.Abs(t);
		Vector256<float> near = (((Vector256.Create(1.5f) * t) - Vector256.Create(2.5f)) * t * t) + Vector256<float>.One;
		Vector256<float> far = (((((Vector256.Create(-0.5f) * t) + Vector256.Create(2.5f)) * t) - Vector256.Create(4f)) * t) + Vector256.Create(2f);
		return Vector256.ConditionalSelect(Vector256.LessThan(t, Vector256<float>.One), near, far & Vector256.LessThan(t, Vector256.Create(2f)));
	}
#endif

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector4 Unpack(uint c)
	{
#if NET
		if (SimdMath.UseVector128Basic)
		{
			// The four bytes widened and converted at once: the same values as one conversion per channel.
			Vector128<uint> channels = Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalar(c).AsByte()));
			return Vector128.ConvertToSingle(channels.AsInt32()).AsVector4();
		}
#endif

		return new Vector4((int)(c & 0xFF), (int)((c >> 8) & 0xFF), (int)((c >> 16) & 0xFF), (int)(c >> 24));
	}

	/// <summary>Rounds and clamps an accumulated premultiplied colour (alpha 0..255, colours 0..alpha).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static uint Pack(Vector4 acc)
	{
		float a = RoundChannel(MathCompat.Clamp(acc.W, 0, 255));
#if NET
		if (SimdMath.UseVector128Basic)
		{
			// The colours at once (basic vector operations; 3.5 to 4 times the speed of the scalar code on CoreCLR and
			// Mono): clamped to 0..a, then rounded half away from zero from their truncation as in RoundChannel.
			Vector128<float> c = Vector128.Min(Vector128.Max(acc.AsVector128(), Vector128<float>.Zero), Vector128.Create(a));
			Vector128<float> whole = Vector128.ConvertToSingle(Vector128.ConvertToInt32(c));
			Vector128<int> rounded = Vector128.ConvertToInt32(whole + (Vector128.GreaterThanOrEqual(c - whole, Vector128.Create(0.5f)) & Vector128.Create(1f)));
			return ((uint)(int)a << 24) | ((uint)rounded.GetElement(2) << 16) | ((uint)rounded.GetElement(1) << 8) | (uint)rounded.GetElement(0);
		}
#endif

		float b = RoundChannel(MathCompat.Clamp(acc.X, 0, a));
		float g = RoundChannel(MathCompat.Clamp(acc.Y, 0, a));
		float r = RoundChannel(MathCompat.Clamp(acc.Z, 0, a));
		return (ScalarMath.ToUInt32(a) << 24) | (ScalarMath.ToUInt32(r) << 16) | (ScalarMath.ToUInt32(g) << 8) | ScalarMath.ToUInt32(b);
	}

	/// <summary>
	/// <c>MathF.Round(value, MidpointRounding.AwayFromZero)</c> for a clamped channel. On Mono, where the rounding with a
	/// mode is a call into the runtime, a non-negative value is rounded from its truncation (the same value; a zero
	/// may lose its sign, which <see cref="Pack"/> ignores).
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static float RoundChannel(float value)
	{
		if (SimdMath.IsMono && value >= 0 && value < 8388608f)
		{
			float whole = (int)value;
			return value - whole >= 0.5f ? whole + 1 : whole;
		}

		return MathF.Round(value, MidpointRounding.AwayFromZero);
	}
}
