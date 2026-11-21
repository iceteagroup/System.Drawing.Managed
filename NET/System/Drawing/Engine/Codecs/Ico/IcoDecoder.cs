// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs.Bmp;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Codecs.Ico;

/// <summary>
/// Decodes ICO and CUR files (Microsoft "Icons" documentation: ICONDIR, ICONDIRENTRY, the DIB with XOR image and
/// AND mask, and PNG-compressed entries).
/// </summary>
/// <remarks>
/// Every entry becomes a Format32bppArgb frame: the XOR image's colours with alpha from a 32 bpp image when any of its
/// alpha bytes is non-zero, otherwise from the AND mask (1 = transparent; "inverted" pixels, AND 1 with a non-black
/// XOR colour, cannot be represented and become transparent with their colour kept). GDI+ parity: unverified (check
/// what Image.FromFile reports for a multi-image icon: frame count, chosen image and pixel format).
/// </remarks>
internal static class IcoDecoder
{
	/// <summary>Returns whether <paramref name="data"/> starts with an ICO or CUR directory header.</summary>
	/// <param name="data">The file bytes.</param>
	/// <returns><c>true</c> for an icon or cursor.</returns>
	public static bool IsIco(ReadOnlySpan<byte> data)
		=> data.Length >= 6 && data[0] == 0 && data[1] == 0 && data[2] is 1 or 2 && data[3] == 0 && (data[4] | data[5]) != 0;

	/// <summary>Reads the directory without decoding the images.</summary>
	/// <param name="data">The file bytes.</param>
	/// <param name="limits">The limits, or <c>null</c> for the defaults.</param>
	/// <param name="isCursor">Whether the file is a cursor.</param>
	/// <returns>The entries.</returns>
	public static IReadOnlyList<IcoEntry> ReadDirectory(ReadOnlySpan<byte> data, CodecLimits? limits, out bool isCursor)
	{
		limits ??= CodecLimits.Default;
		if (!IsIco(data))
		{
			throw new InvalidDataException("Not an icon or cursor file.");
		}

		isCursor = data[2] == 2;
		int count = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(4));
		CodecGuard.CheckFrameCount(count, limits);
		SpanReader r = new(data);
		r.Skip(6);
		List<IcoEntry> entries = new(count);
		for (int i = 0; i < count; i++)
		{
			int width = r.U8();
			int height = r.U8();
			int colorCount = r.U8();
			r.Skip(1);
			int planes = r.U16LE();
			int bitCount = r.U16LE();
			uint size = r.U32LE();
			uint offset = r.U32LE();
			if (offset >= data.Length || offset < 6 || size == 0)
			{
				throw new InvalidDataException("Icon image outside the file.");
			}

			int clamped = (int)Math.Min(size, (uint)data.Length - offset);
			ReadOnlySpan<byte> image = data.Slice((int)offset, clamped);
			width = width == 0 ? 256 : width;
			height = height == 0 ? 256 : height;
			bool png = PngDecoder.IsPng(image);
			int actualBits = isCursor ? 0 : bitCount;
			if (png && image.Length >= 33)
			{
				PngHeader h = PngDecoder.ReadHeader(image);
				(width, height) = (h.Width, h.Height);
				actualBits = h.ColorType == PngFormat.ColorPalette ? h.BitDepth : h.BitDepth * PngFormat.Channels(h.ColorType);
			}
			else if (!png && image.Length >= 16)
			{
				SpanReader dib = new(image);
				int headerSize = dib.I32LE();
				if (headerSize == 12)
				{
					width = dib.U16LE();
					height = dib.U16LE() / 2;
					dib.Skip(2);
				}
				else
				{
					width = dib.I32LE();
					height = (int)(Math.Abs((long)dib.I32LE()) / 2);
					dib.Skip(2);
				}

				actualBits = dib.U16LE();
			}

			entries.Add(new IcoEntry(
				i,
				width,
				height,
				colorCount,
				actualBits,
				isCursor ? planes : 0,
				isCursor ? bitCount : 0,
				(int)offset,
				clamped,
				png));
		}

		return entries;
	}

	/// <summary>Decodes an icon or cursor from a stream (read to the end).</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="limits">The limits, or <c>null</c> for the defaults.</param>
	/// <returns>All entries as frames.</returns>
	public static IcoDecodeResult Decode(Stream stream, CodecLimits? limits = null) => Decode(CodecInput.ReadAll(stream), limits);

	/// <summary>Decodes all the entries of an icon or cursor.</summary>
	/// <param name="data">The file bytes.</param>
	/// <param name="limits">The limits, or <c>null</c> for the defaults.</param>
	/// <returns>All entries as Format32bppArgb frames (<see cref="RawFormats.Icon"/>).</returns>
	public static IcoDecodeResult Decode(ReadOnlyMemory<byte> data, CodecLimits? limits = null)
	{
		limits ??= CodecLimits.Default;
		IReadOnlyList<IcoEntry> entries = ReadDirectory(data.Span, limits, out bool cursor);
		DecodedImage image = new() { RawFormat = RawFormats.Icon };
		long total = 0;
		foreach (IcoEntry entry in entries)
		{
			PixelBuffer frame = DecodeEntry(data, entry, limits);
			total = checked(total + frame.Span.Length);
			if (total > limits.MaxTotalBytes)
			{
				throw new InvalidDataException("The icon is larger than the decoder limits.");
			}

			image.Frames.Add(new DecodedFrame(frame));
		}

		return new IcoDecodeResult { Image = image, Entries = entries, IsCursor = cursor };
	}

	/// <summary>Decodes one entry.</summary>
	/// <param name="data">The file bytes.</param>
	/// <param name="entry">The entry from <see cref="ReadDirectory"/>.</param>
	/// <param name="limits">The limits, or <c>null</c> for the defaults.</param>
	/// <param name="inverseArgb">
	/// For a monochrome (1 bpp) image: the colour of the "inverted screen" pixels (AND mask 1, XOR bit 1), or
	/// <see langword="null"/> to make them transparent like every other masked pixel.
	/// </param>
	/// <returns>The Format32bppArgb pixels.</returns>
	/// <remarks>
	/// Pixels the AND mask makes transparent become transparent black (0x00000000, the XOR colour is dropped):
	/// GDI+ parity verified for <c>Icon.ToBitmap</c> by the corpus goldens <c>icons/tobitmap-4bpp</c>,
	/// <c>-8bpp</c> and <c>-24bpp</c> (the pixel hashes include the colour of the transparent pixels).
	/// </remarks>
	public static PixelBuffer DecodeEntry(ReadOnlyMemory<byte> data, IcoEntry entry, CodecLimits? limits = null, uint? inverseArgb = null)
	{
		limits ??= CodecLimits.Default;
		ReadOnlyMemory<byte> image = data.Slice(entry.Offset, entry.Size);
		if (entry.IsPng)
		{
			PixelBuffer png = PngDecoder.Decode(image, new PngDecoderOptions { ReadMetadata = false }, limits).Frames[0].Pixels;
			return ArgbConverter.ToArgb32(png);
		}

		DibInfo info = DibInfo.Parse(image.Span);
		if (info.Compression is DibCompression.Jpeg or DibCompression.Png)
		{
			throw new NotSupportedException("Embedded JPEG/PNG DIBs in icons are not supported.");
		}

		int height = Math.Max(1, info.Height / 2);
		ReadOnlySpan<byte> bits = image.Span.Slice(info.BitsOffset);
		PixelBuffer xor = DibDecoder.DecodePixels(info, height, bits, limits);
		PixelBuffer result = ArgbConverter.ToArgb32(xor, xByteIsAlpha: info.BitCount == 32);
		result.DpiX = 96;
		result.DpiY = 96;

		bool alphaChannel = false;
		if (info.BitCount == 32)
		{
			ReadOnlySpan<byte> bytes = result.Span;
			for (int i = 3; i < bytes.Length && !alphaChannel; i += 4)
			{
				alphaChannel = bytes[i] != 0;
			}
		}

		if (alphaChannel)
		{
			return result;
		}

		// the AND mask follows the XOR image: 1 bpp rows, DWORD aligned, in the same row order.
		long xorSize = info.Compression is DibCompression.Rle4 or DibCompression.Rle8
			? info.SizeImage
			: info.SourceStride * height;
		int maskStride = ((info.Width + 31) / 32) * 4;
		ReadOnlySpan<byte> mask = xorSize < bits.Length ? bits.Slice((int)xorSize) : default;
		bool inverse = inverseArgb.HasValue && info.BitCount == 1 && info.Compression == DibCompression.Rgb;
		for (int y = 0; y < height; y++)
		{
			long sourceRow = info.TopDown ? y : height - 1 - y;
			long rowStart = sourceRow * maskStride;
			Span<byte> row = result.Row(y);
			for (int x = 0; x < info.Width; x++)
			{
				long index = rowStart + (x >> 3);
				bool transparent = index < mask.Length && (mask[(int)index] & (0x80 >> (x & 7))) != 0;
				Span<byte> pixel = row.Slice(x * 4, 4);
				if (!transparent)
				{
					pixel[3] = 255;
					continue;
				}

				long xorIndex = (sourceRow * info.SourceStride) + (x >> 3);
				if (inverse && xorIndex < xorSize && xorIndex < bits.Length && (bits[(int)xorIndex] & (0x80 >> (x & 7))) != 0)
				{
					BinaryPrimitives.WriteUInt32LittleEndian(pixel, inverseArgb!.Value);
				}
				else
				{
					pixel.Clear();
				}
			}
		}

		return result;
	}

	/// <summary>
	/// Picks the entry that best fits a size and colour depth, by the rule GDI+ and <c>System.Drawing.Icon</c> follow
	/// (the image closest to the requested size, then the best colour depth for the display):
	/// <list type="number">
	/// <item>the smallest size distance <c>|w - width| + |h - height|</c> (an exact size has distance 0);</item>
	/// <item>then the deepest colour not above <paramref name="bitCount"/>; deeper images come last, shallowest first;</item>
	/// <item>then the first in the directory: neither the smaller nor the larger image is preferred.</item>
	/// </list>
	/// </summary>
	/// <param name="entries">The entries.</param>
	/// <param name="width">The wanted width.</param>
	/// <param name="height">The wanted height.</param>
	/// <param name="bitCount">The wanted colour depth (32 for the screen, as GDI+ assumes).</param>
	/// <returns>The index of the entry in <paramref name="entries"/>, or -1 when empty.</returns>
	/// <remarks>
	/// GDI+ parity: verified by the corpus goldens <c>icons/select-*</c> (images 16 at 4 bpp, 24 at 24 bpp, 32 at
	/// 32 bpp, 32 at 8 bpp, 48 at 32 bpp, 64 PNG, in that order): 20 picks 24 and 28 picks 32 (same distance, the
	/// deeper image wins), 40 picks 32 and 56 picks 48 (same distance and depth, the first wins), 16 x 48 and
	/// 48 x 16 pick the 32 bpp 32 x 32 image (five images at distance 32: the deepest first one), and
	/// <c>icons/select-tie</c> picks 24 from (24, 40) but 40 from (40, 24) for a request of 32: directory order.
	/// </remarks>
	public static int SelectBest(IReadOnlyList<IcoEntry> entries, int width, int height, int bitCount = 32)
	{
		int best = -1;
		(int Distance, int Depth) bestScore = default;
		for (int i = 0; i < entries.Count; i++)
		{
			IcoEntry e = entries[i];
			int distance = Math.Abs(e.Width - width) + Math.Abs(e.Height - height);
			int depth = e.BitCount <= bitCount ? bitCount - e.BitCount : 1000 + e.BitCount;
			(int, int) score = (distance, depth);
			if (best < 0 || score.CompareTo(bestScore) < 0)
			{
				best = i;
				bestScore = score;
			}
		}

		return best;
	}
}
