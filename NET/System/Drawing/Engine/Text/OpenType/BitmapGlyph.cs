// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The bitmap of one glyph in one strike, decoded: 8-bit coverage (monochrome and grayscale <c>EBDT</c> bitmaps) or
/// premultiplied ARGB pixels (color <c>CBDT</c> and <c>sbix</c> images), with its metrics in strike pixels (y up from
/// the baseline, like the font's metrics).
/// </summary>
internal sealed class BitmapGlyph
{
	/// <summary>Initializes a new instance of the <see cref="BitmapGlyph"/> class.</summary>
	/// <param name="strike">The strike.</param>
	/// <param name="width">The width of the image in pixels.</param>
	/// <param name="height">The height of the image in pixels.</param>
	/// <param name="coverage">The 8-bit coverage (row-major, <paramref name="width"/> per row), or null for a color image.</param>
	/// <param name="pixels">The premultiplied ARGB pixels (0xAARRGGBB, row-major), or null for a coverage bitmap.</param>
	internal BitmapGlyph(BitmapStrike strike, int width, int height, byte[]? coverage, uint[]? pixels)
	{
		this.Strike = strike;
		this.Width = width;
		this.Height = height;
		this.Coverage = coverage;
		this.Pixels = pixels;
		this.PixelsPerEmX = strike.PixelsPerEmX;
		this.PixelsPerEmY = strike.PixelsPerEmY;
	}

	/// <summary>
	/// Gets the horizontal size the image was drawn at, in pixels per em: the strike's, or the exact (fractional) size a
	/// painted glyph was drawn at.
	/// </summary>
	public float PixelsPerEmX { get; init; }

	/// <summary>Gets the vertical size the image was drawn at, in pixels per em.</summary>
	public float PixelsPerEmY { get; init; }

	/// <summary>Gets the strike the bitmap comes from.</summary>
	public BitmapStrike Strike { get; }

	/// <summary>Gets the width of the image in pixels.</summary>
	public int Width { get; }

	/// <summary>Gets the height of the image in pixels.</summary>
	public int Height { get; }

	/// <summary>
	/// Gets the coverage of a monochrome or grayscale bitmap: one byte per pixel (0 transparent, 255 ink), row-major
	/// from the top row; null for a color image.
	/// </summary>
	public byte[]? Coverage { get; }

	/// <summary>
	/// Gets the pixels of a color image: premultiplied ARGB (0xAARRGGBB), row-major from the top row; null for a
	/// coverage bitmap.
	/// </summary>
	public uint[]? Pixels { get; }

	/// <summary>Gets a value indicating whether the bitmap is a color image.</summary>
	public bool IsColor => this.Pixels is not null;

	/// <summary>Gets the horizontal distance from the glyph origin to the left edge of the image, in pixels.</summary>
	public int BearingX { get; init; }

	/// <summary>Gets the vertical distance from the baseline up to the top edge of the image, in pixels.</summary>
	public int BearingY { get; init; }

	/// <summary>Gets the horizontal advance in pixels (for <c>sbix</c>, the <c>hmtx</c> advance scaled to the strike).</summary>
	public int Advance { get; init; }

	/// <summary>Gets the horizontal distance from the vertical origin to the left edge of the image, in pixels.</summary>
	public int VerticalBearingX { get; init; }

	/// <summary>Gets the vertical distance from the vertical origin down to the top edge of the image, in pixels.</summary>
	public int VerticalBearingY { get; init; }

	/// <summary>Gets the vertical advance in pixels.</summary>
	public int VerticalAdvance { get; init; }

	/// <summary>Gets the approximate bytes the bitmap holds (for caches).</summary>
	public int EstimatedSize => 64 + (this.Coverage?.Length ?? 0) + ((this.Pixels?.Length ?? 0) * 4);
}
