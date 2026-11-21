// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Runtime.InteropServices;

namespace System.Drawing.Imaging.Metafiles.Wmf;

/// <summary>
/// A decoded bitmap: 32-bit ARGB pixels, top-down. A monochrome raster (from a monochrome Bitmap16) holds 0 and 1
/// instead, which take the text and background colours when the bitmap is used, as in GDI.
/// </summary>
internal sealed class WmfRaster
{
	/// <summary>
	/// Initializes a new instance of the <see cref="WmfRaster"/> class.
	/// </summary>
	/// <param name="width">The width in pixels.</param>
	/// <param name="height">The height in pixels.</param>
	/// <param name="pixels">The pixels, top-down.</param>
	/// <param name="isMonochrome">Whether the pixels are 0/1 colour indexes.</param>
	public WmfRaster(int width, int height, int[] pixels, bool isMonochrome = false)
	{
		this.Width = width;
		this.Height = height;
		this.Pixels = pixels;
		this.IsMonochrome = isMonochrome;
	}

	/// <summary>Gets the width in pixels.</summary>
	public int Width { get; }

	/// <summary>Gets the height in pixels.</summary>
	public int Height { get; }

	/// <summary>Gets the pixels (ARGB, or 0/1 for a monochrome raster), top-down.</summary>
	public int[] Pixels { get; }

	/// <summary>Gets a value indicating whether the pixels are 0/1 colour indexes.</summary>
	public bool IsMonochrome { get; }

	/// <summary>Creates a 32-bit ARGB bitmap of the raster.</summary>
	/// <param name="fore">The ARGB colour of the 0 pixels of a monochrome raster (the text colour).</param>
	/// <param name="back">The ARGB colour of the 1 pixels of a monochrome raster (the background colour).</param>
	/// <returns>The bitmap; the caller owns it.</returns>
	public Bitmap ToBitmap(uint fore, uint back)
	{
		int[] pixels = this.Pixels;
		if (this.IsMonochrome)
		{
			pixels = new int[this.Pixels.Length];
			for (int i = 0; i < pixels.Length; i++)
			{
				pixels[i] = (int)(this.Pixels[i] == 0 ? fore : back);
			}
		}

		return CreateBitmap(this.Width, this.Height, pixels);
	}

	/// <summary>Creates a 32-bit ARGB bitmap from pixels.</summary>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="pixels">The ARGB pixels, top-down, <paramref name="width"/> per row.</param>
	/// <returns>The bitmap; the caller owns it.</returns>
	public static Bitmap CreateBitmap(int width, int height, int[] pixels)
	{
		PixelBuffer buffer = new(width, height, PixelLayout.Format32bppArgb);
		for (int y = 0; y < height; y++)
		{
			MemoryMarshal.AsBytes(pixels.AsSpan(y * width, width)).CopyTo(buffer.Row(y));
		}

		return new Bitmap(buffer);
	}

	/// <summary>Reads the 32-bit ARGB pixels of a rectangle of a bitmap.</summary>
	/// <param name="bitmap">The bitmap.</param>
	/// <param name="rect">The rectangle, inside the bitmap.</param>
	/// <returns>The pixels, top-down, <c>rect.Width</c> per row.</returns>
	public static int[] ReadPixels(Bitmap bitmap, Rectangle rect)
		=> ReadPixels(bitmap.Raster, rect);

	/// <summary>Reads the pixels of a rectangle of a pixel buffer as 32-bit ARGB, whatever its layout.</summary>
	/// <param name="buffer">The pixels.</param>
	/// <param name="rect">The rectangle, inside the buffer.</param>
	/// <returns>The pixels, top-down, <c>rect.Width</c> per row.</returns>
	public static int[] ReadPixels(PixelBuffer buffer, Rectangle rect)
	{
		int[] pixels = new int[rect.Width * rect.Height];
		for (int y = 0; y < rect.Height; y++)
		{
			Span<uint> row = MemoryMarshal.Cast<int, uint>(pixels.AsSpan(y * rect.Width, rect.Width));
			PixelConverter.ToArgb(buffer.Layout, buffer.Row(rect.Y + y), rect.X, buffer.PaletteSpan, row);
		}

		return pixels;
	}
}
