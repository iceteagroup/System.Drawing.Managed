// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Tests.Codecs;

/// <summary>Reads and writes single pixels of the layouts produced by the codecs, for assertions.</summary>
internal static class PixelTestHelper
{
	/// <summary>Gets the palette index of an indexed pixel.</summary>
	public static int Index(PixelBuffer p, int x, int y)
	{
		int bits = PixelLayoutInfo.BitsPerPixel(p.Layout);
		int bit = x * bits;
		byte b = p.Data[(y * p.Stride) + (bit >> 3)];
		return (b >> (8 - bits - (bit & 7))) & ((1 << bits) - 1);
	}

	/// <summary>Gets a pixel as 0xAARRGGBB for layouts of up to 32 bits per pixel.</summary>
	public static uint Argb(PixelBuffer p, int x, int y)
	{
		int o = y * p.Stride;
		switch (p.Layout)
		{
			case PixelLayout.Format1bppIndexed:
			case PixelLayout.Format4bppIndexed:
			case PixelLayout.Format8bppIndexed:
				return p.Palette![Index(p, x, y)];
			case PixelLayout.Format24bppRgb:
				o += x * 3;
				return 0xFF000000u | ((uint)p.Data[o + 2] << 16) | ((uint)p.Data[o + 1] << 8) | p.Data[o];
			case PixelLayout.Format32bppRgb:
				return 0xFF000000u | (BinaryPrimitives.ReadUInt32LittleEndian(p.Data.AsSpan(o + (x * 4))) & 0xFFFFFF);
			case PixelLayout.Format32bppArgb:
				return BinaryPrimitives.ReadUInt32LittleEndian(p.Data.AsSpan(o + (x * 4)));
			case PixelLayout.Format16bppRgb555:
			{
				int v = BinaryPrimitives.ReadUInt16LittleEndian(p.Data.AsSpan(o + (x * 2)));
				return 0xFF000000u | ((uint)Expand5(v >> 10) << 16) | ((uint)Expand5(v >> 5) << 8) | Expand5(v);
			}

			case PixelLayout.Format16bppRgb565:
			{
				int v = BinaryPrimitives.ReadUInt16LittleEndian(p.Data.AsSpan(o + (x * 2)));
				int g = (v >> 5) & 63;
				return 0xFF000000u | ((uint)Expand5(v >> 11) << 16) | ((uint)((g << 2) | (g >> 4)) << 8) | Expand5(v);
			}

			case PixelLayout.Format16bppArgb1555:
			{
				int v = BinaryPrimitives.ReadUInt16LittleEndian(p.Data.AsSpan(o + (x * 2)));
				uint a = (v & 0x8000) != 0 ? 0xFF000000u : 0;
				return a | ((uint)Expand5(v >> 10) << 16) | ((uint)Expand5(v >> 5) << 8) | Expand5(v);
			}

			default:
				throw new NotSupportedException(p.Layout.ToString());
		}
	}

	/// <summary>Gets a wide pixel (48/64bpp) as B, G, R, A (A = 8192 for 48bpp).</summary>
	public static (int B, int G, int R, int A) Wide(PixelBuffer p, int x, int y)
	{
		int size = PixelLayoutInfo.BitsPerPixel(p.Layout) / 8;
		Span<byte> s = p.Data.AsSpan((y * p.Stride) + (x * size));
		int a = size == 8 ? BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(6)) : 8192;
		return (BinaryPrimitives.ReadUInt16LittleEndian(s), BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(2)), BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(4)), a);
	}

	/// <summary>Fills a buffer with deterministic pseudo-random bytes (and a random palette for indexed layouts).</summary>
	public static PixelBuffer Random(int width, int height, PixelLayout layout, int seed)
	{
		PixelBuffer p = new(width, height, layout);
		Random random = new(seed);
		random.NextBytes(p.Span);
		if (p.Palette != null)
		{
			for (int i = 0; i < p.Palette.Length; i++)
			{
				p.Palette[i] = (uint)random.Next() | ((uint)random.Next(2) << 31) | ((uint)random.Next(2) << 30);
			}
		}

		if (layout is PixelLayout.Format48bppRgb or PixelLayout.Format64bppArgb or PixelLayout.Format64bppPArgb)
		{
			// wide channels are 0-8192; premultiplied colours must not exceed alpha.
			int size = PixelLayoutInfo.BitsPerPixel(layout) / 8;
			for (int y = 0; y < height; y++)
			{
				Span<byte> row = p.Row(y);
				for (int x = 0; x < width; x++)
				{
					int a = random.Next(8193);
					for (int c = 0; c < size / 2; c++)
					{
						int max = layout == PixelLayout.Format64bppPArgb && c < 3 ? a : 8192;
						int v = c == 3 ? a : random.Next(max + 1);
						BinaryPrimitives.WriteUInt16LittleEndian(row.Slice((x * size) + (c * 2)), (ushort)v);
					}
				}
			}
		}

		if (layout == PixelLayout.Format32bppPArgb)
		{
			for (int y = 0; y < height; y++)
			{
				Span<byte> row = p.Row(y);
				for (int x = 0; x < width; x++)
				{
					byte a = row[(x * 4) + 3];
					for (int c = 0; c < 3; c++)
					{
						row[(x * 4) + c] = (byte)(row[(x * 4) + c] * a / 255);
					}
				}
			}
		}

		return p;
	}

	/// <summary>Compares the pixel bytes of two buffers row by row (ignoring stride padding).</summary>
	public static bool SamePixels(PixelBuffer a, PixelBuffer b)
	{
		if (a.Width != b.Width || a.Height != b.Height || a.Layout != b.Layout)
		{
			return false;
		}

		for (int y = 0; y < a.Height; y++)
		{
			if (!a.Row(y).SequenceEqual(b.Row(y)))
			{
				// sub-byte layouts: compare only the used bits of the last byte.
				int bits = PixelLayoutInfo.BitsPerPixel(a.Layout);
				if (bits >= 8)
				{
					return false;
				}

				for (int x = 0; x < a.Width; x++)
				{
					if (Index(a, x, y) != Index(b, x, y))
					{
						return false;
					}
				}
			}
		}

		return true;
	}

	private static byte Expand5(int v)
	{
		v &= 31;
		return (byte)((v << 3) | (v >> 2));
	}
}
