// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;

namespace System.Drawing.Engine.Codecs.Tiff;

/// <summary>
/// An image file directory (TIFF 6.0 section 2, "Image File Directory") read from untrusted bytes. Entries whose value
/// lies outside the file or whose type is unknown are dropped; nothing here throws for damaged values.
/// </summary>
internal sealed class TiffDirectory
{
	/// <summary>The largest number of entries read from one directory.</summary>
	public const int MaxEntries = 4096;

	private readonly Dictionary<int, TiffEntry> entries = new();
	private readonly List<TiffEntry> ordered = new();

	private TiffDirectory(byte[] data, int length, bool little)
	{
		this.Data = data;
		this.DataLength = length;
		this.LittleEndian = little;
	}

	/// <summary>Gets the file bytes the offsets refer to.</summary>
	public byte[] Data { get; }

	/// <summary>Gets the number of valid bytes in <see cref="Data"/>.</summary>
	public int DataLength { get; }

	/// <summary>Gets a value indicating whether the file is little-endian ("II").</summary>
	public bool LittleEndian { get; }

	/// <summary>Gets the offset of the next directory in the chain (0 when none).</summary>
	public long NextOffset { get; private set; }

	/// <summary>Gets the entries in file order.</summary>
	public IReadOnlyList<TiffEntry> Entries => this.ordered;

	/// <summary>Gets the size in bytes of one value of a field type, or 0 for an unknown type.</summary>
	/// <param name="type">The field type.</param>
	/// <returns>1, 2, 4, 8 or 0.</returns>
	public static int TypeSize(int type) => type switch
	{
		1 or 2 or 6 or 7 => 1,
		3 or 8 => 2,
		4 or 9 or 11 or 13 => 4,
		5 or 10 or 12 => 8,
		_ => 0,
	};

	/// <summary>Reads the directory at <paramref name="offset"/>.</summary>
	/// <param name="data">The file bytes.</param>
	/// <param name="length">The number of valid bytes.</param>
	/// <param name="little">Whether the file is little-endian.</param>
	/// <param name="offset">The directory offset.</param>
	/// <returns>The directory.</returns>
	/// <exception cref="InvalidDataException">The directory header lies outside the file.</exception>
	public static TiffDirectory Read(byte[] data, int length, bool little, long offset)
	{
		if (offset < 8 || offset > length - 2)
		{
			throw new InvalidDataException("A TIFF directory offset is outside the file.");
		}

		var dir = new TiffDirectory(data, length, little);
		int start = (int)offset;
		int count = dir.U16(start);
		long end = start + 2 + (count * 12L);
		bool complete = end + 4 <= length;
		if (!complete)
		{
			// A truncated directory: keep the entries that fit; there is no next pointer.
			count = (length - start - 2) / 12;
		}

		count = Math.Min(count, MaxEntries);
		for (int i = 0; i < count; i++)
		{
			dir.AddEntry(start + 2 + (i * 12));
		}

		dir.NextOffset = complete ? dir.U32((int)end) : 0;
		return dir;
	}

	/// <summary>Gets an entry.</summary>
	/// <param name="tag">The tag.</param>
	/// <param name="entry">The entry.</param>
	/// <returns>Whether the directory has a valid entry for the tag.</returns>
	public bool TryGet(int tag, out TiffEntry entry) => this.entries.TryGetValue(tag, out entry);

	/// <summary>Gets whether the directory has a valid entry for <paramref name="tag"/>.</summary>
	/// <param name="tag">The tag.</param>
	/// <returns>Whether it is present.</returns>
	public bool Has(int tag) => this.entries.ContainsKey(tag);

	/// <summary>Gets the raw value bytes of an entry (file byte order).</summary>
	/// <param name="entry">The entry.</param>
	/// <returns>The bytes.</returns>
	public ReadOnlySpan<byte> Raw(TiffEntry entry) => this.Data.AsSpan(entry.Offset, entry.Length);

	/// <summary>Reads value <paramref name="index"/> of an integer entry (BYTE, SHORT, LONG, signed or IFD) as unsigned.</summary>
	/// <param name="entry">The entry.</param>
	/// <param name="index">The value index (less than the count).</param>
	/// <returns>The value.</returns>
	public uint ValueAt(TiffEntry entry, int index)
	{
		int p = entry.Offset;
		switch (entry.Type)
		{
			case 1:
			case 6:
			case 7:
				return this.Data[p + index];
			case 3:
			case 8:
				return this.U16(p + (index * 2));
			case 4:
			case 9:
			case 13:
				return this.U32(p + (index * 4));
			default:
				return 0;
		}
	}

	/// <summary>Gets the first value of an integer field, or <paramref name="fallback"/> when it is missing.</summary>
	/// <param name="tag">The tag.</param>
	/// <param name="fallback">The value used when the field is missing or not an integer type.</param>
	/// <returns>The value.</returns>
	public uint GetUInt(int tag, uint fallback)
	{
		if (!this.entries.TryGetValue(tag, out TiffEntry e) || e.Count == 0 || !IsInteger(e.Type))
		{
			return fallback;
		}

		return this.ValueAt(e, 0);
	}

	/// <summary>Reads all values of an integer field.</summary>
	/// <param name="tag">The tag.</param>
	/// <param name="maxCount">The largest count accepted.</param>
	/// <returns>The values, or <c>null</c> when the field is missing, not an integer type or longer than <paramref name="maxCount"/>.</returns>
	public uint[]? GetUInts(int tag, long maxCount)
	{
		if (!this.entries.TryGetValue(tag, out TiffEntry e) || !IsInteger(e.Type) || e.Count > maxCount)
		{
			return null;
		}

		uint[] values = new uint[e.Count];
		for (int i = 0; i < values.Length; i++)
		{
			values[i] = this.ValueAt(e, i);
		}

		return values;
	}

	/// <summary>Reads value <paramref name="index"/> of a RATIONAL, SRATIONAL, FLOAT, DOUBLE or integer field.</summary>
	/// <param name="tag">The tag.</param>
	/// <param name="index">The value index.</param>
	/// <param name="fallback">The value used when missing or invalid.</param>
	/// <returns>The value.</returns>
	public double GetReal(int tag, int index, double fallback)
	{
		if (!this.entries.TryGetValue(tag, out TiffEntry e) || index >= e.Count)
		{
			return fallback;
		}

		int p = e.Offset;
		double value;
		switch (e.Type)
		{
			case 5:
			{
				uint d = this.U32(p + (index * 8) + 4);
				value = d == 0 ? double.NaN : this.U32(p + (index * 8)) / (double)d;
				break;
			}

			case 10:
			{
				int d = (int)this.U32(p + (index * 8) + 4);
				value = d == 0 ? double.NaN : (int)this.U32(p + (index * 8)) / (double)d;
				break;
			}

			case 11:
				value = MathCompat.Int32BitsToSingle((int)this.U32(p + (index * 4)));
				break;
			case 12:
			{
				ulong bits = this.LittleEndian
					? BinaryPrimitives.ReadUInt64LittleEndian(this.Data.AsSpan(p + (index * 8)))
					: BinaryPrimitives.ReadUInt64BigEndian(this.Data.AsSpan(p + (index * 8)));
				value = BitConverter.Int64BitsToDouble((long)bits);
				break;
			}

			default:
				value = IsInteger(e.Type) ? this.ValueAt(e, index) : double.NaN;
				break;
		}

		return MathCompat.IsFinite(value) ? value : fallback;
	}

	/// <summary>Reads a 16-bit value in file byte order.</summary>
	/// <param name="offset">The offset (must be in range).</param>
	/// <returns>The value.</returns>
	public ushort U16(int offset) => this.LittleEndian
		? BinaryPrimitives.ReadUInt16LittleEndian(this.Data.AsSpan(offset, 2))
		: BinaryPrimitives.ReadUInt16BigEndian(this.Data.AsSpan(offset, 2));

	/// <summary>Reads a 32-bit value in file byte order.</summary>
	/// <param name="offset">The offset (must be in range).</param>
	/// <returns>The value.</returns>
	public uint U32(int offset) => this.LittleEndian
		? BinaryPrimitives.ReadUInt32LittleEndian(this.Data.AsSpan(offset, 4))
		: BinaryPrimitives.ReadUInt32BigEndian(this.Data.AsSpan(offset, 4));

	private static bool IsInteger(int type) => type is 1 or 3 or 4 or 6 or 8 or 9 or 13;

	private void AddEntry(int p)
	{
		int tag = this.U16(p);
		int type = this.U16(p + 2);
		uint count = this.U32(p + 4);
		int size = TypeSize(type);
		if (size == 0)
		{
			return;
		}

		long length = count * (long)size;
		long offset = length <= 4 ? p + 8 : this.U32(p + 8);
		if (offset + length > this.DataLength)
		{
			return;
		}

		var entry = new TiffEntry(tag, type, count, (int)offset, (int)length);

		// The first of duplicated tags wins (TIFF 6.0 requires unique, sorted tags).
		if (this.entries.TryAdd(tag, entry))
		{
			this.ordered.Add(entry);
		}
	}
}
