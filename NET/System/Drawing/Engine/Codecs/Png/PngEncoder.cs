// Copyright (c) Ice Tea Group LLC.

using System.Buffers;
using System.Buffers.Binary;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Pixels;
using System.IO.Compression;
using System.Text;

namespace System.Drawing.Engine.Codecs.Png;

/// <summary>
/// PNG encoder (W3C PNG 3rd edition) for every <see cref="PixelLayout"/> except Format16bppGrayScale.
/// </summary>
/// <remarks>
/// Layout → PNG: 1/4/8bpp indexed → indexed-colour of that depth with PLTE and, when an entry is not opaque, tRNS;
/// 24bpp, 32bppRgb, 16bpp 555/565 → truecolour 8-bit; 32bppArgb, 32bppPArgb (unpremultiplied), 16bpp 1555 →
/// truecolour with alpha 8-bit (always, even when opaque: GDI+ parity: unverified); 48bpp → truecolour 16-bit;
/// 64bppArgb/PArgb → truecolour with alpha 16-bit (wide samples converted with <see cref="WideSamples"/>).
/// <c>Image.Save</c> with <c>ImageFormat.Icon</c> also lands here: GDI+ has no ICO encoder and, as documented for
/// <c>Image.Save</c>, uses the PNG encoder when no encoder exists for the format.
/// </remarks>
internal static partial class PngEncoder
{
	/// <summary>Encodes a pixel buffer as PNG.</summary>
	/// <param name="pixels">The pixels.</param>
	/// <param name="output">The stream to write to.</param>
	/// <param name="options">The options, or <c>null</c> for the defaults.</param>
	public static void Encode(PixelBuffer pixels, Stream output, PngEncoderOptions? options = null)
	{
		Arguments.ThrowIfNull(pixels);
		Arguments.ThrowIfNull(output);
		options ??= PngEncoderOptions.Default;
		WriteHeader(pixels, output, options);
		using (DataStream idat = new(output, Math.Max(1, options.MaxIdatSize)))
		{
			WriteImageData(pixels, idat, options);
		}

		PngFormat.WriteChunk(output, PngFormat.IEND, default);
	}

	/// <summary>Encodes a pixel buffer as a PNG byte array.</summary>
	/// <param name="pixels">The pixels.</param>
	/// <param name="options">The options, or <c>null</c> for the defaults.</param>
	/// <returns>The PNG file.</returns>
	public static byte[] Encode(PixelBuffer pixels, PngEncoderOptions? options = null)
	{
		using PooledOutputStream stream = new();
		Encode(pixels, stream, options);
		return stream.ToArray();
	}

	/// <summary>Writes the signature and the chunks before the image data.</summary>
	private static void WriteHeader(PixelBuffer pixels, Stream output, PngEncoderOptions options)
	{
		(int colorType, int depth) = Target(pixels.Layout);
		output.Write(PngFormat.Signature);
		Span<byte> ihdr = stackalloc byte[13];
		BinaryPrimitives.WriteInt32BigEndian(ihdr, pixels.Width);
		BinaryPrimitives.WriteInt32BigEndian(ihdr.Slice(4), pixels.Height);
		ihdr[8] = (byte)depth;
		ihdr[9] = (byte)colorType;
		ihdr[10] = 0;
		ihdr[11] = 0;
		ihdr[12] = 0;
		PngFormat.WriteChunk(output, PngFormat.IHDR, ihdr);

		if (options.Gamma is double gamma && gamma > 0)
		{
			Span<byte> g = stackalloc byte[4];
			BinaryPrimitives.WriteUInt32BigEndian(g, (uint)MathCompat.Clamp(Math.Round(gamma * 100000), 1, int.MaxValue));
			PngFormat.WriteChunk(output, PngFormat.Gama, g);
		}

		if (colorType == PngFormat.ColorPalette)
		{
			WritePalette(output, pixels, depth);
		}

		if (options.WriteResolution && pixels.DpiX > 0 && pixels.DpiY > 0 && MathCompat.IsFinite(pixels.DpiX) && MathCompat.IsFinite(pixels.DpiY))
		{
			Span<byte> phys = stackalloc byte[9];
			BinaryPrimitives.WriteUInt32BigEndian(phys, (uint)Math.Min(Math.Round(pixels.DpiX / 0.0254), int.MaxValue));
			BinaryPrimitives.WriteUInt32BigEndian(phys.Slice(4), (uint)Math.Min(Math.Round(pixels.DpiY / 0.0254), int.MaxValue));
			phys[8] = 1;
			PngFormat.WriteChunk(output, PngFormat.Phys, phys);
		}

		if (options.Properties != null)
		{
			WriteText(output, options.Properties);
		}
	}

	/// <summary>Writes the filtered and compressed scanlines (the zlib stream of the IDAT or fdAT chunks).</summary>
	private static void WriteImageData(PixelBuffer pixels, Stream output, PngEncoderOptions options)
	{
		(int colorType, int depth) = Target(pixels.Layout);
		int channels = PngFormat.Channels(colorType);
		int bitsPerPixel = channels * depth;
		int bpp = Math.Max(1, bitsPerPixel / 8);
		int rowBytes = checked((int)((((long)pixels.Width * bitsPerPixel) + 7) / 8));
		PngFilterStrategy strategy = options.Filter;
		if (strategy == PngFilterStrategy.Adaptive && (colorType == PngFormat.ColorPalette || depth < 8))
		{
			strategy = PngFilterStrategy.None;
		}

		using ZLibStream zlib = Zlib.CreateCompressor(output, options.Level, leaveOpen: true);

		// one rented scratch buffer: two raw rows (current and previous), each preceded by zero padding for the
		// filters' left neighbours, then the filtered candidates.
		const int Pad = PngFilters.Padding;
		int slot = checked(Pad + rowBytes);
		int scratchSize = checked((2 * slot) + ((strategy == PngFilterStrategy.Adaptive ? 4 : 1) * rowBytes));
		byte[] scratch = ArrayBuffers<byte>.Rent(scratchSize);
		scratch.AsSpan(0, 2 * slot).Clear();
		Span<byte> buffer = scratch.AsSpan(0, 2 * slot);
		Span<byte> candidates = scratch.AsSpan(2 * slot, scratchSize - (2 * slot));
		Span<byte> filterByte = stackalloc byte[1];
		Span<long> sums = stackalloc long[5];
		for (int y = 0; y < pixels.Height; y++)
		{
			Span<byte> current = buffer.Slice((y & 1) * slot, slot);
			Span<byte> previous = buffer.Slice(((y + 1) & 1) * slot, slot);
			ToRaw(pixels, y, current.Slice(Pad));
			ReadOnlySpan<byte> data;
			if (strategy == PngFilterStrategy.Adaptive)
			{
				PngFilters.FilterAll(current, previous, bpp, candidates, sums);
				int best = 0;
				for (int f = 1; f <= 4; f++)
				{
					if (sums[f] < sums[best])
					{
						best = f;
					}
				}

				filterByte[0] = (byte)best;
				data = best == 0 ? current.Slice(Pad) : candidates.Slice((best - 1) * rowBytes, rowBytes);
			}
			else
			{
				int f = (int)strategy - 1;
				filterByte[0] = (byte)f;
				PngFilters.Filter(f, current.Slice(Pad), previous.Slice(Pad), bpp, candidates);
				data = candidates.Slice(0, rowBytes);
			}

			zlib.Write(filterByte);
			zlib.Write(data);
		}

		ArrayBuffers<byte>.Return(scratch);
	}

	private static (int ColorType, int Depth) Target(PixelLayout layout) => layout switch
	{
		PixelLayout.Format1bppIndexed => (PngFormat.ColorPalette, 1),
		PixelLayout.Format4bppIndexed => (PngFormat.ColorPalette, 4),
		PixelLayout.Format8bppIndexed => (PngFormat.ColorPalette, 8),
		PixelLayout.Format16bppRgb555 or PixelLayout.Format16bppRgb565 => (PngFormat.ColorRgb, 8),
		PixelLayout.Format24bppRgb or PixelLayout.Format32bppRgb => (PngFormat.ColorRgb, 8),
		PixelLayout.Format16bppArgb1555 or PixelLayout.Format32bppArgb or PixelLayout.Format32bppPArgb => (PngFormat.ColorRgba, 8),
		PixelLayout.Format48bppRgb => (PngFormat.ColorRgb, 16),
		PixelLayout.Format64bppArgb or PixelLayout.Format64bppPArgb => (PngFormat.ColorRgba, 16),
		_ => throw new NotSupportedException($"PNG encoding of {layout} is not supported."),
	};

	private static void WritePalette(Stream output, PixelBuffer pixels, int depth)
	{
		uint[] palette = pixels.Palette ?? throw new InvalidOperationException("Indexed pixels need a palette.");
		int count = MathCompat.Clamp(palette.Length, 1, 1 << depth);
		byte[] plte = new byte[count * 3];
		int alphaCount = 0;
		for (int i = 0; i < count; i++)
		{
			uint c = i < palette.Length ? palette[i] : 0xFF000000u;
			plte[i * 3] = (byte)(c >> 16);
			plte[(i * 3) + 1] = (byte)(c >> 8);
			plte[(i * 3) + 2] = (byte)c;
			if ((c >> 24) != 0xFF)
			{
				alphaCount = i + 1;
			}
		}

		PngFormat.WriteChunk(output, PngFormat.PLTE, plte);
		if (alphaCount > 0)
		{
			byte[] trns = new byte[alphaCount];
			for (int i = 0; i < alphaCount; i++)
			{
				trns[i] = (byte)(palette[i] >> 24);
			}

			PngFormat.WriteChunk(output, PngFormat.Trns, trns);
		}
	}

	private static void WriteText(Stream output, IReadOnlyList<PropertyEntry> properties)
	{
		foreach (PropertyEntry p in properties)
		{
			string? keyword = p.Id switch
			{
				PropertyTags.ImageTitle => "Title",
				PropertyTags.Artist => "Author",
				PropertyTags.ImageDescription => "Description",
				PropertyTags.Copyright => "Copyright",
				PropertyTags.SoftwareUsed => "Software",
				PropertyTags.EquipModel => "Source",
				_ => null,
			};
			if (keyword == null || p.Type != PropertyTags.TypeAscii || p.Value == null)
			{
				continue;
			}

			ReadOnlySpan<byte> text = p.Value;
			int nul = text.IndexOf((byte)0);
			if (nul >= 0)
			{
				text = text.Slice(0, nul);
			}

			byte[] chunk = new byte[keyword.Length + 1 + text.Length];
			RuntimeCompat.Latin1.GetBytes(keyword, chunk);
			text.CopyTo(chunk.AsSpan(keyword.Length + 1));
			PngFormat.WriteChunk(output, PngFormat.Text, chunk);
		}
	}

	// converts row y of the buffer to raw PNG samples.
	private static void ToRaw(PixelBuffer pixels, int y, Span<byte> raw)
	{
		ReadOnlySpan<byte> src = pixels.Row(y);
		int width = pixels.Width;
		switch (pixels.Layout)
		{
			case PixelLayout.Format1bppIndexed:
			case PixelLayout.Format4bppIndexed:
			case PixelLayout.Format8bppIndexed:
				src.CopyTo(raw);
				break;

			case PixelLayout.Format16bppRgb555:
			case PixelLayout.Format16bppRgb565:
			case PixelLayout.Format16bppArgb1555:
			{
				bool is565 = pixels.Layout == PixelLayout.Format16bppRgb565;
				bool alpha = pixels.Layout == PixelLayout.Format16bppArgb1555;
				int size = alpha ? 4 : 3;
				for (int x = 0; x < width; x++)
				{
					int v = BinaryPrimitives.ReadUInt16LittleEndian(src.Slice(x * 2));
					int r, g, b;
					if (is565)
					{
						r = (v >> 11) & 31;
						g = (v >> 5) & 63;
						b = v & 31;
						g = (g << 2) | (g >> 4);
					}
					else
					{
						r = (v >> 10) & 31;
						g = (v >> 5) & 31;
						b = v & 31;
						g = (g << 3) | (g >> 2);
					}

					Span<byte> o = raw.Slice(x * size);
					o[0] = (byte)((r << 3) | (r >> 2));
					o[1] = (byte)g;
					o[2] = (byte)((b << 3) | (b >> 2));
					if (alpha)
					{
						o[3] = (v & 0x8000) != 0 ? (byte)255 : (byte)0;
					}
				}

				break;
			}

			case PixelLayout.Format24bppRgb:
				ChannelSwap.Swap24(src, raw, width);
				break;

			case PixelLayout.Format32bppRgb:
				for (int x = 0; x < width; x++)
				{
					raw[x * 3] = src[(x * 4) + 2];
					raw[(x * 3) + 1] = src[(x * 4) + 1];
					raw[(x * 3) + 2] = src[x * 4];
				}

				break;

			case PixelLayout.Format32bppArgb:
				ChannelSwap.Swap32(src, raw, width);
				break;

			case PixelLayout.Format32bppPArgb:
				for (int o = 0; o < width * 4; o += 4)
				{
					int a = src[o + 3];
					raw[o] = Unpremultiply(src[o + 2], a);
					raw[o + 1] = Unpremultiply(src[o + 1], a);
					raw[o + 2] = Unpremultiply(src[o], a);
					raw[o + 3] = (byte)a;
				}

				break;

			case PixelLayout.Format48bppRgb:
				for (int x = 0; x < width; x++)
				{
					ReadOnlySpan<byte> s = src.Slice(x * 6);
					Span<byte> o = raw.Slice(x * 6);
					BinaryPrimitives.WriteUInt16BigEndian(o, WideSamples.WideToColor16(BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(4))));
					BinaryPrimitives.WriteUInt16BigEndian(o.Slice(2), WideSamples.WideToColor16(BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(2))));
					BinaryPrimitives.WriteUInt16BigEndian(o.Slice(4), WideSamples.WideToColor16(BinaryPrimitives.ReadUInt16LittleEndian(s)));
				}

				break;

			case PixelLayout.Format64bppArgb:
			case PixelLayout.Format64bppPArgb:
			{
				bool premultiplied = pixels.Layout == PixelLayout.Format64bppPArgb;
				for (int x = 0; x < width; x++)
				{
					ReadOnlySpan<byte> s = src.Slice(x * 8);
					Span<byte> o = raw.Slice(x * 8);
					int a = Math.Min((int)BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(6)), WideSamples.One);
					int b = BinaryPrimitives.ReadUInt16LittleEndian(s);
					int g = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(2));
					int r = BinaryPrimitives.ReadUInt16LittleEndian(s.Slice(4));
					if (premultiplied)
					{
						r = a == 0 ? 0 : Math.Min(WideSamples.One, ((r * WideSamples.One) + (a / 2)) / a);
						g = a == 0 ? 0 : Math.Min(WideSamples.One, ((g * WideSamples.One) + (a / 2)) / a);
						b = a == 0 ? 0 : Math.Min(WideSamples.One, ((b * WideSamples.One) + (a / 2)) / a);
					}

					BinaryPrimitives.WriteUInt16BigEndian(o, WideSamples.WideToColor16((ushort)r));
					BinaryPrimitives.WriteUInt16BigEndian(o.Slice(2), WideSamples.WideToColor16((ushort)g));
					BinaryPrimitives.WriteUInt16BigEndian(o.Slice(4), WideSamples.WideToColor16((ushort)b));
					BinaryPrimitives.WriteUInt16BigEndian(o.Slice(6), WideSamples.WideToAlpha((ushort)a));
				}

				break;
			}

			default:
				throw new NotSupportedException();
		}
	}

	private static byte Unpremultiply(int c, int a) => a == 0 ? (byte)0 : (byte)Math.Min(255, ((c * 255) + (a / 2)) / a);

	/// <summary>
	/// A write-only stream that frames the bytes written to it as IDAT chunks, or as the fdAT chunks of an animation
	/// frame, which start with a sequence number.
	/// </summary>
	private sealed class DataStream : Stream
	{
		private readonly Stream output;
		private readonly byte[] buffer;
		private readonly int start;
		private readonly int size;
		private int count;
		private bool disposed;

		/// <param name="output">The file.</param>
		/// <param name="chunkSize">The largest number of image data bytes in a chunk.</param>
		/// <param name="sequence">The sequence number of the first fdAT chunk, or <c>null</c> to write IDAT chunks.</param>
		public DataStream(Stream output, int chunkSize, uint? sequence = null)
		{
			this.output = output;
			this.start = sequence == null ? 0 : 4;
			this.size = checked(this.start + chunkSize);
			this.buffer = ArrayBuffers<byte>.Rent(this.size);
			this.count = this.start;
			this.Sequence = sequence;
		}

		/// <summary>Gets the sequence number of the next fdAT chunk.</summary>
		public uint? Sequence { get; private set; }

		public override bool CanRead => false;

		public override bool CanSeek => false;

		public override bool CanWrite => true;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override void Write(byte[] buffer, int offset, int count) => this.Write(buffer.AsSpan(offset, count));

#if NET
		public override void Write(ReadOnlySpan<byte> data)
#else
		public void Write(ReadOnlySpan<byte> data)
#endif
		{
			while (data.Length > 0)
			{
				int n = Math.Min(data.Length, this.size - this.count);
				data.Slice(0, n).CopyTo(this.buffer.AsSpan(this.count));
				this.count += n;
				data = data.Slice(n);
				if (this.count == this.size)
				{
					this.FlushChunk();
				}
			}
		}

		public override void Flush()
		{
		}

		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		protected override void Dispose(bool disposing)
		{
			if (disposing && !this.disposed)
			{
				this.disposed = true;
				this.FlushChunk();
				ArrayBuffers<byte>.Return(this.buffer);
			}

			base.Dispose(disposing);
		}

		/// <summary>Writes the buffered bytes as a chunk.</summary>
		public void FlushChunk()
		{
			if (this.count > this.start)
			{
				if (this.Sequence is uint sequence)
				{
					BinaryPrimitives.WriteUInt32BigEndian(this.buffer, sequence);
					this.Sequence = sequence + 1;
				}

				PngFormat.WriteChunk(this.output, this.Sequence == null ? PngFormat.IDAT : PngFormat.Fdat, this.buffer.AsSpan(0, this.count));
				this.count = this.start;
			}
		}
	}
}
