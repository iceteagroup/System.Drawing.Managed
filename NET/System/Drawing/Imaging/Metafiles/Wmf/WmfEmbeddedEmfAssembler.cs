// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;

namespace System.Drawing.Imaging.Metafiles.Wmf;

/// <summary>
/// Reassembles an EMF embedded in a WMF through META_ESCAPE_ENHANCED_METAFILE records ([MS-WMF] 2.3.6.25): each
/// MFCOMMENT escape with the "WMFC" identifier carries the next chunk of the EMF.
/// </summary>
internal sealed class WmfEmbeddedEmfAssembler
{
	// Offsets in the escape data (after EscapeFunction and ByteCount).
	private const int CurrentRecordSizeOffset = 22;
	private const int RemainingBytesOffset = 26;
	private const int DataSizeOffset = 30;
	private const int DataOffset = 34;

	private byte[]? buffer;
	private int written;
	private bool broken;

	/// <summary>Adds a chunk.</summary>
	/// <param name="escapeData">The escape data, starting with the CommentIdentifier.</param>
	/// <returns><c>false</c> when the chunk is inconsistent (the embedded EMF is then discarded).</returns>
	public bool Add(ReadOnlySpan<byte> escapeData)
	{
		if (this.broken || escapeData.Length < DataOffset)
		{
			this.broken = true;
			return false;
		}

		uint current = BinaryPrimitives.ReadUInt32LittleEndian(escapeData[CurrentRecordSizeOffset..]);
		uint remaining = BinaryPrimitives.ReadUInt32LittleEndian(escapeData[RemainingBytesOffset..]);
		uint total = BinaryPrimitives.ReadUInt32LittleEndian(escapeData[DataSizeOffset..]);
		if (current > (uint)(escapeData.Length - DataOffset) || total > WmfLimits.MaxEmbeddedEmfBytes || (ulong)current + remaining != total - (ulong)this.written)
		{
			this.broken = true;
			return false;
		}

		this.buffer ??= new byte[total];
		if (this.buffer.Length != total)
		{
			this.broken = true;
			return false;
		}

		escapeData.Slice(DataOffset, (int)current).CopyTo(this.buffer.AsSpan(this.written));
		this.written += (int)current;
		return true;
	}

	/// <summary>Returns the reassembled EMF, or <c>null</c> when it is incomplete or inconsistent.</summary>
	/// <returns>The EMF bytes.</returns>
	public byte[]? GetResult() => !this.broken && this.buffer is not null && this.written == this.buffer.Length && this.written > 0 ? this.buffer : null;

	/// <summary>Scans the records of a metafile and reassembles its embedded EMF.</summary>
	/// <param name="data">The metafile bytes.</param>
	/// <param name="recordsOffset">The offset of the first record.</param>
	/// <returns>The EMF, or <c>null</c>.</returns>
	public static byte[]? Extract(ReadOnlySpan<byte> data, int recordsOffset)
	{
		WmfEmbeddedEmfAssembler? assembler = null;
		int position = recordsOffset, count = 0;
		while (position >= 0 && position <= data.Length - 6 && count++ < WmfLimits.MaxRecords)
		{
			uint words = BinaryPrimitives.ReadUInt32LittleEndian(data[position..]);
			ushort function = BinaryPrimitives.ReadUInt16LittleEndian(data[(position + 4)..]);
			if (words < 3 || words > (uint)(data.Length - position) / 2 || function == 0)
			{
				break;
			}

			ReadOnlySpan<byte> p = data.Slice(position + 6, ((int)words * 2) - 6);
			position += (int)words * 2;
			if (function == (ushort)WmfRecordType.Escape && p.Length >= 4 + 34 && BinaryPrimitives.ReadUInt16LittleEndian(p) == 0x000F)
			{
				ReadOnlySpan<byte> payload = p[4..];
				int byteCount = BinaryPrimitives.ReadUInt16LittleEndian(p[2..]);
				if (byteCount < payload.Length)
				{
					payload = payload[..byteCount];
				}

				if (IsChunk(payload))
				{
					assembler ??= new WmfEmbeddedEmfAssembler();
					assembler.Add(payload);
				}
			}
		}

		return assembler?.GetResult();
	}

	/// <summary>Returns whether escape data is a META_ESCAPE_ENHANCED_METAFILE chunk ("WMFC", type 1).</summary>
	/// <param name="escapeData">The escape data after EscapeFunction and ByteCount.</param>
	/// <returns><c>true</c> for a chunk.</returns>
	public static bool IsChunk(ReadOnlySpan<byte> escapeData)
		=> escapeData.Length >= DataOffset && BinaryPrimitives.ReadUInt32LittleEndian(escapeData) == 0x43464D57
			&& BinaryPrimitives.ReadUInt32LittleEndian(escapeData[4..]) == 1;
}
