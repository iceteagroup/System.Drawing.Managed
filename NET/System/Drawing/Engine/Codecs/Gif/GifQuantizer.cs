// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Codecs.Gif;

/// <summary>Turns pixel buffers into <see cref="GifIndexedImage"/>s.</summary>
internal static class GifQuantizer
{
	/// <summary>Converts a pixel buffer to indices and a palette as the GIF encoder needs.</summary>
	/// <remarks>
	/// <para>Indexed buffers (1, 4, 8 bpp) keep their indices and palette, written as a 256-entry table (GDI+ goldens: a
	/// 1bpp bitmap saved as GIF loads with a 256-entry palette). The first palette entry with alpha 0 that a pixel uses
	/// becomes the transparent index, so a transparent GIF loaded and saved again stays transparent; unused transparent
	/// entries (entries 16-39 of the GDI+ halftone palette) are not (GDI+ goldens: an 8bpp halftone bitmap saved as GIF
	/// loads without <c>ImageFlags.HasAlpha</c>).</para>
	/// <para>True-colour buffers (24bpp RGB, 32bpp RGB/ARGB/PARGB) are quantized per <paramref name="options"/>. The
	/// default (GDI+) path maps them onto the GDI+ colour cube palette (<see cref="GifColorCubePalette"/>) and drops
	/// their alpha (GDI+ golden <c>codecs/gif-encode-argb-transparent</c>: transparent pixels load as their colour), and
	/// marks the entry 252 as the transparent index (the same golden; 32bpp ARGB, 32bpp RGB and 24bpp RGB bitmaps saved
	/// as GIF load with <c>ImageFlags.HasAlpha</c>). GDI+ parity: unverified (the mapping of colours to entries, see
	/// <see cref="GifColorCubePalette"/>).</para>
	/// </remarks>
	/// <exception cref="NotSupportedException">The layout is not supported (convert it to 32bpp ARGB first).</exception>
	public static GifIndexedImage ToIndexed(PixelBuffer pixels, GifEncoderOptions options)
	{
		Arguments.ThrowIfNull(pixels);
		Arguments.ThrowIfNull(options);
		return PixelLayoutInfo.IsIndexed(pixels.Layout) ? FromIndexed(pixels) : FromTrueColor(pixels, options);
	}

	private static GifIndexedImage FromIndexed(PixelBuffer pixels)
	{
		int bits = PixelLayoutInfo.BitsPerPixel(pixels.Layout);
		if (bits != 1 && bits != 4 && bits != 8)
		{
			throw new NotSupportedException("Unsupported indexed pixel layout for GIF.");
		}

		int width = pixels.Width;
		int height = pixels.Height;
		byte[] indices = new byte[checked(width * height)];
		for (int y = 0; y < height; y++)
		{
			ReadOnlySpan<byte> row = pixels.Row(y);
			Span<byte> target = indices.AsSpan(y * width, width);
			switch (bits)
			{
				case 8:
					row.CopyTo(target);
					break;
				case 4:
					for (int x = 0; x < width; x++)
					{
						target[x] = (byte)((x & 1) == 0 ? row[x >> 1] >> 4 : row[x >> 1] & 0x0F);
					}

					break;
				default:
					for (int x = 0; x < width; x++)
					{
						target[x] = (byte)((row[x >> 3] >> (7 - (x & 7))) & 1);
					}

					break;
			}
		}

		// GDI+ goldens: an 8bpp image keeps the size of its palette (codecs/gif-encode-indexed4 and
		// gif-encode-indexed-transparent: a GIF with a 4-entry palette saved again loads with 4 entries; the table is
		// written with the next power of two entries), a 1bpp image is written with 256 entries
		// (codecs/roundtrip-gif-indexed1). GDI+ parity: unverified for 4bpp (written with 256 entries, like 1bpp).
		uint[] source = pixels.Palette is { Length: > 0 } p ? p : GifHalftonePalette.CreatePalette();
		int maxIndex = 0;
		foreach (byte index in indices)
		{
			maxIndex = Math.Max(maxIndex, index);
		}

		int size = bits == 8 ? MathCompat.Clamp(Math.Max(source.Length, maxIndex + 1), 2, 256) : 256;
		uint[] palette = new uint[size];
		source.AsSpan(0, Math.Min(source.Length, size)).CopyTo(palette);
		for (int i = source.Length; i < size; i++)
		{
			palette[i] = 0xFF000000;
		}

		// The first transparent entry that a pixel uses.
		Span<bool> used = stackalloc bool[256];
		foreach (byte index in indices)
		{
			used[index] = true;
		}

		int transparent = -1;
		for (int i = 0; i < source.Length && i < size; i++)
		{
			if ((palette[i] >> 24) == 0 && used[i])
			{
				transparent = i;
				break;
			}
		}

		return new GifIndexedImage(width, height, indices, palette, transparent);
	}

	private static GifIndexedImage FromTrueColor(PixelBuffer pixels, GifEncoderOptions options)
	{
		PixelLayout layout = pixels.Layout;
		if (layout != PixelLayout.Format24bppRgb && layout != PixelLayout.Format32bppRgb
			&& layout != PixelLayout.Format32bppArgb && layout != PixelLayout.Format32bppPArgb)
		{
			throw new NotSupportedException("Unsupported pixel layout for GIF encoding; convert to 32bpp ARGB first.");
		}

		int width = pixels.Width;
		int height = pixels.Height;

		// Normalize to unpremultiplied BGRA rows (one row at a time keeps memory small).
		byte[] indices = new byte[checked(width * height)];
		return options.Quantizer == GifQuantizerKind.Octree
			? QuantizeOctree(pixels, options, indices)
			: QuantizeHalftone(pixels, indices);
	}

	/// <summary>Reads row <paramref name="y"/> as unpremultiplied B, G, R, A bytes.</summary>
	internal static void ReadBgra(PixelBuffer pixels, int y, Span<byte> bgra)
	{
		ReadOnlySpan<byte> row = pixels.Row(y);
		int width = pixels.Width;
		switch (pixels.Layout)
		{
			case PixelLayout.Format24bppRgb:
				for (int x = 0, s = 0, d = 0; x < width; x++, s += 3, d += 4)
				{
					bgra[d] = row[s];
					bgra[d + 1] = row[s + 1];
					bgra[d + 2] = row[s + 2];
					bgra[d + 3] = 255;
				}

				break;
			case PixelLayout.Format32bppRgb:
				row.CopyTo(bgra);
				for (int d = 3; d < width * 4; d += 4)
				{
					bgra[d] = 255;
				}

				break;
			case PixelLayout.Format32bppPArgb:
				for (int d = 0; d < width * 4; d += 4)
				{
					int a = row[d + 3];
					bgra[d + 3] = (byte)a;
					if (a == 0)
					{
						bgra[d] = bgra[d + 1] = bgra[d + 2] = 0;
					}
					else if (a == 255)
					{
						bgra[d] = row[d];
						bgra[d + 1] = row[d + 1];
						bgra[d + 2] = row[d + 2];
					}
					else
					{
						bgra[d] = (byte)Math.Min(255, ((row[d] * 255) + (a / 2)) / a);
						bgra[d + 1] = (byte)Math.Min(255, ((row[d + 1] * 255) + (a / 2)) / a);
						bgra[d + 2] = (byte)Math.Min(255, ((row[d + 2] * 255) + (a / 2)) / a);
					}
				}

				break;
			default:
				row.CopyTo(bgra);
				break;
		}
	}

	private static GifIndexedImage QuantizeHalftone(PixelBuffer pixels, byte[] indices)
	{
		int width = pixels.Width;
		byte[] bgra = new byte[width * 4];

		// A small direct-mapped cache in front of the nearest-colour search: images repeat colours a lot.
		const int CacheSize = 4096;
		int[] cacheKeys = new int[CacheSize];
		byte[] cacheValues = new byte[CacheSize];
		cacheKeys.AsSpan().Fill(-1);
		for (int y = 0; y < pixels.Height; y++)
		{
			ReadBgra(pixels, y, bgra);
			Span<byte> target = indices.AsSpan(y * width, width);
			for (int x = 0, s = 0; x < width; x++, s += 4)
			{
				int key = (bgra[s + 2] << 16) | (bgra[s + 1] << 8) | bgra[s];
				int slot = (int)(((uint)key * 2654435761u) >> 20);
				if (cacheKeys[slot] != key)
				{
					cacheKeys[slot] = key;
					cacheValues[slot] = (byte)GifColorCubePalette.Nearest(bgra[s + 2], bgra[s + 1], bgra[s]);
				}

				target[x] = cacheValues[slot];
			}
		}

		return new GifIndexedImage(width, pixels.Height, indices, GifColorCubePalette.CreatePalette(), GifColorCubePalette.TransparentIndex);
	}

	private static GifIndexedImage QuantizeOctree(PixelBuffer pixels, GifEncoderOptions options, byte[] indices)
	{
		int width = pixels.Width;
		int height = pixels.Height;
		bool keepTransparency = options.PreserveTransparency;
		int maxColors = MathCompat.Clamp(options.MaxColors, 2, 256);
		int colorSlots = keepTransparency ? maxColors - 1 : maxColors;

		byte[] bgra = new byte[width * 4];
		var octree = new GifOctree(colorSlots);
		bool anyTransparent = false;
		int lastKey = -1;
		for (int y = 0; y < height; y++)
		{
			ReadBgra(pixels, y, bgra);
			for (int s = 0; s < bgra.Length; s += 4)
			{
				if (keepTransparency && bgra[s + 3] < 128)
				{
					anyTransparent = true;
					continue;
				}

				int key = (bgra[s + 2] << 16) | (bgra[s + 1] << 8) | bgra[s];
				if (key != lastKey)
				{
					lastKey = key;
					octree.Add(bgra[s + 2], bgra[s + 1], bgra[s], 1);
				}
				else
				{
					octree.AddToLast(1);
				}
			}
		}

		uint[] colors = octree.BuildPalette();
		int transparent = -1;
		uint[] palette = colors;
		if (anyTransparent)
		{
			transparent = colors.Length;
			palette = new uint[colors.Length + 1];
			colors.CopyTo(palette, 0);
			palette[transparent] = 0x00000000;
		}
		else if (palette.Length == 0)
		{
			palette = new uint[] { 0xFF000000 };
		}

		if (options.Dither)
		{
			DitherFloydSteinberg(pixels, octree, colors, keepTransparency, transparent, indices);
		}
		else
		{
			for (int y = 0; y < height; y++)
			{
				ReadBgra(pixels, y, bgra);
				Span<byte> target = indices.AsSpan(y * width, width);
				for (int x = 0, s = 0; x < width; x++, s += 4)
				{
					target[x] = keepTransparency && bgra[s + 3] < 128
						? (byte)transparent
						: (byte)octree.IndexOf(bgra[s + 2], bgra[s + 1], bgra[s]);
				}
			}
		}

		return new GifIndexedImage(width, height, indices, palette, transparent);
	}

	/// <summary>Floyd-Steinberg error diffusion (7/16 right, 3/16 below left, 5/16 below, 1/16 below right).</summary>
	private static void DitherFloydSteinberg(PixelBuffer pixels, GifOctree octree, uint[] colors, bool keepTransparency, int transparent, byte[] indices)
	{
		int width = pixels.Width;
		byte[] bgra = new byte[width * 4];

		// Errors in 1/16 units for the current and the next row, with one guard pixel on each side.
		int[] current = new int[(width + 2) * 3];
		int[] next = new int[(width + 2) * 3];
		for (int y = 0; y < pixels.Height; y++)
		{
			ReadBgra(pixels, y, bgra);
			Span<byte> target = indices.AsSpan(y * width, width);
			Array.Clear(next, 0, next.Length);
			for (int x = 0; x < width; x++)
			{
				int s = x * 4;
				if (keepTransparency && bgra[s + 3] < 128)
				{
					target[x] = (byte)transparent;
					continue;
				}

				int e = (x + 1) * 3;
				int r = MathCompat.Clamp(bgra[s + 2] + ((current[e] + 8) >> 4), 0, 255);
				int g = MathCompat.Clamp(bgra[s + 1] + ((current[e + 1] + 8) >> 4), 0, 255);
				int b = MathCompat.Clamp(bgra[s] + ((current[e + 2] + 8) >> 4), 0, 255);
				int index = octree.IndexOf(r, g, b);
				target[x] = (byte)index;
				uint c = colors[index];
				int er = r - (int)((c >> 16) & 0xFF);
				int eg = g - (int)((c >> 8) & 0xFF);
				int eb = b - (int)(c & 0xFF);
				current[e + 3] += er * 7;
				current[e + 4] += eg * 7;
				current[e + 5] += eb * 7;
				next[e - 3] += er * 3;
				next[e - 2] += eg * 3;
				next[e - 1] += eb * 3;
				next[e] += er * 5;
				next[e + 1] += eg * 5;
				next[e + 2] += eb * 5;
				next[e + 3] += er;
				next[e + 4] += eg;
				next[e + 5] += eb;
			}

			(current, next) = (next, current);
		}
	}
}
