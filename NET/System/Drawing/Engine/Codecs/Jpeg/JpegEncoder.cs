// Copyright (c) Ice Tea Group LLC.

using System.Buffers;
using System.Buffers.Binary;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Pixels;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Intrinsics;
#endif

namespace System.Drawing.Engine.Codecs.Jpeg;

/// <summary>
/// Writes baseline sequential JPEG files (ITU-T T.81 annex F, Huffman coding, 8-bit samples) with a JFIF 1.01 APP0
/// segment carrying the resolution, an EXIF APP1 segment and an ICC APP2 segment built from the property items.
/// </summary>
internal static class JpegEncoder
{
	/// <summary>Encodes <paramref name="pixels"/> to <paramref name="stream"/>.</summary>
	/// <remarks>The file is written through a small pooled buffer: no copy of the whole file is held in memory.</remarks>
	public static void Encode(PixelBuffer pixels, Stream stream, JpegEncoderOptions? options = null)
	{
		Arguments.ThrowIfNull(pixels);
		Arguments.ThrowIfNull(stream);

		// The coefficient planes are pooled (they are large-object-heap arrays from about 200 × 200 pixels).
		List<EncoderComponent> rented = new(3);
		var output = new ByteWriter(stream);
		try
		{
			Encode(pixels, options, rented, output);
			output.FlushToStream();
		}
		finally
		{
			output.Release();
			foreach (EncoderComponent component in rented)
			{
				component.Release();
			}
		}
	}

	/// <summary>Encodes <paramref name="pixels"/> and returns the file bytes.</summary>
	public static byte[] Encode(PixelBuffer pixels, JpegEncoderOptions? options = null)
	{
		Arguments.ThrowIfNull(pixels);
		using var stream = new MemoryStream();
		Encode(pixels, stream, options);
		return stream.ToArray();
	}

	private static void Encode(PixelBuffer pixels, JpegEncoderOptions? options, List<EncoderComponent> rented, ByteWriter output)
	{
		Arguments.ThrowIfNull(pixels);
		options ??= new JpegEncoderOptions();
		if (options.RestartInterval is < 0 or > 65535)
		{
			throw new ArgumentOutOfRangeException(nameof(options), "Restart interval out of range.");
		}

		bool grey = options.Grayscale ?? JpegPixelReader.IsGrey(pixels);
		int hy = 1;
		int vy = 1;
		if (!grey)
		{
			hy = options.Subsampling == JpegChromaSubsampling.Ratio444 ? 1 : 2;
			vy = options.Subsampling == JpegChromaSubsampling.Ratio420 ? 2 : 1;
		}

		Span<ushort> luminance = stackalloc ushort[64];
		Span<ushort> chrominance = stackalloc ushort[64];
		QuantizationTable(options.LuminanceTable, JpegTables.LuminanceQuantization, options.Quality, luminance);
		QuantizationTable(options.ChrominanceTable, JpegTables.ChrominanceQuantization, options.Quality, chrominance);

		int width = pixels.Width;
		int height = pixels.Height;
		int mcusX = (width + (8 * hy) - 1) / (8 * hy);
		int mcusY = (height + (8 * vy) - 1) / (8 * vy);
		int componentCount = grey ? 1 : 3;

		// Forward DCT and quantization, one MCU row (band) at a time: the level-shifted float samples of a band are
		// padded to whole MCUs by replicating the last column and row, then chroma is box-filtered to its resolution.
		var components = new EncoderComponent[componentCount];
		for (int i = 0; i < componentCount; i++)
		{
			int h = i == 0 ? hy : 1;
			int v = i == 0 ? vy : 1;
			components[i] = new EncoderComponent(i + 1, h, v, i == 0 ? 0 : 1, mcusX * h, mcusY * v);
			rented.Add(components[i]);
		}

		var luma = new Plane(mcusX * hy * 8, vy * 8);
		Plane? cb = grey ? null : new Plane(luma.Width, luma.Height);
		Plane? cr = grey ? null : new Plane(luma.Width, luma.Height);
		Plane? cbSmall = grey ? null : new Plane(mcusX * 8, 8);
		Plane? crSmall = grey ? null : new Plane(mcusX * 8, 8);
		byte[] rowBuffer = ArrayPool<byte>.Shared.Rent(width * 3);
		try
		{
			for (int my = 0; my < mcusY; my++)
			{
				FillBand(pixels, my * luma.Height, luma, cb, cr, rowBuffer);
				JpegForwardDct.TransformBand(luma, luminance, components[0], my * vy);
				if (!grey)
				{
					Downsample(cb!, cbSmall!, hy, vy);
					Downsample(cr!, crSmall!, hy, vy);
					JpegForwardDct.TransformBand(cbSmall!, chrominance, components[1], my);
					JpegForwardDct.TransformBand(crSmall!, chrominance, components[2], my);
				}
			}
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(rowBuffer);
			luma.Release();
			cb?.Release();
			cr?.Release();
			cbSmall?.Release();
			crSmall?.Release();
		}

		// Huffman tables.
		var tables = new HuffmanCode[4];
		if (options.OptimizeHuffman)
		{
			var frequencies = new long[4][];
			for (int i = 0; i < 4; i++)
			{
				frequencies[i] = new long[257];
			}

			var counter = new EntropyWriter(null, frequencies);
			EncodeScan(counter, components, mcusX, mcusY, options.RestartInterval);
			for (int i = 0; i < 4; i++)
			{
				tables[i] = HuffmanCode.FromFrequencies(frequencies[i]);
			}
		}
		else
		{
			tables[0] = HuffmanCode.FromSpecification(JpegTables.DcLuminanceBits, JpegTables.DcLuminanceValues);
			tables[1] = HuffmanCode.FromSpecification(JpegTables.AcLuminanceBits, JpegTables.AcLuminanceValues);
			tables[2] = HuffmanCode.FromSpecification(JpegTables.DcChrominanceBits, JpegTables.DcChrominanceValues);
			tables[3] = HuffmanCode.FromSpecification(JpegTables.AcChrominanceBits, JpegTables.AcChrominanceValues);
		}

		output.Marker(JpegTables.SOI);
		WriteJfif(output, pixels);
		WriteMetadata(output, options.Properties);

		// DQT: both tables in zig-zag order.
		ReadOnlySpan<byte> zigzag = JpegTables.ZigZag;
		output.Marker(JpegTables.DQT);
		output.U16(2 + ((grey ? 1 : 2) * 65));
		for (int t = 0; t < (grey ? 1 : 2); t++)
		{
			Span<ushort> table = t == 0 ? luminance : chrominance;
			output.Byte((byte)t);
			for (int k = 0; k < 64; k++)
			{
				output.Byte((byte)table[zigzag[k]]);
			}
		}

		// SOF0.
		output.Marker(JpegTables.SOF0);
		output.U16(8 + (3 * componentCount));
		output.Byte(8);
		output.U16(height);
		output.U16(width);
		output.Byte((byte)componentCount);
		foreach (EncoderComponent c in components)
		{
			output.Byte((byte)c.Id);
			output.Byte((byte)((c.H << 4) | c.V));
			output.Byte((byte)c.Table);
		}

		// DHT.
		for (int t = 0; t < (grey ? 2 : 4); t++)
		{
			HuffmanCode code = tables[t];
			output.Marker(JpegTables.DHT);
			output.U16(2 + 1 + 16 + code.Values.Length);
			output.Byte((byte)(((t & 1) << 4) | (t >> 1)));
			output.Bytes(code.Bits);
			output.Bytes(code.Values);
		}

		if (options.RestartInterval > 0)
		{
			output.Marker(JpegTables.DRI);
			output.U16(4);
			output.U16(options.RestartInterval);
		}

		// SOS.
		output.Marker(JpegTables.SOS);
		output.U16(6 + (2 * componentCount));
		output.Byte((byte)componentCount);
		foreach (EncoderComponent c in components)
		{
			output.Byte((byte)c.Id);
			output.Byte((byte)((c.Table << 4) | c.Table));
		}

		output.Byte(0);
		output.Byte(63);
		output.Byte(0);

		var writer = new EntropyWriter(output, null) { Tables = tables };
		EncodeScan(writer, components, mcusX, mcusY, options.RestartInterval);
		writer.Flush();
		output.Marker(JpegTables.EOI);
	}

	private static void QuantizationTable(ushort[]? custom, ReadOnlySpan<byte> standard, int quality, Span<ushort> result)
	{
		if (custom is not null)
		{
			if (custom.Length != 64)
			{
				throw new ArgumentException("A quantization table has 64 entries.");
			}

			for (int i = 0; i < 64; i++)
			{
				result[i] = (ushort)MathCompat.Clamp((int)custom[i], 1, 255);
			}
		}
		else
		{
			JpegTables.ScaleQuantization(standard, quality, result);
		}
	}

	private static void WriteJfif(ByteWriter output, PixelBuffer pixels)
	{
		// JFIF 1.01 with the resolution in dots per inch.
		// GDI+ parity: unverified (JFIF version GDI+ writes and the rounding of fractional DPI).
		output.Marker(JpegTables.APP0);
		output.U16(16);
		output.Bytes("JFIF\0"u8);
		output.Byte(1);
		output.Byte(1);
		output.Byte(1);
		output.U16(Density(pixels.DpiX));
		output.U16(Density(pixels.DpiY));
		output.Byte(0);
		output.Byte(0);

		static int Density(float dpi) => MathCompat.IsFinite(dpi) ? MathCompat.Clamp((int)MathF.Round(dpi), 1, 65535) : 96;
	}

	private static void WriteMetadata(ByteWriter output, IReadOnlyList<PropertyEntry>? properties)
	{
		if (properties is null || properties.Count == 0)
		{
			return;
		}

		// EXIF in one APP1 segment (at most 65533 bytes); without the thumbnail when it does not fit, else dropped.
		byte[]? exif = JpegExif.Write(properties);
		if (exif is not null && exif.Length + 8 > 65533)
		{
			exif = JpegExif.Write(properties, includeThumbnail: false);
		}

		if (exif is not null && exif.Length + 8 <= 65533)
		{
			output.Marker(JpegTables.APP1);
			output.U16(2 + 6 + exif.Length);
			output.Bytes("Exif\0\0"u8);
			output.Bytes(exif);
		}

		// ICC profile in APP2 chunks of at most 65519 bytes (ICC.1 B.4).
		foreach (PropertyEntry p in properties)
		{
			if (p.Id != 0x8773 || p.Value is not { Length: > 0 })
			{
				continue;
			}

			const int ChunkSize = 65519;
			int chunks = (p.Value.Length + ChunkSize - 1) / ChunkSize;
			if (chunks > 255)
			{
				break;
			}

			for (int i = 0; i < chunks; i++)
			{
				int offset = i * ChunkSize;
				int length = Math.Min(ChunkSize, p.Value.Length - offset);
				output.Marker(JpegTables.APP2);
				output.U16(2 + 14 + length);
				output.Bytes("ICC_PROFILE\0"u8);
				output.Byte((byte)(i + 1));
				output.Byte((byte)chunks);
				output.Bytes(p.Value.AsSpan(offset, length));
			}

			break;
		}
	}

	/// <summary>Fills the band of rows starting at <paramref name="top"/> (rows past the image repeat the last one).</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void FillBand(PixelBuffer pixels, int top, Plane luma, Plane? cb, Plane? cr, byte[] rgb)
	{
		int width = pixels.Width;
		int height = pixels.Height;
		for (int y = 0; y < luma.Height; y++)
		{
			int sy = Math.Min(top + y, height - 1);
			Span<float> l = luma.Row(y);
			if (cb is null)
			{
				JpegPixelReader.ReadGrey(pixels, sy, rgb.AsSpan(0, width));
				for (int x = 0; x < width; x++)
				{
					l[x] = (int)rgb[x] - 128f;
				}

				l[width..].Fill(l[width - 1]);
				continue;
			}

			Span<float> b = cb.Row(y);
			Span<float> r = cr!.Row(y);
			int step = JpegEncoderKernels.DirectStep(pixels.Layout);
			int done = 0;
			ReadOnlySpan<byte> source;
			if (step > 0)
			{
				source = pixels.Row(sy);
#if NET
				done = JpegEncoderKernels.BgrToYCbCr(source, step, l[..width], b, r);
#endif
			}
			else
			{
				JpegPixelReader.ReadRgb(pixels, sy, rgb);
				source = rgb;
				step = -3;
			}

			// The pixels left, read as B, G, R at step bytes (the row in place) or as R, G, B triples (the copy), through
			// references: the slices check the bounds once.
			int pixelBytes = Math.Abs(step);
			ref byte px = ref MemoryMarshal.GetReference(source.Slice(0, ((width - 1) * pixelBytes) + 3));
			ref float lp = ref MemoryMarshal.GetReference(l.Slice(0, width));
			ref float bp = ref MemoryMarshal.GetReference(b.Slice(0, width));
			ref float rp = ref MemoryMarshal.GetReference(r.Slice(0, width));
			int redAt = step > 0 ? 2 : 0, blueAt = 2 - redAt;
			for (int x = done; x < width; x++)
			{
				// JFIF 1.02 RGB to YCbCr; the level shift of T.81 A.3.1 is applied to all three.
				ref byte p = ref Unsafe.Add(ref px, x * pixelBytes);
				float red = (int)Unsafe.Add(ref p, redAt);
				float green = (int)Unsafe.Add(ref p, 1);
				float blue = (int)Unsafe.Add(ref p, blueAt);
				Unsafe.Add(ref lp, x) = (0.299f * red) + (0.587f * green) + (0.114f * blue) - 128f;
				Unsafe.Add(ref bp, x) = (-0.168736f * red) - (0.331264f * green) + (0.5f * blue);
				Unsafe.Add(ref rp, x) = (0.5f * red) - (0.418688f * green) - (0.081312f * blue);
			}

			l[width..].Fill(l[width - 1]);
			b[width..].Fill(b[width - 1]);
			r[width..].Fill(r[width - 1]);
		}
	}

	/// <summary>Box-filters <paramref name="source"/> by <paramref name="h"/> × <paramref name="v"/> into <paramref name="result"/>.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void Downsample(Plane source, Plane result, int h, int v)
	{
		float scale = 1f / (h * v);
		for (int y = 0; y < result.Height; y++)
		{
			Span<float> o = result.Row(y);
			if (h == 1 && v == 1)
			{
				source.Row(y).CopyTo(o);
				continue;
			}

			if (h == 2)
			{
				// With v = 1 the same row is passed twice: four terms either way.
				JpegEncoderKernels.Downsample2(source.Row(y * v), source.Row((y * v) + v - 1), o, 0.25f);
				continue;
			}

			for (int x = 0; x < result.Width; x++)
			{
				float sum = 0;
				for (int dy = 0; dy < v; dy++)
				{
					Span<float> s = source.Row((y * v) + dy);
					for (int dx = 0; dx < h; dx++)
					{
						sum += s[(x * h) + dx];
					}
				}

				o[x] = sum * scale;
			}
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void EncodeScan(EntropyWriter writer, EncoderComponent[] components, int mcusX, int mcusY, int restartInterval)
	{
		foreach (EncoderComponent c in components)
		{
			c.Predictor = 0;
		}

		int mcu = 0;
		int restarts = 0;
		for (int my = 0; my < mcusY; my++)
		{
			for (int mx = 0; mx < mcusX; mx++)
			{
				if (restartInterval > 0 && mcu > 0 && mcu % restartInterval == 0)
				{
					writer.Restart(restarts++ & 7);
					foreach (EncoderComponent c in components)
					{
						c.Predictor = 0;
					}
				}

				foreach (EncoderComponent c in components)
				{
					for (int v = 0; v < c.V; v++)
					{
						for (int h = 0; h < c.H; h++)
						{
							writer.Block(c, (((my * c.V) + v) * c.BlocksPerLine) + (mx * c.H) + h);
						}
					}
				}

				mcu++;
			}
		}
	}

	/// <summary>A float sample plane (a pooled array, at least <see cref="Width"/> × <see cref="Height"/> long).</summary>
	internal sealed class Plane
	{
		public Plane(int width, int height)
		{
			this.Width = width;
			this.Height = height;
			this.Data = ArrayPool<float>.Shared.Rent(checked(width * height));
		}

		public int Width { get; }

		public int Height { get; }

		public float[] Data { get; private set; }

		/// <summary>Gives the array back to the pool; the plane must not be used afterwards.</summary>
		public void Release()
		{
			float[] data = this.Data;
			this.Data = [];
			if (data.Length != 0)
			{
				ArrayPool<float>.Shared.Return(data);
			}
		}

		public Span<float> Row(int y) => this.Data.AsSpan(y * this.Width, this.Width);
	}

	/// <summary>A component being encoded, with its quantized coefficients (natural order, 64 per block).</summary>
	internal sealed class EncoderComponent
	{
		public EncoderComponent(int id, int h, int v, int table, int blocksPerLine, int blockRows)
		{
			this.Id = id;
			this.H = h;
			this.V = v;
			this.Table = table;
			this.BlocksPerLine = blocksPerLine;
			this.BlockRows = blockRows;
			this.Coefficients = LargeArrayPool<short>.RentExact(checked(blocksPerLine * blockRows * 64), clear: true);
		}

		public int Id { get; }

		public int H { get; }

		public int V { get; }

		public int Table { get; }

		public int BlocksPerLine { get; }

		public int BlockRows { get; }

		public short[] Coefficients { get; private set; }

		public int Predictor { get; set; }

		/// <summary>Gives the coefficient plane back to the pool; the component must not be used afterwards.</summary>
		public void Release()
		{
			short[] coefficients = this.Coefficients;
			this.Coefficients = [];
			LargeArrayPool<short>.ReturnExact(coefficients);
		}
	}

	/// <summary>Huffman code words for encoding (T.81 C.2).</summary>
	internal sealed class HuffmanCode
	{
		private HuffmanCode(byte[] bits, byte[] values)
		{
			this.Bits = bits;
			this.Values = values;
			int code = 0;
			int k = 0;
			for (int length = 1; length <= 16; length++)
			{
				for (int i = 0; i < bits[length - 1]; i++)
				{
					this.Code[values[k]] = (ushort)code;
					this.Size[values[k]] = (byte)length;
					code++;
					k++;
				}

				code <<= 1;
			}
		}

		public byte[] Bits { get; }

		public byte[] Values { get; }

		public ushort[] Code { get; } = new ushort[256];

		public byte[] Size { get; } = new byte[256];

		public static HuffmanCode FromSpecification(ReadOnlySpan<byte> bits, ReadOnlySpan<byte> values) => new(bits.ToArray(), values.ToArray());

		/// <summary>Builds optimal code lengths limited to 16 bits (T.81 K.2, figures K.1 to K.4).</summary>
		public static HuffmanCode FromFrequencies(long[] frequencies)
		{
			long[] freq = (long[])frequencies.Clone();
			freq[256] = 1; // Reserved code point, so that no code is all ones.
			int[] codeSize = new int[257];
			int[] others = new int[257];
			ArrayCompat.Fill(others, -1);
			while (true)
			{
				int v1 = -1;
				int v2 = -1;
				for (int i = 0; i < 257; i++)
				{
					if (freq[i] > 0 && (v1 < 0 || freq[i] <= freq[v1]))
					{
						v1 = i;
					}
				}

				for (int i = 0; i < 257; i++)
				{
					if (freq[i] > 0 && i != v1 && (v2 < 0 || freq[i] <= freq[v2]))
					{
						v2 = i;
					}
				}

				if (v2 < 0)
				{
					break;
				}

				freq[v1] += freq[v2];
				freq[v2] = 0;
				codeSize[v1]++;
				while (others[v1] >= 0)
				{
					v1 = others[v1];
					codeSize[v1]++;
				}

				others[v1] = v2;
				codeSize[v2]++;
				while (others[v2] >= 0)
				{
					v2 = others[v2];
					codeSize[v2]++;
				}
			}

			int[] bits = new int[258];
			for (int i = 0; i < 257; i++)
			{
				if (codeSize[i] > 0)
				{
					bits[codeSize[i]]++;
				}
			}

			// Adjust_BITS: no code longer than 16 bits.
			for (int i = 257; i > 16; i--)
			{
				while (bits[i] > 0)
				{
					int j = i - 2;
					while (bits[j] == 0)
					{
						j--;
					}

					bits[i] -= 2;
					bits[i - 1]++;
					bits[j + 1] += 2;
					bits[j]--;
				}
			}

			// Remove the reserved code point from the longest length.
			int last = 16;
			while (last > 0 && bits[last] == 0)
			{
				last--;
			}

			if (last > 0)
			{
				bits[last]--;
			}

			var values = new List<byte>();
			for (int size = 1; size <= 257; size++)
			{
				for (int symbol = 0; symbol < 256; symbol++)
				{
					if (codeSize[symbol] == size)
					{
						values.Add((byte)symbol);
					}
				}
			}

			byte[] result = new byte[16];
			for (int i = 1; i <= 16; i++)
			{
				result[i - 1] = (byte)bits[i];
			}

			if (values.Count == 0)
			{
				// No symbol at all (cannot happen for a scan, kept for safety): one dummy code.
				result[0] = 1;
				values.Add(0);
			}

			return new HuffmanCode(result, values.ToArray());
		}
	}

	/// <summary>Writes (or, without an output, counts) Huffman-coded symbols, with 0xFF byte stuffing (T.81 F.1.2.3).</summary>
	/// <remarks>
	/// Per block the coefficients are gathered in zig-zag order and a 64-bit mask of the non-zero ones is built with
	/// vector compares, so zero runs are found with a trailing-zero count instead of a test per coefficient. Every
	/// symbol's code word and length come from one table entry and are emitted together with the value bits; bits
	/// accumulate in a 64-bit register and leave in 32-bit words (byte by byte only when a word holds 0xFF).
	/// </remarks>
	private sealed class EntropyWriter
	{
		/// <summary>The most bytes one block can produce: 64 symbols of at most 16 + 11 bits, every byte stuffed.</summary>
		private const int MaxBlockBytes = 2 * ((64 * 27 / 8) + 8);

		private readonly ByteWriter? output;
		private readonly long[][]? frequencies;
		private readonly uint[][] codes = new uint[4][];
		private ulong buffer;
		private int count;

		public EntropyWriter(ByteWriter? output, long[][]? frequencies)
		{
			this.output = output;
			this.frequencies = frequencies;
		}

		/// <summary>Sets the Huffman tables (DC 0, AC 0, DC 1, AC 1).</summary>
		public HuffmanCode[]? Tables
		{
			init
			{
				for (int t = 0; t < 4 && value is not null; t++)
				{
					// (code << 8) | length per symbol; 0 for symbols without a code.
					uint[] entry = new uint[256];
					for (int symbol = 0; symbol < 256; symbol++)
					{
						int size = value[t].Size[symbol];
						entry[symbol] = size == 0 ? 0 : ((uint)value[t].Code[symbol] << 8) | (uint)size;
					}

					this.codes[t] = entry;
				}
			}
		}

		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		[SkipLocalsInit]
		public unsafe void Block(EncoderComponent c, int blockIndex)
		{
			ReadOnlySpan<short> block = c.Coefficients.AsSpan(blockIndex * 64, 64);
			short* zz = stackalloc short[64];
			ref short first = ref MemoryMarshal.GetReference(block);
			ReadOnlySpan<byte> zigzag = JpegTables.ZigZag;
			ulong mask;
#if NET
			if (SimdMath.UseVector128)
			{
				for (int k = 0; k < 64; k++)
				{
					zz[k] = Unsafe.Add(ref first, zigzag[k]);
				}

				mask = NonZeroMask(zz) & ~1UL;
			}
			else
#endif
			{
				// The mask built while reordering (v | -v is negative exactly when v is not zero).
				mask = 0;
				for (int k = 0; k < 64; k++)
				{
					int v = Unsafe.Add(ref first, zigzag[k]);
					zz[k] = (short)v;
					mask |= (ulong)((uint)(v | -v) >> 31) << k;
				}

				mask &= ~1UL;
			}

			int dcTable = c.Table * 2;
			int acTable = dcTable + 1;
			int diff = zz[0] - c.Predictor;
			c.Predictor = zz[0];

			if (this.frequencies is not null)
			{
				this.frequencies[dcTable][Category(diff)]++;
				long[] ac = this.frequencies[acTable];
				int previous = 0;
				while (mask != 0)
				{
					int k = BitOperations.TrailingZeroCount(mask);
					mask &= mask - 1;
					int run = k - previous - 1;
					previous = k;
					while (run > 15)
					{
						ac[0xF0]++;
						run -= 16;
					}

					ac[(run << 4) | Category(zz[k])]++;
				}

				if (previous != 63)
				{
					ac[0x00]++;
				}

				return;
			}

			this.output!.Ensure(MaxBlockBytes);
			uint[] dc = this.codes[dcTable];
			uint[] acCodes = this.codes[acTable];
			int size = Category(diff);
			this.Emit(Code(dc, size), size, diff);
			int last = 0;
			while (mask != 0)
			{
				int k = BitOperations.TrailingZeroCount(mask);
				mask &= mask - 1;
				int run = k - last - 1;
				last = k;
				while (run > 15)
				{
					uint zrl = Code(acCodes, 0xF0);
					this.Put(zrl >> 8, (int)(zrl & 0xFF));
					run -= 16;
				}

				int value = zz[k];
				size = Category(value);
				this.Emit(Code(acCodes, (run << 4) | size), size, value);
			}

			if (last != 63)
			{
				uint eob = Code(acCodes, 0x00);
				this.Put(eob >> 8, (int)(eob & 0xFF));
			}
		}

		public void Restart(int index)
		{
			if (this.output is null)
			{
				return;
			}

			this.Flush();
			this.output.Marker((byte)(JpegTables.RST0 + index));
		}

		/// <summary>Pads the last byte with 1 bits (T.81 F.1.2.3) and writes the pending bytes.</summary>
		public void Flush()
		{
			if (this.output is null)
			{
				return;
			}

			this.output.Ensure(16);
			int pad = (8 - (this.count & 7)) & 7;
			this.buffer = (this.buffer << pad) | ((1UL << pad) - 1);
			this.count += pad;
			while (this.count >= 8)
			{
				this.count -= 8;
				this.output.StuffedByte((byte)(this.buffer >> this.count));
			}
		}

		/// <summary>Returns a non-zero mask: bit k is set when coefficient k (zig-zag order) is not zero.</summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static unsafe ulong NonZeroMask(short* zz)
		{
			return SimdMath.NonZeroMask64(zz);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static int Category(int value)
		{
			uint magnitude = (uint)Math.Abs(value);
			return 32 - BitOperations.LeadingZeroCount(magnitude);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private static uint Code(uint[] table, int symbol)
		{
			uint entry = table[symbol];
			if (entry == 0)
			{
				ThrowNoCode();
			}

			return entry;
		}

		private static void ThrowNoCode() => throw new InvalidOperationException("Symbol without a Huffman code.");

		/// <summary>Emits a symbol's code word followed by the <paramref name="size"/> value bits of <paramref name="value"/>.</summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private void Emit(uint code, int size, int value)
		{
			// Negative values are coded as value - 1 in 'size' bits (one's complement of the magnitude).
			uint bits = (uint)(value < 0 ? value - 1 : value) & (uint)((1 << size) - 1);
			int length = (int)(code & 0xFF);
			this.Put(((code >> 8) << size) | bits, length + size);
		}

		/// <summary>Appends <paramref name="length"/> (at most 27) bits; full 32-bit words go to the output.</summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		private void Put(uint bits, int length)
		{
			this.buffer = (this.buffer << length) | bits;
			this.count += length;
			if (this.count >= 32)
			{
				this.count -= 32;
				this.output!.StuffedWord((uint)(this.buffer >> this.count));
			}
		}
	}

	/// <summary>
	/// A byte buffer with big-endian helpers that drains into a stream whenever it needs room (a pooled 64 KB
	/// buffer, larger only for a segment that does not fit).
	/// </summary>
	private sealed class ByteWriter
	{
		private const int ChunkSize = 64 * 1024;

		private readonly Stream sink;
		private byte[] data;
		private int length;

		public ByteWriter(Stream sink)
		{
			this.sink = sink;
			this.data = ArrayPool<byte>.Shared.Rent(ChunkSize);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Byte(byte value)
		{
			if (this.length == this.data.Length)
			{
				this.Ensure(1);
			}

			this.data[this.length++] = value;
		}

		public void Bytes(ReadOnlySpan<byte> values)
		{
			this.Ensure(values.Length);
			values.CopyTo(this.data.AsSpan(this.length));
			this.length += values.Length;
		}

		public void U16(int value)
		{
			this.Byte((byte)(value >> 8));
			this.Byte((byte)value);
		}

		public void Marker(byte marker)
		{
			this.Byte(0xFF);
			this.Byte(marker);
		}

		/// <summary>Writes the buffered bytes to the stream.</summary>
		public void FlushToStream()
		{
			this.sink.Write(this.data, 0, this.length);
			this.length = 0;
		}

		/// <summary>Returns the buffer to the pool; the writer must not be used afterwards.</summary>
		public void Release()
		{
			byte[] data = this.data;
			this.data = [];
			if (data.Length != 0)
			{
				ArrayPool<byte>.Shared.Return(data);
			}
		}

		/// <summary>Makes room for <paramref name="bytes"/> more bytes (for the unchecked writers below).</summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void Ensure(int bytes)
		{
			if (this.length + bytes > this.data.Length)
			{
				this.MakeRoom(bytes);
			}
		}

		private void MakeRoom(int bytes)
		{
			this.FlushToStream();
			if (bytes > this.data.Length)
			{
				ArrayPool<byte>.Shared.Return(this.data);
				this.data = ArrayPool<byte>.Shared.Rent(bytes);
			}
		}

		/// <summary>Writes one entropy-coded byte, followed by a stuffed zero when it is 0xFF (room ensured).</summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void StuffedByte(byte value)
		{
			ref byte d = ref ArrayCompat.GetDataReference(this.data);
			Unsafe.Add(ref d, this.length++) = value;
			if (value == 0xFF)
			{
				Unsafe.Add(ref d, this.length++) = 0;
			}
		}

		/// <summary>Writes four entropy-coded bytes, big-endian, with byte stuffing (room ensured).</summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public void StuffedWord(uint word)
		{
			// A byte is 0xFF exactly when the complement has a zero byte.
			uint inverse = ~word;
			if (((inverse - 0x01010101u) & ~inverse & 0x80808080u) == 0)
			{
				Unsafe.WriteUnaligned(ref Unsafe.Add(ref ArrayCompat.GetDataReference(this.data), this.length), BitConverter.IsLittleEndian ? BinaryPrimitives.ReverseEndianness(word) : word);
				this.length += 4;
				return;
			}

			this.StuffedByte((byte)(word >> 24));
			this.StuffedByte((byte)(word >> 16));
			this.StuffedByte((byte)(word >> 8));
			this.StuffedByte((byte)word);
		}
	}
}
