// Copyright (c) Ice Tea Group LLC.

using System.Buffers;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Pixels;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Codecs.Tiff;

/// <summary>
/// Decodes the pixels of one <see cref="TiffPage"/>: reads every strip or tile (and plane), decompresses it into a
/// buffer of its exact expected size, undoes the byte order and the horizontal predictor, and converts the rows to
/// the page's output layout.
/// </summary>
/// <remarks>
/// Damaged data is decoded leniently: a strip that is short, truncated or points outside the file leaves the missing
/// pixels zero (GDI+ parity: unverified, GDI+ may fail on such files instead).
/// </remarks>
internal sealed class TiffPageDecoder
{
	private static readonly byte[] BitReverse = CreateBitReverse();

	private static readonly byte[] StartOfImage = { 0xFF, 0xD8 };

	private static readonly byte[] AdobeRgbSegment = { 0xFF, 0xEE, 0, 14, (byte)'A', (byte)'d', (byte)'o', (byte)'b', (byte)'e', 0, 100, 0, 0, 0, 0, 0 };

	private readonly TiffPage page;
	private readonly byte[] data;
	private readonly int dataLength;
	private readonly CodecLimits limits;
	private readonly TiffRowConverter converter;
	private byte[]? reversed;

	private TiffPageDecoder(TiffPage page, CodecLimits limits)
	{
		this.page = page;
		this.data = page.Directory.Data;
		this.dataLength = page.Directory.DataLength;
		this.limits = limits;
		this.converter = new TiffRowConverter(page);
	}

	/// <summary>Decodes a page.</summary>
	/// <param name="page">The page.</param>
	/// <param name="limits">The limits.</param>
	/// <param name="totalBytes">The decoded bytes allocated so far by the caller's decode (all pages of one
	/// <see cref="TiffDecoder"/> call, or <c>0</c> for a lazily decoded page); updated with the page's pixels.</param>
	/// <returns>The pixels.</returns>
	/// <exception cref="InvalidDataException">The page exceeds the limits or its data is unusable.</exception>
	/// <exception cref="NotSupportedException">The data uses an unsupported feature.</exception>
	public static PixelBuffer Decode(TiffPage page, CodecLimits limits, ref long totalBytes)
	{
		PixelBuffer output = CodecGuard.Allocate(page.Width, page.Height, page.Layout, limits, ref totalBytes);
		try
		{
			// The intermediate buffers of the decode are alive together with the pixels, so they count against the limit.
			if (totalBytes + TransientBytes(page, limits) > limits.MaxTotalBytes)
			{
				throw new InvalidDataException("The image is larger than the decoder limits.");
			}

			if (page.DpiX > 0)
			{
				output.DpiX = page.DpiX;
				output.DpiY = page.DpiY;
			}

			if (PixelLayoutInfo.IsIndexed(page.Layout))
			{
				uint[] palette = page.Palette ?? GreyPalette(page.Bits);
				output.Palette = (uint[])palette.Clone();
				output.PaletteFlags = Palettes.DescribeFlags(palette);
			}

			var decoder = new TiffPageDecoder(page, limits);
			if (page.Compression == TiffCompression.Jpeg)
			{
				decoder.DecodeJpeg(output);
			}
			else
			{
				decoder.DecodeChunks(output);
			}

			return output;
		}
		catch
		{
			output.Release();
			throw;
		}
	}

	/// <summary>Returns the size of the buffers a page decode allocates besides its pixels, which are all alive at once.</summary>
	/// <param name="p">The page.</param>
	/// <param name="limits">The limits.</param>
	/// <returns>The bytes.</returns>
	private static long TransientBytes(TiffPage p, CodecLimits limits)
	{
		if (p.Compression == TiffCompression.Jpeg)
		{
			// The decoder of a chunk is bounded by the limits DecodeJpeg gives it.
			return Math.Min((long)(p.ChunkWidth + 32) * (p.ChunkHeight + 32) * 4, limits.MaxTotalBytes);
		}

		long bytes = Math.Max(1, p.ChunkBytes(p.ChunkWidth, p.ChunkHeight)) * p.Planes;
		if (p.Planar)
		{
			bytes += ((((long)p.ChunkWidth * p.Samples * p.Bits) + 7) / 8);
		}

		return bytes;
	}

	/// <summary>Creates the grey palette of a bit depth (2, 4, 16 or 256 entries, black first).</summary>
	/// <param name="bits">The bits per sample.</param>
	/// <returns>The palette.</returns>
	internal static uint[] GreyPalette(int bits)
	{
		int n = 1 << Math.Min(bits, 8);
		var palette = new uint[n];
		for (int i = 0; i < n; i++)
		{
			uint v = (uint)(i * 255 / (n - 1));
			palette[i] = 0xFF000000u | (v << 16) | (v << 8) | v;
		}

		return palette;
	}

	private static byte[] CreateBitReverse()
	{
		var table = new byte[256];
		for (int i = 0; i < 256; i++)
		{
			int r = 0;
			for (int b = 0; b < 8; b++)
			{
				r |= ((i >> b) & 1) << (7 - b);
			}

			table[i] = (byte)r;
		}

		return table;
	}

	private static int Inflate(byte[] source, int offset, int length, Span<byte> destination)
	{
		int total = 0;
		try
		{
			using var input = new MemoryStream(source, offset, length, writable: false);
			using var z = new ZLibStream(input, CompressionMode.Decompress);
			while (total < destination.Length)
			{
				int n = z.Read(destination.Slice(total));
				if (n <= 0)
				{
					break;
				}

				total += n;
			}
		}
		catch (InvalidDataException)
		{
			// Keep what was decoded.
		}
		catch (IOException)
		{
			// Keep what was decoded.
		}

		return total;
	}

	private int ChunkIndex(int plane, int cy, int cx) => (((plane * this.page.ChunksDown) + cy) * this.page.ChunksAcross) + cx;

	/// <summary>Gets the compressed bytes of a chunk, clamped to the file (empty when the offset is outside it).</summary>
	private (int Offset, int Length) Source(int index, long expected)
	{
		long offset = this.page.Offsets[index];
		if (offset >= this.dataLength)
		{
			return (0, 0);
		}

		long count;
		if (this.page.ByteCounts != null && this.page.ByteCounts[index] != 0)
		{
			count = this.page.ByteCounts[index];
		}
		else
		{
			count = this.page.Compression == TiffCompression.None ? expected : this.dataLength - offset;
		}

		return ((int)offset, (int)Math.Min(count, this.dataLength - offset));
	}

	/// <summary>
	/// Decompresses chunk <paramref name="index"/> and returns its bytes: either a slice of the file (uncompressed data
	/// needing no fix-up) or <paramref name="buffer"/>, filled to exactly <paramref name="expected"/> bytes.
	/// </summary>
	private ReadOnlySpan<byte> Chunk(int index, int width, int rows, int expected, byte[] buffer)
	{
		TiffPage p = this.page;
		(int offset, int length) = this.Source(index, expected);
		bool swap = p.Bits == 16 && !p.Directory.LittleEndian;
		if (p.Compression == TiffCompression.None && !p.ReversedBits && !swap && !p.HorizontalPredictor && length >= expected)
		{
			return this.data.AsSpan(offset, expected);
		}

		byte[] source = this.data;
		if (p.ReversedBits && length > 0)
		{
			if (this.reversed == null || this.reversed.Length < length)
			{
				this.reversed = new byte[length];
			}

			for (int i = 0; i < length; i++)
			{
				this.reversed[i] = BitReverse[this.data[offset + i]];
			}

			source = this.reversed;
			offset = 0;
		}

		Span<byte> destination = buffer.AsSpan(0, expected);
		ReadOnlySpan<byte> compressed = source.AsSpan(offset, length);
		int produced;
		switch (p.Compression)
		{
			case TiffCompression.None:
				produced = Math.Min(length, expected);
				compressed.Slice(0, produced).CopyTo(destination);
				break;
			case TiffCompression.PackBits:
				produced = TiffPackBits.Decode(compressed, destination);
				break;
			case TiffCompression.Lzw:
				produced = TiffLzw.Decode(compressed, destination);
				break;
			case TiffCompression.AdobeDeflate:
			case TiffCompression.Deflate:
				produced = Inflate(source, offset, length, destination);
				break;
			default:
			{
				destination.Clear();
				TiffFaxMode mode = p.Compression switch
				{
					TiffCompression.CcittRle => TiffFaxMode.ModifiedHuffman,
					TiffCompression.CcittT4 => TiffFaxMode.Group3,
					_ => TiffFaxMode.Group4,
				};
				TiffFax.Decode(compressed, destination, width, rows, p.RowBytes(width), mode, (p.T4Options & 1) != 0);
				produced = expected;
				break;
			}
		}

		if (produced < expected)
		{
			destination.Slice(produced).Clear();
		}

		if (swap)
		{
			Span<ushort> samples = MemoryMarshal.Cast<byte, ushort>(destination.Slice(0, expected & ~1));
			for (int i = 0; i < samples.Length; i++)
			{
				samples[i] = (ushort)((samples[i] >> 8) | (samples[i] << 8));
			}
		}

		if (p.HorizontalPredictor)
		{
			this.UndoPredictor(destination, width, rows);
		}

		return destination;
	}

	private void UndoPredictor(Span<byte> chunk, int width, int rows)
	{
		int stride = this.page.SamplesPerChunk;
		int rowBytes = this.page.RowBytes(width);
		for (int y = 0; y < rows; y++)
		{
			Span<byte> row = chunk.Slice(y * rowBytes, rowBytes);
			if (this.page.Bits == 8)
			{
				for (int i = stride; i < row.Length; i++)
				{
					row[i] += row[i - stride];
				}
			}
			else
			{
				Span<ushort> samples = MemoryMarshal.Cast<byte, ushort>(row);
				for (int i = stride; i < samples.Length; i++)
				{
					samples[i] += samples[i - stride];
				}
			}
		}
	}

	private void DecodeChunks(PixelBuffer output)
	{
		TiffPage p = this.page;
		int maxExpected = (int)p.ChunkBytes(p.ChunkWidth, p.ChunkHeight);
		int planes = p.Planes;
		byte[][] buffers = new byte[planes][];
		for (int i = 0; i < planes; i++)
		{
			buffers[i] = ArrayBuffers<byte>.Rent(Math.Max(1, maxExpected));
		}

		int chunkyRowBytes = checked((int)((((long)p.ChunkWidth * p.Samples * p.Bits) + 7) / 8));
		byte[]? interleaved = p.Planar ? ArrayBuffers<byte>.Rent(chunkyRowBytes) : null;
		try
		{
			for (int cy = 0; cy < p.ChunksDown; cy++)
			{
				int y0 = cy * p.ChunkHeight;
				int visibleRows = Math.Min(p.ChunkHeight, p.Height - y0);
				int rows = p.Tiled ? p.ChunkHeight : visibleRows;
				for (int cx = 0; cx < p.ChunksAcross; cx++)
				{
					int x0 = cx * p.ChunkWidth;
					int visibleWidth = Math.Min(p.ChunkWidth, p.Width - x0);
					int expected = (int)p.ChunkBytes(p.ChunkWidth, rows);
					if (p.IsYCbCrUnits)
					{
						ReadOnlySpan<byte> units = this.Chunk(this.ChunkIndex(0, cy, cx), p.ChunkWidth, rows, expected, buffers[0]);
						this.converter.ConvertYCbCr(units, p.ChunkWidth, output, x0, y0, visibleWidth, visibleRows);
						continue;
					}

					int rowBytes = p.RowBytes(p.ChunkWidth);
					if (!p.Planar)
					{
						ReadOnlySpan<byte> chunk = this.Chunk(this.ChunkIndex(0, cy, cx), p.ChunkWidth, rows, expected, buffers[0]);
						for (int r = 0; r < visibleRows; r++)
						{
							this.converter.Convert(chunk.Slice(r * rowBytes, rowBytes), visibleWidth, output, y0 + r, x0);
						}

						continue;
					}

					// Planar: decode every plane of this position, then interleave row by row.
					for (int s = 0; s < planes; s++)
					{
						ReadOnlySpan<byte> plane = this.Chunk(this.ChunkIndex(s, cy, cx), p.ChunkWidth, rows, expected, buffers[s]);
						if (!plane.Overlaps(buffers[s]))
						{
							plane.CopyTo(buffers[s]);
						}
					}

					for (int r = 0; r < visibleRows; r++)
					{
						Span<byte> row = interleaved.AsSpan(0, chunkyRowBytes);
						this.Interleave(buffers, r * rowBytes, visibleWidth, row);
						this.converter.Convert(row, visibleWidth, output, y0 + r, x0);
					}
				}
			}
		}
		finally
		{
			foreach (byte[] buffer in buffers)
			{
				ArrayBuffers<byte>.Return(buffer);
			}

			if (interleaved != null)
			{
				ArrayBuffers<byte>.Return(interleaved);
			}
		}
	}

	private void Interleave(byte[][] planes, int offset, int count, Span<byte> row)
	{
		int samples = planes.Length;
		switch (this.page.Bits)
		{
			case 8:
				for (int s = 0; s < samples; s++)
				{
					byte[] plane = planes[s];
					for (int i = 0; i < count; i++)
					{
						row[(i * samples) + s] = plane[offset + i];
					}
				}

				break;
			case 16:
			{
				Span<ushort> target = MemoryMarshal.Cast<byte, ushort>(row);
				for (int s = 0; s < samples; s++)
				{
					ReadOnlySpan<ushort> plane = MemoryMarshal.Cast<byte, ushort>(planes[s].AsSpan(offset, count * 2));
					for (int i = 0; i < count; i++)
					{
						target[(i * samples) + s] = plane[i];
					}
				}

				break;
			}

			default:
			{
				int bits = this.page.Bits;
				row.Clear();
				for (int s = 0; s < samples; s++)
				{
					ReadOnlySpan<byte> plane = planes[s].AsSpan(offset);
					for (int i = 0; i < count; i++)
					{
						int value = TiffRowConverter.ReadSample(plane, i, bits);
						int bit = ((i * samples) + s) * bits;
						row[bit >> 3] |= (byte)(value << (8 - bits - (bit & 7)));
					}
				}

				break;
			}
		}
	}

	private void DecodeJpeg(PixelBuffer output)
	{
		TiffPage p = this.page;
		ReadOnlySpan<byte> tables = default;
		if (p.JpegTables is TiffEntry t)
		{
			tables = p.Directory.Raw(t);
			if (tables.Length >= 2 && tables[0] == 0xFF && tables[1] == 0xD8)
			{
				tables = tables.Slice(2);
			}

			if (tables.Length >= 2 && tables[^2] == 0xFF && tables[^1] == 0xD9)
			{
				tables = tables.Slice(0, tables.Length - 2);
			}
		}

		// A JPEG frame of a chunk may not be larger than the chunk (rounded up to whole MCUs).
		int maxSide = Math.Max(p.ChunkWidth, p.ChunkHeight) + 32;
		var chunkLimits = new CodecLimits
		{
			MaxDimension = Math.Min(maxSide, this.limits.MaxDimension),
			MaxPixels = Math.Min((long)(p.ChunkWidth + 32) * (p.ChunkHeight + 32), this.limits.MaxPixels),
			MaxFrames = 1,
			MaxTotalBytes = Math.Min((long)(p.ChunkWidth + 32) * (p.ChunkHeight + 32) * 4, this.limits.MaxTotalBytes),
		};

		using var stream = new MemoryStream();
		for (int cy = 0; cy < p.ChunksDown; cy++)
		{
			int y0 = cy * p.ChunkHeight;
			int visibleRows = Math.Min(p.ChunkHeight, p.Height - y0);
			for (int cx = 0; cx < p.ChunksAcross; cx++)
			{
				int x0 = cx * p.ChunkWidth;
				int visibleWidth = Math.Min(p.ChunkWidth, p.Width - x0);
				(int offset, int length) = this.Source(this.ChunkIndex(0, cy, cx), 0);
				if (length < 4)
				{
					continue;
				}

				ReadOnlySpan<byte> chunk = this.data.AsSpan(offset, length);
				if (chunk[0] == 0xFF && chunk[1] == 0xD8)
				{
					chunk = chunk.Slice(2);
				}

				stream.SetLength(0);
				stream.Write(StartOfImage);
				if (p.Photometric == TiffPhotometric.Rgb)
				{
					// Adobe APP14 with transform 0: the components are RGB, not YCbCr (TIFF Technical Note 2).
					stream.Write(AdobeRgbSegment);
				}

				stream.Write(tables);
				stream.Write(chunk);
				PixelBuffer pixels;
				try
				{
					DecodedImage image = JpegDecoder.Decode(stream.GetBuffer(), (int)stream.Length, chunkLimits, out _);
					pixels = image.Frames[0].Pixels;
				}
				catch (InvalidDataException)
				{
					// A damaged tile stays black.
					continue;
				}

				this.CopyJpegPixels(pixels, output, x0, y0, visibleWidth, visibleRows);
			}
		}
	}

	private void CopyJpegPixels(PixelBuffer source, PixelBuffer output, int x0, int y0, int width, int rows)
	{
		width = Math.Min(width, source.Width);
		rows = Math.Min(rows, source.Height);
		PaletteMapper? mapper = PixelLayoutInfo.IsIndexed(output.Layout) && source.Layout != output.Layout ? new PaletteMapper(output.Palette) : null;
		bool invert = this.page.Photometric == TiffPhotometric.WhiteIsZero && output.Layout == PixelLayout.Format8bppIndexed;
		for (int r = 0; r < rows; r++)
		{
			Span<byte> target = output.Row(y0 + r);
			PixelConverter.ConvertRow(source.Layout, source.Row(r), 0, source.PaletteSpan, output.Layout, target, x0, mapper, width);
			if (invert)
			{
				Span<byte> part = target.Slice(x0, width);
				for (int i = 0; i < part.Length; i++)
				{
					part[i] = (byte)~part[i];
				}
			}
		}
	}
}
