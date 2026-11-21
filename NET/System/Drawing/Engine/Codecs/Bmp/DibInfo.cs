// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Common;

namespace System.Drawing.Engine.Codecs.Bmp;

/// <summary>
/// The parsed header of a device-independent bitmap: BITMAPCOREHEADER (12 bytes), OS/2 2.x BITMAPINFOHEADER2
/// (16-64 bytes), BITMAPINFOHEADER (40), the V2/V3 extensions with masks (52/56), BITMAPV4HEADER (108) and
/// BITMAPV5HEADER (124), plus the masks and colour table that follow it.
/// </summary>
internal sealed class DibInfo
{
	/// <summary>Gets the header size (the first DWORD).</summary>
	public int HeaderSize { get; init; }

	/// <summary>Gets a value indicating whether the header is a BITMAPCOREHEADER (RGBTRIPLE colour table).</summary>
	public bool IsCore { get; init; }

	/// <summary>Gets a value indicating whether the header is an OS/2 2.x header.</summary>
	public bool IsOs2 { get; init; }

	/// <summary>Gets the width in pixels.</summary>
	public int Width { get; init; }

	/// <summary>Gets the height in pixels as stored (for icons, twice the image height).</summary>
	public int Height { get; init; }

	/// <summary>Gets a value indicating whether the rows are stored top-down (negative height).</summary>
	public bool TopDown { get; init; }

	/// <summary>Gets the bits per pixel.</summary>
	public int BitCount { get; init; }

	/// <summary>Gets the compression.</summary>
	public DibCompression Compression { get; init; }

	/// <summary>Gets biSizeImage (0 when not given).</summary>
	public uint SizeImage { get; init; }

	/// <summary>Gets the horizontal resolution in pixels per metre.</summary>
	public int XPelsPerMeter { get; init; }

	/// <summary>Gets the vertical resolution in pixels per metre.</summary>
	public int YPelsPerMeter { get; init; }

	/// <summary>Gets biClrUsed.</summary>
	public uint ColorsUsed { get; init; }

	/// <summary>Gets the red mask (BITFIELDS), or 0.</summary>
	public uint RedMask { get; init; }

	/// <summary>Gets the green mask (BITFIELDS), or 0.</summary>
	public uint GreenMask { get; init; }

	/// <summary>Gets the blue mask (BITFIELDS), or 0.</summary>
	public uint BlueMask { get; init; }

	/// <summary>Gets the alpha mask (ALPHABITFIELDS or a V3+ header with BITFIELDS), or 0.</summary>
	public uint AlphaMask { get; init; }

	/// <summary>Gets the colour table as 0xAARRGGBB (alpha 255), or <c>null</c> for 16/24/32 bpp.</summary>
	public uint[]? Palette { get; init; }

	/// <summary>Gets the size of header, masks and colour table: where the bits start in a packed DIB.</summary>
	public int BitsOffset { get; init; }

	/// <summary>Gets the horizontal resolution in dpi (96 when the header has none).</summary>
	public float DpiX => this.XPelsPerMeter > 0 ? (float)(this.XPelsPerMeter * 0.0254) : 96f;

	/// <summary>Gets the vertical resolution in dpi (96 when the header has none).</summary>
	public float DpiY => this.YPelsPerMeter > 0 ? (float)(this.YPelsPerMeter * 0.0254) : 96f;

	/// <summary>Gets the stride of the stored uncompressed rows (DWORD aligned).</summary>
	public long SourceStride => (((long)this.Width * this.BitCount) + 31) / 32 * 4;

	/// <summary>
	/// Parses a DIB header, its masks and colour table.
	/// </summary>
	/// <param name="data">The bytes starting at the header; the colour table may be cut short by the data end or
	/// by <paramref name="maxTableBytes"/>.</param>
	/// <param name="maxTableBytes">The most bytes the masks and colour table may take (e.g. up to bfOffBits), or -1.</param>
	/// <param name="logicalPalette">For DIB_PAL_COLORS (WMF/EMF): the colour table holds 16-bit indices into this
	/// palette; <c>null</c> for DIB_RGB_COLORS.</param>
	/// <returns>The header.</returns>
	public static DibInfo Parse(ReadOnlySpan<byte> data, int maxTableBytes = -1, uint[]? logicalPalette = null)
	{
		SpanReader r = new(data);
		int size = r.I32LE();
		if (size < 12 || size > data.Length)
		{
			throw new InvalidDataException("Invalid bitmap header size.");
		}

		bool core = size == 12;
		bool os2 = size == 64 || (size >= 16 && size < 40);
		int width, height, bitCount;
		uint compression = 0, sizeImage = 0, colorsUsed = 0;
		int xppm = 0, yppm = 0;
		if (core)
		{
			width = r.U16LE();
			height = r.U16LE();
			r.Skip(2);
			bitCount = r.U16LE();
		}
		else
		{
			width = r.I32LE();
			height = r.I32LE();
			r.Skip(2);
			bitCount = r.U16LE();
			if (size >= 20)
			{
				compression = r.U32LE();
			}

			if (size >= 24)
			{
				sizeImage = r.U32LE();
			}

			if (size >= 32)
			{
				xppm = r.I32LE();
				yppm = r.I32LE();
			}

			if (size >= 36)
			{
				colorsUsed = r.U32LE();
			}
		}

		if (height == int.MinValue || width <= 0 || height == 0)
		{
			throw new InvalidDataException("Invalid bitmap dimensions.");
		}

		bool topDown = height < 0;
		height = Math.Abs(height);
		if (os2 && compression is 3 or 4)
		{
			throw new NotSupportedException("OS/2 Huffman 1D and RLE24 bitmaps are not supported.");
		}

		if (compression > 6)
		{
			throw new NotSupportedException("Unsupported bitmap compression.");
		}

		DibCompression kind = (DibCompression)compression;
		bool valid = kind switch
		{
			DibCompression.Rgb => bitCount is 1 or 2 or 4 or 8 or 16 or 24 or 32,
			DibCompression.Rle8 => bitCount == 8,
			DibCompression.Rle4 => bitCount == 4,
			DibCompression.BitFields or DibCompression.AlphaBitFields => bitCount is 16 or 32,
			_ => true,
		};
		if (!valid)
		{
			throw new InvalidDataException("Invalid bitmap bit count for its compression.");
		}

		if (topDown && kind is DibCompression.Rle4 or DibCompression.Rle8)
		{
			// "Top-down DIBs cannot be compressed" (BITMAPINFOHEADER documentation).
			throw new InvalidDataException("Top-down bitmaps cannot be compressed.");
		}

		// masks: in the V2+ header, or as DWORDs after a 40-byte header.
		r.Position = size;
		uint red = 0, green = 0, blue = 0, alpha = 0;
		if (kind is DibCompression.BitFields or DibCompression.AlphaBitFields && !os2)
		{
			int tableLimit = maxTableBytes < 0 ? int.MaxValue : maxTableBytes;
			if (size >= 52)
			{
				SpanReader m = new(data.Slice(40));
				red = m.U32LE();
				green = m.U32LE();
				blue = m.U32LE();
				alpha = size >= 56 ? m.U32LE() : 0;
			}
			else
			{
				int count = kind == DibCompression.AlphaBitFields ? 4 : 3;
				if (count * 4 > tableLimit)
				{
					throw new InvalidDataException("The bitmap masks are missing.");
				}

				red = r.U32LE();
				green = r.U32LE();
				blue = r.U32LE();
				alpha = count == 4 ? r.U32LE() : 0;
			}
		}
		else if (kind == DibCompression.Rgb && bitCount == 16)
		{
			(red, green, blue) = (0x7C00, 0x03E0, 0x001F);
		}
		else if (kind == DibCompression.Rgb && bitCount is 24 or 32)
		{
			(red, green, blue) = (0xFF0000, 0x00FF00, 0x0000FF);
		}

		// colour table: RGBTRIPLE for core headers, RGBQUAD otherwise; for more than 8 bpp an optional table of
		// biClrUsed entries that is skipped.
		int entrySize = core ? 3 : 4;
		int entries;
		if (bitCount <= 8 && kind is not (DibCompression.Jpeg or DibCompression.Png))
		{
			entries = colorsUsed == 0 || colorsUsed > (1u << bitCount) ? 1 << bitCount : (int)colorsUsed;
		}
		else
		{
			entries = (int)Math.Min(colorsUsed, 256u);
		}

		if (logicalPalette != null)
		{
			entrySize = 2;
		}

		int available = r.Remaining;
		if (maxTableBytes >= 0)
		{
			available = Math.Min(available, Math.Max(0, maxTableBytes - (r.Position - size)));
		}

		uint[]? palette = null;
		if (bitCount <= 8 && kind is not (DibCompression.Jpeg or DibCompression.Png))
		{
			// a table cut short by the data (or bfOffBits) keeps the entries present (GDI+ parity: unverified).
			int present = Math.Min(entries, available / entrySize);
			if (present == 0)
			{
				throw new InvalidDataException("The bitmap colour table is missing.");
			}

			palette = new uint[present];
			for (int i = 0; i < present; i++)
			{
				if (logicalPalette != null)
				{
					int index = r.U16LE();
					palette[i] = index < logicalPalette.Length ? logicalPalette[index] : 0xFF000000u;
				}
				else
				{
					ReadOnlySpan<byte> e = r.Bytes(entrySize);
					palette[i] = 0xFF000000u | ((uint)e[2] << 16) | ((uint)e[1] << 8) | e[0];
				}
			}

			entries = present;
		}
		else
		{
			entries = Math.Min(entries, available / entrySize);
			r.Skip(entries * entrySize);
		}

		return new DibInfo
		{
			HeaderSize = size,
			IsCore = core,
			IsOs2 = os2,
			Width = width,
			Height = height,
			TopDown = topDown,
			BitCount = bitCount,
			Compression = kind,
			SizeImage = sizeImage,
			XPelsPerMeter = xppm,
			YPelsPerMeter = yppm,
			ColorsUsed = colorsUsed,
			RedMask = red,
			GreenMask = green,
			BlueMask = blue,
			AlphaMask = alpha,
			Palette = palette,
			BitsOffset = r.Position,
		};
	}
}
