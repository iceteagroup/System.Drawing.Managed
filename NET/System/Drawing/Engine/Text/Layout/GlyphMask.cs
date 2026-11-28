// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Raster;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Intrinsics.X86;
#endif

namespace System.Drawing.Engine.Text.Layout;

/// <summary>
/// The coverage of one glyph rasterized at one sub-pixel position, in a small rectangle of pixels. Immutable once
/// built, so one mask is shared by every thread that draws the glyph.
/// </summary>
internal sealed class GlyphMask
{
	/// <summary>
	/// The coverage followed by the row tables (RowStart, RowEnd, VectorStart and VectorEnd, <see cref="Height"/> 16-bit
	/// values each, from an even offset): one array, so drawing a glyph whose mask is not in the CPU cache touches as
	/// few cache lines as possible.
	/// </summary>
	private readonly byte[] data;

	/// <summary>The length of the coverage at the start of <see cref="data"/>.</summary>
	private readonly int coverageLength;

	/// <summary>The offset of the row tables in <see cref="data"/>.</summary>
	private readonly int rowsOffset;

	/// <summary>Initializes a new instance of the <see cref="GlyphMask"/> class.</summary>
	/// <param name="coverage">The coverage, <paramref name="width"/> bytes per row.</param>
	/// <param name="width">The width in pixels.</param>
	/// <param name="height">The height in pixels.</param>
	/// <param name="left">The x offset of the mask from the glyph's anchor pixel.</param>
	/// <param name="top">The y offset of the mask from the glyph's anchor pixel.</param>
	/// <param name="outlineBounds">The bounds of the glyph's control points relative to the anchor pixel.</param>
	public GlyphMask(byte[] coverage, int width, int height, int left, int top, RectangleF outlineBounds = default)
		: this(coverage, width, height, left, top, 1, outlineBounds)
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="GlyphMask"/> class for a color glyph (a bitmap glyph of a color
	/// font): premultiplied ARGB pixels drawn as they are; the coverage is their alpha.
	/// </summary>
	/// <param name="pixels">The premultiplied ARGB pixels (0xAARRGGBB), <paramref name="width"/> per row.</param>
	/// <param name="width">The width in pixels.</param>
	/// <param name="height">The height in pixels.</param>
	/// <param name="left">The x offset of the mask from the glyph's anchor pixel.</param>
	/// <param name="top">The y offset of the mask from the glyph's anchor pixel.</param>
	/// <param name="bounds">The bounds of the image relative to the anchor pixel.</param>
	public GlyphMask(uint[] pixels, int width, int height, int left, int top, RectangleF bounds)
		: this(AlphaOf(pixels), width, height, left, top, 1, bounds)
	{
		this.Pixels = pixels;
	}

	/// <summary>Initializes a new instance of the <see cref="GlyphMask"/> class with one or three values per pixel.</summary>
	/// <param name="coverage">The coverage, <paramref name="width"/> × <paramref name="channels"/> bytes per row.</param>
	/// <param name="width">The width in pixels.</param>
	/// <param name="height">The height in pixels.</param>
	/// <param name="left">The x offset of the mask from the glyph's anchor pixel.</param>
	/// <param name="top">The y offset of the mask from the glyph's anchor pixel.</param>
	/// <param name="channels">1 (grayscale) or 3 (subpixel: red, green and blue subpixels of each pixel).</param>
	/// <param name="outlineBounds">The bounds of the glyph's control points relative to the anchor pixel.</param>
	public GlyphMask(byte[] coverage, int width, int height, int left, int top, int channels, RectangleF outlineBounds = default)
	{
		this.OutlineBounds = outlineBounds;
		this.Channels = channels;
		this.Width = width;
		this.Height = height;
		this.Left = left;
		this.Top = top;
		if (channels == 3)
		{
			// The subpixel values, and their mean as the grayscale coverage (destinations ClearType cannot blend into).
			this.SubpixelCoverage = coverage;
			coverage = new byte[width * height];
			for (int i = 0; i < coverage.Length; i++)
			{
				coverage[i] = (byte)((this.SubpixelCoverage[3 * i] + this.SubpixelCoverage[(3 * i) + 1] + this.SubpixelCoverage[(3 * i) + 2] + 1) / 3);
			}
		}

		this.coverageLength = coverage.Length;
		this.rowsOffset = (coverage.Length + 1) & ~1;
		this.data = new byte[this.rowsOffset + (height * 8)];
		coverage.CopyTo(this.data, 0);

		// The non-zero extent of every row, so blending skips the empty pixels.
		Span<short> rows = MemoryMarshal.Cast<byte, short>(this.data.AsSpan(this.rowsOffset, height * 8));
		Span<short> rowStart = rows.Slice(0, height);
		Span<short> rowEnd = rows.Slice(height, height);
		Span<short> vectorStart = rows.Slice(height * 2, height);
		Span<short> vectorEnd = rows.Slice(height * 3, height);
		for (int y = 0; y < height; y++)
		{
			int s, e;
			if (this.SubpixelCoverage is { } subpixels)
			{
				ReadOnlySpan<byte> sub = subpixels.AsSpan(y * width * 3, width * 3);
				int first = sub.IndexOfAnyExcept((byte)0);
				s = first < 0 ? -1 : first / 3;
				e = first < 0 ? 0 : (sub.LastIndexOfAnyExcept((byte)0) / 3) + 1;
			}
			else
			{
				ReadOnlySpan<byte> row = coverage.AsSpan(y * width, width);
				s = row.IndexOfAnyExcept((byte)0);
				e = s < 0 ? 0 : row.LastIndexOfAnyExcept((byte)0) + 1;
			}

			rowStart[y] = (short)Math.Max(s, 0);
			rowEnd[y] = (short)e;
			(vectorStart[y], vectorEnd[y]) = s < 0 ? ((short)0, (short)0) : PixelMath.WidenToVectors(s, e, width);
		}
	}

	/// <summary>Initializes a new instance of the <see cref="GlyphMask"/> class sharing the pixels of another (see <see cref="CloneForCache"/>).</summary>
	private GlyphMask(GlyphMask other)
	{
		this.data = other.data;
		this.coverageLength = other.coverageLength;
		this.rowsOffset = other.rowsOffset;
		this.Channels = other.Channels;
		this.SubpixelCoverage = other.SubpixelCoverage;
		this.Pixels = other.Pixels;
		this.Width = other.Width;
		this.Height = other.Height;
		this.Left = other.Left;
		this.Top = other.Top;
		this.OutlineBounds = other.OutlineBounds;
	}

	/// <summary>Gets the mask of a glyph without an outline (a space).</summary>
	public static GlyphMask Empty { get; } = new GlyphMask(Array.Empty<byte>(), 0, 0, 0, 0);

	/// <summary>Gets the coverage bytes, row after row (for a subpixel mask, the mean of the three subpixels).</summary>
	public ReadOnlySpan<byte> Coverage => new(this.data, 0, this.coverageLength);

	/// <summary>Gets the number of coverage values per pixel of the mask as built: 1, or 3 for a subpixel mask.</summary>
	public int Channels { get; }

	/// <summary>
	/// Gets the subpixel coverage of a subpixel mask (<see cref="Channels"/> 3): the red, green and blue subpixels of
	/// every pixel, row after row (<see cref="Width"/> × 3 bytes per row); null for a grayscale mask.
	/// </summary>
	public byte[]? SubpixelCoverage { get; }

	/// <summary>
	/// Gets the premultiplied ARGB pixels of a color glyph (<see cref="Width"/> per row), drawn as they are instead of
	/// with the brush; null for a coverage mask.
	/// </summary>
	public uint[]? Pixels { get; }

	/// <summary>Gets the width in pixels.</summary>
	public int Width { get; }

	/// <summary>Gets the height in pixels.</summary>
	public int Height { get; }

	/// <summary>Gets the x offset of the mask from the glyph's anchor pixel.</summary>
	public int Left { get; }

	/// <summary>Gets the y offset of the mask from the glyph's anchor pixel.</summary>
	public int Top { get; }

	/// <summary>Gets the bounds of the glyph's control points relative to the anchor pixel (for clipping tests).</summary>
	public RectangleF OutlineBounds { get; }

	/// <summary>Gets the first non-zero column of every row.</summary>
	public ReadOnlySpan<short> RowStart => this.Rows(0);

	/// <summary>Gets the end (exclusive) of the non-zero columns of every row (0 for an empty row).</summary>
	public ReadOnlySpan<short> RowEnd => this.Rows(1);

	/// <summary>Gets the rows' non-zero columns widened to whole vectors of four pixels (<see cref="PixelMath.WidenToVectors"/>), first columns.</summary>
	public ReadOnlySpan<short> VectorStart => this.Rows(2);

	/// <summary>Gets the ends of <see cref="VectorStart"/> (0 for an empty row).</summary>
	public ReadOnlySpan<short> VectorEnd => this.Rows(3);

	/// <summary>Gets an estimate of the memory the mask holds (the object, its coverage and its row tables).</summary>
	public int EstimatedSize => 72 + this.data.Length + (this.SubpixelCoverage?.Length ?? 0) + ((this.Pixels?.Length ?? 0) * 4);

	// The cache's bookkeeping (GlyphMaskCache): a cached mask is its own cache entry, so a lookup reads the strike's
	// slot and the mask, and nothing else. A mask belongs to one cache at a time (CloneForCache otherwise).
	// Written under the cache's shard lock, except CacheReferenced and CacheStamp (plain writes, races are harmless).

	/// <summary>Gets or sets the mask's key in its strike (<see cref="GlyphStrikeKey.GlyphKey"/>); -1 for a removed slot.</summary>
	internal int CacheKey { get; set; } = -1;

	/// <summary>Gets or sets the strike that holds the mask (null when not cached).</summary>
	internal GlyphMaskCache.Strike? CacheStrike { get; set; }

	/// <summary>Gets or sets the next mask in the cache's clock ring.</summary>
	internal GlyphMask? CacheNext { get; set; }

	/// <summary>Gets or sets the previous mask in the cache's clock ring.</summary>
	internal GlyphMask? CachePrevious { get; set; }

	/// <summary>Gets or sets a value indicating whether the mask was used since the clock hand last passed.</summary>
	internal bool CacheReferenced { get; set; }

	/// <summary>Gets or sets the mask's last use (IdleTrimmer.CoarseNow).</summary>
	internal long CacheStamp { get; set; }

	/// <summary>Returns a mask with the same pixels and no cache bookkeeping (to cache a mask that is already cached or shared).</summary>
	internal GlyphMask CloneForCache() => new(this);

	/// <summary>
	/// Asks the CPU to start loading the mask's coverage and row tables (a hint, no effect on results): text looks every
	/// glyph's mask up before it blends any, so the loads of many masks overlap instead of stalling the blend one by one.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public unsafe void Prefetch()
	{
#if NET
		// x86 only: .NET has no prefetch for ARM64 AdvSimd (only for SVE, which Apple's processors lack), and there the
		// method is empty.
		if (Sse.IsSupported && this.data.Length > 0)
		{
			// A hint only: if the array moved meanwhile, the CPU loads another line and nothing else happens.
			// The row tables at the end (read first by the blend), then the coverage.
			byte* p = (byte*)Unsafe.AsPointer(ref MemoryMarshal.GetArrayDataReference(this.data));
			for (int offset = this.rowsOffset & ~63; offset < this.data.Length; offset += 64)
			{
				Sse.Prefetch0(p + offset);
			}

			int length = Math.Min(this.rowsOffset, 512);
			for (int offset = 0; offset < length; offset += 64)
			{
				Sse.Prefetch0(p + offset);
			}
		}
#endif
	}

	private ReadOnlySpan<short> Rows(int table)
		=> MemoryMarshal.Cast<byte, short>(new ReadOnlySpan<byte>(this.data, this.rowsOffset + (table * this.Height * 2), this.Height * 2));

	private static byte[] AlphaOf(uint[] pixels)
	{
		Arguments.ThrowIfNull(pixels);
		byte[] alpha = new byte[pixels.Length];
		for (int i = 0; i < pixels.Length; i++)
		{
			alpha[i] = (byte)(pixels[i] >> 24);
		}

		return alpha;
	}
}
