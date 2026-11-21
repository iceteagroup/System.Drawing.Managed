// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Imaging.Metafiles.Emf;
using System.Drawing.Imaging.Metafiles.EmfPlus;
using System.Drawing.Imaging.Metafiles.Wmf;

namespace System.Drawing.Imaging.Metafiles;

/// <summary>One record found by <see cref="MetafileRecordCursor"/>.</summary>
/// <param name="Type">The record type as <see cref="EmfPlusRecordType"/> reports it.</param>
/// <param name="Flags">The record flags (0 for WMF and EMF records).</param>
/// <param name="Offset">The offset of the record data (after the record header) in the metafile bytes.</param>
/// <param name="Length">The size of the record data in bytes.</param>
internal readonly record struct MetafileRecordInfo(int Type, int Flags, int Offset, int Length);

/// <summary>
/// Reads the records of a metafile in the order <c>Graphics.EnumerateMetafile</c> reports them, with the same
/// validation and limits as the players: a malformed record ends the enumeration where playback would stop.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>WMF ([MS-WMF] 2.3): every record from the first after META_HEADER, as <c>WmfRecordBase | RecordFunction</c>,
/// the data being the parameters after RecordSize and RecordFunction. META_EOF ends the enumeration and is not
/// reported.</item>
/// <item>EMF ([MS-EMF] 2.3): every record, EMR_HEADER and EMR_EOF included, the data being the bytes after Type and
/// Size.</item>
/// <item>EMF+ ([MS-EMFPLUS] 2.3): the EMF+ records that EMR_COMMENT records carry, each with its type, flags and
/// DataSize bytes of data; the EMR_COMMENT records that carry them are not reported. EMR_HEADER and EMR_EOF are
/// reported, and the EMF records played by GDI+: those before the first EMF+ record and those after
/// EmfPlusGetDC ([MS-EMFPLUS] 2.3.3.2). The other EMF records (the EMF part of an EMF+ dual metafile) are neither
/// reported nor played, state records included: after EmfPlusGetDC, GDI+ draws with the default pen, not the one
/// the EMF part selected (real GDI+ 10.0.26100, corpus cases metafiles/*-emfplus-getdc).</item>
/// </list>
/// Every reported offset and length lies within the metafile bytes.
/// </remarks>
internal sealed class MetafileRecordCursor
{
	private readonly byte[] data;
	private readonly bool wmf;
	private readonly bool plusFile;
	private int position;
	private int recordCount;
	private int plusRecordCount;
	private int plusPosition;
	private int plusEnd = -1;
	private bool plusSeen;
	private bool afterGetDC;
	private bool plusEnded;
	private bool done;

	/// <summary>
	/// Initializes a new instance of the <see cref="MetafileRecordCursor"/> class.
	/// </summary>
	/// <param name="data">The metafile bytes.</param>
	/// <param name="recordsOffset">The offset of the first record (after META_HEADER for a WMF, 0 for an EMF).</param>
	/// <param name="wmf"><see langword="true"/> for a WMF, <see langword="false"/> for an EMF.</param>
	/// <param name="plusFile"><see langword="true"/> for an EMF with an EMF+ header (EMF+ only or EMF+ dual).</param>
	public MetafileRecordCursor(byte[] data, int recordsOffset, bool wmf, bool plusFile)
	{
		Arguments.ThrowIfNull(data);
		this.data = data;
		this.wmf = wmf;
		this.plusFile = plusFile && !wmf;
		this.position = recordsOffset;
		this.done = recordsOffset < 0 || recordsOffset > data.Length;
	}

	/// <summary>Reads the next record.</summary>
	/// <param name="record">The record.</param>
	/// <returns><see langword="false"/> at the end of the records.</returns>
	public bool MoveNext(out MetafileRecordInfo record)
	{
		record = default;
		if (this.done)
		{
			return false;
		}

		bool found = this.wmf ? this.NextWmf(out record) : this.NextEmf(out record);
		if (!found)
		{
			this.done = true;
		}

		return found;
	}

	private bool NextWmf(out MetafileRecordInfo record)
	{
		record = default;
		ReadOnlySpan<byte> d = this.data;
		if (this.position > d.Length - 6 || this.recordCount >= WmfLimits.MaxRecords)
		{
			return false;
		}

		uint words = BinaryPrimitives.ReadUInt32LittleEndian(d[this.position..]);
		ushort function = BinaryPrimitives.ReadUInt16LittleEndian(d[(this.position + 4)..]);
		if (words < 3 || words > (uint)(d.Length - this.position) / 2)
		{
			return false;
		}

		this.recordCount++;
		int start = this.position;
		int length = checked((int)words * 2);
		this.position = checked(start + length);
		if ((WmfRecordType)function == WmfRecordType.Eof)
		{
			return false;
		}

		record = new((int)EmfPlusRecordType.WmfRecordBase | function, 0, start + 6, length - 6);
		return true;
	}

	private bool NextEmf(out MetafileRecordInfo record)
	{
		ReadOnlySpan<byte> d = this.data;
		while (true)
		{
			if (this.plusEnd >= 0)
			{
				if (this.NextPlus(out record, out bool stop))
				{
					return true;
				}

				if (stop)
				{
					return false;
				}
			}

			record = default;
			if (this.position > d.Length - 8 || this.recordCount >= EmfLimits.MaxRecords)
			{
				return false;
			}

			uint type = BinaryPrimitives.ReadUInt32LittleEndian(d[this.position..]);
			uint size = BinaryPrimitives.ReadUInt32LittleEndian(d[(this.position + 4)..]);
			if (size < 8 || size > (uint)(d.Length - this.position))
			{
				return false;
			}

			this.recordCount++;
			int start = this.position;

			// Records are 32-bit aligned; a final record may omit its padding.
			this.position = (int)Math.Min((long)start + ((size + 3) & ~3u), d.Length + 1L);
			EmfRecordType kind = (EmfRecordType)type;
			record = new((int)type, 0, start + 8, (int)size - 8);
			if (kind == EmfRecordType.Eof)
			{
				this.done = true;
				return true;
			}

			// A type outside the EMF range is not an EMF record (the players ignore it); reporting it would make it
			// look like an EMF+ or WMF record.
			if (type is 0 or >= (uint)EmfPlusRecordType.EmfPlusRecordBase)
			{
				continue;
			}

			if (!this.plusFile || kind == EmfRecordType.Header)
			{
				return true;
			}

			if (kind == EmfRecordType.Comment && this.TryEnterPlusComment(start, (int)size))
			{
				continue;
			}

			// The EMF records GDI+ plays in an EMF+ metafile: before EMF+ drawing starts and after EmfPlusGetDC.
			if (!this.plusSeen || this.afterGetDC)
			{
				return true;
			}

			// The EMF part of a dual metafile is not played: skipped.
		}
	}

	/// <summary>Starts reading the EMF+ records of an EMR_COMMENT that carries them ([MS-EMFPLUS] 2.3.1).</summary>
	/// <param name="start">The offset of the EMR_COMMENT record.</param>
	/// <param name="size">The size of the record.</param>
	/// <returns><see langword="true"/> when the comment carries EMF+ records.</returns>
	private bool TryEnterPlusComment(int start, int size)
	{
		// EMR_COMMENT: Type, Size, DataSize, then the data; EMF+ records follow the "EMF+" identifier.
		if (size < 16)
		{
			return false;
		}

		uint dataSize = BinaryPrimitives.ReadUInt32LittleEndian(this.data.AsSpan(start + 8));
		int payload = (int)Math.Min(dataSize, (uint)(size - 12));
		if (payload < 4 || BinaryPrimitives.ReadUInt32LittleEndian(this.data.AsSpan(start + 12)) != EmfHeader.EmfPlusIdentifier)
		{
			return false;
		}

		this.plusPosition = start + 16;
		this.plusEnd = start + 12 + payload;
		return true;
	}

	private bool NextPlus(out MetafileRecordInfo record, out bool stop)
	{
		record = default;
		stop = false;
		ReadOnlySpan<byte> d = this.data;
		if (this.plusPosition > this.plusEnd - 12)
		{
			this.plusEnd = -1;
			return false;
		}

		if (this.plusRecordCount >= EmfLimits.MaxPlusRecords)
		{
			stop = true;
			return false;
		}

		int p = this.plusPosition;
		ushort type = BinaryPrimitives.ReadUInt16LittleEndian(d[p..]);
		ushort flags = BinaryPrimitives.ReadUInt16LittleEndian(d[(p + 2)..]);
		uint size = BinaryPrimitives.ReadUInt32LittleEndian(d[(p + 4)..]);
		uint dataSize = BinaryPrimitives.ReadUInt32LittleEndian(d[(p + 8)..]);
		if (size < 12 || size > (uint)(this.plusEnd - p) || dataSize > size - 12)
		{
			// A malformed EMF+ record stops playback, so it ends the enumeration.
			stop = true;
			return false;
		}

		this.plusRecordCount++;
		this.plusPosition = p + (int)size;
		this.plusSeen = true;
		this.afterGetDC = type == (ushort)EmfPlusRecordKind.GetDC && !this.plusEnded;
		this.plusEnded |= type == (ushort)EmfPlusRecordKind.EndOfFile;
		record = new(type, flags, p + 12, (int)dataSize);
		return true;
	}
}
