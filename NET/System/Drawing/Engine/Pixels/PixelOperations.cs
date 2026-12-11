// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Pixels;

/// <summary>The GDI+ <c>RotateFlipType</c> values (same numeric values; the 16 names map onto 8 values).</summary>
internal enum RotateFlipKind
{
	/// <summary>No rotation, no flip (also Rotate180FlipXY).</summary>
	RotateNoneFlipNone = 0,

	/// <summary>90° clockwise (also Rotate270FlipXY).</summary>
	Rotate90FlipNone = 1,

	/// <summary>180° (also RotateNoneFlipXY).</summary>
	Rotate180FlipNone = 2,

	/// <summary>270° clockwise (also Rotate90FlipXY).</summary>
	Rotate270FlipNone = 3,

	/// <summary>Horizontal flip (also Rotate180FlipY).</summary>
	RotateNoneFlipX = 4,

	/// <summary>90° clockwise then horizontal flip (also Rotate270FlipY).</summary>
	Rotate90FlipX = 5,

	/// <summary>180° then horizontal flip, i.e. a vertical flip (also RotateNoneFlipY).</summary>
	Rotate180FlipX = 6,

	/// <summary>270° clockwise then horizontal flip (also Rotate90FlipY).</summary>
	Rotate270FlipX = 7,
}

/// <summary>Image operations on a <see cref="PixelBuffer"/> with GDI+ semantics.</summary>
internal static class PixelOperations
{
	/// <summary>Gets the straight ARGB colour of a pixel (Bitmap.GetPixel).</summary>
	/// <exception cref="ArgumentOutOfRangeException">The coordinates are outside the buffer (parameter x or y).</exception>
	public static uint GetPixel(PixelBuffer buffer, int x, int y)
	{
		Arguments.ThrowIfNull(buffer);
		CheckPoint(buffer, x, y);

		// The common layouts directly (the values PixelConverter.ToArgb gives one pixel).
		switch (buffer.Layout)
		{
			case PixelLayout.Format32bppArgb:
				return MemoryMarshal.Read<uint>(buffer.Row(y).Slice(x * 4));
			case PixelLayout.Format32bppPArgb:
				return ColorMath.Unpremultiply(MemoryMarshal.Read<uint>(buffer.Row(y).Slice(x * 4)));
			case PixelLayout.Format32bppRgb:
				return 0xFF000000u | MemoryMarshal.Read<uint>(buffer.Row(y).Slice(x * 4));
			case PixelLayout.Format24bppRgb:
			{
				ReadOnlySpan<byte> p = buffer.Row(y).Slice(x * 3, 3);
				return 0xFF000000u | ((uint)p[2] << 16) | ((uint)p[1] << 8) | p[0];
			}
		}

		Span<uint> c = stackalloc uint[1];
		PixelConverter.ToArgb(buffer.Layout, buffer.Row(y), x, buffer.PaletteSpan, c);
		return c[0];
	}

	/// <summary>Sets a pixel from a straight ARGB colour (Bitmap.SetPixel).</summary>
	/// <exception cref="InvalidOperationException">The layout is indexed (as GDI+/System.Drawing).</exception>
	/// <exception cref="ArgumentOutOfRangeException">The coordinates are outside the buffer.</exception>
	public static void SetPixel(PixelBuffer buffer, int x, int y, uint argb)
	{
		Arguments.ThrowIfNull(buffer);
		if (PixelLayoutInfo.IsIndexed(buffer.Layout))
		{
			throw new InvalidOperationException("SetPixel is not supported for images with indexed pixel formats.");
		}

		CheckPoint(buffer, x, y);

		// The common layouts directly (the values PixelConverter.FromArgb writes for one pixel).
		switch (buffer.Layout)
		{
			case PixelLayout.Format32bppArgb:
			case PixelLayout.Format32bppRgb:
				MemoryMarshal.Write(buffer.Row(y).Slice(x * 4), ref argb);
				return;
			case PixelLayout.Format32bppPArgb:
				argb = ColorMath.Premultiply(argb);
				MemoryMarshal.Write(buffer.Row(y).Slice(x * 4), ref argb);
				return;
			case PixelLayout.Format24bppRgb:
			{
				Span<byte> p = buffer.Row(y).Slice(x * 3, 3);
				p[2] = (byte)(argb >> 16);
				p[1] = (byte)(argb >> 8);
				p[0] = (byte)argb;
				return;
			}
		}

		ReadOnlySpan<uint> c = stackalloc uint[1] { argb };
		PixelConverter.FromArgb(c, buffer.Layout, buffer.Row(y), x, null);
	}

	/// <summary>
	/// Returns the buffer rotated and/or flipped (Image.RotateFlip): rotation clockwise by 0/90/180/270°, then an
	/// optional horizontal flip. Works on every layout, including 1bpp and 4bpp; the palette is copied.
	/// </summary>
	public static PixelBuffer RotateFlip(PixelBuffer source, RotateFlipKind kind)
	{
		Arguments.ThrowIfNull(source);
		if ((uint)kind > 7)
		{
			throw new ArgumentOutOfRangeException(nameof(kind));
		}

		int r = (int)kind & 3;
		bool flip = (int)kind >= 4;
		int w = source.Width;
		int h = source.Height;
		bool swap = (r & 1) != 0;
		int dw = swap ? h : w;
		int dh = swap ? w : h;
		PixelBuffer dest = new PixelBuffer(dw, dh, source.Layout)
		{
			Palette = (uint[]?)source.Palette?.Clone(),
			PaletteFlags = source.PaletteFlags,
			DpiX = swap ? source.DpiY : source.DpiX,
			DpiY = swap ? source.DpiX : source.DpiY,
		};

		// Source coordinates as sx = ax*dx + bx*dy + cx, sy = ay*dx + by*dy + cy.
		int ax, bx, cx, ay, by, cy;
		switch (r)
		{
			case 0: ax = 1; bx = 0; cx = 0; ay = 0; by = 1; cy = 0; break;
			case 1: ax = 0; bx = 1; cx = 0; ay = -1; by = 0; cy = h - 1; break;
			case 2: ax = -1; bx = 0; cx = w - 1; ay = 0; by = -1; cy = h - 1; break;
			default: ax = 0; bx = -1; cx = w - 1; ay = 1; by = 0; cy = 0; break;
		}

		if (flip)
		{
			// dx → dw - 1 - dx.
			cx += ax * (dw - 1);
			cy += ay * (dw - 1);
			ax = -ax;
			ay = -ay;
		}

		int bpp = PixelLayoutInfo.BitsPerPixel(source.Layout);
		if (ay != 0 && bpp >= 8)
		{
			TransposeTiles(source, dest, bx, cx, ay, cy, bpp / 8);
			return dest;
		}

		for (int dy = 0; dy < dh; dy++)
		{
			Span<byte> drow = dest.Row(dy);
			int sx0 = (bx * dy) + cx;
			int sy0 = (by * dy) + cy;
			if (ay == 0)
			{
				// The destination row reads one source row.
				ReadOnlySpan<byte> srow = source.Row(sy0);
				if (ax == 1)
				{
					PixelConverter.CopyPixels(source.Layout, srow, sx0, drow, 0, dw);
				}
				else
				{
					CopyReversed(source.Layout, bpp, srow, sx0, drow, dw);
				}

				continue;
			}

			// The destination row reads one source column.
			switch (bpp)
			{
				case 32:
				{
					Span<uint> d = MemoryMarshal.Cast<byte, uint>(drow);
					for (int dx = 0, sy = sy0; dx < dw; dx++, sy += ay)
					{
						d[dx] = MemoryMarshal.Read<uint>(source.Row(sy).Slice(sx0 * 4));
					}

					break;
				}

				case 1:
				case 4:
					for (int dx = 0, sy = sy0; dx < dw; dx++, sy += ay)
					{
						PixelConverter.WriteIndex(source.Layout, drow, dx, PixelConverter.ReadIndex(source.Layout, source.Row(sy), sx0));
					}

					break;

				default:
				{
					int b = bpp / 8;
					for (int dx = 0, sy = sy0; dx < dw; dx++, sy += ay)
					{
						source.Row(sy).Slice(sx0 * b, b).CopyTo(drow.Slice(dx * b, b));
					}

					break;
				}
			}
		}

		return dest;
	}

	/// <summary>
	/// The quarter turns of <see cref="RotateFlip"/> for whole-byte pixels: destination pixel (dx, dy) is source pixel
	/// (<paramref name="bx"/> · dy + <paramref name="cx"/>, <paramref name="ay"/> · dx + <paramref name="cy"/>), so a
	/// destination row reads a source column. The pixels move tile by tile through a small buffer, which is read
	/// along the source rows and written along the destination rows: walking whole columns of a large image touches
	/// a new cache line (and page) for every pixel.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void TransposeTiles(PixelBuffer source, PixelBuffer dest, int bx, int cx, int ay, int cy, int bytes)
	{
		const int Tile = 64;
		int dw = dest.Width, dh = dest.Height;
		Span<byte> tile = stackalloc byte[Tile * Tile * 8];
		if (bytes > 8)
		{
			tile = new byte[Tile * Tile * bytes];
		}

		for (int dy0 = 0; dy0 < dh; dy0 += Tile)
		{
			int th = Math.Min(Tile, dh - dy0);

			// The source columns of the tile's rows, in increasing order (first: the column of row dy0 or of the last row).
			int sxFirst = bx > 0 ? (bx * dy0) + cx : (bx * (dy0 + th - 1)) + cx;
			for (int dx0 = 0; dx0 < dw; dx0 += Tile)
			{
				int tw = Math.Min(Tile, dw - dx0);

				// tile[i, j] = destination pixel (dx0 + i, dy0 + j): row i of the tile is a piece of one source row.
				for (int i = 0; i < tw; i++)
				{
					ReadOnlySpan<byte> srow = source.Row((ay * (dx0 + i)) + cy).Slice(sxFirst * bytes, th * bytes);
					Span<byte> trow = tile.Slice(i * Tile * bytes, th * bytes);
					if (bx > 0)
					{
						srow.CopyTo(trow);
					}
					else if (bytes == 4)
					{
						ReadOnlySpan<uint> s32 = MemoryMarshal.Cast<byte, uint>(srow);
						Span<uint> t32 = MemoryMarshal.Cast<byte, uint>(trow);
						for (int j = 0; j < t32.Length; j++)
						{
							t32[j] = s32[s32.Length - 1 - j];
						}
					}
					else
					{
						for (int j = 0; j < th; j++)
						{
							srow.Slice((th - 1 - j) * bytes, bytes).CopyTo(trow.Slice(j * bytes));
						}
					}
				}

				for (int j = 0; j < th; j++)
				{
					Span<byte> drow = dest.Row(dy0 + j).Slice(dx0 * bytes, tw * bytes);
					if (bytes == 4)
					{
						Span<uint> d32 = MemoryMarshal.Cast<byte, uint>(drow);
						ref uint t = ref MemoryMarshal.GetReference(MemoryMarshal.Cast<byte, uint>(tile.Slice(j * 4)));
						for (int i = 0; i < d32.Length; i++)
						{
							d32[i] = Unsafe.Add(ref t, i * Tile);
						}
					}
					else if (bytes == 3)
					{
						ref byte t = ref tile[j * 3];
						for (int i = 0, o = 0; i < tw; i++, o += 3)
						{
							ref byte p = ref Unsafe.Add(ref t, i * Tile * 3);
							drow[o + 2] = Unsafe.Add(ref p, 2);
							drow[o + 1] = Unsafe.Add(ref p, 1);
							drow[o] = p;
						}
					}
					else
					{
						for (int i = 0; i < tw; i++)
						{
							tile.Slice(((i * Tile) + j) * bytes, bytes).CopyTo(drow.Slice(i * bytes));
						}
					}
				}
			}
		}
	}

	/// <summary>
	/// Returns a 32bpp ARGB copy in which every pixel whose red, green and blue equal those of
	/// <paramref name="argb"/> is fully transparent (Bitmap.MakeTransparent).
	/// </summary>
	/// <remarks>
	/// GDI+ parity: unverified (System.Drawing's MakeTransparent compares like a colour key: RGB only, alpha ignored, and
	/// sets matching pixels to 0x00000000; the result is always 32bpp ARGB).
	/// </remarks>
	public static PixelBuffer MakeTransparent(PixelBuffer source, uint argb)
	{
		Arguments.ThrowIfNull(source);
		PixelBuffer dest = new PixelBuffer(source.Width, source.Height, PixelLayout.Format32bppArgb) { DpiX = source.DpiX, DpiY = source.DpiY };
		uint key = argb & 0x00FFFFFF;
		for (int y = 0; y < source.Height; y++)
		{
			Span<uint> d = MemoryMarshal.Cast<byte, uint>(dest.Row(y));
			PixelConverter.ToArgb(source.Layout, source.Row(y), 0, source.PaletteSpan, d);
			for (int x = 0; x < d.Length; x++)
			{
				if ((d[x] & 0x00FFFFFF) == key)
				{
					d[x] = 0;
				}
			}
		}

		return dest;
	}

	/// <summary>
	/// The colour Bitmap.MakeTransparent() without arguments makes transparent: the bottom-left pixel.
	/// </summary>
	/// <remarks>GDI+ parity: unverified (pixel used by the parameterless MakeTransparent).</remarks>
	public static uint DefaultTransparentColor(PixelBuffer source) => GetPixel(source, 0, source.Height - 1);

	/// <summary>
	/// Copies <paramref name="rect"/> of <paramref name="source"/> into a new buffer of <paramref name="layout"/>
	/// (Bitmap.Clone(Rectangle, PixelFormat)); <see cref="PixelLayout.Undefined"/> keeps the source layout.
	/// </summary>
	/// <remarks>
	/// An empty or out-of-bounds rectangle throws <see cref="ArgumentException"/>; GDI+ reports OutOfMemory for it, which
	/// System.Drawing surfaces as <see cref="OutOfMemoryException"/>, so the coordinator maps it.
	/// Indexed destinations of the same layout keep the indices and palette; other conversions to an indexed layout map
	/// each colour to the nearest entry of the destination's default palette.
	/// GDI+ parity: unverified (palette chosen when cloning to a different indexed layout).
	/// </remarks>
	public static PixelBuffer Clone(PixelBuffer source, Rectangle rect, PixelLayout layout)
	{
		Arguments.ThrowIfNull(source);
		if (layout == PixelLayout.Undefined)
		{
			layout = source.Layout;
		}

		if (PixelLayoutInfo.BitsPerPixel(layout) == 0 || !Enum.IsDefined(typeof(PixelLayout), layout))
		{
			throw new ArgumentException("Parameter is not valid.", nameof(layout));
		}

		if (rect.Width <= 0 || rect.Height <= 0 || rect.X < 0 || rect.Y < 0 ||
			(long)rect.X + rect.Width > source.Width || (long)rect.Y + rect.Height > source.Height)
		{
			throw new ArgumentException("Parameter is not valid.", nameof(rect));
		}

		PixelBuffer dest = new PixelBuffer(rect.Width, rect.Height, layout) { DpiX = source.DpiX, DpiY = source.DpiY };
		PaletteMapper? mapper = null;
		if (layout == source.Layout && source.Palette != null)
		{
			dest.Palette = (uint[])source.Palette.Clone();
			dest.PaletteFlags = source.PaletteFlags;
		}
		else if (dest.Palette != null)
		{
			mapper = new PaletteMapper(dest.Palette);
		}

		for (int y = 0; y < rect.Height; y++)
		{
			PixelConverter.ConvertRow(source.Layout, source.Row(rect.Y + y), rect.X, source.PaletteSpan, layout, dest.Row(y), 0, mapper, rect.Width);
		}

		return dest;
	}

	/// <summary>Converts the whole buffer to <paramref name="layout"/> (a full-size <see cref="Clone"/>).</summary>
	public static PixelBuffer ConvertTo(PixelBuffer source, PixelLayout layout) =>
		Clone(source, new Rectangle(0, 0, source.Width, source.Height), layout);

	/// <summary>Fills every pixel with a straight ARGB colour (indexed layouts: the nearest palette entry).</summary>
	public static void Clear(PixelBuffer buffer, uint argb)
	{
		Arguments.ThrowIfNull(buffer);
		int bpp = PixelLayoutInfo.BitsPerPixel(buffer.Layout);
		Span<byte> first = buffer.Row(0);
		if (bpp < 8)
		{
			int index = new PaletteMapper(buffer.PaletteSpan).Map(argb);
			byte pattern = bpp == 1 ? (byte)(index != 0 ? 0xFF : 0) : (byte)((index & 0xF) * 0x11);
			first.Fill(pattern);
		}
		else
		{
			ReadOnlySpan<uint> c = stackalloc uint[1] { argb };
			PaletteMapper? mapper = buffer.Palette != null ? new PaletteMapper(buffer.PaletteSpan) : null;
			PixelConverter.FromArgb(c, buffer.Layout, first, 0, mapper);
			int b = bpp / 8;
			for (int filled = b; filled < first.Length; filled *= 2)
			{
				first.Slice(0, Math.Min(filled, first.Length - filled)).CopyTo(first.Slice(filled));
			}
		}

		for (int y = 1; y < buffer.Height; y++)
		{
			first.CopyTo(buffer.Row(y));
		}
	}

	private static void CheckPoint(PixelBuffer buffer, int x, int y)
	{
		if ((uint)x >= (uint)buffer.Width)
		{
			throw new ArgumentOutOfRangeException(nameof(x));
		}

		if ((uint)y >= (uint)buffer.Height)
		{
			throw new ArgumentOutOfRangeException(nameof(y));
		}
	}

	private static void CopyReversed(PixelLayout layout, int bpp, ReadOnlySpan<byte> srow, int sxStart, Span<byte> drow, int count)
	{
		// Destination pixel dx reads source pixel sxStart - dx.
		switch (bpp)
		{
			case 32:
			{
				ReadOnlySpan<uint> s = MemoryMarshal.Cast<byte, uint>(srow);
				Span<uint> d = MemoryMarshal.Cast<byte, uint>(drow);
				s.Slice(sxStart - count + 1, count).CopyTo(d.Slice(0, count));
				d.Slice(0, count).Reverse();
				break;
			}

			case 1:
			case 4:
				for (int dx = 0; dx < count; dx++)
				{
					PixelConverter.WriteIndex(layout, drow, dx, PixelConverter.ReadIndex(layout, srow, sxStart - dx));
				}

				break;

			default:
			{
				int b = bpp / 8;
				for (int dx = 0; dx < count; dx++)
				{
					srow.Slice((sxStart - dx) * b, b).CopyTo(drow.Slice(dx * b, b));
				}

				break;
			}
		}
	}
}
