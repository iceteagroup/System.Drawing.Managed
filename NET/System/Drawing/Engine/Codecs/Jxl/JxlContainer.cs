// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.IO;
#if NET
using System.IO.Compression;
#endif

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>A JPEG XL file: a bare codestream, or a container of boxes with a codestream and metadata (ISO/IEC 18181-2).</summary>
internal sealed class JxlContainer
{
	private const uint SignatureBox = 0x4A584C20;
	private const uint CodestreamBox = 0x6A786C63;
	private const uint PartialCodestreamBox = 0x6A786C70;
	private const uint ExifBox = 0x45786966;
	private const uint CompressedBox = 0x62726F62;
	private const int MaxExifSize = 4 << 20;

	private JxlContainer(byte[] codestream, byte[]? exif)
	{
		this.Codestream = codestream;
		this.Exif = exif;
	}

	/// <summary>Gets the codestream.</summary>
	public byte[] Codestream { get; }

	/// <summary>Gets the Exif metadata, starting with the TIFF header; null without any.</summary>
	public byte[]? Exif { get; }

	/// <summary>Returns whether data starts like a JPEG XL file.</summary>
	/// <param name="data">The data.</param>
	/// <returns>True for JPEG XL.</returns>
	public static bool IsJxl(ReadOnlySpan<byte> data) => IsCodestream(data)
		|| data.StartsWith(new byte[] { 0, 0, 0, 12, 0x4A, 0x58, 0x4C, 0x20, 0x0D, 0x0A, 0x87, 0x0A });

	/// <summary>Reads a file.</summary>
	/// <param name="data">The file.</param>
	/// <returns>The parts of the file.</returns>
	public static JxlContainer Read(byte[] data)
	{
		if (IsCodestream(data))
		{
			return new JxlContainer(data, null);
		}

		byte[]? codestream = null;
		MemoryStream? parts = null;
		byte[]? exif = null;
		long position = 0;
		while (data.Length - position >= 8)
		{
			ReadOnlySpan<byte> rest = data.AsSpan((int)position);
			long size = BinaryPrimitives.ReadUInt32BigEndian(rest);
			uint type = BinaryPrimitives.ReadUInt32BigEndian(rest.Slice(4));
			int header = 8;
			if (size == 1)
			{
				if (rest.Length < 16)
				{
					break;
				}

				size = BinaryPrimitives.ReadInt64BigEndian(rest.Slice(8));
				header = 16;
			}

			// A box of size 0 lasts until the end of the file. Of a truncated file, what is there is read.
			size = size == 0 ? rest.Length : size;
			if (size < header)
			{
				throw new InvalidDataException("A box of the JPEG XL file has an invalid size.");
			}

			ReadOnlySpan<byte> content = rest.Slice(header, (int)Math.Min(size, rest.Length) - header);
			switch (type)
			{
				case SignatureBox when position != 0:
					throw new InvalidDataException("The JPEG XL file has more than one signature.");
				case CodestreamBox:
					codestream ??= content.ToArray();
					break;
				case PartialCodestreamBox when content.Length >= 4:
					parts ??= new MemoryStream();
#if NET
					parts.Write(content.Slice(4));
#else
					parts.Write(content.Slice(4).ToArray(), 0, content.Length - 4);
#endif
					break;
				case ExifBox:
					exif ??= ReadExif(content);
					break;
				case CompressedBox when content.Length > 4 && BinaryPrimitives.ReadUInt32BigEndian(content) == ExifBox:
					exif ??= ReadExif(Decompress(content.Slice(4)));
					break;
			}

			position += Math.Min(size, rest.Length);
		}

		codestream ??= parts?.ToArray() ?? throw new InvalidDataException("The JPEG XL file has no codestream.");
		return new JxlContainer(codestream, exif);
	}

	private static bool IsCodestream(ReadOnlySpan<byte> data) => data.Length >= 2 && data[0] == 0xFF && data[1] == 0x0A;

	/// <summary>Returns the TIFF part of an Exif box, which starts with the offset of the TIFF header.</summary>
	private static byte[]? ReadExif(ReadOnlySpan<byte> content)
	{
		if (content.Length < 4 || content.Length > MaxExifSize)
		{
			return null;
		}

		uint offset = BinaryPrimitives.ReadUInt32BigEndian(content);
		return offset < content.Length - 4 ? content.Slice(4 + (int)offset).ToArray() : null;
	}

	/// <summary>Decompresses a Brotli box; without Brotli in the runtime, or for damaged data, the result is empty.</summary>
	private static byte[] Decompress(ReadOnlySpan<byte> content)
	{
#if NET
		byte[] result = new byte[Math.Min(MaxExifSize, 65536)];
		using BrotliDecoder decoder = default;
		int written = 0;
		while (true)
		{
			Buffers.OperationStatus status = decoder.Decompress(content, result.AsSpan(written), out int consumed, out int count);
			content = content.Slice(consumed);
			written += count;
			if (status == Buffers.OperationStatus.Done)
			{
				return result.AsSpan(0, written).ToArray();
			}

			if (status != Buffers.OperationStatus.DestinationTooSmall || result.Length >= MaxExifSize)
			{
				return Array.Empty<byte>();
			}

			Array.Resize(ref result, result.Length * 2);
		}
#else
		_ = content;
		return Array.Empty<byte>();
#endif
	}
}
