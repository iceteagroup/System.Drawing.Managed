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
/// PNG decoder (W3C PNG 3rd edition) producing the pixel layout GDI+ reports for each kind of PNG.
/// </summary>
/// <remarks>
/// <para>Output layouts:</para>
/// <list type="bullet">
/// <item>indexed 1/4/8 bits → Format1/4/8bppIndexed with the PLTE palette (tRNS alpha in the palette entries);</item>
/// <item>greyscale 1/4/8 bits → Format1/4/8bppIndexed with a grey ramp palette
/// (GDI+ parity: unverified, check PixelFormat and Palette.Entries of a greyscale PNG);</item>
/// <item>2-bit indexed or greyscale → Format8bppIndexed with a 4-entry palette
/// (GDI+ parity: unverified, GDI+ has no 2bpp format: check what it reports);</item>
/// <item>greyscale with tRNS, greyscale with alpha, truecolour with tRNS, truecolour with alpha (8-bit) →
/// Format32bppArgb;</item>
/// <item>truecolour 8-bit → Format24bppRgb;</item>
/// <item>16-bit greyscale/truecolour → Format48bppRgb; 16-bit with alpha or tRNS → Format64bppArgb, converted to the
/// GDI+ linear 0-8192 scale by <see cref="WideSamples"/> (GDI+ parity: unverified).</item>
/// </list>
/// <para>Chunk handling: a CRC error in a critical chunk (IHDR, PLTE, IDAT, IEND) throws; an ancillary chunk with a
/// bad CRC is ignored, the libpng default that GDI+ is believed to follow (GDI+ parity: unverified, check a PNG with a
/// corrupted tEXt CRC loads). Unknown critical chunks throw; <c>Decode</c> ignores the animation chunks (acTL, fcTL,
/// fdAT) and gives the default image (IDAT), like GDI+; <c>OpenAnimation</c> gives the frames of an animated PNG. Missing or truncated image data throws; data after the image
/// data and a missing IEND are accepted (GDI+ parity: unverified, check a PNG truncated in IEND).</para>
/// <para>Metadata as GDI+ property items (GDI+ parity: unverified, check Image.PropertyIdList of a PNG with these
/// chunks): gAMA → PropertyTagGamma (100000/gAMA), cHRM → WhitePoint and PrimaryChromaticities, sRGB →
/// SRGBRenderingIntent, iCCP → ICCProfileDescriptor and ICCProfile, pHYs → PixelUnit, PixelPerUnitX/Y, tIME →
/// DateTime, tEXt/zTXt keywords Title, Author, Description, Copyright, Software, Source → ImageTitle, Artist,
/// ImageDescription, Copyright, SoftwareUsed, EquipModel. iTXt and other keywords are ignored (GDI+'s PNG codec
/// predates iTXt support; unverified). pHYs in metres sets the resolution; otherwise it stays 96 dpi.</para>
/// </remarks>
internal static partial class PngDecoder
{
	private const int MaxTextKeyword = 79;

	// how a scanline is converted to the output layout.
	private enum Kind
	{
		// indexed or greyscale samples copied as indices (1, 4, 8 bits; 2 bits are unpacked to 8).
		Indices,
		GreyKey8,
		Grey16,
		GreyKey16,
		GreyAlpha8,
		GreyAlpha16,
		Rgb8,
		RgbKey8,
		Rgb16,
		RgbKey16,
		Rgba8,
		Rgba16,

		// 16-bit samples of any colour type reduced to 8-bit 32bpp ARGB (the high byte), as GDI+ decodes them.
		Wide16To8,

		// palette indices expanded to 32bpp ARGB through the palette (indexed PNGs with tRNS, as GDI+ decodes them).
		PaletteArgb,
	}

	/// <summary>Returns whether <paramref name="data"/> starts with the PNG signature.</summary>
	/// <param name="data">The file bytes.</param>
	/// <returns><c>true</c> for a PNG file.</returns>
	public static bool IsPng(ReadOnlySpan<byte> data) => data.StartsWith(PngFormat.Signature);

	/// <summary>Reads the header of a PNG file without decoding it.</summary>
	/// <param name="data">The file bytes.</param>
	/// <returns>The header.</returns>
	public static PngHeader ReadHeader(ReadOnlySpan<byte> data) => ReadHeader(data, checkCrc: true);

	private static PngHeader ReadHeader(ReadOnlySpan<byte> data, bool checkCrc)
	{
		if (!IsPng(data))
		{
			throw new InvalidDataException("Not a PNG file.");
		}

		SpanReader reader = new(data);
		reader.Skip(8);
		uint length = reader.U32BE();
		uint type = reader.U32BE();
		if (type != PngFormat.IHDR || length != 13)
		{
			throw new InvalidDataException("The PNG file does not start with IHDR.");
		}

		ReadOnlySpan<byte> ihdr = reader.Bytes(13);
		if (reader.U32BE() != Crc32.Compute(data.Slice(12, 4), ihdr) && checkCrc)
		{
			throw new InvalidDataException("IHDR CRC mismatch.");
		}

		return ParseHeader(ihdr);
	}

	/// <summary>Decodes a PNG from a stream (read to the end, up to <see cref="CodecInput.DefaultMaxFileBytes"/>).</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="options">The options, or <c>null</c> for the defaults.</param>
	/// <param name="limits">The limits, or <c>null</c> for the defaults.</param>
	/// <returns>The image.</returns>
	public static DecodedImage Decode(Stream stream, PngDecoderOptions? options = null, CodecLimits? limits = null)
		=> Decode(CodecInput.ReadAll(stream), options, limits);

	/// <summary>Decodes a PNG file.</summary>
	/// <param name="data">The file bytes.</param>
	/// <param name="options">The options, or <c>null</c> for the defaults.</param>
	/// <param name="limits">The limits, or <c>null</c> for the defaults.</param>
	/// <returns>The image: one frame, <see cref="RawFormats.Png"/>, and the metadata as property items.</returns>
	/// <exception cref="InvalidDataException">The data is not a valid PNG or exceeds the limits.</exception>
	public static DecodedImage Decode(ReadOnlyMemory<byte> data, PngDecoderOptions? options = null, CodecLimits? limits = null)
	{
		options ??= PngDecoderOptions.Default;
		limits ??= CodecLimits.Default;
		return DecodeStill(ReadFile(data, options, limits), options, limits);
	}

	private static State ReadFile(ReadOnlyMemory<byte> data, PngDecoderOptions options, CodecLimits limits)
	{
		PngHeader header = ReadHeader(data.Span, !options.Lenient);
		CodecGuard.CheckDimensions(header.Width, header.Height, limits);

		State state = new() { Header = header };
		ReadChunks(data, state, options);

		if (state.Idat.Count == 0)
		{
			throw new InvalidDataException("The PNG file has no image data.");
		}

		if (header.ColorType == PngFormat.ColorPalette && state.Palette == null)
		{
			throw new InvalidDataException("The indexed PNG file has no palette.");
		}

		return state;
	}

	private static DecodedImage DecodeStill(State state, PngDecoderOptions options, CodecLimits limits)
	{
		DecodedImage image = new() { RawFormat = RawFormats.Png };
		image.Properties.AddRange(state.Properties);
		PixelBuffer pixels = DecodePixels(state, options, limits);
		SetResolution(pixels, state);
		image.Frames.Add(new DecodedFrame(pixels));
		return image;
	}

	private static void SetResolution(PixelBuffer pixels, State state)
	{
		if (state.PhysUnit == 1 && state.PhysX > 0 && state.PhysY > 0)
		{
			pixels.DpiX = (float)(state.PhysX * 0.0254);
			pixels.DpiY = (float)(state.PhysY * 0.0254);
		}
	}

	private static PngHeader ParseHeader(ReadOnlySpan<byte> ihdr)
	{
		uint width = BinaryPrimitives.ReadUInt32BigEndian(ihdr);
		uint height = BinaryPrimitives.ReadUInt32BigEndian(ihdr.Slice(4));
		int bitDepth = ihdr[8];
		int colorType = ihdr[9];
		if (width == 0 || height == 0 || width > int.MaxValue || height > int.MaxValue)
		{
			throw new InvalidDataException("Invalid PNG dimensions.");
		}

		if (!PngFormat.IsValid(colorType, bitDepth))
		{
			throw new InvalidDataException("Invalid PNG colour type and bit depth.");
		}

		if (ihdr[10] != 0 || ihdr[11] != 0 || ihdr[12] > 1)
		{
			throw new InvalidDataException("Unknown PNG compression, filter or interlace method.");
		}

		return new PngHeader((int)width, (int)height, bitDepth, colorType, ihdr[12] == 1);
	}

	private static void ReadChunks(ReadOnlyMemory<byte> memory, State state, PngDecoderOptions options)
	{
		ReadOnlySpan<byte> data = memory.Span;
		int position = 8 + 25;
		bool idatEnded = false;
		bool afterIdat = false;
		while (true)
		{
			if (data.Length - position < 12)
			{
				// end of file without IEND (or with trailing garbage shorter than a chunk).
				if (state.Idat.Count == 0 && data.Length - position > 0)
				{
					throw new InvalidDataException("Truncated PNG chunk.");
				}

				break;
			}

			uint length = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(position));
			uint type = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(position + 4));
			if (length > int.MaxValue || length > (uint)(data.Length - position - 12))
			{
				if (options.Lenient && type == PngFormat.IDAT && !idatEnded && data.Length - position > 8)
				{
					// GDI+ decodes the rows that a truncated file still holds.
					state.Idat.Add(memory.Slice(position + 8));
					break;
				}

				if (state.Idat.Count == 0 || type == PngFormat.IDAT)
				{
					throw new InvalidDataException("Truncated PNG chunk.");
				}

				break;
			}

			if (!PngFormat.IsValidType(type))
			{
				throw new InvalidDataException("Invalid PNG chunk type.");
			}

			ReadOnlySpan<byte> chunk = data.Slice(position + 8, (int)length);
			uint crc = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(position + 8 + (int)length));
			bool critical = PngFormat.IsCritical(type);
			bool crcOk = crc == Crc32.Compute(data.Slice(position + 4, 4), chunk);
			ReadOnlyMemory<byte> chunkMemory = memory.Slice(position + 8, (int)length);
			position += 12 + (int)length;
			if (!crcOk && !(critical && options.Lenient))
			{
				if (critical)
				{
					throw new InvalidDataException("PNG chunk CRC mismatch.");
				}

				continue;
			}

			if (type == PngFormat.IDAT)
			{
				if (idatEnded)
				{
					throw new InvalidDataException("The PNG IDAT chunks are not consecutive.");
				}

				state.Idat.Add(chunkMemory);
				if (!afterIdat)
				{
					state.Animation?.StartDefaultImage();
				}

				afterIdat = true;
				continue;
			}

			if (afterIdat)
			{
				idatEnded = true;
			}

			switch (type)
			{
				case PngFormat.IEND:
					return;

				case PngFormat.IHDR:
					throw new InvalidDataException("Duplicate IHDR chunk.");

				case PngFormat.PLTE:
					ReadPalette(chunk, state, afterIdat);
					break;

				case PngFormat.Trns:
					if (!afterIdat)
					{
						ReadTransparency(chunk, state);
					}

					break;

				case PngFormat.Gama:
					if (!afterIdat && chunk.Length == 4 && state.Gamma == 0)
					{
						state.Gamma = BinaryPrimitives.ReadUInt32BigEndian(chunk);
						if (state.Gamma != 0 && options.ReadMetadata)
						{
							state.AddProperty(PropertyTags.Rational(PropertyTags.Gamma, 100000, state.Gamma));
						}
					}

					break;

				case PngFormat.Srgb:
					if (!afterIdat)
					{
						state.HasColorSpace = true;
						if (chunk.Length == 1 && options.ReadMetadata)
						{
							state.AddProperty(PropertyTags.Byte(PropertyTags.SrgbRenderingIntent, chunk[0]));
						}
					}

					break;

				case PngFormat.Iccp:
					if (!afterIdat)
					{
						state.HasColorSpace = true;
						if (options.ReadMetadata)
						{
							ReadIccProfile(chunkMemory, state, options);
						}
					}

					break;

				case PngFormat.Chrm:
					if (options.ReadMetadata && chunk.Length == 32)
					{
						uint[] v = new uint[8];
						for (int i = 0; i < 8; i++)
						{
							v[i] = BinaryPrimitives.ReadUInt32BigEndian(chunk.Slice(i * 4));
						}

						state.AddProperty(PropertyTags.Rational(PropertyTags.WhitePoint, v[0], 100000, v[1], 100000));
						uint[] primaries = { v[2], 100000, v[3], 100000, v[4], 100000, v[5], 100000, v[6], 100000, v[7], 100000 };
						state.AddProperty(PropertyTags.Rational(PropertyTags.PrimaryChromaticities, primaries));
					}

					break;

				case PngFormat.Phys:
					if (chunk.Length == 9 && state.PhysUnit < 0)
					{
						state.PhysX = BinaryPrimitives.ReadUInt32BigEndian(chunk);
						state.PhysY = BinaryPrimitives.ReadUInt32BigEndian(chunk.Slice(4));
						state.PhysUnit = chunk[8];
						if (options.ReadMetadata)
						{
							state.AddProperty(PropertyTags.Byte(PropertyTags.PixelUnit, chunk[8]));
							state.AddProperty(PropertyTags.Long(PropertyTags.PixelPerUnitX, state.PhysX));
							state.AddProperty(PropertyTags.Long(PropertyTags.PixelPerUnitY, state.PhysY));
						}
					}

					break;

				case PngFormat.Actl:
					if (!afterIdat && state.Animation == null)
					{
						state.Animation = AnimationControl.Read(chunk, state.Header);
					}

					break;

				case PngFormat.Fctl:
					state.Animation?.AddFrame(chunk);
					break;

				case PngFormat.Fdat:
					state.Animation?.AddData(chunkMemory);
					break;

				case PngFormat.Time:
					if (options.ReadMetadata && chunk.Length == 7)
					{
						string text = FormattableString.Invariant(
							$"{BinaryPrimitives.ReadUInt16BigEndian(chunk):D4}:{chunk[2]:D2}:{chunk[3]:D2} {chunk[4]:D2}:{chunk[5]:D2}:{chunk[6]:D2}");
						state.AddProperty(PropertyTags.Ascii(PropertyTags.DateTime, text));
					}

					break;

				case PngFormat.Text:
				case PngFormat.Ztxt:
					if (options.ReadMetadata)
					{
						ReadText(chunkMemory, type == PngFormat.Ztxt, state, options);
					}

					break;

				default:
					if (critical)
					{
						throw new InvalidDataException("Unknown critical PNG chunk.");
					}

					break;
			}
		}
	}

	private static void ReadPalette(ReadOnlySpan<byte> chunk, State state, bool afterIdat)
	{
		if (state.Palette != null || afterIdat)
		{
			throw new InvalidDataException("Misplaced PLTE chunk.");
		}

		if (chunk.Length == 0 || chunk.Length % 3 != 0 || chunk.Length > 256 * 3)
		{
			throw new InvalidDataException("Invalid PLTE chunk length.");
		}

		// a suggested palette in truecolour images is not used; greyscale images must not have one: ignore it.
		if (state.Header.ColorType != PngFormat.ColorPalette)
		{
			return;
		}

		// entries beyond 2^bitdepth cannot be referenced: drop them (GDI+ parity: unverified, libpng truncates).
		int count = Math.Min(chunk.Length / 3, 1 << state.Header.BitDepth);
		uint[] palette = new uint[count];
		for (int i = 0; i < count; i++)
		{
			palette[i] = 0xFF000000u | ((uint)chunk[i * 3] << 16) | ((uint)chunk[(i * 3) + 1] << 8) | chunk[(i * 3) + 2];
		}

		state.Palette = palette;
	}

	private static void ReadTransparency(ReadOnlySpan<byte> chunk, State state)
	{
		switch (state.Header.ColorType)
		{
			case PngFormat.ColorPalette:
				// tRNS must follow PLTE; a tRNS before PLTE (or a second one) is ignored.
				if (state.Palette != null && !state.HasTransparency)
				{
					for (int i = 0; i < chunk.Length && i < state.Palette.Length; i++)
					{
						state.Palette[i] = (state.Palette[i] & 0x00FFFFFFu) | ((uint)chunk[i] << 24);
					}

					state.HasTransparency = true;
				}

				break;

			case PngFormat.ColorGrey:
				if (chunk.Length == 2 && !state.HasTransparency)
				{
					ushort grey = BinaryPrimitives.ReadUInt16BigEndian(chunk);
					state.Key = (grey, grey, grey);
					state.HasTransparency = true;
				}

				break;

			case PngFormat.ColorRgb:
				if (chunk.Length == 6 && !state.HasTransparency)
				{
					state.Key = (
						BinaryPrimitives.ReadUInt16BigEndian(chunk),
						BinaryPrimitives.ReadUInt16BigEndian(chunk.Slice(2)),
						BinaryPrimitives.ReadUInt16BigEndian(chunk.Slice(4)));
					state.HasTransparency = true;
				}

				break;

			// colour types with alpha must not have tRNS: ignore it.
		}
	}

	private static void ReadIccProfile(ReadOnlyMemory<byte> chunk, State state, PngDecoderOptions options)
	{
		ReadOnlySpan<byte> span = chunk.Span;
		int nul = span.IndexOf((byte)0);
		if (nul < 1 || nul > MaxTextKeyword || nul + 2 > span.Length || span[nul + 1] != 0)
		{
			return;
		}

		byte[]? profile = Zlib.TryDecompress(chunk.Slice(nul + 2), options.MaxIccProfileBytes);
		if (profile == null)
		{
			return;
		}

		state.AddProperty(PropertyTags.Ascii(PropertyTags.IccProfileDescriptor, span.Slice(0, nul)));
		state.AddProperty(new PropertyEntry(PropertyTags.IccProfile, PropertyTags.TypeByte, profile));
	}

	private static void ReadText(ReadOnlyMemory<byte> chunk, bool compressed, State state, PngDecoderOptions options)
	{
		ReadOnlySpan<byte> span = chunk.Span;
		int nul = span.IndexOf((byte)0);
		if (nul < 1 || nul > MaxTextKeyword)
		{
			return;
		}

		int id = RuntimeCompat.Latin1.GetString(span.Slice(0, nul)) switch
		{
			"Title" => PropertyTags.ImageTitle,
			"Author" => PropertyTags.Artist,
			"Description" => PropertyTags.ImageDescription,
			"Copyright" => PropertyTags.Copyright,
			"Software" => PropertyTags.SoftwareUsed,
			"Source" => PropertyTags.EquipModel,
			_ => 0,
		};
		if (id == 0)
		{
			return;
		}

		if (!compressed)
		{
			state.AddProperty(PropertyTags.Ascii(id, span.Slice(nul + 1)));
			return;
		}

		if (nul + 2 > span.Length || span[nul + 1] != 0)
		{
			return;
		}

		byte[]? text = Zlib.TryDecompress(chunk.Slice(nul + 2), options.MaxTextBytes);
		if (text != null)
		{
			state.AddProperty(PropertyTags.Ascii(id, text));
		}
	}

	private static PixelBuffer DecodePixels(State state, PngDecoderOptions options, CodecLimits limits)
	{
		PngHeader h = state.Header;
		int depth = h.BitDepth;
		int channels = PngFormat.Channels(h.ColorType);
		int bitsPerPixel = depth * channels;
		int bpp = Math.Max(1, bitsPerPixel / 8);
		bool key = state.HasTransparency && h.ColorType != PngFormat.ColorPalette;

		Kind kind;
		PixelLayout layout;
		if (options.GdiPlusLayouts)
		{
			// The layouts GDI+ (WIC) reports, from the GDI+ goldens: 16-bit samples are reduced to 8 bits, greyscale
			// deeper than 1 bit and indexed images with tRNS become 32bpp ARGB, 1-bit greyscale stays 1bpp indexed.
			switch (h.ColorType)
			{
				case PngFormat.ColorPalette when !state.HasTransparency:
				case PngFormat.ColorGrey when depth == 1 && !key:
					kind = Kind.Indices;
					layout = depth switch
					{
						1 => PixelLayout.Format1bppIndexed,
						4 => PixelLayout.Format4bppIndexed,
						_ => PixelLayout.Format8bppIndexed, // GDI+ parity: unverified (2-bit palette).
					};
					break;
				case PngFormat.ColorPalette:
					(kind, layout) = (Kind.PaletteArgb, PixelLayout.Format32bppArgb);
					break;
				case PngFormat.ColorGrey when depth <= 8:
					(kind, layout) = (Kind.GreyKey8, PixelLayout.Format32bppArgb);
					break;
				case PngFormat.ColorRgb when depth == 8:
					(kind, layout) = key ? (Kind.RgbKey8, PixelLayout.Format32bppArgb) : (Kind.Rgb8, PixelLayout.Format24bppRgb);
					break;
				case PngFormat.ColorGreyAlpha when depth == 8:
					(kind, layout) = (Kind.GreyAlpha8, PixelLayout.Format32bppArgb);
					break;
				case PngFormat.ColorRgba when depth == 8:
					(kind, layout) = (Kind.Rgba8, PixelLayout.Format32bppArgb);
					break;
				default:
					(kind, layout) = (Kind.Wide16To8, PixelLayout.Format32bppArgb);
					break;
			}
		}
		else
		{
			switch (h.ColorType)
			{
				case PngFormat.ColorPalette:
				case PngFormat.ColorGrey when depth <= 8 && !key:
					kind = Kind.Indices;
					layout = depth switch
					{
						1 => PixelLayout.Format1bppIndexed,
						4 => PixelLayout.Format4bppIndexed,
						_ => PixelLayout.Format8bppIndexed,
					};
					break;
				case PngFormat.ColorGrey when depth <= 8:
					(kind, layout) = (Kind.GreyKey8, PixelLayout.Format32bppArgb);
					break;
				case PngFormat.ColorGrey:
					(kind, layout) = key ? (Kind.GreyKey16, PixelLayout.Format64bppArgb) : (Kind.Grey16, PixelLayout.Format48bppRgb);
					break;
				case PngFormat.ColorGreyAlpha:
					(kind, layout) = depth == 8 ? (Kind.GreyAlpha8, PixelLayout.Format32bppArgb) : (Kind.GreyAlpha16, PixelLayout.Format64bppArgb);
					break;
				case PngFormat.ColorRgb when depth == 8:
					(kind, layout) = key ? (Kind.RgbKey8, PixelLayout.Format32bppArgb) : (Kind.Rgb8, PixelLayout.Format24bppRgb);
					break;
				case PngFormat.ColorRgb:
					(kind, layout) = key ? (Kind.RgbKey16, PixelLayout.Format64bppArgb) : (Kind.Rgb16, PixelLayout.Format48bppRgb);
					break;
				default:
					(kind, layout) = depth == 8 ? (Kind.Rgba8, PixelLayout.Format32bppArgb) : (Kind.Rgba16, PixelLayout.Format64bppArgb);
					break;
			}
		}

		long totalBytes = 0;
		PixelBuffer output = CodecGuard.Allocate(h.Width, h.Height, layout, limits, ref totalBytes);

		// the optional browser gamma correction (not GDI+): only with gAMA and without sRGB/iCCP.
		double exponent = 1;
		if (options.ApplyGamma && state.Gamma != 0 && !state.HasColorSpace)
		{
			exponent = 1 / (state.Gamma / 100000.0 * 2.2);
			if (!MathCompat.IsFinite(exponent) || Math.Abs(exponent - 1) < 1e-3)
			{
				exponent = 1;
			}
		}

		(ushort R, ushort G, ushort B) keyValue = key ? state.Key : (ushort.MaxValue, ushort.MaxValue, ushort.MaxValue);
		if (kind == Kind.GreyKey8 && !key)
		{
			// no tRNS: a key no 8-bit sample can match.
			keyValue = (ushort.MaxValue, 0, 0);
		}

		Converter converter = new(kind, depth, keyValue, exponent, channels, key) { ClearKeyedGrey = options.GdiPlusLayouts };
		if (kind == Kind.PaletteArgb)
		{
			converter.Palette = converter.GammaPalette(state.Palette!);
		}

		if (kind == Kind.Indices)
		{
			output.Palette = state.Palette != null ? converter.GammaPalette(state.Palette) : converter.GreyPalette(depth);
		}

		using ZLibStream zlib = new(new SegmentStream(state.Idat), CompressionMode.Decompress);
		try
		{
			DecodeImage(zlib, output, converter, h, bitsPerPixel, bpp);
		}
		catch (InvalidDataException) when (options.Lenient)
		{
			// a truncated or damaged stream: GDI+ keeps the rows decoded so far.
		}

		return output;
	}

	private static void DecodeImage(Stream zlib, PixelBuffer output, Converter converter, PngHeader h, int bitsPerPixel, int bpp)
	{
		if (!h.Interlaced)
		{
			DecodePass(zlib, output, converter, 0, 0, 1, 1, h.Width, h.Height, bitsPerPixel, bpp);
		}
		else
		{
			ReadOnlySpan<byte> adam7 = PngFormat.Adam7;
			for (int pass = 0; pass < 7; pass++)
			{
				int x0 = adam7[pass * 4], y0 = adam7[(pass * 4) + 1], dx = adam7[(pass * 4) + 2], dy = adam7[(pass * 4) + 3];
				int passWidth = (h.Width - x0 + dx - 1) / dx;
				int passHeight = (h.Height - y0 + dy - 1) / dy;
				if (passWidth > 0 && passHeight > 0)
				{
					DecodePass(zlib, output, converter, x0, y0, dx, dy, passWidth, passHeight, bitsPerPixel, bpp);
				}
			}
		}
	}

	private static void DecodePass(
		Stream zlib, PixelBuffer output, Converter converter, int x0, int y0, int dx, int dy, int width, int height, int bitsPerPixel, int bpp)
	{
		int rowBytes = (int)((((long)width * bitsPerPixel) + 7) / 8);
		int outBits = PixelLayoutInfo.BitsPerPixel(output.Layout);
		bool direct = dx == 1;
		int unpackedBpp = Math.Max(1, outBits / 8);

		// two slots (filter byte + scanline) alternate as current and previous row; rented, not allocated per pass.
		int slot = rowBytes + 1;
		int tempSize = direct ? 0 : checked(width * unpackedBpp);
		byte[] buffer = ArrayBuffers<byte>.Rent(checked((2 * slot) + tempSize));
		try
		{
			Span<byte> temp = buffer.AsSpan(2 * slot, tempSize);
			for (int i = 0; i < height; i++)
			{
				Span<byte> current = buffer.AsSpan((i & 1) * slot, slot);
				Span<byte> previous = buffer.AsSpan((((i + 1) & 1) * slot) + 1, rowBytes);
				if (i == 0)
				{
					// the first row of a pass is filtered against a row of zeros.
					previous.Clear();
				}

				Zlib.ReadExactly(zlib, current);
				Span<byte> row = current.Slice(1);
				PngFilters.Unfilter(current[0], row, previous, bpp);
				Span<byte> dst = output.Data.AsSpan((y0 + (i * dy)) * output.Stride, output.Stride);
				if (direct)
				{
					converter.Convert(row, dst, width, unpack: false);
				}
				else
				{
					converter.Convert(row, temp, width, unpack: true);
					Scatter(temp, dst, width, x0, dx, outBits);
				}
			}
		}
		finally
		{
			ArrayBuffers<byte>.Return(buffer);
		}
	}

	private static void Scatter(ReadOnlySpan<byte> pixels, Span<byte> row, int count, int x0, int dx, int outBits)
	{
		if (outBits < 8)
		{
			int mask = (1 << outBits) - 1;
			for (int i = 0, x = x0; i < count; i++, x += dx)
			{
				int bit = x * outBits;
				int shift = 8 - outBits - (bit & 7);
				ref byte b = ref row[bit >> 3];
				b = (byte)((b & ~(mask << shift)) | ((pixels[i] & mask) << shift));
			}

			return;
		}

		int size = outBits / 8;
		for (int i = 0, x = x0; i < count; i++, x += dx)
		{
			pixels.Slice(i * size, size).CopyTo(row.Slice(x * size));
		}
	}

	private sealed class State
	{
		public List<ReadOnlyMemory<byte>> Idat { get; init; } = new();

		public List<PropertyEntry> Properties { get; } = new();

		public PngHeader Header { get; init; }

		public uint[]? Palette { get; set; }

		public bool HasTransparency { get; set; }

		public (ushort R, ushort G, ushort B) Key { get; set; }

		public uint Gamma { get; set; }

		public bool HasColorSpace { get; set; }

		public int PhysUnit { get; set; } = -1;

		public uint PhysX { get; set; }

		public uint PhysY { get; set; }

		public AnimationControl? Animation { get; set; }

		/// <summary>Returns the state to decode an animation frame with: its header and data, and the colors of this file.</summary>
		public State ForFrame(PngHeader header, List<ReadOnlyMemory<byte>> data) => new()
		{
			Header = header,
			Idat = data,
			Palette = this.Palette,
			HasTransparency = this.HasTransparency,
			Key = this.Key,
			Gamma = this.Gamma,
			HasColorSpace = this.HasColorSpace,
		};

		public void AddProperty(PropertyEntry entry)
		{
			foreach (PropertyEntry existing in this.Properties)
			{
				if (existing.Id == entry.Id)
				{
					return;
				}
			}

			this.Properties.Add(entry);
		}
	}

	/// <summary>Converts reconstructed scanlines to the output layout.</summary>
	private sealed class Converter
	{
		private readonly Kind kind;
		private readonly int depth;
		private readonly (ushort R, ushort G, ushort B) key;
		private readonly byte[]? gamma8;
		private readonly ushort[]? wide;

		private readonly int channels;
		private readonly bool hasKey;

		public Converter(Kind kind, int depth, (ushort R, ushort G, ushort B) key, double exponent, int channels = 0, bool hasKey = false)
		{
			this.kind = kind;
			this.depth = depth;
			this.key = key;
			this.channels = channels;
			this.hasKey = hasKey;
			if (exponent != 1)
			{
				this.gamma8 = new byte[256];
				for (int i = 0; i < 256; i++)
				{
					this.gamma8[i] = (byte)Math.Round(Math.Pow(i / 255.0, exponent) * 255);
				}
			}

			if (depth == 16 && kind != Kind.Wide16To8)
			{
				ushort[] toWide = WideSamples.ColorToWide;
				if (exponent == 1)
				{
					this.wide = toWide;
				}
				else
				{
					this.wide = new ushort[65536];
					for (int i = 0; i < 65536; i++)
					{
						this.wide[i] = toWide[(int)Math.Round(Math.Pow(i / 65535.0, exponent) * 65535)];
					}
				}
			}
		}

		/// <summary>Gets or sets a value indicating whether greyscale pixels that match the tRNS key become transparent black (GDI+ goldens).</summary>
		public bool ClearKeyedGrey { get; set; }

		/// <summary>Gets or sets the palette of <see cref="Kind.PaletteArgb"/>.</summary>
		public uint[]? Palette { get; set; }

		public uint[] GammaPalette(uint[] palette)
		{
			uint[] result = (uint[])palette.Clone();
			if (this.gamma8 != null)
			{
				for (int i = 0; i < result.Length; i++)
				{
					uint c = result[i];
					result[i] = (c & 0xFF000000u)
						| ((uint)this.gamma8[(c >> 16) & 0xFF] << 16)
						| ((uint)this.gamma8[(c >> 8) & 0xFF] << 8)
						| this.gamma8[c & 0xFF];
				}
			}

			return result;
		}

		public uint[] GreyPalette(int depth)
		{
			int count = 1 << depth;
			uint[] palette = new uint[count];
			for (int i = 0; i < count; i++)
			{
				uint v = (uint)(i * 255 / (count - 1));
				palette[i] = 0xFF000000u | (v * 0x010101u);
			}

			return this.GammaPalette(palette);
		}

		public void Convert(ReadOnlySpan<byte> raw, Span<byte> dst, int count, bool unpack)
		{
			switch (this.kind)
			{
				case Kind.Indices:
					if (this.depth == 8)
					{
						raw.Slice(0, count).CopyTo(dst);
					}
					else if (unpack || this.depth == 2)
					{
						for (int i = 0; i < count; i++)
						{
							dst[i] = (byte)Sample(raw, i, this.depth);
						}
					}
					else
					{
						int bytes = ((count * this.depth) + 7) / 8;
						raw.Slice(0, bytes).CopyTo(dst);
						int used = (count * this.depth) & 7;
						if (used != 0)
						{
							dst[bytes - 1] &= (byte)(0xFF << (8 - used));
						}
					}

					break;

				case Kind.PaletteArgb:
				{
					uint[] palette = this.Palette!;
					for (int i = 0; i < count; i++)
					{
						int index = Sample(raw, i, this.depth);
						uint c = index < palette.Length ? palette[index] : 0xFF000000u; // GDI+ parity: unverified (index past PLTE).
						BinaryPrimitives.WriteUInt32LittleEndian(dst.Slice(i * 4), c);
					}

					break;
				}

				case Kind.Wide16To8:
				{
					int n = this.channels;
					for (int i = 0; i < count; i++)
					{
						ReadOnlySpan<byte> s = raw.Slice(i * n * 2);
						ushort r = BinaryPrimitives.ReadUInt16BigEndian(s);
						ushort g = n >= 3 ? BinaryPrimitives.ReadUInt16BigEndian(s.Slice(2)) : r;
						ushort b = n >= 3 ? BinaryPrimitives.ReadUInt16BigEndian(s.Slice(4)) : r;
						byte a = n switch
						{
							2 => s[2],
							4 => s[6],
							_ => this.hasKey && r == this.key.R && (n == 1 || (g == this.key.G && b == this.key.B)) ? (byte)0 : (byte)255,
						};
						int o = i * 4;
						dst[o] = this.Gamma((byte)(b >> 8));
						dst[o + 1] = this.Gamma((byte)(g >> 8));
						dst[o + 2] = this.Gamma((byte)(r >> 8));
						dst[o + 3] = a;
					}

					break;
				}

				case Kind.GreyKey8:
				{
					int max = (1 << this.depth) - 1;
					for (int i = 0; i < count; i++)
					{
						int s = Sample(raw, i, this.depth);
						byte v = this.Gamma((byte)(s * 255 / max));
						bool transparent = s == this.key.R;
						if (transparent && this.ClearKeyedGrey)
						{
							v = 0;
						}

						int o = i * 4;
						dst[o] = v;
						dst[o + 1] = v;
						dst[o + 2] = v;
						dst[o + 3] = transparent ? (byte)0 : (byte)255;
					}

					break;
				}

				case Kind.Grey16:
				case Kind.GreyKey16:
				{
					bool alpha = this.kind == Kind.GreyKey16;
					int size = alpha ? 8 : 6;
					for (int i = 0; i < count; i++)
					{
						ushort s = BinaryPrimitives.ReadUInt16BigEndian(raw.Slice(i * 2));
						ushort v = this.wide![s];
						Span<byte> o = dst.Slice(i * size);
						BinaryPrimitives.WriteUInt16LittleEndian(o, v);
						BinaryPrimitives.WriteUInt16LittleEndian(o.Slice(2), v);
						BinaryPrimitives.WriteUInt16LittleEndian(o.Slice(4), v);
						if (alpha)
						{
							BinaryPrimitives.WriteUInt16LittleEndian(o.Slice(6), s == this.key.R ? (ushort)0 : (ushort)WideSamples.One);
						}
					}

					break;
				}

				case Kind.GreyAlpha8:
					for (int i = 0; i < count; i++)
					{
						byte v = this.Gamma(raw[i * 2]);
						int o = i * 4;
						dst[o] = v;
						dst[o + 1] = v;
						dst[o + 2] = v;
						dst[o + 3] = raw[(i * 2) + 1];
					}

					break;

				case Kind.GreyAlpha16:
					for (int i = 0; i < count; i++)
					{
						ushort v = this.wide![BinaryPrimitives.ReadUInt16BigEndian(raw.Slice(i * 4))];
						ushort a = WideSamples.AlphaToWide(BinaryPrimitives.ReadUInt16BigEndian(raw.Slice((i * 4) + 2)));
						Span<byte> o = dst.Slice(i * 8);
						BinaryPrimitives.WriteUInt16LittleEndian(o, v);
						BinaryPrimitives.WriteUInt16LittleEndian(o.Slice(2), v);
						BinaryPrimitives.WriteUInt16LittleEndian(o.Slice(4), v);
						BinaryPrimitives.WriteUInt16LittleEndian(o.Slice(6), a);
					}

					break;

				case Kind.Rgb8:
					if (this.gamma8 == null)
					{
						ChannelSwap.Swap24(raw, dst, count);
					}
					else
					{
						byte[] g = this.gamma8;
						for (int i = 0, o = 0; i < count; i++, o += 3)
						{
							dst[o] = g[raw[o + 2]];
							dst[o + 1] = g[raw[o + 1]];
							dst[o + 2] = g[raw[o]];
						}
					}

					break;

				case Kind.RgbKey8:
					for (int i = 0; i < count; i++)
					{
						byte r = raw[i * 3], g = raw[(i * 3) + 1], b = raw[(i * 3) + 2];
						int o = i * 4;
						dst[o] = this.Gamma(b);
						dst[o + 1] = this.Gamma(g);
						dst[o + 2] = this.Gamma(r);
						dst[o + 3] = r == this.key.R && g == this.key.G && b == this.key.B ? (byte)0 : (byte)255;
					}

					break;

				case Kind.Rgb16:
				case Kind.RgbKey16:
				{
					bool alpha = this.kind == Kind.RgbKey16;
					int size = alpha ? 8 : 6;
					ushort[] w = this.wide!;
					for (int i = 0; i < count; i++)
					{
						ReadOnlySpan<byte> s = raw.Slice(i * 6);
						ushort r = BinaryPrimitives.ReadUInt16BigEndian(s);
						ushort g = BinaryPrimitives.ReadUInt16BigEndian(s.Slice(2));
						ushort b = BinaryPrimitives.ReadUInt16BigEndian(s.Slice(4));
						Span<byte> o = dst.Slice(i * size);
						BinaryPrimitives.WriteUInt16LittleEndian(o, w[b]);
						BinaryPrimitives.WriteUInt16LittleEndian(o.Slice(2), w[g]);
						BinaryPrimitives.WriteUInt16LittleEndian(o.Slice(4), w[r]);
						if (alpha)
						{
							bool transparent = r == this.key.R && g == this.key.G && b == this.key.B;
							BinaryPrimitives.WriteUInt16LittleEndian(o.Slice(6), transparent ? (ushort)0 : (ushort)WideSamples.One);
						}
					}

					break;
				}

				case Kind.Rgba8:
					if (this.gamma8 == null)
					{
						ChannelSwap.Swap32(raw, dst, count);
					}
					else
					{
						byte[] g = this.gamma8;
						for (int o = 0; o < count * 4; o += 4)
						{
							byte r = raw[o];
							dst[o] = g[raw[o + 2]];
							dst[o + 1] = g[raw[o + 1]];
							dst[o + 2] = g[r];
							dst[o + 3] = raw[o + 3];
						}
					}

					break;

				case Kind.Rgba16:
				{
					ushort[] w = this.wide!;
					for (int i = 0; i < count; i++)
					{
						ReadOnlySpan<byte> s = raw.Slice(i * 8);
						Span<byte> o = dst.Slice(i * 8);
						BinaryPrimitives.WriteUInt16LittleEndian(o, w[BinaryPrimitives.ReadUInt16BigEndian(s.Slice(4))]);
						BinaryPrimitives.WriteUInt16LittleEndian(o.Slice(2), w[BinaryPrimitives.ReadUInt16BigEndian(s.Slice(2))]);
						BinaryPrimitives.WriteUInt16LittleEndian(o.Slice(4), w[BinaryPrimitives.ReadUInt16BigEndian(s)]);
						BinaryPrimitives.WriteUInt16LittleEndian(o.Slice(6), WideSamples.AlphaToWide(BinaryPrimitives.ReadUInt16BigEndian(s.Slice(6))));
					}

					break;
				}
			}
		}

		private static int Sample(ReadOnlySpan<byte> raw, int index, int depth)
		{
			int bit = index * depth;
			return (raw[bit >> 3] >> (8 - depth - (bit & 7))) & ((1 << depth) - 1);
		}

		private byte Gamma(byte value) => this.gamma8 == null ? value : this.gamma8[value];
	}
}
