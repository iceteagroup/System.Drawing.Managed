// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The table directory of one sfnt face (OpenType 1.9, "Organization of an OpenType font": table directory).
/// </summary>
internal sealed class SfntDirectory
{
	/// <summary>sfnt version of TrueType outlines.</summary>
	public const uint TrueTypeVersion = 0x00010000;

	/// <summary>sfnt version of CFF outlines (<c>OTTO</c>).</summary>
	public const uint CffVersion = 0x4F54544F;

	/// <summary>sfnt version used by old Apple TrueType fonts (<c>true</c>).</summary>
	public const uint AppleTrueVersion = 0x74727565;

	/// <summary>sfnt version of Type 1 fonts wrapped in sfnt (<c>typ1</c>), not supported.</summary>
	public const uint Type1Version = 0x74797031;

	/// <summary>Tag of TrueType/OpenType collections (<c>ttcf</c>).</summary>
	public const uint CollectionTag = 0x74746366;

	private readonly TableRecord[] tables;

	private SfntDirectory(uint version, TableRecord[] tables)
	{
		this.Version = version;
		this.tables = tables;
	}

	/// <summary>Gets the sfnt version.</summary>
	public uint Version { get; }

	/// <summary>Gets the table records, in file order of the directory.</summary>
	public IReadOnlyList<TableRecord> Tables => this.tables;

	/// <summary>
	/// Reads the table directory at <paramref name="offset"/>. Records whose table lies outside the file are dropped
	/// (the font is then treated as missing that table); duplicate tags keep the first record.
	/// </summary>
	/// <exception cref="InvalidDataException">The directory is malformed.</exception>
	/// <exception cref="NotSupportedException">The sfnt flavour is not supported (Type 1 in sfnt).</exception>
	public static SfntDirectory Read(ReadOnlySpan<byte> file, int offset)
	{
		uint version = BigEndian.U32(file, offset);
		if (version == Type1Version)
		{
			throw new NotSupportedException("Type 1 fonts in an sfnt wrapper are not supported.");
		}

		if (version != TrueTypeVersion && version != CffVersion && version != AppleTrueVersion)
		{
			throw BigEndian.Invalid("Not an OpenType font.");
		}

		int numTables = BigEndian.U16(file, offset + 4);
		if (numTables == 0 || numTables > FontLimits.MaxTables)
		{
			throw BigEndian.Invalid("Invalid number of tables.");
		}

		var list = new List<TableRecord>(numTables);
		int record = offset + 12;
		for (int i = 0; i < numTables; i++, record += 16)
		{
			uint tag = BigEndian.U32(file, record);
			uint checksum = BigEndian.U32(file, record + 4);
			uint tableOffset = BigEndian.U32(file, record + 8);
			uint length = BigEndian.U32(file, record + 12);
			if (tableOffset > int.MaxValue || length > int.MaxValue || !BigEndian.InRange(file, tableOffset, length))
			{
				// Tolerate (like GDI does for unused tables) but never read it: required tables are checked later.
				continue;
			}

			if (list.Exists(x => x.Tag == tag))
			{
				continue;
			}

			list.Add(new TableRecord(tag, checksum, (int)tableOffset, (int)length));
		}

		return new SfntDirectory(version, list.ToArray());
	}

	/// <summary>Returns whether the directory has a table with <paramref name="tag"/>.</summary>
	public bool Contains(uint tag) => this.TryGet(tag, out _);

	/// <summary>Finds the record of <paramref name="tag"/>.</summary>
	public bool TryGet(uint tag, out TableRecord record)
	{
		foreach (TableRecord r in this.tables)
		{
			if (r.Tag == tag)
			{
				record = r;
				return true;
			}
		}

		record = default;
		return false;
	}

	/// <summary>
	/// Computes the checksum of every table and returns the tags whose stored checksum differs. GDI does not reject
	/// fonts with wrong table checksums, so neither do we; this is for diagnostics only.
	/// </summary>
	// GDI+ parity: unverified (GDI/AddFontResourceEx are believed to ignore table checksums except for 'head' magic)
	public IReadOnlyList<uint> FindChecksumMismatches(ReadOnlySpan<byte> file)
	{
		var result = new List<uint>();
		foreach (TableRecord r in this.tables)
		{
			uint sum = ComputeChecksum(file.Slice(r.Offset, r.Length), r.Tag == Tags.Head);
			if (sum != r.Checksum)
			{
				result.Add(r.Tag);
			}
		}

		return result;
	}

	/// <summary>
	/// Computes an sfnt table checksum (sum of big-endian 32-bit words, zero padded). For <c>head</c>, the
	/// checkSumAdjustment field is treated as zero.
	/// </summary>
	public static uint ComputeChecksum(ReadOnlySpan<byte> table, bool isHead = false)
	{
		uint sum = 0;
		int i = 0;
		for (; i + 4 <= table.Length; i += 4)
		{
			if (isHead && i == 8)
			{
				continue;
			}

			sum = unchecked(sum + BigEndian.U32(table, i));
		}

		if (i < table.Length)
		{
			uint last = 0;
			for (int k = 0; k < 4; k++)
			{
				last = (last << 8) | (i + k < table.Length ? table[i + k] : 0u);
			}

			sum = unchecked(sum + last);
		}

		return sum;
	}
}
