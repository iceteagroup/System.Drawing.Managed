// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Raster;

namespace System.Drawing.Engine.Text.Layout;

/// <summary>
/// The coverage of one glyph rasterized at one sub-pixel position, in a small rectangle of pixels. Immutable once
/// built, so one mask is shared by every thread that draws the glyph.
/// </summary>
internal sealed class GlyphMask
{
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

		this.Coverage = coverage;

		// The non-zero extent of every row, so blending skips the empty pixels.
		this.RowStart = new short[height];
		this.RowEnd = new short[height];
		this.VectorStart = new short[height];
		this.VectorEnd = new short[height];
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

			this.RowStart[y] = (short)Math.Max(s, 0);
			this.RowEnd[y] = (short)e;
			(this.VectorStart[y], this.VectorEnd[y]) = s < 0 ? ((short)0, (short)0) : PixelMath.WidenToVectors(s, e, width);
		}
	}

	/// <summary>Gets the mask of a glyph without an outline (a space).</summary>
	public static GlyphMask Empty { get; } = new GlyphMask(Array.Empty<byte>(), 0, 0, 0, 0);

	/// <summary>Gets the coverage bytes, row after row (for a subpixel mask, the mean of the three subpixels).</summary>
	public byte[] Coverage { get; }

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
	public short[] RowStart { get; }

	/// <summary>Gets the end (exclusive) of the non-zero columns of every row (0 for an empty row).</summary>
	public short[] RowEnd { get; }

	/// <summary>Gets the rows' non-zero columns widened to whole vectors of four pixels (<see cref="PixelMath.WidenToVectors"/>), first columns.</summary>
	public short[] VectorStart { get; }

	/// <summary>Gets the ends of <see cref="VectorStart"/> (0 for an empty row).</summary>
	public short[] VectorEnd { get; }

	/// <summary>Gets an estimate of the memory the mask holds.</summary>
	public int EstimatedSize => 128 + this.Coverage.Length + (this.SubpixelCoverage?.Length ?? 0) + ((this.Pixels?.Length ?? 0) * 4) + (this.Height * 8);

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
