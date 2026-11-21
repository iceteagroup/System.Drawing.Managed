// Copyright (c) Ice Tea Group LLC.

using System.Buffers;
using System.Buffers.Binary;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Pixels;
using System.Runtime.InteropServices;
using System.Text;

namespace System.Drawing.Engine.Codecs.Gif;

/// <summary>
/// Decodes GIF87a/GIF89a files into a <see cref="DecodedImage"/>, presenting the frames as GDI+ does.
/// </summary>
/// <remarks>
/// <para><b>Frame presentation.</b> GDI+ exposes every frame through <c>SelectActiveFrame(FrameDimension.Time, i)</c>
/// as a full logical-screen image with the previous frames' disposal applied. This decoder composites eagerly:</para>
/// <list type="bullet">
/// <item>A GIF with one image is returned as <see cref="PixelLayout.Format8bppIndexed"/>: the logical screen with the
/// image's indices and its colour table (local, else global, else the GDI+ halftone palette) as the palette. The
/// transparent index (if any) gets alpha 0. Pixels outside the image or missing from a truncated stream use the
/// transparent index, else the background index (global table only), else 0.
/// GDI+ parity: unverified (fill index of uncovered pixels, palette length = colour table length, alpha of the
/// transparent entry keeping the table's RGB).</item>
/// <item>A GIF with several images is returned as one <see cref="PixelLayout.Format32bppArgb"/> buffer per frame
/// (GDI+ goldens <c>codecs/gif-anim-*</c>), composited onto a canvas that starts as the background (see
/// <see cref="AnimationState"/>: the opaque logical-screen background colour unless the first image is transparent).
/// Disposal 0 and 1 leave the image, 2 restores the image's rectangle to that background, 3 restores the canvas as it
/// was before the image; values 4-7 are treated as 0. A frame starts at an image with a Graphic Control Extension;
/// images without one are drawn into the current frame (<see cref="GifMetadata.FrameStarts"/>).</item>
/// </list>
/// <para><b>Canvas size.</b> The logical screen, enlarged to contain the first image when it extends past the screen
/// (or when the screen is 0 × 0). Later images are clipped. GDI+ parity: unverified.</para>
/// <para><b>Leniency.</b> Like GDI+ (which shows what it can of truncated GIFs) the decoder keeps every image whose
/// descriptor is complete; missing pixels are left as described above. A missing Trailer, garbage after the last block
/// (or in place of a block introducer), unknown extensions and a damaged LZW stream end the file or the image quietly.
/// It throws <see cref="InvalidDataException"/> only when the header, the Logical Screen Descriptor or the global
/// colour table is incomplete, when no image is found, or when a <see cref="CodecLimits"/> limit is exceeded.</para>
/// <para><b>Properties</b> (GDI+ property items): 0x5100 FrameDelay (LONG per image, 1/100 s), 0x5101 LoopCount (SHORT,
/// always: the NETSCAPE2.0/ANIMEXTS1.0 loop count, else 1; GDI+ goldens <c>codecs/gif-anim-properties</c>), 0x5102 GlobalPalette (BYTE RGB triplets) and 0x5103
/// IndexBackground (BYTE) when a global colour table is present, 0x5104 IndexTransparent (BYTE) when the first image
/// has a transparent index. Comments are returned in <see cref="GifMetadata.Comments"/>, not as property items.
/// GDI+ parity: unverified (which items exist for a single-image GIF, and whether comments are exposed at all).</para>
/// <para><b>Limits.</b> The file structure is scanned first without decompressing; the canvas, every image, the frame
/// count and the total decoded size are checked against <see cref="CodecLimits"/> before any pixel buffer is
/// allocated. The lazy path (<see cref="Open"/>) keeps one frame at a time, so it checks the size of one composited
/// frame against <see cref="CodecLimits.MaxTotalBytes"/> and bounds the compositing work instead: canvas pixels ×
/// frame count at most <see cref="MaxCompositedPixels"/> (selecting the last frame composites every frame before it).
/// LZW work per image is bounded by its compressed size (at most 4096 indices per code) and by the rows that reach
/// the canvas: an image entirely outside the canvas is not decompressed, and a non-interlaced image stops at the last
/// canvas row.</para>
/// </remarks>
internal static partial class GifDecoder
{
	/// <summary>
	/// The largest canvas pixel count × frame count <see cref="Open"/> accepts (2^32): the worst-case compositing work
	/// of one <c>SelectActiveFrame</c>, a few seconds. A 1920 × 1080 animation may have 2000 frames, an 800 × 600 one
	/// 8900 frames (<see cref="CodecLimits.MaxFrames"/> is 10 000).
	/// </summary>
	public const long MaxCompositedPixels = 1L << 32;

	/// <summary>Receives one decoded row segment: its start in the index buffer, its length and its canvas position.</summary>
	private delegate void RowAction(int sourceStart, int count, int x, int y);

	/// <summary>Returns whether the data starts with a GIF signature ("GIF87a" or "GIF89a").</summary>
	public static bool IsGif(ReadOnlySpan<byte> data)
	{
		return data.Length >= 6 && data[0] == (byte)'G' && data[1] == (byte)'I' && data[2] == (byte)'F' && data[3] == (byte)'8'
			&& (data[4] == (byte)'7' || data[4] == (byte)'9') && data[5] == (byte)'a';
	}

	/// <summary>Decodes a GIF from a stream (read to its end).</summary>
	public static DecodedImage Decode(Stream stream, CodecLimits? limits = null)
	{
		Arguments.ThrowIfNull(stream);
		using var memory = new MemoryStream();
		stream.CopyTo(memory);
		return Decode(memory.GetBuffer().AsSpan(0, (int)memory.Length), limits, out _);
	}

	/// <summary>Decodes a GIF.</summary>
	public static DecodedImage Decode(ReadOnlySpan<byte> data, CodecLimits? limits = null)
	{
		return Decode(data, limits, out _);
	}

	/// <summary>Decodes a GIF and returns its structure.</summary>
	/// <exception cref="InvalidDataException">The data is not a decodable GIF or exceeds a limit.</exception>
	public static DecodedImage Decode(ReadOnlySpan<byte> data, CodecLimits? limits, out GifMetadata metadata)
	{
		limits ??= CodecLimits.Default;
		metadata = Parse(data, limits);

		var image = new DecodedImage { RawFormat = GifConstants.RawFormatGuid };
		var decoder = new GifLzwDecoder();
		if (metadata.Frames.Count == 1)
		{
			image.Frames.Add(DecodeSingle(data, metadata, decoder));
		}
		else
		{
			DecodeAnimation(data, metadata, decoder, image);
			image.LoopCount = metadata.LoopCount ?? 1;
		}

		AddProperties(metadata, image);
		return image;
	}

	/// <summary>Scans the block structure (no decompression) and validates the limits.</summary>
	/// <param name="data">The file.</param>
	/// <param name="limits">The limits, or <c>null</c> for the defaults.</param>
	/// <param name="lazy"><c>true</c> when the frames are decoded one at a time (<see cref="Open"/>): the total size of all frames is not limited, the compositing work is.</param>
	/// <exception cref="InvalidDataException">The header is invalid, no image is present, or a limit is exceeded.</exception>
	public static GifMetadata Parse(ReadOnlySpan<byte> data, CodecLimits? limits = null, bool lazy = false)
	{
		limits ??= CodecLimits.Default;
		if (!IsGif(data))
		{
			throw new InvalidDataException("Not a GIF file.");
		}

		if (data.Length < 13)
		{
			throw new InvalidDataException("Truncated GIF logical screen descriptor.");
		}

		var metadata = new GifMetadata
		{
			Version = data[4] == (byte)'7' ? "87a" : "89a",
			ScreenWidth = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(6)),
			ScreenHeight = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(8)),
			BackgroundIndex = data[11],
			PixelAspectRatio = data[12],
		};

		int pos = 13;
		byte packed = data[10];
		if ((packed & 0x80) != 0)
		{
			int entries = 2 << (packed & 7);
			if (data.Length - pos < entries * 3)
			{
				throw new InvalidDataException("Truncated GIF global colour table.");
			}

			metadata.GlobalColorTable = ReadColorTable(data.Slice(pos, entries * 3));
			pos += entries * 3;
		}

		// Graphic Control Extension state, applying to the next image only (spec section 23).
		bool gcePresent = false;
		int gceDisposal = 0;
		int gceTransparent = -1;
		int gceDelay = 0;

		bool ended = false;
		while (!ended)
		{
			if (pos >= data.Length)
			{
				metadata.Truncated = true;
				break;
			}

			byte introducer = data[pos++];
			switch (introducer)
			{
				case GifConstants.Trailer:
					ended = true;
					break;

				case GifConstants.ExtensionIntroducer:
				{
					if (pos >= data.Length)
					{
						metadata.Truncated = true;
						ended = true;
						break;
					}

					byte label = data[pos++];
					int blockStart = pos;
					if (!SkipSubBlocks(data, ref pos))
					{
						metadata.Truncated = true;
						ended = true;
						break;
					}

					ReadOnlySpan<byte> blocks = data.Slice(blockStart, pos - blockStart);
					switch (label)
					{
						case GifConstants.GraphicControlLabel:
							if (blocks.Length >= 5 && blocks[0] >= 4)
							{
								byte flags = blocks[1];
								gcePresent = true;
								gceDisposal = (flags >> 2) & 7;
								gceDelay = BinaryPrimitives.ReadUInt16LittleEndian(blocks.Slice(2));
								gceTransparent = (flags & 1) != 0 ? blocks[4] : -1;
							}

							break;

						case GifConstants.ApplicationLabel:
							ReadApplicationExtension(blocks, metadata);
							break;

						case GifConstants.CommentLabel:
							ReadComment(blocks, metadata);
							break;

						default:
							// Plain Text Extension and unknown extensions: skipped (GDI+ does not render plain text).
							// GDI+ parity: unverified (Plain Text Extension rendering).
							break;
					}

					break;
				}

				case GifConstants.ImageSeparator:
				{
					if (data.Length - pos < 10)
					{
						metadata.Truncated = true;
						ended = true;
						break;
					}

					var frame = new GifFrameInfo
					{
						Left = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(pos)),
						Top = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(pos + 2)),
						Width = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(pos + 4)),
						Height = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(pos + 6)),
					};
					byte imagePacked = data[pos + 8];
					frame.Interlaced = (imagePacked & 0x40) != 0;
					pos += 9;
					if ((imagePacked & 0x80) != 0)
					{
						int entries = 2 << (imagePacked & 7);
						if (data.Length - pos < entries * 3)
						{
							metadata.Truncated = true;
							ended = true;
							break;
						}

						frame.LocalColorTable = ReadColorTable(data.Slice(pos, entries * 3));
						pos += entries * 3;
					}

					if (pos >= data.Length)
					{
						metadata.Truncated = true;
						ended = true;
						break;
					}

					frame.MinCodeSize = data[pos++];
					if (frame.MinCodeSize < 1 || frame.MinCodeSize > 8)
					{
						// Undecodable image: treat as the end of the file (earlier images are kept).
						metadata.Truncated = true;
						ended = true;
						break;
					}

					frame.DataOffset = pos;
					frame.HasGraphicControl = gcePresent;
					frame.Disposal = gcePresent && gceDisposal <= 3 ? (GifDisposal)gceDisposal : GifDisposal.Unspecified;
					frame.TransparentIndex = gcePresent ? gceTransparent : -1;
					frame.DelayCentiseconds = gcePresent ? gceDelay : 0;
					gcePresent = false;
					gceDisposal = 0;
					gceTransparent = -1;
					gceDelay = 0;

					if (metadata.Frames.Count >= limits.MaxFrames)
					{
						throw new InvalidDataException("The GIF has more frames than allowed.");
					}

					if ((long)frame.Width * frame.Height > Math.Min(limits.MaxPixels, ArrayCompat.MaxLength))
					{
						throw new InvalidDataException("A GIF image is larger than allowed.");
					}

					if (metadata.Frames.Count == 0 || frame.HasGraphicControl)
					{
						metadata.FrameStarts.Add(metadata.Frames.Count);
					}

					metadata.Frames.Add(frame);
					if (!SkipSubBlocks(data, ref pos))
					{
						metadata.Truncated = true;
						ended = true;
					}

					break;
				}

				default:
					// Garbage instead of a block: stop, keeping what was read.
					metadata.Truncated = true;
					ended = true;
					break;
			}
		}

		if (metadata.Frames.Count == 0)
		{
			throw new InvalidDataException("The GIF contains no image.");
		}

		GifFrameInfo firstFrame = metadata.Frames[0];
		metadata.CanvasWidth = Math.Max(metadata.ScreenWidth, firstFrame.Left + firstFrame.Width);
		metadata.CanvasHeight = Math.Max(metadata.ScreenHeight, firstFrame.Top + firstFrame.Height);
		if (metadata.CanvasWidth <= 0 || metadata.CanvasHeight <= 0)
		{
			throw new InvalidDataException("The GIF has an empty logical screen.");
		}

		if (metadata.CanvasWidth > Math.Min(limits.MaxDimension, PixelBuffer.MaxDimension)
			|| metadata.CanvasHeight > Math.Min(limits.MaxDimension, PixelBuffer.MaxDimension))
		{
			throw new InvalidDataException("The GIF is larger than allowed.");
		}

		long canvasPixels = (long)metadata.CanvasWidth * metadata.CanvasHeight;
		if (canvasPixels > limits.MaxPixels || (metadata.Frames.Count > 1 && canvasPixels > ArrayCompat.MaxLength / 4))
		{
			throw new InvalidDataException("The GIF is larger than allowed.");
		}

		long frameBytes = metadata.Frames.Count == 1
			? (long)PixelLayoutInfo.Stride(PixelLayout.Format8bppIndexed, metadata.CanvasWidth) * metadata.CanvasHeight
			: canvasPixels * 4;
		long totalBytes = lazy ? frameBytes : checked(frameBytes * metadata.FrameCount);
		if (totalBytes > limits.MaxTotalBytes)
		{
			throw new InvalidDataException("The decoded GIF would be larger than allowed.");
		}

		if (lazy && canvasPixels * metadata.Frames.Count > MaxCompositedPixels)
		{
			throw new InvalidDataException("The GIF animation needs more work than allowed.");
		}

		return metadata;
	}

	internal static DecodedFrame DecodeSingle(ReadOnlySpan<byte> data, GifMetadata metadata, GifLzwDecoder decoder)
	{
		GifFrameInfo frame = metadata.Frames[0];
		int width = metadata.CanvasWidth;
		int height = metadata.CanvasHeight;
		var buffer = new PixelBuffer(width, height, PixelLayout.Format8bppIndexed);

		uint[] table = frame.LocalColorTable ?? metadata.GlobalColorTable ?? GifHalftonePalette.CreatePalette();
		int fill = frame.TransparentIndex >= 0 ? frame.TransparentIndex
			: metadata.GlobalColorTable != null ? metadata.BackgroundIndex
			: 0;

		bool covers = frame.Left == 0 && frame.Top == 0 && frame.Width == width && frame.Height == height;
		byte[] indices = DecodeIndices(data, frame, decoder, width, height, out int produced);
		try
		{
			if (!covers || produced < frame.Width * frame.Height)
			{
				buffer.Span.Fill((byte)fill);
			}

			int stride = buffer.Stride;
			ForEachRow(frame, produced, width, height, (sourceStart, count, x, y) =>
			{
				indices.AsSpan(sourceStart, count).CopyTo(buffer.Data.AsSpan((y * stride) + x, count));
			});

			// Any index past the table must still have a palette entry.
			int maxIndex = Math.Max(fill, MaxValue(indices.AsSpan(0, produced)));
			int paletteLength = Math.Max(table.Length, Math.Max(maxIndex, frame.TransparentIndex) + 1);
			uint[] palette = new uint[paletteLength];
			table.CopyTo(palette, 0);
			for (int i = table.Length; i < paletteLength; i++)
			{
				// GDI+ parity: unverified (colour of indices beyond the colour table).
				palette[i] = 0xFF000000;
			}

			if (frame.TransparentIndex >= 0)
			{
				palette[frame.TransparentIndex] &= 0x00FFFFFF;
			}

			// GDI+ goldens (codecs/gif-still-frames, gif-still-transparent): the palette of a GIF has the flag HasAlpha
			// with a transparent index and no flags otherwise (never Halftone, the default of a new 8bpp buffer).
			buffer.Palette = palette;
			buffer.PaletteFlags = frame.TransparentIndex >= 0 ? PaletteFlagsKind.HasAlpha : PaletteFlagsKind.None;
		}
		finally
		{
			LargeArrayPool<byte>.Return(indices);
		}

		return new DecodedFrame(buffer) { DelayMilliseconds = frame.DelayCentiseconds * 10 };
	}

	private static void DecodeAnimation(ReadOnlySpan<byte> data, GifMetadata metadata, GifLzwDecoder decoder, DecodedImage image)
	{
		var animation = new AnimationState(metadata);
		for (int i = 0; i < metadata.FrameCount; i++)
		{
			PixelBuffer buffer = animation.Advance(data, decoder);
			image.Frames.Add(new DecodedFrame(buffer) { DelayMilliseconds = metadata.Frames[metadata.FrameStarts[i]].DelayCentiseconds * 10 });
		}
	}

	/// <summary>Calls <paramref name="action"/> for each decoded row segment of a frame that lies on the canvas.</summary>
	private static void ForEachRow(GifFrameInfo frame, int produced, int canvasWidth, int canvasHeight, RowAction action)
	{
		int frameWidth = frame.Width;
		if (frameWidth == 0 || frame.Left >= canvasWidth)
		{
			return;
		}

		int visible = Math.Min(frameWidth, canvasWidth - frame.Left);
		for (int row = 0; row < frame.Height; row++)
		{
			int start = row * frameWidth;
			if (start >= produced)
			{
				break;
			}

			int count = Math.Min(visible, produced - start);
			int y = frame.Top + (frame.Interlaced ? InterlacedRow(row, frame.Height) : row);
			if (y < canvasHeight)
			{
				action(start, count, frame.Left, y);
			}
		}
	}

	/// <summary>Maps the n-th stored row of an interlaced image to its display row (spec appendix E: 4 passes).</summary>
	internal static int InterlacedRow(int n, int height)
	{
		int pass1 = (height + 7) / 8;
		if (n < pass1)
		{
			return n * 8;
		}

		n -= pass1;
		int pass2 = (height + 3) / 8;
		if (n < pass2)
		{
			return 4 + (n * 8);
		}

		n -= pass2;
		int pass3 = (height + 1) / 4;
		if (n < pass3)
		{
			return 2 + (n * 4);
		}

		n -= pass3;
		return 1 + (n * 2);
	}

	/// <summary>Decodes the indices of a frame into a rented array (return it to the shared pool).</summary>
	/// <remarks>
	/// Only the rows that can reach the canvas are decompressed: none when the image lies right of or below the canvas,
	/// and for a non-interlaced image only the rows above the canvas bottom (the rest of the stream is never read).
	/// </remarks>
	private static byte[] DecodeIndices(ReadOnlySpan<byte> data, GifFrameInfo frame, GifLzwDecoder decoder, int canvasWidth, int canvasHeight, out int produced)
	{
		// Concatenate the data sub-blocks (bounded by the file size).
		int pos = frame.DataOffset;
		int total = 0;
		while (pos < data.Length && data[pos] != 0)
		{
			int size = data[pos];
			total += Math.Min(size, data.Length - pos - 1);
			pos += 1 + size;
		}

		// The output is bounded by the input: n codes produce at most n × min(n + 1, 4096) indices, so a tiny stream
		// claiming a huge image never makes us allocate the claimed size.
		long codes = (total * 8L) / (frame.MinCodeSize + 1);
		long bound = codes * Math.Min(codes + 1, GifConstants.MaxCodes);
		long rows = frame.Left >= canvasWidth || frame.Top >= canvasHeight ? 0
			: frame.Interlaced ? frame.Height
			: Math.Min(frame.Height, canvasHeight - frame.Top);
		int pixels = (int)Math.Min(rows * frame.Width, bound);
		byte[] indices = LargeArrayPool<byte>.Rent(Math.Max(1, pixels));
		produced = 0;
		if (pixels == 0)
		{
			frame.DecodedPixels = 0;
			return indices;
		}

		byte[] compressed = LargeArrayPool<byte>.Rent(Math.Max(1, total));
		try
		{
			pos = frame.DataOffset;
			int written = 0;
			while (pos < data.Length && data[pos] != 0)
			{
				int size = data[pos];
				int available = Math.Min(size, data.Length - pos - 1);
				data.Slice(pos + 1, available).CopyTo(compressed.AsSpan(written));
				written += available;
				pos += 1 + size;
			}

			produced = decoder.Decode(compressed.AsSpan(0, written), frame.MinCodeSize, indices.AsSpan(0, pixels));
			frame.DecodedPixels = produced;
			return indices;
		}
		catch
		{
			LargeArrayPool<byte>.Return(indices);
			throw;
		}
		finally
		{
			LargeArrayPool<byte>.Return(compressed);
		}
	}

	private static void FillRect(uint[] canvas, int width, int height, GifFrameInfo frame, uint value)
	{
		int right = Math.Min(width, frame.Left + frame.Width);
		int bottom = Math.Min(height, frame.Top + frame.Height);
		if (frame.Left >= right)
		{
			return;
		}

		for (int y = frame.Top; y < bottom; y++)
		{
			canvas.AsSpan((y * width) + frame.Left, right - frame.Left).Fill(value);
		}
	}

	private static int MaxValue(ReadOnlySpan<byte> values)
	{
		int max = 0;
		foreach (byte value in values)
		{
			if (value > max)
			{
				max = value;
			}
		}

		return max;
	}

	private static uint[] ReadColorTable(ReadOnlySpan<byte> rgb)
	{
		uint[] table = new uint[rgb.Length / 3];
		for (int i = 0; i < table.Length; i++)
		{
			table[i] = 0xFF000000u | ((uint)rgb[i * 3] << 16) | ((uint)rgb[(i * 3) + 1] << 8) | rgb[(i * 3) + 2];
		}

		return table;
	}

	/// <summary>Skips a sequence of data sub-blocks up to and including the block terminator.</summary>
	/// <returns><c>false</c> when the data ends first (pos is then the data length).</returns>
	private static bool SkipSubBlocks(ReadOnlySpan<byte> data, ref int pos)
	{
		while (pos < data.Length)
		{
			int size = data[pos++];
			if (size == 0)
			{
				return true;
			}

			if (data.Length - pos < size)
			{
				pos = data.Length;
				return false;
			}

			pos += size;
		}

		return false;
	}

	/// <summary>Reads the NETSCAPE2.0 / ANIMEXTS1.0 looping sub-block (blocks = the raw sub-blocks with length bytes).</summary>
	private static void ReadApplicationExtension(ReadOnlySpan<byte> blocks, GifMetadata metadata)
	{
		if (blocks.Length < 12 || blocks[0] != 11)
		{
			return;
		}

		ReadOnlySpan<byte> identifier = blocks.Slice(1, 11);
		if (!identifier.SequenceEqual("NETSCAPE2.0"u8) && !identifier.SequenceEqual("ANIMEXTS1.0"u8))
		{
			return;
		}

		int pos = 12;
		while (pos < blocks.Length && blocks[pos] != 0)
		{
			int size = blocks[pos];
			if (size >= 3 && pos + 3 < blocks.Length && blocks[pos + 1] == 1)
			{
				metadata.LoopCount = BinaryPrimitives.ReadUInt16LittleEndian(blocks.Slice(pos + 2));
			}

			pos += 1 + size;
		}
	}

	private static void ReadComment(ReadOnlySpan<byte> blocks, GifMetadata metadata)
	{
		var text = new StringBuilder();
		int pos = 0;
		while (pos < blocks.Length && blocks[pos] != 0)
		{
			int size = blocks[pos];
			text.Append(RuntimeCompat.Latin1.GetString(blocks.Slice(pos + 1, size)));
			pos += 1 + size;
		}

		metadata.Comments.Add(text.ToString());
	}

	internal static void AddProperties(GifMetadata metadata, DecodedImage image)
	{
		byte[] delays = new byte[metadata.Frames.Count * 4];
		for (int i = 0; i < metadata.Frames.Count; i++)
		{
			BinaryPrimitives.WriteInt32LittleEndian(delays.AsSpan(i * 4), metadata.Frames[i].DelayCentiseconds);
		}

		image.Properties.Add(new PropertyEntry(GifConstants.PropertyFrameDelay, GifConstants.TypeLong, delays));

		// GDI+ goldens (codecs/gif-anim-properties): LoopCount is always present, 1 without a looping extension, also
		// for a single image.
		byte[] value = new byte[2];
		BinaryPrimitives.WriteUInt16LittleEndian(value, (ushort)(metadata.LoopCount ?? 1));
		image.Properties.Add(new PropertyEntry(GifConstants.PropertyLoopCount, GifConstants.TypeShort, value));

		if (metadata.GlobalColorTable is uint[] table)
		{
			byte[] rgb = new byte[table.Length * 3];
			for (int i = 0; i < table.Length; i++)
			{
				rgb[i * 3] = (byte)(table[i] >> 16);
				rgb[(i * 3) + 1] = (byte)(table[i] >> 8);
				rgb[(i * 3) + 2] = (byte)table[i];
			}

			image.Properties.Add(new PropertyEntry(GifConstants.PropertyGlobalPalette, GifConstants.TypeByte, rgb));
			image.Properties.Add(new PropertyEntry(GifConstants.PropertyIndexBackground, GifConstants.TypeByte, new[] { (byte)metadata.BackgroundIndex }));
		}

		if (metadata.Frames[0].TransparentIndex >= 0)
		{
			image.Properties.Add(new PropertyEntry(GifConstants.PropertyIndexTransparent, GifConstants.TypeByte, new[] { (byte)metadata.Frames[0].TransparentIndex }));
		}
	}
}
