// Copyright (c) Ice Tea Group LLC.

using System.Buffers;
using System.Buffers.Binary;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Codecs.Bmp;

/// <summary>
/// Encodes BMP files (BITMAPFILEHEADER + BITMAPINFOHEADER, bottom-up rows) and packed DIBs.
/// </summary>
/// <remarks>
/// Layout → BMP: 1/4/8bpp indexed → same depth with the palette (biClrUsed = palette size); 16bpp 555 and 1555 →
/// 16 bpp BI_RGB; 565 → 16 bpp BI_BITFIELDS; 24bpp and 48bpp → 24 bpp; 32bpp Rgb/Argb/PArgb and 64bpp → 32 bpp
/// BI_RGB with the (unpremultiplied) alpha in the fourth byte, which readers ignore (GDI+ parity: unverified, check
/// the header GDI+ writes for a 32bppArgb bitmap and whether it keeps the alpha bytes). Resolution → biX/YPelsPerMeter.
/// </remarks>
internal static class BmpEncoder
{
	private const int FileHeaderSize = 14;

	/// <summary>Encodes a pixel buffer as a BMP file.</summary>
	/// <param name="pixels">The pixels.</param>
	/// <param name="output">The stream to write to.</param>
	public static void Encode(PixelBuffer pixels, Stream output)
	{
		Arguments.ThrowIfNull(output);
		int size = checked(FileHeaderSize + DibSize(pixels));
		byte[] buffer = LargeArrayPool<byte>.Rent(size);
		try
		{
			WriteFile(pixels, buffer.AsSpan(0, size));
			output.Write(buffer, 0, size);
		}
		finally
		{
			LargeArrayPool<byte>.Return(buffer);
		}
	}

	/// <summary>Encodes a pixel buffer as a BMP file (one allocation: the file).</summary>
	/// <param name="pixels">The pixels.</param>
	/// <returns>The file.</returns>
	public static byte[] Encode(PixelBuffer pixels)
	{
		byte[] file = new byte[checked(FileHeaderSize + DibSize(pixels))];
		WriteFile(pixels, file);
		return file;
	}

	/// <summary>Encodes a pixel buffer as a packed DIB (BITMAPINFOHEADER, masks, colour table, bits).</summary>
	/// <param name="pixels">The pixels.</param>
	/// <returns>The packed DIB.</returns>
	public static byte[] EncodeDib(PixelBuffer pixels)
	{
		byte[] dib = new byte[DibSize(pixels)];
		WriteDib(pixels, dib);
		return dib;
	}

	/// <summary>Gets the size of the packed DIB that <see cref="WriteDib"/> writes.</summary>
	/// <param name="pixels">The pixels.</param>
	/// <returns>The size in bytes.</returns>
	public static int DibSize(PixelBuffer pixels)
	{
		Arguments.ThrowIfNull(pixels);
		(int bitCount, int compression) = Format(pixels.Layout);
		int paletteCount = bitCount <= 8 ? MathCompat.Clamp(pixels.Palette?.Length ?? 0, 1, 1 << bitCount) : 0;
		int stride = (((pixels.Width * bitCount) + 31) / 32) * 4;
		return checked(40 + (compression == 3 ? 12 : 0) + (paletteCount * 4) + (stride * pixels.Height));
	}

	/// <summary>Writes a packed DIB into <paramref name="dib"/> (<see cref="DibSize"/> bytes).</summary>
	/// <param name="pixels">The pixels.</param>
	/// <param name="dib">The destination.</param>
	public static void WriteDib(PixelBuffer pixels, Span<byte> dib)
	{
		(int bitCount, int compression) = Format(pixels.Layout);
		int paletteCount = bitCount <= 8 ? MathCompat.Clamp(pixels.Palette?.Length ?? 0, 1, 1 << bitCount) : 0;
		int stride = (((pixels.Width * bitCount) + 31) / 32) * 4;
		int imageSize = checked(stride * pixels.Height);
		int rowBytes = ((pixels.Width * bitCount) + 7) / 8;
		if (dib.Length < DibSize(pixels))
		{
			throw new ArgumentException("The destination is too short.", nameof(dib));
		}

		Span<byte> h = dib;
		h.Slice(0, 40).Clear();
		BinaryPrimitives.WriteInt32LittleEndian(h, 40);
		BinaryPrimitives.WriteInt32LittleEndian(h.Slice(4), pixels.Width);
		BinaryPrimitives.WriteInt32LittleEndian(h.Slice(8), pixels.Height);
		BinaryPrimitives.WriteUInt16LittleEndian(h.Slice(12), 1);
		BinaryPrimitives.WriteUInt16LittleEndian(h.Slice(14), (ushort)bitCount);
		BinaryPrimitives.WriteInt32LittleEndian(h.Slice(16), compression);
		BinaryPrimitives.WriteInt32LittleEndian(h.Slice(20), imageSize);
		BinaryPrimitives.WriteInt32LittleEndian(h.Slice(24), PelsPerMeter(pixels.DpiX));
		BinaryPrimitives.WriteInt32LittleEndian(h.Slice(28), PelsPerMeter(pixels.DpiY));
		BinaryPrimitives.WriteInt32LittleEndian(h.Slice(32), paletteCount);
		int offset = 40;
		if (compression == 3)
		{
			BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(40), 0xF800);
			BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(44), 0x07E0);
			BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(48), 0x001F);
			offset += 12;
		}

		for (int i = 0; i < paletteCount; i++)
		{
			uint c = pixels.Palette != null && i < pixels.Palette.Length ? pixels.Palette[i] : 0;
			BinaryPrimitives.WriteUInt32LittleEndian(h.Slice(offset), c & 0x00FFFFFFu);
			offset += 4;
		}

		for (int y = 0; y < pixels.Height; y++)
		{
			ReadOnlySpan<byte> src = pixels.Row(y);
			Span<byte> dst = h.Slice(offset + ((pixels.Height - 1 - y) * stride), stride);
			switch (pixels.Layout)
			{
				case PixelLayout.Format48bppRgb:
					for (int x = 0; x < pixels.Width; x++)
					{
						for (int c = 0; c < 3; c++)
						{
							dst[(x * 3) + c] = WideToByte(BinaryPrimitives.ReadUInt16LittleEndian(src.Slice((x * 6) + (c * 2))));
						}
					}

					break;

				case PixelLayout.Format64bppArgb:
				case PixelLayout.Format64bppPArgb:
					for (int x = 0; x < pixels.Width; x++)
					{
						int a = Math.Min((int)BinaryPrimitives.ReadUInt16LittleEndian(src.Slice((x * 8) + 6)), WideSamples.One);
						for (int c = 0; c < 3; c++)
						{
							int v = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice((x * 8) + (c * 2)));
							if (pixels.Layout == PixelLayout.Format64bppPArgb)
							{
								v = a == 0 ? 0 : Math.Min(WideSamples.One, ((v * WideSamples.One) + (a / 2)) / a);
							}

							dst[(x * 4) + c] = WideToByte((ushort)v);
						}

						dst[(x * 4) + 3] = (byte)(((a * 255) + (WideSamples.One / 2)) / WideSamples.One);
					}

					break;

				case PixelLayout.Format32bppPArgb:
					for (int x = 0; x < pixels.Width * 4; x += 4)
					{
						int a = src[x + 3];
						for (int c = 0; c < 3; c++)
						{
							dst[x + c] = a == 0 ? (byte)0 : (byte)Math.Min(255, ((src[x + c] * 255) + (a / 2)) / a);
						}

						dst[x + 3] = (byte)a;
					}

					break;

				default:
					src.CopyTo(dst);
					break;
			}

			// the destination may be a rented buffer: zero the row padding.
			dst.Slice(rowBytes).Clear();
		}
	}

	private static void WriteFile(PixelBuffer pixels, Span<byte> file)
	{
		Span<byte> dib = file.Slice(FileHeaderSize);
		WriteDib(pixels, dib);
		file[0] = (byte)'B';
		file[1] = (byte)'M';
		BinaryPrimitives.WriteUInt32LittleEndian(file.Slice(2), (uint)file.Length);
		BinaryPrimitives.WriteUInt32LittleEndian(file.Slice(6), 0);
		BinaryPrimitives.WriteUInt32LittleEndian(file.Slice(10), (uint)(FileHeaderSize + 40 + PaletteBytes(dib)));
	}

	private static (int BitCount, int Compression) Format(PixelLayout layout) => layout switch
	{
		PixelLayout.Format1bppIndexed => (1, 0),
		PixelLayout.Format4bppIndexed => (4, 0),
		PixelLayout.Format8bppIndexed => (8, 0),
		PixelLayout.Format16bppRgb555 or PixelLayout.Format16bppArgb1555 => (16, 0),
		PixelLayout.Format16bppRgb565 => (16, 3),
		PixelLayout.Format24bppRgb or PixelLayout.Format48bppRgb => (24, 0),
		PixelLayout.Format32bppRgb or PixelLayout.Format32bppArgb or PixelLayout.Format32bppPArgb
			or PixelLayout.Format64bppArgb or PixelLayout.Format64bppPArgb => (32, 0),
		_ => throw new NotSupportedException($"BMP encoding of {layout} is not supported."),
	};

	private static int PaletteBytes(ReadOnlySpan<byte> dib)
	{
		int masks = BinaryPrimitives.ReadInt32LittleEndian(dib.Slice(16)) == 3 ? 12 : 0;
		return masks + (BinaryPrimitives.ReadInt32LittleEndian(dib.Slice(32)) * 4);
	}

	private static int PelsPerMeter(float dpi) => dpi > 0 && MathCompat.IsFinite(dpi) ? (int)Math.Min(Math.Round(dpi / 0.0254), int.MaxValue) : 0;

	private static byte WideToByte(ushort wide) => (byte)((WideSamples.WideToColor16(wide) + 128) / 257);
}
