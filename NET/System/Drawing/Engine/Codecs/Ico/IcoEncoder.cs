// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs.Bmp;
using System.Drawing.Engine.Codecs.Png;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Codecs.Ico;

/// <summary>
/// Writes ICO and CUR files, for the <c>Icon</c> class (Icon.Save of an icon built from bitmaps).
/// </summary>
/// <remarks>
/// GDI+ itself has no icon encoder: <c>Image.Save(..., ImageFormat.Icon)</c> writes a PNG, because Image.Save uses
/// the PNG encoder when no encoder exists for the format (Image.Save documentation). Indexed images are written as
/// indexed DIBs with an AND mask from the palette alpha (alpha below 128 is transparent); other layouts as 32 bpp
/// DIBs with alpha plus an AND mask (alpha 0 is transparent); images whose width or height reaches
/// <c>pngThreshold</c> as PNG (the Vista format for 256 × 256 icons).
/// </remarks>
internal static class IcoEncoder
{
	/// <summary>Writes an icon or cursor.</summary>
	/// <param name="images">The images, in directory order.</param>
	/// <param name="output">The stream to write to.</param>
	/// <param name="cursor">Whether to write a cursor (CUR) with hotspots.</param>
	/// <param name="pngThreshold">The size from which images are stored as PNG.</param>
	public static void Encode(IReadOnlyList<IcoImage> images, Stream output, bool cursor = false, int pngThreshold = 256)
	{
		Arguments.ThrowIfNull(images);
		if (images.Count == 0 || images.Count > ushort.MaxValue)
		{
			throw new ArgumentOutOfRangeException(nameof(images));
		}

		List<byte[]> blobs = new(images.Count);
		foreach (IcoImage image in images)
		{
			// images above 256 × 256 (Icon.ExtractIcon resamples up to 65535) are always PNG: the directory records 0
			// (256) and the PNG header the real size, which is what the decoder reads.
			PixelBuffer p = image.Pixels;
			blobs.Add(p.Width >= Math.Min(pngThreshold, 257) || p.Height >= Math.Min(pngThreshold, 257)
				? PngEncoder.Encode(ArgbConverter.ToArgb32(p), new PngEncoderOptions { WriteResolution = false })
				: EncodeDib(p));
		}

		Span<byte> header = stackalloc byte[6];
		header.Clear();
		header[2] = (byte)(cursor ? 2 : 1);
		BinaryPrimitives.WriteUInt16LittleEndian(header.Slice(4), (ushort)images.Count);
		output.Write(header);
		long offset = 6 + (16L * images.Count);
		Span<byte> entry = stackalloc byte[16];
		for (int i = 0; i < images.Count; i++)
		{
			PixelBuffer p = images[i].Pixels;
			int bits = PixelLayoutInfo.IsIndexed(p.Layout) ? PixelLayoutInfo.BitsPerPixel(p.Layout) : 32;
			entry.Clear();
			entry[0] = (byte)(p.Width >= 256 ? 0 : p.Width);
			entry[1] = (byte)(p.Height >= 256 ? 0 : p.Height);
			entry[2] = (byte)(bits < 8 ? 1 << bits : 0);
			BinaryPrimitives.WriteUInt16LittleEndian(entry.Slice(4), (ushort)(cursor ? images[i].HotspotX : 1));
			BinaryPrimitives.WriteUInt16LittleEndian(entry.Slice(6), (ushort)(cursor ? images[i].HotspotY : bits));
			BinaryPrimitives.WriteUInt32LittleEndian(entry.Slice(8), (uint)blobs[i].Length);
			BinaryPrimitives.WriteUInt32LittleEndian(entry.Slice(12), checked((uint)offset));
			output.Write(entry);
			offset += blobs[i].Length;
		}

		foreach (byte[] blob in blobs)
		{
			output.Write(blob);
		}
	}

	/// <summary>Writes an icon or cursor to a byte array.</summary>
	/// <param name="images">The images.</param>
	/// <param name="cursor">Whether to write a cursor.</param>
	/// <param name="pngThreshold">The size from which images are stored as PNG.</param>
	/// <returns>The file.</returns>
	public static byte[] Encode(IReadOnlyList<IcoImage> images, bool cursor = false, int pngThreshold = 256)
	{
		using MemoryStream stream = new();
		Encode(images, stream, cursor, pngThreshold);
		return stream.ToArray();
	}

	private static byte[] EncodeDib(PixelBuffer p)
	{
		bool indexed = PixelLayoutInfo.IsIndexed(p.Layout);
		PixelBuffer xor = indexed ? p : ArgbConverter.ToArgb32(p);
		uint[]? palette = xor.Palette;
		if (indexed)
		{
			// the XOR palette is opaque; the transparency moves to the AND mask.
			xor = new PixelBuffer(p.Width, p.Height, p.Layout) { Palette = Array.ConvertAll(palette!, c => c | 0xFF000000u) };
			for (int y = 0; y < p.Height; y++)
			{
				p.Row(y).CopyTo(xor.Row(y));
			}
		}

		byte[] dib = BmpEncoder.EncodeDib(xor);
		int maskStride = ((p.Width + 31) / 32) * 4;
		int maskSize = maskStride * p.Height;
		byte[] result = new byte[dib.Length + maskSize];
		dib.CopyTo(result, 0);

		// height covers XOR and AND images; biSizeImage both.
		BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(8), p.Height * 2);
		BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(20), BinaryPrimitives.ReadInt32LittleEndian(dib.AsSpan(20)) + maskSize);

		// icons carry no resolution.
		result.AsSpan(24, 8).Clear();
		Span<byte> mask = result.AsSpan(dib.Length);
		for (int y = 0; y < p.Height; y++)
		{
			Span<byte> row = mask.Slice((p.Height - 1 - y) * maskStride, maskStride);
			for (int x = 0; x < p.Width; x++)
			{
				bool transparent;
				if (indexed)
				{
					int bits = PixelLayoutInfo.BitsPerPixel(p.Layout);
					int bit = x * bits;
					int index = (p.Row(y)[bit >> 3] >> (8 - bits - (bit & 7))) & ((1 << bits) - 1);
					transparent = index < palette!.Length && (palette[index] >> 24) < 128;
				}
				else
				{
					transparent = xor.Row(y)[(x * 4) + 3] == 0;
				}

				if (transparent)
				{
					row[x >> 3] |= (byte)(0x80 >> (x & 7));
				}
			}
		}

		return result;
	}
}
