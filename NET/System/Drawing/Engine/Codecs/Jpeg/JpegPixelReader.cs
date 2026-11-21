// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Codecs.Jpeg;

/// <summary>Reads rows of any <see cref="PixelLayout"/> as 8-bit RGB or grey for the encoder.</summary>
/// <remarks>
/// Kept inside the JPEG folder for this round; the coordinator may replace it with stream P's conversions.
/// Alpha is ignored (straight colour channels are written; premultiplied layouts are unpremultiplied first).
/// GDI+ parity: unverified (GDI+ is known to write black for transparent black pixels; check a 0x00FFFFFF pixel, and
/// the 48/64bpp gamma handling).
/// </remarks>
internal static class JpegPixelReader
{
	private static readonly byte[] LinearToSrgb = CreateLinearToSrgb();

	/// <summary>Gets whether the image is grey by construction: 16bpp greyscale, or indexed with an all-grey palette.</summary>
	public static bool IsGrey(PixelBuffer pixels)
	{
		if (pixels.Layout == PixelLayout.Format16bppGrayScale)
		{
			return true;
		}

		if (!PixelLayoutInfo.IsIndexed(pixels.Layout) || pixels.Palette is not { Length: > 0 } palette)
		{
			return false;
		}

		foreach (uint argb in palette)
		{
			byte r = (byte)(argb >> 16);
			byte g = (byte)(argb >> 8);
			byte b = (byte)argb;
			if (r != g || g != b)
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>Reads row <paramref name="y"/> as R, G, B bytes (3 × width).</summary>
	public static void ReadRgb(PixelBuffer pixels, int y, Span<byte> rgb)
	{
		ReadOnlySpan<byte> row = pixels.Row(y);
		int width = pixels.Width;
		switch (pixels.Layout)
		{
			case PixelLayout.Format24bppRgb:
				for (int x = 0; x < width; x++)
				{
					rgb[x * 3] = row[(x * 3) + 2];
					rgb[(x * 3) + 1] = row[(x * 3) + 1];
					rgb[(x * 3) + 2] = row[x * 3];
				}

				return;
			case PixelLayout.Format32bppRgb:
			case PixelLayout.Format32bppArgb:
				for (int x = 0; x < width; x++)
				{
					rgb[x * 3] = row[(x * 4) + 2];
					rgb[(x * 3) + 1] = row[(x * 4) + 1];
					rgb[(x * 3) + 2] = row[x * 4];
				}

				return;
			case PixelLayout.Format32bppPArgb:
				for (int x = 0; x < width; x++)
				{
					int a = row[(x * 4) + 3];
					rgb[x * 3] = Unpremultiply(row[(x * 4) + 2], a);
					rgb[(x * 3) + 1] = Unpremultiply(row[(x * 4) + 1], a);
					rgb[(x * 3) + 2] = Unpremultiply(row[x * 4], a);
				}

				return;
		}

		for (int x = 0; x < width; x++)
		{
			uint argb = ReadArgb(pixels, row, x);
			rgb[x * 3] = (byte)(argb >> 16);
			rgb[(x * 3) + 1] = (byte)(argb >> 8);
			rgb[(x * 3) + 2] = (byte)argb;
		}
	}

	/// <summary>Reads row <paramref name="y"/> as grey bytes (the green channel of grey palettes, else BT.601 luma).</summary>
	public static void ReadGrey(PixelBuffer pixels, int y, Span<byte> grey)
	{
		ReadOnlySpan<byte> row = pixels.Row(y);
		for (int x = 0; x < pixels.Width; x++)
		{
			if (pixels.Layout == PixelLayout.Format16bppGrayScale)
			{
				grey[x] = (byte)(BinaryPrimitives.ReadUInt16LittleEndian(row[(x * 2)..]) >> 8);
				continue;
			}

			uint argb = ReadArgb(pixels, row, x);
			int r = (byte)(argb >> 16);
			int g = (byte)(argb >> 8);
			int b = (byte)argb;
			grey[x] = r == g && g == b ? (byte)g : (byte)(((r * 19595) + (g * 38470) + (b * 7471) + 32768) >> 16);
		}
	}

	private static byte Unpremultiply(int value, int alpha) =>
		alpha == 0 ? (byte)0 : alpha == 255 ? (byte)value : (byte)Math.Min(255, ((value * 255) + (alpha / 2)) / alpha);

	private static uint ReadArgb(PixelBuffer pixels, ReadOnlySpan<byte> row, int x)
	{
		switch (pixels.Layout)
		{
			case PixelLayout.Format1bppIndexed:
				return Palette(pixels, (row[x >> 3] >> (7 - (x & 7))) & 1);
			case PixelLayout.Format4bppIndexed:
				return Palette(pixels, (x & 1) == 0 ? row[x >> 1] >> 4 : row[x >> 1] & 15);
			case PixelLayout.Format8bppIndexed:
				return Palette(pixels, row[x]);
			case PixelLayout.Format16bppGrayScale:
			{
				uint g = (uint)(BinaryPrimitives.ReadUInt16LittleEndian(row[(x * 2)..]) >> 8);
				return 0xFF000000u | (g * 0x010101u);
			}

			case PixelLayout.Format16bppRgb555:
			case PixelLayout.Format16bppArgb1555:
			{
				int v = BinaryPrimitives.ReadUInt16LittleEndian(row[(x * 2)..]);
				return Pack(Expand5(v >> 10), Expand5(v >> 5), Expand5(v));
			}

			case PixelLayout.Format16bppRgb565:
			{
				int v = BinaryPrimitives.ReadUInt16LittleEndian(row[(x * 2)..]);
				int g6 = (v >> 5) & 63;
				return Pack(Expand5(v >> 11), (g6 << 2) | (g6 >> 4), Expand5(v));
			}

			case PixelLayout.Format24bppRgb:
				return Pack(row[(x * 3) + 2], row[(x * 3) + 1], row[x * 3]);
			case PixelLayout.Format32bppRgb:
			case PixelLayout.Format32bppArgb:
				return Pack(row[(x * 4) + 2], row[(x * 4) + 1], row[x * 4]);
			case PixelLayout.Format32bppPArgb:
			{
				int a = row[(x * 4) + 3];
				return Pack(Unpremultiply(row[(x * 4) + 2], a), Unpremultiply(row[(x * 4) + 1], a), Unpremultiply(row[x * 4], a));
			}

			case PixelLayout.Format48bppRgb:
				return Pack(Wide(row, (x * 6) + 4, 0), Wide(row, (x * 6) + 2, 0), Wide(row, x * 6, 0));
			case PixelLayout.Format64bppArgb:
				return Pack(Wide(row, (x * 8) + 4, 0), Wide(row, (x * 8) + 2, 0), Wide(row, x * 8, 0));
			case PixelLayout.Format64bppPArgb:
			{
				int a = BinaryPrimitives.ReadUInt16LittleEndian(row[((x * 8) + 6)..]);
				return Pack(Wide(row, (x * 8) + 4, a), Wide(row, (x * 8) + 2, a), Wide(row, x * 8, a));
			}

			default:
				throw new NotSupportedException("Pixel layout not supported by the JPEG encoder.");
		}
	}

	private static uint Palette(PixelBuffer pixels, int index)
	{
		uint[]? palette = pixels.Palette;
		return palette is not null && index < palette.Length ? palette[index] : 0xFF000000u;
	}

	private static int Expand5(int v)
	{
		v &= 31;
		return (v << 3) | (v >> 2);
	}

	private static uint Pack(int r, int g, int b) => 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b;

	/// <summary>Reads a linear 0..8192 channel of a 48/64bpp layout as 8-bit sRGB (unpremultiplied when alpha &gt; 0).</summary>
	private static int Wide(ReadOnlySpan<byte> row, int offset, int alpha)
	{
		int v = BinaryPrimitives.ReadUInt16LittleEndian(row[offset..]);
		if (alpha > 0 && alpha < 8192)
		{
			v = (int)Math.Min(8192L, ((long)v * 8192) / alpha);
		}

		return LinearToSrgb[Math.Min(v, 8192) >> 3];
	}

	private static byte[] CreateLinearToSrgb()
	{
		byte[] table = new byte[1025];
		for (int i = 0; i <= 1024; i++)
		{
			double l = i / 1024.0;
			double s = l <= 0.0031308 ? 12.92 * l : (1.055 * Math.Pow(l, 1 / 2.4)) - 0.055;
			table[i] = (byte)MathCompat.Clamp((int)Math.Round(s * 255), 0, 255);
		}

		return table;
	}
}
