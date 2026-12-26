// Copyright (c) Ice Tea Group LLC.

using System.Buffers;
using System.Buffers.Binary;
using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Codecs.Tiff;
using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Pixels;
using System.IO.Compression;

namespace System.Drawing.Engine.Codecs.Psd;

/// <summary>
/// Decodes the flattened picture of Photoshop files, PSD and PSB (Adobe Photoshop File Formats Specification): the
/// image data section, which holds all visible layers merged. The layers themselves are not read.
/// </summary>
/// <remarks>
/// <para><b>Colors.</b> Bitmap, grayscale, duotone (as grayscale, as the specification asks of readers), indexed, RGB,
/// CMYK (converted without its profile, like CMYK JPEG and TIFF files), Lab and multichannel (its first inks as cyan,
/// magenta, yellow and black), of 1, 8, 16 and 32 bits per channel. The output has 8 bits per channel; 32-bit samples are
/// linear light and clipped to 0 to 1.</para>
/// <para><b>Layouts.</b> <see cref="PixelLayout.Format32bppArgb"/> when the merged picture has transparency (a negative
/// layer count, or an indexed file with a transparent index), else <see cref="PixelLayout.Format24bppRgb"/>. Photoshop
/// stores the colors of a transparent picture blended with white, which is undone. Other channels (saved selections,
/// spot colors) are ignored.</para>
/// <para><b>Files without a flattened picture.</b> Photoshop writes a blank picture when "Maximize Compatibility" is off
/// and notes it in the version resource; such a file throws <see cref="NotSupportedException"/>.</para>
/// <para><b>Properties.</b> The ICC profile, the EXIF tags and the resolution.</para>
/// </remarks>
internal static class PsdDecoder
{
	private const int ModeBitmap = 0;
	private const int ModeGray = 1;
	private const int ModeIndexed = 2;
	private const int ModeRgb = 3;
	private const int ModeCmyk = 4;
	private const int ModeMultichannel = 7;
	private const int ModeDuotone = 8;
	private const int ModeLab = 9;

	private const int ResourceResolution = 0x03ED;
	private const int ResourceIccProfile = 0x040F;
	private const int ResourceTransparentIndex = 0x0417;
	private const int ResourceVersionInfo = 0x0421;
	private const int ResourceExif = 0x0422;

	/// <summary>Returns whether <paramref name="data"/> starts with the header of a PSD or PSB file.</summary>
	/// <param name="data">The first bytes of the file.</param>
	/// <returns><c>true</c> for a Photoshop file.</returns>
	public static bool IsPsd(ReadOnlySpan<byte> data)
		=> data.Length >= 6 && data.StartsWith("8BPS"u8) && data[4] == 0 && data[5] is 1 or 2;

	/// <summary>Decodes the flattened picture.</summary>
	/// <param name="data">The file.</param>
	/// <param name="limits">The limits, or <c>null</c> for the defaults.</param>
	/// <returns>The image, with one frame.</returns>
	/// <exception cref="InvalidDataException">The data is not a valid Photoshop file or exceeds the limits.</exception>
	/// <exception cref="NotSupportedException">The file has no flattened picture, or uses an unknown color mode.</exception>
	public static DecodedImage Decode(byte[] data, CodecLimits? limits = null)
	{
		Arguments.ThrowIfNull(data);
		limits ??= CodecLimits.Default;
		Header header = ReadHeader(data);
		CodecGuard.CheckDimensions(header.Width, header.Height, limits);

		DecodedImage image = new() { RawFormat = RawFormats.Psd };
		int position = 26;
		ReadOnlySpan<byte> colorData = Section(data, ref position, wide: false);
		Resources resources = ReadResources(Section(data, ref position, wide: false), image.Properties);
		bool transparent = HasMergedTransparency(Section(data, ref position, header.Large), header.Large);
		if (!resources.HasMergedPicture)
		{
			throw new NotSupportedException("The Photoshop file was saved without its flattened picture.");
		}

		uint[]? palette = header.Mode == ModeIndexed ? ReadPalette(colorData, resources.TransparentIndex) : null;
		int colors = ColorChannels(header);
		bool alpha = palette == null && transparent && header.Channels > colors;
		PixelLayout layout = alpha || (palette != null && resources.TransparentIndex >= 0) ? PixelLayout.Format32bppArgb : PixelLayout.Format24bppRgb;

		// Pixels with a palette are written by RowWriter at the stride of the layout; planes hold 8-bit samples.
		long total = 0;
		int planes = colors + (alpha ? 1 : 0);
		long planeBytes = (long)header.Width * header.Height * planes;
		if (planeBytes > limits.MaxTotalBytes || planeBytes > ArrayCompat.MaxLength)
		{
			throw new InvalidDataException("The image is larger than the decoder limits.");
		}

		using PlaneReader reader = new(data, position, header);
		reader.CheckSize(planes);
		PixelBuffer pixels = CodecGuard.Allocate(header.Width, header.Height, layout, limits, ref total);
		byte[] samples = ArrayBuffers<byte>.Rent((int)planeBytes);
		try
		{
			reader.Read(samples.AsSpan(0, (int)planeBytes), planes, colors);
			ConvertRows(samples, header, pixels, palette, colors, alpha);
		}
		finally
		{
			ArrayBuffers<byte>.Return(samples);
		}

		if (resources.DpiX > 0 && resources.DpiY > 0)
		{
			pixels.DpiX = resources.DpiX;
			pixels.DpiY = resources.DpiY;
		}

		image.Frames.Add(new DecodedFrame(pixels));
		return image;
	}

	private static Header ReadHeader(ReadOnlySpan<byte> data)
	{
		if (!IsPsd(data) || data.Length < 26)
		{
			throw new InvalidDataException("Not a Photoshop file.");
		}

		Header header = new(
			data[5] == 2,
			BinaryPrimitives.ReadUInt16BigEndian(data.Slice(12)),
			BinaryPrimitives.ReadInt32BigEndian(data.Slice(18)),
			BinaryPrimitives.ReadInt32BigEndian(data.Slice(14)),
			BinaryPrimitives.ReadUInt16BigEndian(data.Slice(22)),
			BinaryPrimitives.ReadUInt16BigEndian(data.Slice(24)));
		if (header.Mode is not (ModeBitmap or ModeGray or ModeIndexed or ModeRgb or ModeCmyk or ModeMultichannel or ModeDuotone or ModeLab))
		{
			throw new NotSupportedException("The color mode of the Photoshop file is not supported.");
		}

		bool validDepth = header.Mode switch
		{
			ModeBitmap => header.Depth == 1,
			ModeIndexed => header.Depth == 8,
			_ => header.Depth is 8 or 16 or 32,
		};
		if (!validDepth || header.Channels is < 1 or > 56 || header.Channels < ColorChannels(header))
		{
			throw new InvalidDataException("Invalid channels or depth of a Photoshop file.");
		}

		return header;
	}

	private static int ColorChannels(Header header) => header.Mode switch
	{
		ModeRgb or ModeLab => 3,
		ModeCmyk => 4,
		ModeMultichannel => header.Channels >= 4 ? 4 : header.Channels == 3 ? 3 : 1,
		_ => 1,
	};

	/// <summary>Reads a section that starts with its length, which is 8 bytes long in some sections of PSB files.</summary>
	private static ReadOnlySpan<byte> Section(ReadOnlySpan<byte> data, ref int position, bool wide)
	{
		int prefix = wide ? 8 : 4;
		if (data.Length - position < prefix)
		{
			throw new InvalidDataException("The Photoshop file is truncated.");
		}

		ulong length = ReadLength(data.Slice(position), wide);
		position += prefix;
		if (length > (ulong)(data.Length - position))
		{
			throw new InvalidDataException("The Photoshop file is truncated.");
		}

		ReadOnlySpan<byte> section = data.Slice(position, (int)length);
		position += (int)length;
		return section;
	}

	private static ulong ReadLength(ReadOnlySpan<byte> data, bool wide)
		=> wide ? BinaryPrimitives.ReadUInt64BigEndian(data) : BinaryPrimitives.ReadUInt32BigEndian(data);

	/// <summary>Reads the image resources used here; a damaged resource ends the list.</summary>
	private static Resources ReadResources(ReadOnlySpan<byte> section, List<PropertyEntry> properties)
	{
		Resources result = new();
		int position = 0;
		while (section.Length - position >= 12)
		{
			ReadOnlySpan<byte> block = section.Slice(position);
			int id = BinaryPrimitives.ReadUInt16BigEndian(block.Slice(4));

			// The signature ("8BIM", "MeSa", ...), the id, a Pascal string padded to an even size, then the data.
			int start = 6 + ((block[6] + 2) & ~1);
			if (block.Length - start < 4)
			{
				break;
			}

			uint length = BinaryPrimitives.ReadUInt32BigEndian(block.Slice(start));
			start += 4;
			if (length > (uint)(block.Length - start))
			{
				break;
			}

			ReadOnlySpan<byte> value = block.Slice(start, (int)length);
			switch (id)
			{
				case ResourceResolution when value.Length >= 16:
					// 16.16 fixed point numbers, in pixels per inch whatever unit is displayed.
					result.DpiX = BinaryPrimitives.ReadUInt32BigEndian(value) / 65536f;
					result.DpiY = BinaryPrimitives.ReadUInt32BigEndian(value.Slice(8)) / 65536f;
					break;
				case ResourceIccProfile when value.Length > 0:
					properties.Add(new PropertyEntry(PropertyTags.IccProfile, PropertyTags.TypeByte, value.ToArray()));
					break;
				case ResourceTransparentIndex when value.Length >= 2:
					result.TransparentIndex = BinaryPrimitives.ReadInt16BigEndian(value);
					break;
				case ResourceVersionInfo when value.Length >= 5:
					result.HasMergedPicture = value[4] != 0;
					break;
				case ResourceExif:
					JpegExif.Read(value, properties);
					break;
			}

			position += start + (int)length + ((int)length & 1);
		}

		return result;
	}

	/// <summary>Returns whether the first channel after the colors is the transparency of the merged picture.</summary>
	private static bool HasMergedTransparency(ReadOnlySpan<byte> section, bool large)
	{
		int prefix = large ? 8 : 4;
		if (section.Length < prefix)
		{
			return false;
		}

		// The layer info: a negative layer count says so.
		ulong length = ReadLength(section, large);
		ReadOnlySpan<byte> rest = section.Slice(prefix);
		if (length >= 2)
		{
			return rest.Length >= 2 && BinaryPrimitives.ReadInt16BigEndian(rest) < 0;
		}

		// 16- and 32-bit files keep their layer info in a tagged block, after the global layer mask.
		if (length > (ulong)rest.Length || rest.Length - (int)length < 4)
		{
			return false;
		}

		rest = rest.Slice((int)length);
		uint mask = BinaryPrimitives.ReadUInt32BigEndian(rest);
		if (mask > (uint)(rest.Length - 4))
		{
			return false;
		}

		rest = rest.Slice(4 + (int)mask);
		while (rest.Length >= 12)
		{
			// Blocks are padded to 4 bytes, which some lengths do not include: look for the next signature.
			if (!rest.StartsWith("8BIM"u8) && !rest.StartsWith("8B64"u8))
			{
				rest = rest.Slice(1);
				continue;
			}

			ReadOnlySpan<byte> key = rest.Slice(4, 4);
			if (key.SequenceEqual("Mtrn"u8) || key.SequenceEqual("Mt16"u8) || key.SequenceEqual("Mt32"u8))
			{
				return true;
			}

			bool layers = key.SequenceEqual("Lr16"u8) || key.SequenceEqual("Lr32"u8) || key.SequenceEqual("Layr"u8);
			bool wide = large && (layers || IsWideBlock(key));
			int start = wide ? 16 : 12;
			if (rest.Length < start)
			{
				return false;
			}

			ulong size = ReadLength(rest.Slice(8), wide);
			rest = rest.Slice(start);
			if (size > (ulong)rest.Length)
			{
				return false;
			}

			if (layers && size >= 2)
			{
				return BinaryPrimitives.ReadInt16BigEndian(rest) < 0;
			}

			rest = rest.Slice((int)size);
		}

		return false;
	}

	/// <summary>Returns whether a tagged block has an 8-byte length in PSB files.</summary>
	private static bool IsWideBlock(ReadOnlySpan<byte> key)
		=> key.SequenceEqual("LMsk"u8) || key.SequenceEqual("Alph"u8) || key.SequenceEqual("FMsk"u8) || key.SequenceEqual("lnk2"u8)
			|| key.SequenceEqual("FEid"u8) || key.SequenceEqual("FXid"u8) || key.SequenceEqual("PxSD"u8);

	private static uint[] ReadPalette(ReadOnlySpan<byte> table, int transparentIndex)
	{
		if (table.Length < 768)
		{
			throw new InvalidDataException("The indexed Photoshop file has no color table.");
		}

		uint[] palette = new uint[256];
		for (int i = 0; i < 256; i++)
		{
			palette[i] = i == transparentIndex ? 0 : 0xFF000000u | ((uint)table[i] << 16) | ((uint)table[256 + i] << 8) | table[512 + i];
		}

		return palette;
	}

	/// <summary>Converts the planes of 8-bit samples to the pixels.</summary>
	private static void ConvertRows(byte[] samples, Header header, PixelBuffer pixels, uint[]? palette, int colors, bool alpha)
	{
		int width = header.Width;
		int plane = width * header.Height;
		int size = pixels.Layout == PixelLayout.Format32bppArgb ? 4 : 3;
		(int L, int A, int B, byte R, byte G, byte Blue) lab = (-1, 0, 0, 0, 0, 0);
		for (int y = 0; y < header.Height; y++)
		{
			Span<byte> row = pixels.Row(y);
			ReadOnlySpan<byte> c0 = samples.AsSpan(y * width, width);
			ReadOnlySpan<byte> c1 = colors >= 3 ? samples.AsSpan(plane + (y * width), width) : default;
			ReadOnlySpan<byte> c2 = colors >= 3 ? samples.AsSpan((2 * plane) + (y * width), width) : default;
			ReadOnlySpan<byte> c3 = colors >= 4 ? samples.AsSpan((3 * plane) + (y * width), width) : default;
			ReadOnlySpan<byte> a = alpha ? samples.AsSpan((colors * plane) + (y * width), width) : default;
			for (int x = 0, o = 0; x < width; x++, o += size)
			{
				if (palette != null)
				{
					uint color = palette[c0[x]];
					row[o] = (byte)color;
					row[o + 1] = (byte)(color >> 8);
					row[o + 2] = (byte)(color >> 16);
					if (size == 4)
					{
						row[o + 3] = (byte)(color >> 24);
					}

					continue;
				}

				if (header.Mode == ModeLab)
				{
					if (lab.L != c0[x] || lab.A != c1[x] || lab.B != c2[x])
					{
						(byte r, byte g, byte b) = LabColor.ToSrgb(c0[x] * (100 / 255.0), c1[x] - 128, c2[x] - 128);
						lab = (c0[x], c1[x], c2[x], r, g, b);
					}

					row[o] = lab.Blue;
					row[o + 1] = lab.G;
					row[o + 2] = lab.R;
				}
				else if (colors == 4)
				{
					// Inks are stored inverted (0 = full ink), as in Adobe's CMYK JPEG files.
					int k = c3[x];
					row[o] = (byte)(((c2[x] * k) + 127) / 255);
					row[o + 1] = (byte)(((c1[x] * k) + 127) / 255);
					row[o + 2] = (byte)(((c0[x] * k) + 127) / 255);
				}
				else if (colors == 3)
				{
					row[o] = c2[x];
					row[o + 1] = c1[x];
					row[o + 2] = c0[x];
				}
				else
				{
					row[o] = row[o + 1] = row[o + 2] = c0[x];
				}

				if (size == 4)
				{
					int opacity = a[x];
					row[o + 3] = (byte)opacity;
					if (opacity is > 0 and < 255)
					{
						row[o] = RemoveWhite(row[o], opacity);
						row[o + 1] = RemoveWhite(row[o + 1], opacity);
						row[o + 2] = RemoveWhite(row[o + 2], opacity);
					}
				}
			}
		}
	}

	/// <summary>Undoes the blend of a color with white: stored = color × alpha + white × (1 - alpha).</summary>
	private static byte RemoveWhite(int stored, int alpha)
		=> (byte)MathCompat.Clamp((((stored + alpha - 255) * 255) + (alpha / 2)) / alpha, 0, 255);

	private readonly record struct Header(bool Large, int Channels, int Width, int Height, int Depth, int Mode)
	{
		/// <summary>Gets the size of a row of one channel.</summary>
		public int RowBytes => this.Depth == 1 ? (this.Width + 7) / 8 : checked(this.Width * (this.Depth / 8));
	}

	private sealed class Resources
	{
		public float DpiX { get; set; }

		public float DpiY { get; set; }

		public int TransparentIndex { get; set; } = -1;

		public bool HasMergedPicture { get; set; } = true;
	}

	/// <summary>Reads the rows of the image data section, channel after channel, as 8-bit samples.</summary>
	private sealed class PlaneReader : IDisposable
	{
		private readonly byte[] data;
		private readonly Header header;
		private readonly int compression;
		private readonly int start;
		private readonly byte[] row;

		public PlaneReader(byte[] data, int position, Header header)
		{
			if (data.Length - position < 2)
			{
				throw new InvalidDataException("The Photoshop file has no flattened picture.");
			}

			this.data = data;
			this.header = header;
			this.compression = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(position));
			this.start = position + 2;
			if (this.compression > 3)
			{
				throw new NotSupportedException("The compression of the Photoshop file is not supported.");
			}

			this.row = ArrayBuffers<byte>.Rent(header.RowBytes);
		}

		/// <summary>Checks that the file can hold the planes before memory is allocated for them.</summary>
		public void CheckSize(int planes)
		{
			long rows = (long)this.header.Height * planes;
			long needed = this.compression switch
			{
				0 => rows * this.header.RowBytes,
				1 => (long)this.header.Height * this.header.Channels * (this.header.Large ? 4 : 2),
				_ => rows * this.header.RowBytes / 1100,
			};
			if (needed > this.data.Length - this.start)
			{
				throw new InvalidDataException("The Photoshop file is truncated.");
			}
		}

		/// <summary>Reads the first planes.</summary>
		/// <param name="samples">Receives the 8-bit samples, plane after plane.</param>
		/// <param name="planes">The number of planes.</param>
		/// <param name="colors">The number of color planes; the ones after them are opacity.</param>
		public void Read(Span<byte> samples, int planes, int colors)
		{
			int colorRows = this.header.Height * colors;
			int rows = this.header.Height * planes;
			Span<byte> row = this.row.AsSpan(0, this.header.RowBytes);
			if (this.compression == 1)
			{
				// PackBits: the compressed size of every row of every channel, then the rows.
				int entry = this.header.Large ? 4 : 2;
				long position = this.start + ((long)this.header.Height * this.header.Channels * entry);
				for (int i = 0; i < rows; i++)
				{
					ReadOnlySpan<byte> size = this.data.AsSpan(this.start + (i * entry));
					long length = this.header.Large ? BinaryPrimitives.ReadUInt32BigEndian(size) : BinaryPrimitives.ReadUInt16BigEndian(size);
					if (length > this.data.Length - position)
					{
						throw new InvalidDataException("The Photoshop file is truncated.");
					}

					int count = TiffPackBits.Decode(this.data.AsSpan((int)position, (int)length), row);
					row.Slice(count).Clear();
					position += length;
					this.Convert(row, samples.Slice(i * this.header.Width, this.header.Width), linear: i < colorRows);
				}

				return;
			}

			if (this.compression == 0)
			{
				for (int i = 0; i < rows; i++)
				{
					this.data.AsSpan(this.start + (i * row.Length), row.Length).CopyTo(row);
					this.Convert(row, samples.Slice(i * this.header.Width, this.header.Width), linear: i < colorRows);
				}

				return;
			}

			using ZLibStream zlib = new(new MemoryStream(this.data, this.start, this.data.Length - this.start), CompressionMode.Decompress);
			for (int i = 0; i < rows; i++)
			{
				Zlib.ReadExactly(zlib, row);
				if (this.compression == 3)
				{
					this.Unpredict(row);
				}

				this.Convert(row, samples.Slice(i * this.header.Width, this.header.Width), linear: i < colorRows);
			}
		}

		public void Dispose() => ArrayBuffers<byte>.Return(this.row);

		/// <summary>Undoes the horizontal prediction of a row.</summary>
		private void Unpredict(Span<byte> row)
		{
			if (this.header.Depth == 16)
			{
				for (int i = 2; i + 1 < row.Length; i += 2)
				{
					int value = BinaryPrimitives.ReadUInt16BigEndian(row.Slice(i)) + BinaryPrimitives.ReadUInt16BigEndian(row.Slice(i - 2));
					BinaryPrimitives.WriteUInt16BigEndian(row.Slice(i), (ushort)value);
				}

				return;
			}

			for (int i = 1; i < row.Length; i++)
			{
				row[i] += row[i - 1];
			}

			if (this.header.Depth == 32)
			{
				// The bytes of the floating point numbers are stored apart: every first byte, every second byte, ...
				int width = this.header.Width;
				byte[] planes = row.ToArray();
				for (int x = 0; x < width; x++)
				{
					for (int b = 0; b < 4; b++)
					{
						row[(x * 4) + b] = planes[(b * width) + x];
					}
				}
			}
		}

		/// <summary>Converts a row to 8-bit samples.</summary>
		/// <param name="row">The row.</param>
		/// <param name="samples">Receives the samples.</param>
		/// <param name="linear">Whether 32-bit samples are linear light (colors) and not opacity.</param>
		private void Convert(ReadOnlySpan<byte> row, Span<byte> samples, bool linear)
		{
			switch (this.header.Depth)
			{
				case 1:
					// 1 is black.
					for (int x = 0; x < samples.Length; x++)
					{
						samples[x] = (row[x >> 3] & (0x80 >> (x & 7))) != 0 ? (byte)0 : (byte)255;
					}

					break;
				case 8:
					row.CopyTo(samples);
					break;
				case 16:
					for (int x = 0; x < samples.Length; x++)
					{
						samples[x] = (byte)(((BinaryPrimitives.ReadUInt16BigEndian(row.Slice(x * 2)) * 255) + 32767) / 65535);
					}

					break;
				default:
					for (int x = 0; x < samples.Length; x++)
					{
						float value = MathCompat.Int32BitsToSingle(BinaryPrimitives.ReadInt32BigEndian(row.Slice(x * 4)));
						samples[x] = linear ? LabColor.LinearToSrgb(value) : value >= 1 ? (byte)255 : value > 0 ? (byte)((value * 255) + 0.5f) : (byte)0;
					}

					break;
			}
		}
	}
}
