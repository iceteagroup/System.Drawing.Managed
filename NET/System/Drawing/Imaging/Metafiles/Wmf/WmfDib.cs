// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;

namespace System.Drawing.Imaging.Metafiles.Wmf;

/// <summary>
/// Decodes the bitmaps of WMF records: device-independent bitmaps ([MS-WMF] 2.2.2.9 DeviceIndependentBitmap with a
/// 2.2.2.2 BitmapCoreHeader, a 2.2.2.3 BitmapInfoHeader or the V4/V5 headers 2.2.2.4/2.2.2.5; DIB_RGB_COLORS,
/// DIB_PAL_COLORS and DIB_PAL_INDICES colour usage; BI_RGB, BI_RLE8, BI_RLE4, BI_BITFIELDS, BI_JPEG and BI_PNG) and
/// device-dependent bitmaps (2.2.2.1 Bitmap16). Every read is bounds-checked; malformed bitmaps return <c>null</c>.
/// </summary>
/// <remarks>
/// The engine's <c>Engine.Codecs.Bmp.DibDecoder</c> decodes the same DIB headers, but its results differ from what
/// GDI does when it plays a metafile, so the players keep this decoder: pixels skipped by RLE escapes stay
/// transparent here (the ternary ROPs use them as coverage) while the codec gives them palette index 0; truncated
/// bits leave the missing rows transparent instead of failing; the alpha byte of 32 bpp BI_RGB bits is kept for
/// AlphaBlend; DIB_PAL_INDICES and short colour tables are accepted; and the result is the 32-bit ARGB raster the
/// compositor and the monochrome text/background colour mapping work on. Embedded BI_JPEG/BI_PNG payloads are
/// decoded by the engine codecs (through <see cref="Bitmap"/>).
/// </remarks>
internal static class WmfDib
{
	/// <summary>DIB_RGB_COLORS: the colour table holds RGBQUAD values.</summary>
	public const int DibRgbColors = 0;

	/// <summary>DIB_PAL_COLORS: the colour table holds 16-bit indexes into the selected logical palette.</summary>
	public const int DibPalColors = 1;

	/// <summary>DIB_PAL_INDICES: there is no colour table; the bits index the selected palette.</summary>
	public const int DibPalIndices = 2;

	// The 20 static colours of the default palette (DEFAULT_PALETTE), as 0x00bbggrr.
	private static readonly uint[] DefaultPalette =
	{
		0x000000, 0x000080, 0x008000, 0x008080, 0x800000, 0x800080, 0x808000, 0xC0C0C0, 0xC0DCC0, 0xF0CAA6,
		0xF0FBFF, 0xA4A0A0, 0x808080, 0x0000FF, 0x00FF00, 0x00FFFF, 0xFF0000, 0xFF00FF, 0xFFFF00, 0xFFFFFF,
	};

	/// <summary>Decodes a packed DIB (header, colour table, bits).</summary>
	/// <param name="dib">The DIB bytes.</param>
	/// <param name="colorUsage">The ColorUsage of the record (DIB_RGB_COLORS, DIB_PAL_COLORS, DIB_PAL_INDICES).</param>
	/// <param name="palette">The selected logical palette, for DIB_PAL_COLORS.</param>
	/// <param name="bottomUp">Receives whether the rows are stored bottom-up.</param>
	/// <param name="keepAlpha">
	/// Whether the alpha of 32 bits per pixel DIBs is kept (the high byte, or the alpha mask of a V4/V5 header), for
	/// the EMF AlphaBlend record. Otherwise the pixels are opaque, as BitBlt and StretchDIBits draw them.
	/// </param>
	/// <returns>The raster, or <c>null</c> when the DIB is malformed or too large.</returns>
	public static WmfRaster? Decode(ReadOnlySpan<byte> dib, int colorUsage, WmfPalette? palette, out bool bottomUp, bool keepAlpha = false)
	{
		bottomUp = true;
		if (dib.Length < 12)
		{
			return null;
		}

		uint headerSize = BinaryPrimitives.ReadUInt32LittleEndian(dib);
		int width, height, bitCount;
		uint compression = 0, colorsUsed = 0;
		uint[] masks = Array.Empty<uint>();
		uint alphaMask = 0xFF000000u;
		int tableOffset;
		int entrySize;
		if (headerSize == 12)
		{
			// BitmapCoreHeader: unsigned 16-bit size, always bottom-up, RGBTRIPLE colour table.
			width = BinaryPrimitives.ReadUInt16LittleEndian(dib[4..]);
			height = BinaryPrimitives.ReadUInt16LittleEndian(dib[6..]);
			bitCount = BinaryPrimitives.ReadUInt16LittleEndian(dib[10..]);
			tableOffset = 12;
			entrySize = 3;
		}
		else if (headerSize >= 40 && headerSize <= 124 && dib.Length >= headerSize)
		{
			width = BinaryPrimitives.ReadInt32LittleEndian(dib[4..]);
			height = BinaryPrimitives.ReadInt32LittleEndian(dib[8..]);
			bitCount = BinaryPrimitives.ReadUInt16LittleEndian(dib[14..]);
			compression = BinaryPrimitives.ReadUInt32LittleEndian(dib[16..]);
			colorsUsed = BinaryPrimitives.ReadUInt32LittleEndian(dib[32..]);
			tableOffset = (int)headerSize;
			entrySize = 4;
			if (compression is 3 or 6)
			{
				// BI_BITFIELDS / BI_ALPHABITFIELDS: the masks are part of V4/V5 headers, or follow a 40-byte header.
				int count = compression == 6 ? 4 : 3;
				int maskOffset = 40;
				if (headerSize < 40 + (count * 4))
				{
					if (dib.Length < tableOffset + (count * 4))
					{
						return null;
					}

					tableOffset += count * 4;
				}

				masks = new uint[count];
				for (int i = 0; i < count; i++)
				{
					masks[i] = BinaryPrimitives.ReadUInt32LittleEndian(dib[(maskOffset + (i * 4))..]);
				}

				alphaMask = count == 4 ? masks[3] : headerSize >= 56 ? BinaryPrimitives.ReadUInt32LittleEndian(dib[52..]) : 0;
			}
		}
		else
		{
			return null;
		}

		if (height < 0)
		{
			if (height == int.MinValue || compression is 1 or 2)
			{
				return null;
			}

			height = -height;
			bottomUp = false;
		}

		if (width <= 0 || height <= 0 || (long)width * height > WmfLimits.MaxBitmapPixels)
		{
			return null;
		}

		if (compression is 4 or 5)
		{
			return DecodeEmbedded(dib[tableOffset..], width, height);
		}

		if (bitCount is not (1 or 2 or 4 or 8 or 16 or 24 or 32))
		{
			return null;
		}

		// The colour table.
		int tableEntries = colorUsage == DibPalIndices ? 0
			: colorsUsed != 0 ? (int)Math.Min(colorsUsed, 65536u)
			: bitCount <= 8 ? 1 << bitCount
			: 0;
		if (colorUsage == DibPalColors)
		{
			entrySize = 2;
		}

		long tableBytes = (long)tableEntries * entrySize;
		if (tableOffset + tableBytes > dib.Length)
		{
			// Some writers declare a full table but store fewer entries: use what is there.
			tableEntries = (dib.Length - tableOffset) / entrySize;
			tableBytes = (long)tableEntries * entrySize;
		}

		uint[] colors = new uint[bitCount <= 8 ? 1 << bitCount : 0];
		for (int i = 0; i < colors.Length; i++)
		{
			if (colorUsage == DibPalIndices)
			{
				colors[i] = PaletteColor(palette, i);
			}
			else if (i < tableEntries)
			{
				ReadOnlySpan<byte> entry = dib.Slice(tableOffset + (i * entrySize), entrySize);
				colors[i] = colorUsage == DibPalColors
					? PaletteColor(palette, BinaryPrimitives.ReadUInt16LittleEndian(entry))
					: 0xFF000000u | ((uint)entry[2] << 16) | ((uint)entry[1] << 8) | entry[0];
			}
			else
			{
				colors[i] = 0xFF000000u;
			}
		}

		ReadOnlySpan<byte> bits = dib[(int)(tableOffset + tableBytes)..];
		int[] pixels = new int[width * height];
		switch (compression)
		{
			case 0:
			case 3:
			case 6:
				DecodeUncompressed(bits, width, height, bitCount, bottomUp, colors, compression == 0 ? null : masks, pixels, keepAlpha && bitCount == 32 ? alphaMask : 0);
				break;
			case 1 when bitCount == 8:
				DecodeRle(bits, width, height, false, colors, pixels);
				break;
			case 2 when bitCount == 4:
				DecodeRle(bits, width, height, true, colors, pixels);
				break;
			default:
				return null;
		}

		return new WmfRaster(width, height, pixels);
	}

	/// <summary>Decodes a device-dependent bitmap ([MS-WMF] 2.2.2.1 Bitmap16).</summary>
	/// <param name="data">The Bitmap16 bytes.</param>
	/// <param name="bitsOffset">The offset of the bits (10 when they follow the header directly).</param>
	/// <returns>The raster (monochrome for 1 bit per pixel), or <c>null</c> when it is malformed or unsupported.</returns>
	public static WmfRaster? DecodeBitmap16(ReadOnlySpan<byte> data, int bitsOffset)
	{
		if (data.Length < 10 || bitsOffset > data.Length)
		{
			return null;
		}

		int width = BinaryPrimitives.ReadInt16LittleEndian(data[2..]);
		int height = BinaryPrimitives.ReadInt16LittleEndian(data[4..]);
		int widthBytes = BinaryPrimitives.ReadInt16LittleEndian(data[6..]);
		int planes = data[8];
		int bitsPixel = data[9];
		if (width <= 0 || height <= 0 || planes != 1 || (long)width * height > WmfLimits.MaxBitmapPixels)
		{
			return null;
		}

		if (bitsPixel is not (1 or 4 or 8 or 16 or 24 or 32) || widthBytes < ((width * bitsPixel) + 7) / 8)
		{
			return null;
		}

		ReadOnlySpan<byte> bits = data[bitsOffset..];
		int[] pixels = new int[width * height];
		if (bitsPixel == 1)
		{
			for (int y = 0; y < height; y++)
			{
				int row = y * widthBytes;
				if (row + widthBytes > bits.Length)
				{
					break;
				}

				for (int x = 0; x < width; x++)
				{
					pixels[(y * width) + x] = (bits[row + (x >> 3)] >> (7 - (x & 7))) & 1;
				}
			}

			return new WmfRaster(width, height, pixels, isMonochrome: true);
		}

		// Colour DDBs carry no palette: 4 and 8 bits per pixel index the default palette (an approximation).
		uint[] colors = new uint[bitsPixel <= 8 ? 1 << bitsPixel : 0];
		for (int i = 0; i < colors.Length; i++)
		{
			colors[i] = PaletteColor(null, i);
		}

		uint[]? masks = bitsPixel == 16 ? new uint[] { 0x7C00, 0x03E0, 0x001F } : null;
		for (int y = 0; y < height; y++)
		{
			int row = y * widthBytes;
			if (row + widthBytes > bits.Length)
			{
				break;
			}

			DecodeRow(bits.Slice(row, widthBytes), width, bitsPixel, colors, masks, pixels.AsSpan(y * width, width));
		}

		return new WmfRaster(width, height, pixels);
	}

	/// <summary>Returns the colour of a palette index as opaque ARGB.</summary>
	/// <param name="palette">The selected palette, or <c>null</c> for the default palette.</param>
	/// <param name="index">The index.</param>
	/// <returns>The colour.</returns>
	public static uint PaletteColor(WmfPalette? palette, int index)
	{
		uint[] entries = palette?.Entries ?? DefaultPalette;
		if (entries.Length == 0)
		{
			return 0xFF000000u;
		}

		uint bgr = entries[(uint)index < (uint)entries.Length ? index : entries.Length - 1];
		return 0xFF000000u | ((bgr & 0xFF) << 16) | (bgr & 0xFF00) | ((bgr >> 16) & 0xFF);
	}

	private static WmfRaster? DecodeEmbedded(ReadOnlySpan<byte> bytes, int width, int height)
	{
		try
		{
			using MemoryStream stream = new(bytes.ToArray(), false);
			using Bitmap bitmap = new(stream);
			if (bitmap.Width != width || bitmap.Height != height)
			{
				return null;
			}

			return new WmfRaster(width, height, WmfRaster.ReadPixels(bitmap, new Rectangle(0, 0, width, height)));
		}
		catch (Exception e) when (e is not OutOfMemoryException)
		{
			return null;
		}
	}

	private static void DecodeUncompressed(ReadOnlySpan<byte> bits, int width, int height, int bitCount, bool bottomUp, uint[] colors, uint[]? masks, int[] pixels, uint alphaMask)
	{
		long stride = ((((long)width * bitCount) + 31) / 32) * 4;
		if (masks is null)
		{
			masks = bitCount switch
			{
				16 => new uint[] { 0x7C00, 0x03E0, 0x001F },
				32 => new uint[] { 0xFF0000, 0x00FF00, 0x0000FF },
				_ => null,
			};
		}

		for (int row = 0; row < height; row++)
		{
			long offset = row * stride;
			if (offset + stride > bits.Length)
			{
				// Truncated bits: the missing rows stay transparent.
				break;
			}

			int y = bottomUp ? height - 1 - row : row;
			DecodeRow(bits.Slice((int)offset, (int)stride), width, bitCount, colors, masks, pixels.AsSpan(y * width, width), alphaMask);
		}
	}

	private static void DecodeRow(ReadOnlySpan<byte> row, int width, int bitCount, uint[] colors, uint[]? masks, Span<int> target, uint alphaMask = 0)
	{
		switch (bitCount)
		{
			case 1:
			case 2:
			case 4:
			case 8:
			{
				int perByte = 8 / bitCount;
				int mask = (1 << bitCount) - 1;
				for (int x = 0; x < width; x++)
				{
					int shift = 8 - (bitCount * ((x % perByte) + 1));
					int index = (row[x / perByte] >> shift) & mask;
					target[x] = (int)colors[index];
				}

				break;
			}

			case 24:
				for (int x = 0; x < width; x++)
				{
					int o = x * 3;
					target[x] = (int)(0xFF000000u | ((uint)row[o + 2] << 16) | ((uint)row[o + 1] << 8) | row[o]);
				}

				break;
			case 16:
			case 32:
			{
				MaskChannel r = new(masks![0]), g = new(masks[1]), b = new(masks[2]), a = new(alphaMask);
				for (int x = 0; x < width; x++)
				{
					uint v = bitCount == 16
						? BinaryPrimitives.ReadUInt16LittleEndian(row[(x * 2)..])
						: BinaryPrimitives.ReadUInt32LittleEndian(row[(x * 4)..]);

					// GDI ignores the alpha of BitBlt/StretchDIBits sources: the pixels are opaque, unless the caller keeps
					// it (AlphaBlend).
					uint alpha = alphaMask == 0 ? 0xFF000000u : a.Extract(v) << 24;
					target[x] = (int)(alpha | (r.Extract(v) << 16) | (g.Extract(v) << 8) | b.Extract(v));
				}

				break;
			}
		}
	}

	private static void DecodeRle(ReadOnlySpan<byte> bits, int width, int height, bool four, uint[] colors, int[] pixels)
	{
		// Run-length encoding, bottom-up; skipped pixels stay transparent.
		int x = 0, y = 0, i = 0;
		while (i + 1 < bits.Length && y < height)
		{
			int count = bits[i];
			int value = bits[i + 1];
			i += 2;
			if (count > 0)
			{
				for (int k = 0; k < count; k++, x++)
				{
					int index = four ? ((k & 1) == 0 ? value >> 4 : value & 0x0F) : value;
					Put(x, y, index);
				}

				continue;
			}

			switch (value)
			{
				case 0:
					x = 0;
					y++;
					break;
				case 1:
					return;
				case 2:
					if (i + 1 >= bits.Length)
					{
						return;
					}

					x += bits[i];
					y += bits[i + 1];
					i += 2;
					break;
				default:
				{
					// Absolute mode: 'value' pixels, padded to a 16-bit boundary.
					int bytes = four ? (value + 1) / 2 : value;
					if (i + bytes > bits.Length)
					{
						return;
					}

					for (int k = 0; k < value; k++, x++)
					{
						int index = four ? ((k & 1) == 0 ? bits[i + (k / 2)] >> 4 : bits[i + (k / 2)] & 0x0F) : bits[i + k];
						Put(x, y, index);
					}

					i += (bytes + 1) & ~1;
					break;
				}
			}
		}

		void Put(int px, int py, int index)
		{
			if (px < width && py < height)
			{
				pixels[((height - 1 - py) * width) + px] = (int)colors[index & (colors.Length - 1)];
			}
		}
	}

	private readonly struct MaskChannel
	{
		private readonly uint mask;
		private readonly int shift;
		private readonly uint max;

		public MaskChannel(uint mask)
		{
			this.mask = mask;
			this.shift = mask == 0 ? 0 : Numerics.BitOperations.TrailingZeroCount(mask);
			this.max = mask >> this.shift;
		}

		public uint Extract(uint value)
		{
			if (this.max == 0)
			{
				return 0;
			}

			uint v = (value & this.mask) >> this.shift;
			return (uint)((((ulong)v * 255) + (this.max / 2)) / this.max);
		}
	}
}
