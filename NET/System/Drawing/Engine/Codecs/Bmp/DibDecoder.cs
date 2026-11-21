// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Pixels;
using System.Numerics;

namespace System.Drawing.Engine.Codecs.Bmp;

/// <summary>
/// Decodes device-independent bitmaps (Microsoft "Bitmap Storage", BITMAPINFOHEADER, BITMAPV4HEADER,
/// BITMAPV5HEADER, "Bitmap Compression" documentation) without a BITMAPFILEHEADER: packed DIBs (clipboard CF_DIB,
/// WMF records) and DIBs whose header and bits are stored apart (EMF records). <see cref="BmpDecoder"/> uses it for
/// files.
/// </summary>
/// <remarks>
/// <para>Output layouts:</para>
/// <list type="bullet">
/// <item>1/4/8 bpp (and RLE4/RLE8) → Format1/4/8bppIndexed with the colour table (biClrUsed entries);</item>
/// <item>2 bpp → Format8bppIndexed (GDI+ parity: unverified, GDI+ may reject 2bpp DIBs);</item>
/// <item>16 bpp BI_RGB or 5-5-5 masks → Format16bppRgb555; 5-6-5 masks → Format16bppRgb565; 1-5-5-5 masks with an
/// alpha mask → Format16bppArgb1555; other masks → Format32bppRgb, or Format32bppArgb with an alpha mask
/// (GDI+ parity: unverified);</item>
/// <item>24 bpp → Format24bppRgb;</item>
/// <item>32 bpp BI_RGB → Format32bppRgb: the fourth byte is not alpha, as GDI+ loads such BMPs (widely observed);
/// BITFIELDS/ALPHABITFIELDS with a non-zero alpha mask (V3+ header or ALPHABITFIELDS) → Format32bppArgb, other masks
/// → Format32bppRgb (GDI+ parity: unverified, check a V5 BMP with an alpha mask).</item>
/// </list>
/// <para>RLE: pixels skipped by delta, end-of-line and end-of-bitmap escapes keep palette index 0
/// (GDI+ parity: unverified, check whether GDI+ makes them transparent in a 32bppArgb image instead); runs past the
/// row end are clipped; a missing end-of-bitmap is accepted.</para>
/// <para>Uncompressed bits shorter than the image by at most one row are accepted with the missing bytes zero;
/// shorter data throws (GDI+ parity: unverified).</para>
/// </remarks>
internal static class DibDecoder
{
	/// <summary>Decodes a packed DIB: header, masks, colour table and bits, contiguous.</summary>
	/// <param name="dib">The packed DIB.</param>
	/// <param name="limits">The limits, or <c>null</c> for the defaults.</param>
	/// <param name="logicalPalette">For DIB_PAL_COLORS: the logical palette the colour table indexes; else <c>null</c>.</param>
	/// <returns>The image, or the embedded JPEG/PNG payload.</returns>
	public static DibDecodeResult DecodePacked(ReadOnlyMemory<byte> dib, CodecLimits? limits = null, uint[]? logicalPalette = null)
	{
		DibInfo info = DibInfo.Parse(dib.Span, -1, logicalPalette);
		return Decode(info, dib.Slice(info.BitsOffset), limits);
	}

	/// <summary>Decodes a DIB whose header (with masks and colour table) and bits are stored apart (EMF records).</summary>
	/// <param name="header">The BITMAPINFO: header, masks and colour table.</param>
	/// <param name="bits">The bits.</param>
	/// <param name="limits">The limits, or <c>null</c> for the defaults.</param>
	/// <param name="logicalPalette">For DIB_PAL_COLORS: the logical palette the colour table indexes; else <c>null</c>.</param>
	/// <returns>The image, or the embedded JPEG/PNG payload.</returns>
	public static DibDecodeResult Decode(ReadOnlySpan<byte> header, ReadOnlyMemory<byte> bits, CodecLimits? limits = null, uint[]? logicalPalette = null)
		=> Decode(DibInfo.Parse(header, -1, logicalPalette), bits, limits);

	/// <summary>Decodes the bits of a parsed DIB.</summary>
	/// <param name="info">The header.</param>
	/// <param name="bits">The bits.</param>
	/// <param name="limits">The limits, or <c>null</c> for the defaults.</param>
	/// <returns>The image (<see cref="RawFormats.Bmp"/>), or the embedded JPEG/PNG payload.</returns>
	public static DibDecodeResult Decode(DibInfo info, ReadOnlyMemory<byte> bits, CodecLimits? limits = null)
	{
		if (info.Compression is DibCompression.Jpeg or DibCompression.Png)
		{
			ReadOnlyMemory<byte> payload = info.SizeImage > 0 && info.SizeImage <= bits.Length ? bits.Slice(0, (int)info.SizeImage) : bits;
			return new DibDecodeResult
			{
				Info = info,
				Embedded = info.Compression == DibCompression.Jpeg ? DibEmbeddedFormat.Jpeg : DibEmbeddedFormat.Png,
				EmbeddedPayload = payload,
			};
		}

		PixelBuffer pixels = DecodePixels(info, info.Height, bits.Span, limits ?? CodecLimits.Default);
		DecodedImage image = new() { RawFormat = RawFormats.Bmp };
		image.Frames.Add(new DecodedFrame(pixels));
		return new DibDecodeResult { Info = info, Image = image };
	}

	/// <summary>Decodes the pixels of a DIB (also used for the XOR image of icons, whose header height is doubled).</summary>
	/// <param name="info">The header.</param>
	/// <param name="height">The number of rows to decode (the header height, or half of it for icons).</param>
	/// <param name="bits">The bits.</param>
	/// <param name="limits">The limits.</param>
	/// <returns>The pixels, with the resolution of the header.</returns>
	internal static PixelBuffer DecodePixels(DibInfo info, int height, ReadOnlySpan<byte> bits, CodecLimits limits)
	{
		CodecGuard.CheckDimensions(info.Width, height, limits);
		long total = 0;
		PixelBuffer output;
		switch (info.Compression)
		{
			case DibCompression.Rle8:
			case DibCompression.Rle4:
				output = CodecGuard.Allocate(info.Width, height, info.BitCount == 8 ? PixelLayout.Format8bppIndexed : PixelLayout.Format4bppIndexed, limits, ref total);
				output.Palette = info.Palette;
				DecodeRle(bits, output, info.BitCount);
				break;

			default:
				output = DecodeUncompressed(info, height, bits, limits, ref total);
				break;
		}

		output.DpiX = info.DpiX;
		output.DpiY = info.DpiY;
		return output;
	}

	private static PixelBuffer DecodeUncompressed(DibInfo info, int height, ReadOnlySpan<byte> bits, CodecLimits limits, ref long total)
	{
		long stride = info.SourceStride;
		long needed = checked(stride * height);
		if (bits.Length < needed - stride)
		{
			throw new InvalidDataException("The bitmap data is truncated.");
		}

		PixelLayout layout = ChooseLayout(info);
		PixelBuffer output = CodecGuard.Allocate(info.Width, height, layout, limits, ref total);
		output.Palette = info.Palette;
		bool direct = layout switch
		{
			PixelLayout.Format1bppIndexed or PixelLayout.Format4bppIndexed => true,
			PixelLayout.Format8bppIndexed => info.BitCount == 8,
			PixelLayout.Format16bppRgb555 or PixelLayout.Format16bppRgb565 or PixelLayout.Format16bppArgb1555 => true,
			PixelLayout.Format24bppRgb => true,
			PixelLayout.Format32bppRgb or PixelLayout.Format32bppArgb => info.BitCount == 32 && IsStandard32(info),
			_ => false,
		};

		MaskChannel r = new(info.RedMask), g = new(info.GreenMask), b = new(info.BlueMask), a = new(info.AlphaMask);
		for (int y = 0; y < height; y++)
		{
			long start = y * stride;
			int rowLength = (int)MathCompat.Clamp(bits.Length - start, 0, stride);
			ReadOnlySpan<byte> src = bits.Slice((int)Math.Min(start, bits.Length), rowLength);
			Span<byte> dst = output.Row(info.TopDown ? y : height - 1 - y);
			if (direct)
			{
				src.Slice(0, Math.Min(src.Length, dst.Length)).CopyTo(dst);
				continue;
			}

			if (info.BitCount == 2)
			{
				for (int x = 0; x < info.Width && (x >> 2) < src.Length; x++)
				{
					dst[x] = (byte)((src[x >> 2] >> (6 - ((x & 3) * 2))) & 3);
				}

				continue;
			}

			// masked 16/32 bpp to 32bpp (A)RGB.
			int size = info.BitCount / 8;
			bool hasAlpha = layout == PixelLayout.Format32bppArgb;
			for (int x = 0; x < info.Width && (x * size) + size <= src.Length; x++)
			{
				uint v = size == 2 ? BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(x * 2)) : BinaryPrimitives.ReadUInt32LittleEndian(src.Slice(x * 4));
				int o = x * 4;
				dst[o] = b.Get(v);
				dst[o + 1] = g.Get(v);
				dst[o + 2] = r.Get(v);
				dst[o + 3] = hasAlpha ? a.Get(v) : (byte)255;
			}
		}

		return output;
	}

	private static PixelLayout ChooseLayout(DibInfo info)
	{
		switch (info.BitCount)
		{
			case 1:
				return PixelLayout.Format1bppIndexed;
			case 4:
				return PixelLayout.Format4bppIndexed;
			case 2:
			case 8:
				return PixelLayout.Format8bppIndexed;
			case 24:
				return PixelLayout.Format24bppRgb;
			case 16:
				CheckMasks(info);
				return (info.RedMask, info.GreenMask, info.BlueMask, info.AlphaMask) switch
				{
					(0x7C00, 0x03E0, 0x001F, 0) => PixelLayout.Format16bppRgb555,
					(0xF800, 0x07E0, 0x001F, 0) => PixelLayout.Format16bppRgb565,
					(0x7C00, 0x03E0, 0x001F, 0x8000) => PixelLayout.Format16bppArgb1555,
					(_, _, _, 0) => PixelLayout.Format32bppRgb,
					_ => PixelLayout.Format32bppArgb,
				};
			default:
				CheckMasks(info);
				return info.AlphaMask != 0 && info.Compression != DibCompression.Rgb ? PixelLayout.Format32bppArgb : PixelLayout.Format32bppRgb;
		}
	}

	private static bool IsStandard32(DibInfo info)
		=> info.RedMask == 0xFF0000 && info.GreenMask == 0xFF00 && info.BlueMask == 0xFF && (info.AlphaMask is 0 or 0xFF000000u || info.Compression == DibCompression.Rgb);

	private static void CheckMasks(DibInfo info)
	{
		uint limit = info.BitCount == 16 ? 0xFFFFu : 0xFFFFFFFFu;
		foreach (uint mask in new[] { info.RedMask, info.GreenMask, info.BlueMask, info.AlphaMask })
		{
			if (mask == 0)
			{
				continue;
			}

			// a mask must be one run of contiguous bits inside the pixel (BITMAPINFOHEADER documentation).
			uint shifted = mask >> BitOperations.TrailingZeroCount(mask);
			if ((shifted & (shifted + 1)) != 0 || mask > limit)
			{
				throw new InvalidDataException("Invalid bitmap colour mask.");
			}
		}
	}

	private static void DecodeRle(ReadOnlySpan<byte> bits, PixelBuffer output, int bitCount)
	{
		int width = output.Width, height = output.Height;
		int x = 0, y = 0, p = 0;
		while (p + 1 < bits.Length && y < height)
		{
			int count = bits[p], value = bits[p + 1];
			p += 2;
			if (count > 0)
			{
				// encoded mode: a run of count pixels (RLE4: alternating the two nibbles of value).
				int row = height - 1 - y;
				for (int i = 0; i < count && x < width; i++, x++)
				{
					int index = bitCount == 8 ? value : (i & 1) == 0 ? value >> 4 : value & 0xF;
					Set(output, x, row, index, bitCount);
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
					if (p + 1 >= bits.Length)
					{
						return;
					}

					x += bits[p];
					y += bits[p + 1];
					p += 2;
					break;

				default:
				{
					// absolute mode: value literal pixels, padded to a 16-bit boundary.
					int bytes = bitCount == 8 ? value : (value + 1) / 2;
					if (p + bytes > bits.Length)
					{
						throw new InvalidDataException("Truncated RLE bitmap data.");
					}

					int row = height - 1 - y;
					for (int i = 0; i < value && x < width; i++, x++)
					{
						int index = bitCount == 8 ? bits[p + i] : (i & 1) == 0 ? bits[p + (i >> 1)] >> 4 : bits[p + (i >> 1)] & 0xF;
						Set(output, x, row, index, bitCount);
					}

					p += (bytes + 1) & ~1;
					break;
				}
			}
		}
	}

	private static void Set(PixelBuffer output, int x, int row, int index, int bitCount)
	{
		int offset = row * output.Stride;
		if (bitCount == 8)
		{
			output.Data[offset + x] = (byte)index;
		}
		else
		{
			ref byte b = ref output.Data[offset + (x >> 1)];
			b = (x & 1) == 0 ? (byte)((b & 0x0F) | (index << 4)) : (byte)((b & 0xF0) | index);
		}
	}

	/// <summary>Extracts one channel of a masked pixel and scales it to 8 bits.</summary>
	private readonly struct MaskChannel
	{
		private readonly uint mask;
		private readonly int shift;
		private readonly uint max;

		public MaskChannel(uint mask)
		{
			this.mask = mask;
			this.shift = mask == 0 ? 0 : BitOperations.TrailingZeroCount(mask);
			this.max = mask >> this.shift;
		}

		public byte Get(uint value)
		{
			if (this.mask == 0)
			{
				return 0;
			}

			uint v = (value & this.mask) >> this.shift;
			return this.max == 255 ? (byte)v : (byte)((((ulong)v * 255) + (this.max / 2)) / this.max);
		}
	}
}
