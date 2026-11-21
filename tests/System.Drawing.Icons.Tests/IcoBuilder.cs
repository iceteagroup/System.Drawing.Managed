// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Imaging;

namespace System.Drawing.Icons.Tests;

/// <summary>
/// Writes ICO files by hand from the "Icons" documentation (ICONDIR, ICONDIRENTRY, BITMAPINFOHEADER with doubled
/// height, palette, XOR image rows bottom-up and DWORD aligned, 1 bpp AND mask), independently of SDM's encoder.
/// </summary>
public static class IcoBuilder
{
	/// <summary>The colours of the indexed test images.</summary>
	public static readonly Color[] Palette =
	{
		Color.FromArgb(0, 0, 0), Color.FromArgb(255, 255, 255), Color.FromArgb(255, 0, 0), Color.FromArgb(0, 128, 0),
		Color.FromArgb(0, 0, 255), Color.FromArgb(255, 255, 0), Color.FromArgb(0, 255, 255), Color.FromArgb(255, 0, 255),
	};

	/// <summary>An image of an icon file.</summary>
	/// <param name="Size">The width and height.</param>
	/// <param name="Bits">1, 4, 8, 24 or 32 for a DIB; 0 for PNG.</param>
	/// <param name="Pixel">The colour of a pixel (alpha used by 32 bpp and PNG).</param>
	/// <param name="Transparent">Whether the AND mask marks a pixel transparent.</param>
	public sealed record Image(int Size, int Bits, Func<int, int, Color> Pixel, Func<int, int, bool>? Transparent = null);

	/// <summary>Builds an ICO file.</summary>
	/// <param name="images">The images in directory order.</param>
	/// <returns>The file.</returns>
	public static byte[] Build(params Image[] images)
	{
		List<byte[]> blobs = images.Select(i => i.Bits == 0 ? Png(i) : Dib(i)).ToList();
		using MemoryStream o = new();
		byte[] header = new byte[6];
		header[2] = 1;
		BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(4), (ushort)images.Length);
		o.Write(header);
		int offset = 6 + (16 * images.Length);
		for (int i = 0; i < images.Length; i++)
		{
			byte[] e = new byte[16];
			int bits = images[i].Bits == 0 ? 32 : images[i].Bits;
			e[0] = (byte)(images[i].Size >= 256 ? 0 : images[i].Size);
			e[1] = e[0];
			e[2] = (byte)(bits < 8 ? 1 << bits : 0);
			BinaryPrimitives.WriteUInt16LittleEndian(e.AsSpan(4), 1);
			BinaryPrimitives.WriteUInt16LittleEndian(e.AsSpan(6), (ushort)bits);
			BinaryPrimitives.WriteUInt32LittleEndian(e.AsSpan(8), (uint)blobs[i].Length);
			BinaryPrimitives.WriteUInt32LittleEndian(e.AsSpan(12), (uint)offset);
			o.Write(e);
			offset += blobs[i].Length;
		}

		foreach (byte[] blob in blobs)
		{
			o.Write(blob);
		}

		return o.ToArray();
	}

	/// <summary>A simple test pattern: palette colours in diagonal bands; alpha falls with y for 32 bpp.</summary>
	/// <param name="size">The image size.</param>
	/// <param name="bits">The bit depth (the palette size limits the colours).</param>
	/// <returns>The pixel function.</returns>
	public static Func<int, int, Color> Pattern(int size, int bits)
	{
		int colors = bits == 1 ? 2 : Palette.Length;
		return (x, y) =>
		{
			Color c = Palette[((x + y) / Math.Max(1, size / 8)) % colors];
			return bits is 32 or 0 ? Color.FromArgb(255 - (y * 200 / size), c) : c;
		};
	}

	private static byte[] Png(Image image)
	{
		using Bitmap bitmap = new(image.Size, image.Size, PixelFormat.Format32bppArgb);
		for (int y = 0; y < image.Size; y++)
		{
			for (int x = 0; x < image.Size; x++)
			{
				bitmap.SetPixel(x, y, image.Pixel(x, y));
			}
		}

		using MemoryStream stream = new();
		bitmap.Save(stream, ImageFormat.Png);
		return stream.ToArray();
	}

	private static byte[] Dib(Image image)
	{
		int n = image.Size;
		int bits = image.Bits;
		int paletteCount = bits <= 8 ? 1 << bits : 0;
		int stride = ((n * bits) + 31) / 32 * 4;
		int maskStride = (n + 31) / 32 * 4;
		byte[] dib = new byte[40 + (paletteCount * 4) + (stride * n) + (maskStride * n)];
		BinaryPrimitives.WriteInt32LittleEndian(dib, 40);
		BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(4), n);
		BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(8), n * 2);
		BinaryPrimitives.WriteInt16LittleEndian(dib.AsSpan(12), 1);
		BinaryPrimitives.WriteInt16LittleEndian(dib.AsSpan(14), (short)bits);
		for (int i = 0; i < paletteCount && i < Palette.Length; i++)
		{
			dib[40 + (i * 4)] = Palette[i].B;
			dib[41 + (i * 4)] = Palette[i].G;
			dib[42 + (i * 4)] = Palette[i].R;
		}

		int xor = 40 + (paletteCount * 4);
		int and = xor + (stride * n);
		for (int y = 0; y < n; y++)
		{
			int row = n - 1 - y;
			for (int x = 0; x < n; x++)
			{
				Color c = image.Pixel(x, y);
				int p = xor + (row * stride);
				switch (bits)
				{
					case 32:
						dib[p + (x * 4)] = c.B;
						dib[p + (x * 4) + 1] = c.G;
						dib[p + (x * 4) + 2] = c.R;
						dib[p + (x * 4) + 3] = c.A;
						break;
					case 24:
						dib[p + (x * 3)] = c.B;
						dib[p + (x * 3) + 1] = c.G;
						dib[p + (x * 3) + 2] = c.R;
						break;
					default:
						int index = Array.FindIndex(Palette, q => q.ToArgb() == Color.FromArgb(255, c).ToArgb());
						int bit = x * bits;
						dib[p + (bit >> 3)] |= (byte)(index << (8 - bits - (bit & 7)));
						break;
				}

				if (image.Transparent?.Invoke(x, y) == true)
				{
					dib[and + (row * maskStride) + (x >> 3)] |= (byte)(0x80 >> (x & 7));
				}
			}
		}

		return dib;
	}
}
