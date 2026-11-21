// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Pixels;

/// <summary>
/// The memory layout of a pixel buffer. The values are identical to the GDI+ <c>PixelFormat</c> values, so the public
/// <c>System.Drawing.Imaging.PixelFormat</c> converts with a cast.
/// </summary>
internal enum PixelLayout
{
	Undefined = 0,
	Format1bppIndexed = 0x00030101,
	Format4bppIndexed = 0x00030402,
	Format8bppIndexed = 0x00030803,
	Format16bppGrayScale = 0x00101004,
	Format16bppRgb555 = 0x00021005,
	Format16bppRgb565 = 0x00021006,
	Format16bppArgb1555 = 0x00061007,
	Format24bppRgb = 0x00021808,
	Format32bppRgb = 0x00022009,
	Format32bppArgb = 0x0026200A,
	Format32bppPArgb = 0x000E200B,
	Format48bppRgb = 0x0010300C,
	Format64bppArgb = 0x0034400D,
	Format64bppPArgb = 0x001C400E,
}

/// <summary>Helpers for <see cref="PixelLayout"/>.</summary>
internal static class PixelLayoutInfo
{
	/// <summary>Gets the number of bits per pixel (bits 8-15 of the GDI+ value).</summary>
	public static int BitsPerPixel(PixelLayout layout) => ((int)layout >> 8) & 0xFF;

	/// <summary>Gets whether the layout uses a palette.</summary>
	public static bool IsIndexed(PixelLayout layout) => ((int)layout & 0x00010000) != 0;

	/// <summary>Gets whether the layout has an alpha channel.</summary>
	public static bool HasAlpha(PixelLayout layout) => ((int)layout & 0x00040000) != 0;

	/// <summary>Gets whether the layout stores premultiplied alpha.</summary>
	public static bool IsPremultiplied(PixelLayout layout) => ((int)layout & 0x00080000) != 0;

	/// <summary>Gets the GDI+ stride for a row: whole bytes, rounded up to a multiple of 4.</summary>
	public static int Stride(PixelLayout layout, int width) => checked((((width * BitsPerPixel(layout)) + 31) / 32) * 4);
}
