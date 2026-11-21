// Copyright (c) Ice Tea Group LLC.

using System.IO.Compression;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>Decodes WOFF 1.0 (W3C Recommendation, 13 December 2012) to an sfnt font.</summary>
internal static class WoffDecoder
{
	/// <summary>The WOFF signature <c>wOFF</c>.</summary>
	public const uint Signature = 0x774F4646;

	/// <summary>Decodes a WOFF file.</summary>
	/// <exception cref="InvalidDataException">The data is not a valid WOFF file.</exception>
	public static byte[] Decode(ReadOnlySpan<byte> data)
	{
		if (BigEndian.U32(data, 0) != Signature)
		{
			throw new InvalidDataException("Not a WOFF file.");
		}

		uint flavor = BigEndian.U32(data, 4);
		uint length = BigEndian.U32(data, 8);
		int numTables = BigEndian.U16(data, 12);
		if (length > data.Length || numTables == 0 || numTables > FontLimits.MaxTables || BigEndian.U16(data, 14) != 0)
		{
			throw new InvalidDataException("Invalid WOFF header.");
		}

		var tables = new List<(uint, ReadOnlyMemory<byte>)>(numTables);
		long total = 12 + (16L * numTables);
		for (int i = 0; i < numTables; i++)
		{
			int e = 44 + (20 * i);
			uint tag = BigEndian.U32(data, e);
			uint offset = BigEndian.U32(data, e + 4);
			uint compLength = BigEndian.U32(data, e + 8);
			uint origLength = BigEndian.U32(data, e + 12);
			if (!BigEndian.InRange(data, offset, compLength) || compLength > origLength)
			{
				throw new InvalidDataException("Invalid WOFF table entry.");
			}

			total += (origLength + 3L) & ~3L;
			if (total > FontLimits.MaxFontFileSize)
			{
				throw new InvalidDataException("The decoded font is too large.");
			}

			ReadOnlySpan<byte> source = data.Slice((int)offset, (int)compLength);
			byte[] table = compLength == origLength ? source.ToArray() : Inflate(source, (int)origLength);
			tables.Add((tag, table));
		}

		return SfntWriter.Write(flavor, tables);
	}

	private static byte[] Inflate(ReadOnlySpan<byte> source, int expected)
	{
		using var input = new MemoryStream(source.ToArray(), writable: false);
		using var zlib = new ZLibStream(input, CompressionMode.Decompress);
		using var output = new MemoryStream(Math.Min(expected, 1 << 20));
		byte[] chunk = new byte[65536];
		try
		{
			int read;
			while ((read = zlib.Read(chunk, 0, chunk.Length)) > 0)
			{
				if (output.Length + read > expected)
				{
					throw new InvalidDataException("WOFF table decompresses to more than its declared length.");
				}

				output.Write(chunk, 0, read);
			}
		}
		catch (Exception ex) when (ex is not InvalidDataException)
		{
			throw new InvalidDataException("Corrupt WOFF table data.", ex);
		}

		if (output.Length != expected)
		{
			throw new InvalidDataException("WOFF table decompresses to less than its declared length.");
		}

		return output.ToArray();
	}
}
