// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Pixels;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Codecs.Tiff;

/// <summary>
/// Writes TIFF 6.0 files with the semantics of the GDI+ TIFF encoder: LZW by default, uncompressed, CCITT RLE, Group 3
/// and Group 4 for bilevel pages, the <c>ColorDepth</c> parameter, resolution, property items, and several pages in one
/// file (GDI+ <c>Save</c> + <c>SaveAdd(FrameDimensionPage)</c> + <c>SaveAdd(Flush)</c>: collect the pages and call
/// <see cref="Encode(IReadOnlyList{TiffEncoderFrame}, TiffEncoderOptions?)"/> once).
/// </summary>
/// <remarks>
/// <para>Written layouts by source pixel layout (the default ColorDepth): 1bpp → 1-bit (BlackIsZero or WhiteIsZero for
/// a black/white palette, otherwise a 2-entry palette); 4bpp and 8bpp → palette (8bpp with the 256-level grey ramp →
/// BlackIsZero); 32bppArgb, 32bppPArgb, 16bppArgb1555 → RGBA with unassociated alpha (ExtraSamples 2); 48bpp → 16-bit
/// RGB; 64bpp → 16-bit RGBA; everything else → 8-bit RGB.</para>
/// <para>GDI+ parity: unverified (RowsPerStrip, the use of NewSubfileType/PageNumber, SHORT or LONG field types, the
/// ExtraSamples value, writing 48/64bpp as 16-bit samples, halftone mapping for ColorDepth 4/8, the black/white
/// reduction for CCITT of colour pages, and the fill/EOL layout of Group 3 data: check against files written by
/// GDI+).</para>
/// </remarks>
internal static class TiffEncoder
{
	private static readonly HashSet<int> StructuralTags = new()
	{
		254, 255, 256, 257, 258, 259, 262, 263, 266, 273, 277, 278, 279, 280, 281, 282, 283, 284, 288, 289, 290, 291, 292,
		293, 296, 297, 317, 320, 322, 323, 324, 325, 330, 332, 338, 339, 340, 341, 347, 513, 514, 529, 530, 531, 532,
		TiffTags.ExifIfd, TiffTags.GpsIfd, TiffTags.InteropIfd,
	};

	private enum Target
	{
		Bilevel,
		Palette,
		Grey8,
		Rgb8,
		Rgba8,
		Rgb16,
		Rgba16,
	}

	/// <summary>Encodes one page.</summary>
	/// <param name="pixels">The pixels.</param>
	/// <param name="options">The options, or <c>null</c> for the defaults (LZW).</param>
	/// <returns>The file bytes.</returns>
	public static byte[] Encode(PixelBuffer pixels, TiffEncoderOptions? options = null) =>
		Encode(new[] { new TiffEncoderFrame(pixels) }, options);

	/// <summary>Encodes pages into one file.</summary>
	/// <param name="pages">The pages.</param>
	/// <param name="options">The options for pages without their own, or <c>null</c> for the defaults.</param>
	/// <returns>The file bytes.</returns>
	public static byte[] Encode(IReadOnlyList<PixelBuffer> pages, TiffEncoderOptions? options = null)
	{
		Arguments.ThrowIfNull(pages);
		var frames = new TiffEncoderFrame[pages.Count];
		for (int i = 0; i < frames.Length; i++)
		{
			frames[i] = new TiffEncoderFrame(pages[i]);
		}

		return Encode(frames, options);
	}

	/// <summary>Encodes pages into a stream.</summary>
	/// <param name="pages">The pages.</param>
	/// <param name="stream">The destination.</param>
	/// <param name="options">The options for pages without their own, or <c>null</c> for the defaults.</param>
	public static void Encode(IReadOnlyList<TiffEncoderFrame> pages, Stream stream, TiffEncoderOptions? options = null)
	{
		Arguments.ThrowIfNull(stream);
		TiffByteSink sink = EncodeToSink(pages, options);
		stream.Write(sink.WrittenSpan);
	}

	/// <summary>Encodes pages into one file.</summary>
	/// <param name="pages">The pages, each with optional options of its own.</param>
	/// <param name="options">The options for pages without their own, or <c>null</c> for the defaults.</param>
	/// <returns>The file bytes.</returns>
	/// <exception cref="ArgumentException">There are no pages, or an option value is invalid.</exception>
	public static byte[] Encode(IReadOnlyList<TiffEncoderFrame> pages, TiffEncoderOptions? options = null) =>
		EncodeToSink(pages, options).ToArray();

	private static TiffByteSink EncodeToSink(IReadOnlyList<TiffEncoderFrame> pages, TiffEncoderOptions? options)
	{
		Arguments.ThrowIfNull(pages);
		if (pages.Count == 0)
		{
			throw new ArgumentException("At least one page is needed.", nameof(pages));
		}

		options ??= TiffEncoderOptions.Default;
		bool bigEndian = (pages[0].Options ?? options).BigEndian;
		long estimate = 0;
		foreach (TiffEncoderFrame f in pages)
		{
			estimate += (f?.Pixels?.Span.Length ?? 0) + 4096;
		}

		var sink = new TiffByteSink((int)MathCompat.Clamp(estimate, 4096, 1 << 26));
		var writer = new FieldWriter(sink, bigEndian);
		sink.Write(bigEndian ? "MM\0*"u8 : "II*\0"u8);
		int nextPointer = sink.Length;
		writer.U32(0);
		for (int i = 0; i < pages.Count; i++)
		{
			TiffEncoderFrame frame = pages[i];
			Arguments.ThrowIfNull(frame?.Pixels, nameof(pages));
			int ifd = new PageWriter(frame.Pixels, frame.Options ?? options, writer, i, pages.Count).Write(out int pointer);
			writer.Patch32(nextPointer, (uint)ifd);
			nextPointer = pointer;
		}

		return sink;
	}

	/// <summary>A directory field with its value in little-endian order.</summary>
	private readonly record struct Field(int Tag, int Type, int Count, byte[] Value)
	{
		public static Field Short(int tag, params int[] values)
		{
			byte[] bytes = new byte[values.Length * 2];
			for (int i = 0; i < values.Length; i++)
			{
				BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i * 2), (ushort)values[i]);
			}

			return new Field(tag, 3, values.Length, bytes);
		}

		public static Field Long(int tag, params uint[] values)
		{
			byte[] bytes = new byte[values.Length * 4];
			for (int i = 0; i < values.Length; i++)
			{
				BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * 4), values[i]);
			}

			return new Field(tag, 4, values.Length, bytes);
		}

		public static Field Rational(int tag, double value)
		{
			uint numerator;
			uint denominator;
			if (value == Math.Floor(value) && value < uint.MaxValue)
			{
				numerator = (uint)value;
				denominator = 1;
			}
			else
			{
				numerator = (uint)Math.Round(Math.Min(value, 400_000) * 10000);
				denominator = 10000;
			}

			byte[] bytes = new byte[8];
			BinaryPrimitives.WriteUInt32LittleEndian(bytes, numerator);
			BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), denominator);
			return new Field(tag, 5, 1, bytes);
		}
	}

	/// <summary>Writes the fields of a directory in file byte order.</summary>
	private sealed class FieldWriter
	{
		public FieldWriter(TiffByteSink sink, bool bigEndian)
		{
			this.Sink = sink;
			this.BigEndian = bigEndian;
		}

		public TiffByteSink Sink { get; }

		public bool BigEndian { get; }

		public void U16(int value)
		{
			Span<byte> s = this.Sink.GetSpan(2);
			if (this.BigEndian)
			{
				BinaryPrimitives.WriteUInt16BigEndian(s, (ushort)value);
			}
			else
			{
				BinaryPrimitives.WriteUInt16LittleEndian(s, (ushort)value);
			}

			this.Sink.Advance(2);
		}

		public void U32(uint value)
		{
			Span<byte> s = this.Sink.GetSpan(4);
			if (this.BigEndian)
			{
				BinaryPrimitives.WriteUInt32BigEndian(s, value);
			}
			else
			{
				BinaryPrimitives.WriteUInt32LittleEndian(s, value);
			}

			this.Sink.Advance(4);
		}

		public void Patch32(int offset, uint value)
		{
			Span<byte> s = this.Sink.Buffer.AsSpan(offset, 4);
			if (this.BigEndian)
			{
				BinaryPrimitives.WriteUInt32BigEndian(s, value);
			}
			else
			{
				BinaryPrimitives.WriteUInt32LittleEndian(s, value);
			}
		}

		/// <summary>Writes a directory (fields sorted by tag) followed by its out-of-line values.</summary>
		/// <param name="fields">The fields (values little-endian).</param>
		/// <param name="nextPointer">Receives the position of the next-directory pointer.</param>
		/// <returns>The directory offset.</returns>
		public int WriteIfd(List<Field> fields, out int nextPointer)
		{
			fields.Sort((a, b) => a.Tag.CompareTo(b.Tag));
			this.Sink.AlignWord();
			int ifd = this.Sink.Length;
			int cursor = checked(ifd + 2 + (12 * fields.Count) + 4);
			Span<byte> inline = stackalloc byte[4];
			this.U16(fields.Count);
			foreach (Field f in fields)
			{
				this.U16(f.Tag);
				this.U16(f.Type);
				this.U32((uint)f.Count);
				if (f.Value.Length <= 4)
				{
					inline.Clear();
					this.ToFileOrder(f.Value, f.Type).CopyTo(inline);
					this.Sink.Write(inline);
				}
				else
				{
					this.U32((uint)cursor);
					cursor = checked(cursor + f.Value.Length + (f.Value.Length & 1));
				}
			}

			nextPointer = this.Sink.Length;
			this.U32(0);
			foreach (Field f in fields)
			{
				if (f.Value.Length > 4)
				{
					this.Sink.Write(this.ToFileOrder(f.Value, f.Type));
					this.Sink.AlignWord();
				}
			}

			return ifd;
		}

		private byte[] ToFileOrder(byte[] value, int type)
		{
			int unit = type switch
			{
				3 or 8 => 2,
				4 or 9 or 11 or 5 or 10 or 13 => 4,
				12 => 8,
				_ => 1,
			};
			if (!this.BigEndian || unit == 1)
			{
				return value;
			}

			byte[] copy = (byte[])value.Clone();
			for (int i = 0; i + unit <= copy.Length; i += unit)
			{
				copy.AsSpan(i, unit).Reverse();
			}

			return copy;
		}
	}

	/// <summary>Converts and writes one page: sample rows, chunks, then its directories.</summary>
	private sealed class PageWriter
	{
		private readonly PixelBuffer source;
		private readonly TiffEncoderOptions options;
		private readonly FieldWriter writer;
		private readonly int pageIndex;
		private readonly int pageCount;
		private readonly int width;
		private readonly int height;
		private Target target;
		private TiffPhotometric photometric;
		private int bits;
		private int samples;
		private uint[]? palette;
		private bool invertBits;
		private byte[] sampleRows = Array.Empty<byte>();
		private int rowBytes;

		public PageWriter(PixelBuffer source, TiffEncoderOptions options, FieldWriter writer, int pageIndex, int pageCount)
		{
			this.source = source;
			this.options = options;
			this.writer = writer;
			this.pageIndex = pageIndex;
			this.pageCount = pageCount;
			this.width = source.Width;
			this.height = source.Height;
		}

		private bool IsFax => this.options.Compression is TiffCompression.CcittRle or TiffCompression.CcittT4 or TiffCompression.CcittT6;

		public int Write(out int nextPointer)
		{
			this.Validate();
			this.ChooseTarget();
			this.BuildSampleRows();
			(uint[] offsets, uint[] counts, int chunkWidth, int chunkHeight, bool planar, bool predictor) = this.WriteChunks();
			List<Field> fields = this.BuildFields(offsets, counts, chunkWidth, chunkHeight, planar, predictor);
			return this.writer.WriteIfd(fields, out nextPointer);
		}

		private static bool IsGreyRamp(ReadOnlySpan<uint> palette)
		{
			if (palette.Length != 256)
			{
				return false;
			}

			for (int i = 0; i < 256; i++)
			{
				if (palette[i] != (0xFF000000u | (uint)(i * 0x010101)))
				{
					return false;
				}
			}

			return true;
		}

		private void Validate()
		{
			TiffEncoderOptions o = this.options;
			if (o.Compression is not (TiffCompression.None or TiffCompression.Lzw or TiffCompression.PackBits or TiffCompression.AdobeDeflate
				or TiffCompression.Deflate or TiffCompression.CcittRle or TiffCompression.CcittT4 or TiffCompression.CcittT6))
			{
				throw new ArgumentException("The TIFF encoder does not support this compression.", nameof(o.Compression));
			}

			if (o.ColorDepth is not (0 or 1 or 4 or 8 or 24 or 32 or 48 or 64))
			{
				throw new ArgumentException("The TIFF encoder supports colour depths 1, 4, 8, 24, 32, 48 and 64.", nameof(o.ColorDepth));
			}

			if (o.TileWidth != 0 && (o.TileWidth < 16 || o.TileHeight < 16 || (o.TileWidth % 16) != 0 || (o.TileHeight % 16) != 0))
			{
				throw new ArgumentException("TIFF tile sizes must be positive multiples of 16.", nameof(o.TileWidth));
			}

			if (o.RowsPerStrip < 0)
			{
				throw new ArgumentException("RowsPerStrip must not be negative.", nameof(o.RowsPerStrip));
			}
		}

		private void ChooseTarget()
		{
			PixelLayout layout = this.source.Layout;
			int depth = this.options.ColorDepth;
			if (this.IsFax)
			{
				depth = 1;
			}
			else if (depth == 0)
			{
				depth = layout switch
				{
					PixelLayout.Format1bppIndexed => 1,
					PixelLayout.Format4bppIndexed => 4,
					PixelLayout.Format8bppIndexed => 8,
					PixelLayout.Format32bppArgb or PixelLayout.Format32bppPArgb or PixelLayout.Format16bppArgb1555 => 32,
					PixelLayout.Format48bppRgb => 48,
					PixelLayout.Format64bppArgb or PixelLayout.Format64bppPArgb => 64,
					_ => 24,
				};
			}

			this.samples = 1;
			switch (depth)
			{
				case 1:
					this.bits = 1;
					this.target = Target.Bilevel;
					this.ChooseBilevel();
					break;
				case 4:
				case 8:
					this.bits = depth;
					this.target = Target.Palette;
					this.photometric = TiffPhotometric.Palette;
					PixelLayout indexed = depth == 4 ? PixelLayout.Format4bppIndexed : PixelLayout.Format8bppIndexed;
					uint[] palette;
					if (PixelLayoutInfo.IsIndexed(layout) && this.source.PaletteSpan.Length is > 0 and var n && n <= (1 << depth))
					{
						palette = new uint[1 << depth];
						this.source.PaletteSpan.CopyTo(palette);
						for (int i = n; i < palette.Length; i++)
						{
							palette[i] = 0xFF000000;
						}
					}
					else
					{
						// GDI+ parity: unverified (GDI+ may dither to the halftone palette).
						palette = Palettes.CreateDefault(indexed);
					}

					this.palette = palette;
					if (depth == 8 && IsGreyRamp(palette))
					{
						this.target = Target.Grey8;
						this.photometric = TiffPhotometric.BlackIsZero;
					}

					break;
				case 24:
					this.Set(Target.Rgb8, 8, 3);
					break;
				case 32:
					this.Set(Target.Rgba8, 8, 4);
					break;
				case 48:
					this.Set(Target.Rgb16, 16, 3);
					break;
				default:
					this.Set(Target.Rgba16, 16, 4);
					break;
			}
		}

		private void Set(Target t, int bitsPerSample, int samplesPerPixel)
		{
			this.target = t;
			this.bits = bitsPerSample;
			this.samples = samplesPerPixel;
			this.photometric = TiffPhotometric.Rgb;
		}

		private void ChooseBilevel()
		{
			ReadOnlySpan<uint> p = this.source.PaletteSpan;
			bool oneBit = this.source.Layout == PixelLayout.Format1bppIndexed && p.Length >= 2;
			if (oneBit && p[0] == 0xFF000000 && p[1] == 0xFFFFFFFF)
			{
				// Index 0 is black.
				this.photometric = this.IsFax ? TiffPhotometric.WhiteIsZero : TiffPhotometric.BlackIsZero;
				this.invertBits = this.IsFax;
				return;
			}

			if (oneBit && p[0] == 0xFFFFFFFF && p[1] == 0xFF000000)
			{
				this.photometric = TiffPhotometric.WhiteIsZero;
				return;
			}

			if (oneBit && !this.IsFax)
			{
				this.photometric = TiffPhotometric.Palette;
				this.palette = new[] { p[0], p[1] };
				return;
			}

			// Reduce to black and white (index 0 black) (GDI+ parity: unverified, GDI+ may dither).
			this.palette = new uint[] { 0xFF000000, 0xFFFFFFFF };
			this.photometric = this.IsFax ? TiffPhotometric.WhiteIsZero : TiffPhotometric.BlackIsZero;
			this.invertBits = this.IsFax;
		}

		/// <summary>Builds the chunky sample rows of the whole page, in machine (little-endian) order.</summary>
		private void BuildSampleRows()
		{
			this.rowBytes = checked((int)((((long)this.width * this.samples * this.bits) + 7) / 8));
			this.sampleRows = ArrayCompat.AllocateUninitialized<byte>(checked(this.rowBytes * this.height));
			PixelBuffer src = this.source;
			PixelLayout work = this.target switch
			{
				Target.Bilevel => PixelLayout.Format1bppIndexed,
				Target.Palette or Target.Grey8 => this.bits == 4 ? PixelLayout.Format4bppIndexed : PixelLayout.Format8bppIndexed,
				Target.Rgb8 => PixelLayout.Format24bppRgb,
				Target.Rgba8 => PixelLayout.Format32bppArgb,
				Target.Rgb16 => PixelLayout.Format48bppRgb,
				_ => PixelLayout.Format64bppArgb,
			};

			bool direct = src.Layout == work && (!PixelLayoutInfo.IsIndexed(work) || this.palette == null || this.SamePalette());
			PaletteMapper? mapper = !direct && PixelLayoutInfo.IsIndexed(work) ? new PaletteMapper(this.palette ?? Palettes.CreateDefault(work)) : null;
			byte[]? temp = direct ? null : new byte[PixelLayoutInfo.Stride(work, this.width)];
			ushort[] fromWide = WideSamples.WideToColor;
			for (int y = 0; y < this.height; y++)
			{
				ReadOnlySpan<byte> row;
				if (direct)
				{
					row = src.Row(y);
				}
				else
				{
					PixelConverter.ConvertRow(src.Layout, src.Row(y), 0, src.PaletteSpan, work, temp, 0, mapper, this.width);
					row = temp;
				}

				Span<byte> target = this.sampleRows.AsSpan(y * this.rowBytes, this.rowBytes);
				switch (this.target)
				{
					case Target.Rgb8:
						ChannelSwap.Swap24(row, target, this.width);
						break;
					case Target.Rgba8:
						ChannelSwap.Swap32(row, target, this.width);
						break;
					case Target.Rgb16:
					case Target.Rgba16:
					{
						int channels = this.samples;
						ReadOnlySpan<ushort> wide = MemoryMarshal.Cast<byte, ushort>(row.Slice(0, this.width * channels * 2));
						Span<ushort> output = MemoryMarshal.Cast<byte, ushort>(target);
						for (int i = 0; i < wide.Length; i += channels)
						{
							output[i] = fromWide[Math.Min((int)wide[i + 2], WideSamples.One)];
							output[i + 1] = fromWide[Math.Min((int)wide[i + 1], WideSamples.One)];
							output[i + 2] = fromWide[Math.Min((int)wide[i], WideSamples.One)];
							if (channels == 4)
							{
								output[i + 3] = WideSamples.WideToAlpha(wide[i + 3]);
							}
						}

						break;
					}

					default:
						row.Slice(0, this.rowBytes).CopyTo(target);
						if (this.invertBits)
						{
							for (int i = 0; i < target.Length; i++)
							{
								target[i] = (byte)~target[i];
							}
						}

						int spare = (this.rowBytes * 8) - (this.width * this.bits);
						if (spare > 0)
						{
							target[^1] &= (byte)(0xFF << spare);
						}

						break;
				}
			}
		}

		private bool SamePalette()
		{
			ReadOnlySpan<uint> p = this.source.PaletteSpan;
			return p.Length <= this.palette!.Length && p.SequenceEqual(this.palette.AsSpan(0, p.Length));
		}

		private (uint[] Offsets, uint[] Counts, int ChunkWidth, int ChunkHeight, bool Planar, bool Predictor) WriteChunks()
		{
			TiffEncoderOptions o = this.options;
			bool tiled = o.TileWidth > 0;
			int cw = tiled ? o.TileWidth : this.width;
			int ch;
			if (tiled)
			{
				ch = o.TileHeight;
			}
			else if (o.RowsPerStrip > 0)
			{
				ch = Math.Min(o.RowsPerStrip, this.height);
			}
			else if (this.IsFax)
			{
				ch = this.height;
			}
			else
			{
				ch = MathCompat.Clamp(65536 / Math.Max(1, this.rowBytes), 1, this.height);
			}

			bool planar = o.Planar && this.samples > 1;
			bool predictor = o.HorizontalPredictor && this.bits >= 8
				&& o.Compression is TiffCompression.Lzw or TiffCompression.AdobeDeflate or TiffCompression.Deflate;
			int across = (this.width + cw - 1) / cw;
			int down = (this.height + ch - 1) / ch;
			int planes = planar ? this.samples : 1;
			int chunkSamples = planar ? 1 : this.samples;
			int chunkRowBytes = checked((int)((((long)cw * chunkSamples * this.bits) + 7) / 8));
			var offsets = new uint[across * down * planes];
			var counts = new uint[offsets.Length];
			byte[] chunk = new byte[checked(chunkRowBytes * ch)];
			var compressed = new TiffByteSink(Math.Max(4096, chunk.Length / 2));
			TiffByteSink sink = this.writer.Sink;
			for (int plane = 0; plane < planes; plane++)
			{
				for (int cy = 0; cy < down; cy++)
				{
					int y0 = cy * ch;
					int rows = tiled ? ch : Math.Min(ch, this.height - y0);
					for (int cx = 0; cx < across; cx++)
					{
						int x0 = cx * cw;
						int size = chunkRowBytes * rows;
						ReadOnlySpan<byte> data;
						if (!tiled && !planar && !predictor && !(this.writer.BigEndian && this.bits == 16))
						{
							data = this.sampleRows.AsSpan(y0 * this.rowBytes, size);
						}
						else
						{
							this.Gather(chunk, planar ? plane : -1, x0, y0, cw, rows, chunkRowBytes);
							if (predictor)
							{
								ApplyPredictor(chunk.AsSpan(0, size), chunkRowBytes, chunkSamples, this.bits);
							}

							if (this.writer.BigEndian && this.bits == 16)
							{
								Span<ushort> words = MemoryMarshal.Cast<byte, ushort>(chunk.AsSpan(0, size));
								for (int i = 0; i < words.Length; i++)
								{
									words[i] = (ushort)((words[i] >> 8) | (words[i] << 8));
								}
							}

							data = chunk.AsSpan(0, size);
						}

						compressed.Clear();
						this.Compress(data, cw, rows, chunkRowBytes, compressed);
						int index = (((plane * down) + cy) * across) + cx;
						sink.AlignWord();
						offsets[index] = (uint)sink.Length;
						counts[index] = (uint)compressed.Length;
						sink.Write(compressed.WrittenSpan);
					}
				}
			}

			return (offsets, counts, cw, ch, planar, predictor);
		}

		private static void ApplyPredictor(Span<byte> chunk, int rowBytes, int stride, int bits)
		{
			for (int y = 0; y < chunk.Length / rowBytes; y++)
			{
				Span<byte> row = chunk.Slice(y * rowBytes, rowBytes);
				if (bits == 8)
				{
					for (int i = row.Length - 1; i >= stride; i--)
					{
						row[i] -= row[i - stride];
					}
				}
				else
				{
					Span<ushort> s = MemoryMarshal.Cast<byte, ushort>(row);
					for (int i = s.Length - 1; i >= stride; i--)
					{
						s[i] -= s[i - stride];
					}
				}
			}
		}

		/// <summary>Copies a chunk (a strip or tile region, one plane or all samples) out of the sample rows; outside the page stays zero.</summary>
		private void Gather(byte[] chunk, int plane, int x0, int y0, int cw, int rows, int chunkRowBytes)
		{
			Array.Clear(chunk, 0, chunkRowBytes * rows);
			int visibleWidth = Math.Min(cw, this.width - x0);
			int visibleRows = Math.Min(rows, this.height - y0);
			int bytesPerSample = this.bits / 8;
			for (int r = 0; r < visibleRows; r++)
			{
				ReadOnlySpan<byte> src = this.sampleRows.AsSpan((y0 + r) * this.rowBytes, this.rowBytes);
				Span<byte> dst = chunk.AsSpan(r * chunkRowBytes, chunkRowBytes);
				if (plane < 0)
				{
					int start = (int)((long)x0 * this.samples * this.bits / 8);
					int count = (int)((((long)visibleWidth * this.samples * this.bits) + 7) / 8);
					src.Slice(start, count).CopyTo(dst);
					continue;
				}

				int pixelBytes = this.samples * bytesPerSample;
				for (int i = 0; i < visibleWidth; i++)
				{
					int s = ((x0 + i) * pixelBytes) + (plane * bytesPerSample);
					dst[i * bytesPerSample] = src[s];
					if (bytesPerSample == 2)
					{
						dst[(i * 2) + 1] = src[s + 1];
					}
				}
			}
		}

		private void Compress(ReadOnlySpan<byte> data, int cw, int rows, int chunkRowBytes, TiffByteSink output)
		{
			switch (this.options.Compression)
			{
				case TiffCompression.None:
					output.Write(data);
					break;
				case TiffCompression.PackBits:
					for (int r = 0; r < rows; r++)
					{
						TiffPackBits.EncodeRow(data.Slice(r * chunkRowBytes, chunkRowBytes), output);
					}

					break;
				case TiffCompression.Lzw:
					TiffLzw.Encode(data, output);
					break;
				case TiffCompression.AdobeDeflate:
				case TiffCompression.Deflate:
				{
					using var memory = new MemoryStream();
					using (var z = Zlib.CreateCompressor(memory, 6, leaveOpen: true))
					{
						z.Write(data);
					}

					output.Write(memory.GetBuffer().AsSpan(0, (int)memory.Length));
					break;
				}

				default:
				{
					TiffFaxMode mode = this.options.Compression switch
					{
						TiffCompression.CcittRle => TiffFaxMode.ModifiedHuffman,
						TiffCompression.CcittT4 => TiffFaxMode.Group3,
						_ => TiffFaxMode.Group4,
					};
					TiffFax.Encode(data, cw, rows, chunkRowBytes, mode, output);
					break;
				}
			}
		}

		private List<Field> BuildFields(uint[] offsets, uint[] counts, int chunkWidth, int chunkHeight, bool planar, bool predictor)
		{
			bool tiled = this.options.TileWidth > 0;
			var fields = new List<Field>();
			if (this.pageCount > 1)
			{
				fields.Add(Field.Long(TiffTags.NewSubfileType, 2));
				fields.Add(Field.Short(TiffTags.PageNumber, this.pageIndex, this.pageCount));
			}

			fields.Add(Field.Long(TiffTags.ImageWidth, (uint)this.width));
			fields.Add(Field.Long(TiffTags.ImageLength, (uint)this.height));
			int[] bitsPerSample = new int[this.samples];
			ArrayCompat.Fill(bitsPerSample, this.bits);
			fields.Add(Field.Short(TiffTags.BitsPerSample, bitsPerSample));
			fields.Add(Field.Short(TiffTags.Compression, (int)this.options.Compression));
			fields.Add(Field.Short(TiffTags.Photometric, (int)this.photometric));
			fields.Add(Field.Long(tiled ? TiffTags.TileOffsets : TiffTags.StripOffsets, offsets));
			fields.Add(Field.Short(TiffTags.SamplesPerPixel, this.samples));
			if (!tiled)
			{
				fields.Add(Field.Long(TiffTags.RowsPerStrip, (uint)chunkHeight));
			}

			fields.Add(Field.Long(tiled ? TiffTags.TileByteCounts : TiffTags.StripByteCounts, counts));
			fields.Add(Field.Rational(TiffTags.XResolution, this.source.DpiX > 0 ? this.source.DpiX : 96));
			fields.Add(Field.Rational(TiffTags.YResolution, this.source.DpiY > 0 ? this.source.DpiY : 96));
			fields.Add(Field.Short(TiffTags.PlanarConfiguration, planar ? 2 : 1));
			if (this.options.Compression == TiffCompression.CcittT4)
			{
				fields.Add(Field.Long(TiffTags.T4Options, 0));
			}
			else if (this.options.Compression == TiffCompression.CcittT6)
			{
				fields.Add(Field.Long(TiffTags.T6Options, 0));
			}

			fields.Add(Field.Short(TiffTags.ResolutionUnit, 2));
			if (predictor)
			{
				fields.Add(Field.Short(TiffTags.Predictor, 2));
			}

			if (this.photometric == TiffPhotometric.Palette)
			{
				uint[] p = this.palette!;
				int[] map = new int[3 * p.Length];
				for (int i = 0; i < p.Length; i++)
				{
					map[i] = (int)((p[i] >> 16) & 0xFF) * 257;
					map[p.Length + i] = (int)((p[i] >> 8) & 0xFF) * 257;
					map[(2 * p.Length) + i] = (int)(p[i] & 0xFF) * 257;
				}

				fields.Add(Field.Short(TiffTags.ColorMap, map));
			}

			if (tiled)
			{
				fields.Add(Field.Long(TiffTags.TileWidth, (uint)chunkWidth));
				fields.Add(Field.Long(TiffTags.TileLength, (uint)chunkHeight));
			}

			if (this.target is Target.Rgba8 or Target.Rgba16)
			{
				fields.Add(Field.Short(TiffTags.ExtraSamples, 2));
			}

			this.AddProperties(fields);
			return fields;
		}

		private void AddProperties(List<Field> fields)
		{
			IReadOnlyList<PropertyEntry>? properties = this.options.Properties;
			if (properties == null || properties.Count == 0)
			{
				return;
			}

			var seen = new HashSet<int>();
			foreach (Field f in fields)
			{
				seen.Add(f.Tag);
			}

			var exif = new List<Field>();
			var gps = new List<Field>();
			var interop = new List<Field>();
			foreach (PropertyEntry p in properties)
			{
				int size = TiffDirectory.TypeSize(p.Type);
				if (size == 0 || p.Value == null || p.Value.Length == 0 || p.Value.Length % size != 0 || p.Id < 0 || p.Id > 0xFFFF)
				{
					continue;
				}

				var field = new Field(p.Id, p.Type, p.Value.Length / size, p.Value);
				if (p.Id == 0x5041 || p.Id == 0x5042)
				{
					interop.Add(field with { Tag = p.Id == 0x5041 ? 1 : 2 });
				}
				else if (p.Id <= 0x001F)
				{
					gps.Add(field);
				}
				else if (JpegExif.IsExifTag(p.Id))
				{
					exif.Add(field);
				}
				else if (!StructuralTags.Contains(p.Id) && p.Id is not (>= 0x5000 and <= 0x5FFF) && seen.Add(p.Id))
				{
					fields.Add(field);
				}
			}

			Dedupe(exif);
			Dedupe(gps);
			Dedupe(interop);
			if (interop.Count > 0)
			{
				int interopOffset = this.writer.WriteIfd(interop, out _);
				exif.Add(Field.Long(TiffTags.InteropIfd, (uint)interopOffset));
			}

			if (exif.Count > 0)
			{
				int exifOffset = this.writer.WriteIfd(exif, out _);
				fields.Add(Field.Long(TiffTags.ExifIfd, (uint)exifOffset));
			}

			if (gps.Count > 0)
			{
				int gpsOffset = this.writer.WriteIfd(gps, out _);
				fields.Add(Field.Long(TiffTags.GpsIfd, (uint)gpsOffset));
			}
		}

		private static void Dedupe(List<Field> fields)
		{
			var seen = new HashSet<int>();
			fields.RemoveAll(f => !seen.Add(f.Tag));
		}
	}
}
