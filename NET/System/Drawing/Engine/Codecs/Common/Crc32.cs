// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;

namespace System.Drawing.Engine.Codecs.Common;

/// <summary>
/// CRC-32 as used by PNG chunks, zlib/gzip and ZIP: polynomial 0xEDB88320 (reflected), initial value and final XOR
/// 0xFFFFFFFF (W3C PNG 3rd edition, annex D; ISO 3309 / ITU-T V.42).
/// </summary>
/// <remarks>
/// Table driven "slicing by 8": eight 256-entry tables, eight input bytes per iteration (about 1-2 GB/s), no
/// allocations. Incremental use: start with <see cref="Initial"/>, call <see cref="Update"/> for each piece and
/// finish with <see cref="Finish"/>; or call <see cref="Compute(ReadOnlySpan{byte})"/> for one span.
/// </remarks>
internal static class Crc32
{
	/// <summary>The running value to start an incremental computation with.</summary>
	public const uint Initial = 0xFFFFFFFFu;

	// Table[k * 256 + b]: the CRC of byte b followed by k zero bytes.
	private static readonly uint[] Table = CreateTable();

	/// <summary>Computes the CRC-32 of <paramref name="data"/>.</summary>
	/// <param name="data">The bytes.</param>
	/// <returns>The finished CRC.</returns>
	public static uint Compute(ReadOnlySpan<byte> data) => Finish(Update(Initial, data));

	/// <summary>Computes the CRC-32 of two consecutive pieces (e.g. a PNG chunk type and its data).</summary>
	/// <param name="first">The first bytes.</param>
	/// <param name="second">The bytes that follow.</param>
	/// <returns>The finished CRC.</returns>
	public static uint Compute(ReadOnlySpan<byte> first, ReadOnlySpan<byte> second) => Finish(Update(Update(Initial, first), second));

	/// <summary>Finishes an incremental computation.</summary>
	/// <param name="running">The running value.</param>
	/// <returns>The CRC.</returns>
	public static uint Finish(uint running) => ~running;

	/// <summary>Adds bytes to a running (not finished) CRC value.</summary>
	/// <param name="running">The running value, <see cref="Initial"/> for the first piece.</param>
	/// <param name="data">The bytes to add.</param>
	/// <returns>The new running value.</returns>
	public static uint Update(uint running, ReadOnlySpan<byte> data)
	{
		uint[] t = Table;
		uint crc = running;
		while (data.Length >= 8)
		{
			uint lo = BinaryPrimitives.ReadUInt32LittleEndian(data) ^ crc;
			uint hi = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4));
			crc = t[(7 * 256) + (lo & 0xFF)]
				^ t[(6 * 256) + ((lo >> 8) & 0xFF)]
				^ t[(5 * 256) + ((lo >> 16) & 0xFF)]
				^ t[(4 * 256) + (lo >> 24)]
				^ t[(3 * 256) + (hi & 0xFF)]
				^ t[(2 * 256) + ((hi >> 8) & 0xFF)]
				^ t[256 + ((hi >> 16) & 0xFF)]
				^ t[hi >> 24];
			data = data.Slice(8);
		}

		foreach (byte b in data)
		{
			crc = t[(crc ^ b) & 0xFF] ^ (crc >> 8);
		}

		return crc;
	}

	private static uint[] CreateTable()
	{
		uint[] table = new uint[8 * 256];
		for (uint n = 0; n < 256; n++)
		{
			uint c = n;
			for (int k = 0; k < 8; k++)
			{
				c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
			}

			table[n] = c;
		}

		for (int k = 1; k < 8; k++)
		{
			for (int n = 0; n < 256; n++)
			{
				uint previous = table[((k - 1) * 256) + n];
				table[(k * 256) + n] = table[previous & 0xFF] ^ (previous >> 8);
			}
		}

		return table;
	}
}
