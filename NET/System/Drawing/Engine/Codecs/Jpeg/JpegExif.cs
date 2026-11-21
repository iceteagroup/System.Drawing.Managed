// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;

namespace System.Drawing.Engine.Codecs.Jpeg;

/// <summary>
/// Reads and writes EXIF metadata (EXIF 2.3 / CIPA DC-008 section 4.6: a TIFF 6.0 structure of IFD0, EXIF IFD, GPS
/// IFD, Interoperability IFD and the IFD1 thumbnail) as GDI+ property items.
/// </summary>
/// <remarks>
/// GDI+ property ids are the TIFF/EXIF tag numbers for IFD0, the EXIF IFD and the GPS IFD. IFD1 (thumbnail) tags are
/// mapped to the 0x50xx "Thumbnail" ids and the JPEG thumbnail itself to PropertyTagThumbnailData (0x501B), as listed
/// in the GDI+ "Property Item Descriptions". Values are converted to little-endian (Windows byte order).
/// </remarks>
internal static class JpegExif
{
	/// <summary>The largest number of property items read from one EXIF block.</summary>
	public const int MaxEntries = 4096;

	/// <summary>The largest total size of the property values read from one EXIF block.</summary>
	public const int MaxValueBytes = 4 << 20;

	/// <summary>The PropertyTagThumbnailData id.</summary>
	public const int ThumbnailDataId = 0x501B;

	/// <summary>The EXIF IFD pointer tag (PropertyTagExifIFD).</summary>
	public const int ExifIfdPointer = 0x8769;

	/// <summary>The GPS IFD pointer tag (PropertyTagGpsIFD).</summary>
	public const int GpsIfdPointer = 0x8825;

	/// <summary>The Interoperability IFD pointer tag (PropertyTagExifInterop).</summary>
	public const int InteropIfdPointer = 0xA005;

	// GDI+ parity: unverified (ids GDI+ uses for the Interoperability IFD tags InteroperabilityIndex (1) and
	// InteroperabilityVersion (2); 0x5041/0x5042 are not in the documented list).
	private const int InteropIndexId = 0x5041;
	private const int InteropVersionId = 0x5042;

	/// <summary>The IFD1 tags and the GDI+ thumbnail property ids they become.</summary>
	private static readonly (int Tag, int Id)[] ThumbnailMap =
	{
		(0x0100, 0x5020), (0x0101, 0x5021), (0x0102, 0x5022), (0x0103, 0x5023), (0x0106, 0x5024), (0x010E, 0x5025),
		(0x010F, 0x5026), (0x0110, 0x5027), (0x0111, 0x5028), (0x0112, 0x5029), (0x0115, 0x502A), (0x0116, 0x502B),
		(0x0117, 0x502C), (0x011A, 0x502D), (0x011B, 0x502E), (0x011C, 0x502F), (0x0128, 0x5030), (0x012D, 0x5031),
		(0x0131, 0x5032), (0x0132, 0x5033), (0x013B, 0x5034), (0x013E, 0x5035), (0x013F, 0x5036), (0x0211, 0x5037),
		(0x0212, 0x5038), (0x0213, 0x5039), (0x0214, 0x503A), (0x8298, 0x503B),
	};

	private enum IfdKind
	{
		Ifd0,
		Exif,
		Gps,
		Interop,
		Ifd1,
	}

	/// <summary>Gets the size in bytes of one value of a TIFF field type, or 0 for an unknown type.</summary>
	public static int TypeSize(int type) => type switch
	{
		1 or 2 or 6 or 7 => 1,
		3 or 8 => 2,
		4 or 9 or 11 => 4,
		5 or 10 or 12 => 8,
		_ => 0,
	};

	/// <summary>Reads the TIFF structure of an EXIF APP1 segment (after "Exif\0\0") into property items.</summary>
	/// <remarks>
	/// <para>
	/// Damaged structures never throw: entries with an unknown type or out-of-range data are skipped, an IFD with an
	/// out-of-range offset or seen before (a loop) ends the walk of that chain. An IFD1 whose entry count runs past the
	/// end of the data is ignored as a whole (no thumbnail property items), as GDI+ does.
	/// </para>
	/// <para>
	/// The thumbnail (IFD1 JPEGInterchangeFormat and JPEGInterchangeFormatLength) becomes PropertyTagThumbnailData
	/// when its offset (0 included) lies inside the data; a length that runs past the end is cut at the end. The
	/// embedded thumbnail that <c>Image.GetThumbnailImage</c> uses is returned separately, and only when the whole
	/// stream lies inside the data and IFD1 does not name another compression than JPEG (6): GDI+ keeps the property
	/// item but does not use such a thumbnail (real GDI+ 10.0.26100, corpus cases codecs/thumbnail-exif-offset-zero
	/// and -length-out-of-range; the length GDI+ gives the property item there is not recorded).
	/// </para>
	/// </remarks>
	/// <param name="tiff">The TIFF bytes; offsets are relative to their start.</param>
	/// <param name="properties">Receives the property items.</param>
	/// <returns>The embedded JPEG thumbnail, or <see langword="null"/>.</returns>
	public static byte[]? Read(ReadOnlySpan<byte> tiff, List<PropertyEntry> properties)
	{
		if (tiff.Length < 8)
		{
			return null;
		}

		bool little;
		if (tiff[0] == (byte)'I' && tiff[1] == (byte)'I')
		{
			little = true;
		}
		else if (tiff[0] == (byte)'M' && tiff[1] == (byte)'M')
		{
			little = false;
		}
		else
		{
			return null;
		}

		if (U16(tiff, 2, little) != 42)
		{
			return null;
		}

		var reader = new Reader(little, properties);
		long ifd1 = reader.ReadIfd(tiff, U32(tiff, 4, little), IfdKind.Ifd0);

		// Order: IFD0, EXIF, Interoperability, GPS, IFD1 (GDI+ parity: unverified (property order)).
		if (reader.ExifOffset > 0)
		{
			reader.ReadIfd(tiff, reader.ExifOffset, IfdKind.Exif);
		}

		if (reader.InteropOffset > 0)
		{
			reader.ReadIfd(tiff, reader.InteropOffset, IfdKind.Interop);
		}

		if (reader.GpsOffset > 0)
		{
			reader.ReadIfd(tiff, reader.GpsOffset, IfdKind.Gps);
		}

		byte[]? embedded = null;
		if (ifd1 > 0)
		{
			reader.ReadIfd(tiff, ifd1, IfdKind.Ifd1);
			long offset = reader.ThumbnailOffset, length = Math.Min(reader.ThumbnailLength, tiff.Length - offset);
			if (reader.HasThumbnailOffset && offset >= 0 && length > 0 && reader.Add(length))
			{
				byte[] thumbnail = tiff.Slice((int)offset, (int)length).ToArray();
				properties.Add(new PropertyEntry(ThumbnailDataId, 1, thumbnail));
				if (length == reader.ThumbnailLength && reader.ThumbnailCompression is null or 6)
				{
					embedded = thumbnail;
				}
			}
		}

		return embedded;
	}

	private static ushort U16(ReadOnlySpan<byte> s, int offset, bool little) =>
		little ? BinaryPrimitives.ReadUInt16LittleEndian(s[offset..]) : BinaryPrimitives.ReadUInt16BigEndian(s[offset..]);

	private static uint U32(ReadOnlySpan<byte> s, int offset, bool little) =>
		little ? BinaryPrimitives.ReadUInt32LittleEndian(s[offset..]) : BinaryPrimitives.ReadUInt32BigEndian(s[offset..]);

	/// <summary>Builds the TIFF structure of an EXIF APP1 segment from property items, or returns <c>null</c> when none apply.</summary>
	/// <remarks>
	/// Pointers (0x8769, 0x8825, 0xA005) are recomputed; the quantization tables (0x5090/0x5091), the ICC profile
	/// (written as APP2) and the other GDI+-internal 0x5xxx ids are not written. IFD1 is written only with a thumbnail.
	/// GDI+ parity: unverified (exact set of tags GDI+ writes back, byte order "II", and whether the thumbnail is kept).
	/// </remarks>
	/// <param name="properties">The property items (values little-endian).</param>
	/// <param name="includeThumbnail">Whether to write IFD1 with the thumbnail when there is one.</param>
	public static byte[]? Write(IReadOnlyList<PropertyEntry> properties, bool includeThumbnail = true)
	{
		var ifd0 = new List<PropertyEntry>();
		var exif = new List<PropertyEntry>();
		var gps = new List<PropertyEntry>();
		var interop = new List<PropertyEntry>();
		var ifd1 = new List<PropertyEntry>();
		byte[]? thumbnail = null;
		var seen = new HashSet<int>();
		foreach (PropertyEntry p in properties)
		{
			int id = p.Id;
			if (!seen.Add(id) || p.Value is null)
			{
				continue;
			}

			int size = TypeSize(p.Type);
			if (size == 0 || p.Value.Length % size != 0)
			{
				continue;
			}

			if (id == ThumbnailDataId)
			{
				thumbnail = p.Value;
			}
			else if (id is ExifIfdPointer or GpsIfdPointer or InteropIfdPointer or 0x0201 or 0x0202 or 0x8773)
			{
			}
			else if (id <= 0x001F)
			{
				gps.Add(p);
			}
			else if (id == InteropIndexId)
			{
				interop.Add(p with { Id = 1 });
			}
			else if (id == InteropVersionId)
			{
				interop.Add(p with { Id = 2 });
			}
			else if (id is >= 0x5020 and <= 0x503B)
			{
				int index = Array.FindIndex(ThumbnailMap, m => m.Id == id);
				if (index >= 0 && ThumbnailMap[index].Tag != 0x0111 && ThumbnailMap[index].Tag != 0x0117)
				{
					ifd1.Add(p with { Id = ThumbnailMap[index].Tag });
				}
			}
			else if (id is >= 0x5000 and <= 0x5FFF)
			{
			}
			else if (IsExifTag(id))
			{
				exif.Add(p);
			}
			else if (id <= 0xFFFF)
			{
				ifd0.Add(p);
			}
		}

		if (!includeThumbnail)
		{
			thumbnail = null;
		}

		if (thumbnail is null)
		{
			ifd1.Clear();
		}

		if (ifd0.Count == 0 && exif.Count == 0 && gps.Count == 0 && thumbnail is null)
		{
			return null;
		}

		if (interop.Count > 0)
		{
			exif.Add(new PropertyEntry(InteropIfdPointer, 4, new byte[4]));
		}

		if (exif.Count > 0)
		{
			ifd0.Add(new PropertyEntry(ExifIfdPointer, 4, new byte[4]));
		}

		if (gps.Count > 0)
		{
			ifd0.Add(new PropertyEntry(GpsIfdPointer, 4, new byte[4]));
		}

		if (thumbnail is not null)
		{
			ifd1.Add(new PropertyEntry(0x0201, 4, new byte[4]));
			ifd1.Add(new PropertyEntry(0x0202, 4, BitConverter.GetBytes(thumbnail.Length)));
			if (!ifd1.Exists(p => p.Id == 0x0103))
			{
				ifd1.Add(new PropertyEntry(0x0103, 3, new byte[] { 6, 0 }));
			}
		}

		var writer = new TiffWriter();
		writer.WriteHeader();

		// Layout: IFD0, EXIF, Interop, GPS, IFD1, then thumbnail; pointer values are patched once offsets are known.
		int ifd0Offset = writer.WriteIfd(ifd0);
		int exifOffset = exif.Count > 0 ? writer.WriteIfd(exif) : 0;
		int interopOffset = interop.Count > 0 ? writer.WriteIfd(interop) : 0;
		int gpsOffset = gps.Count > 0 ? writer.WriteIfd(gps) : 0;
		int ifd1Offset = 0;
		int thumbnailOffset = 0;
		if (thumbnail is not null)
		{
			ifd1Offset = writer.WriteIfd(ifd1);
			thumbnailOffset = writer.Append(thumbnail);
			writer.PatchNextIfd(ifd0Offset, ifd1Offset);
			writer.PatchValue(ifd1Offset, 0x0201, thumbnailOffset);
		}

		writer.PatchValue(ifd0Offset, ExifIfdPointer, exifOffset);
		writer.PatchValue(ifd0Offset, GpsIfdPointer, gpsOffset);
		if (exifOffset > 0)
		{
			writer.PatchValue(exifOffset, InteropIfdPointer, interopOffset);
		}

		return writer.ToArray();
	}

	/// <summary>Gets whether a tag belongs in the EXIF IFD rather than IFD0 (EXIF 2.3 table 4-table 7 ranges).</summary>
	public static bool IsExifTag(int id) =>
		id is 0x829A or 0x829D or 0x8822 or 0x8824 or 0x8827 or 0x8828 or (>= 0x8830 and <= 0x8835)
		|| (id is >= 0x9000 and <= 0x9FFF)
		|| (id is >= 0xA000 and <= 0xA4FF and not InteropIfdPointer);

	private sealed class Reader
	{
		private readonly bool little;
		private readonly List<PropertyEntry> properties;
		private readonly HashSet<long> visited = new();
		private long totalBytes;

		public Reader(bool little, List<PropertyEntry> properties)
		{
			this.little = little;
			this.properties = properties;
		}

		public long ExifOffset { get; private set; }

		public long GpsOffset { get; private set; }

		public long InteropOffset { get; private set; }

		public bool HasThumbnailOffset { get; private set; }

		public long ThumbnailOffset { get; private set; }

		public long ThumbnailLength { get; private set; }

		public int? ThumbnailCompression { get; private set; }

		/// <summary>Accounts for <paramref name="bytes"/> more value bytes; false once the limits are reached.</summary>
		public bool Add(long bytes)
		{
			if (this.properties.Count >= MaxEntries || this.totalBytes + bytes > MaxValueBytes)
			{
				return false;
			}

			this.totalBytes += bytes;
			return true;
		}

		/// <summary>Reads one IFD and returns the offset of the next one (0 when none or invalid).</summary>
		public long ReadIfd(ReadOnlySpan<byte> tiff, long offset, IfdKind kind)
		{
			if (offset < 8 || offset + 2 > tiff.Length || !this.visited.Add(offset))
			{
				return 0;
			}

			int count = U16(tiff, (int)offset, this.little);
			long entries = offset + 2;
			if (entries + (count * 12L) + 4 > tiff.Length)
			{
				if (kind == IfdKind.Ifd1)
				{
					// GDI+ ignores a truncated IFD1: no thumbnail (codecs/thumbnail-exif-truncated-ifd1).
					return 0;
				}

				// Read the entries that fit; there is no valid next pointer.
				count = (int)((tiff.Length - entries) / 12);
				this.ReadEntries(tiff, entries, count, kind);
				return 0;
			}

			this.ReadEntries(tiff, entries, count, kind);
			long next = U32(tiff, (int)(entries + (count * 12L)), this.little);
			return kind == IfdKind.Ifd0 ? next : 0;
		}

		private void ReadEntries(ReadOnlySpan<byte> tiff, long start, int count, IfdKind kind)
		{
			for (int i = 0; i < count; i++)
			{
				int e = (int)(start + (i * 12L));
				int tag = U16(tiff, e, this.little);
				int type = U16(tiff, e + 2, this.little);
				long n = U32(tiff, e + 4, this.little);
				int size = TypeSize(type);
				if (size == 0)
				{
					continue;
				}

				long length = n * size;
				long dataOffset = length <= 4 ? e + 8 : U32(tiff, e + 8, this.little);
				if (length > tiff.Length || dataOffset + length > tiff.Length)
				{
					continue;
				}

				ReadOnlySpan<byte> raw = tiff.Slice((int)dataOffset, (int)length);
				int pointerValue = n == 1 && (type == 4 || type == 3) ? (type == 4 ? (int)Math.Min(U32(raw, 0, this.little), int.MaxValue) : U16(raw, 0, this.little)) : 0;
				int id = tag;
				switch (kind)
				{
					case IfdKind.Ifd0:
						if (tag == ExifIfdPointer)
						{
							this.ExifOffset = pointerValue;
						}
						else if (tag == GpsIfdPointer)
						{
							this.GpsOffset = pointerValue;
						}

						break;
					case IfdKind.Exif:
						if (tag == InteropIfdPointer)
						{
							this.InteropOffset = pointerValue;
						}

						break;
					case IfdKind.Gps:
						if (tag > 0x001F)
						{
							continue;
						}

						break;
					case IfdKind.Interop:
						if (tag == 1)
						{
							id = InteropIndexId;
						}
						else if (tag == 2)
						{
							id = InteropVersionId;
						}
						else
						{
							continue;
						}

						break;
					case IfdKind.Ifd1:
						if (tag == 0x0201)
						{
							this.ThumbnailOffset = pointerValue;
							this.HasThumbnailOffset = n == 1 && type is 3 or 4;
							continue;
						}

						if (tag == 0x0103 && n == 1 && type == 3)
						{
							this.ThumbnailCompression = pointerValue;
						}

						if (tag == 0x0202)
						{
							this.ThumbnailLength = pointerValue;
							continue;
						}

						int index = Array.FindIndex(ThumbnailMap, m => m.Tag == tag);
						if (index < 0)
						{
							continue;
						}

						id = ThumbnailMap[index].Id;
						break;
				}

				if (!this.Add(length))
				{
					return;
				}

				this.properties.Add(new PropertyEntry(id, (short)type, ToLittleEndian(raw, type, this.little)));
			}
		}

		private static byte[] ToLittleEndian(ReadOnlySpan<byte> raw, int type, bool little)
		{
			byte[] value = raw.ToArray();
			if (little)
			{
				return value;
			}

			int unit = type switch
			{
				3 or 8 => 2,
				4 or 9 or 11 or 5 or 10 => 4,
				12 => 8,
				_ => 1,
			};
			if (unit > 1)
			{
				for (int i = 0; i + unit <= value.Length; i += unit)
				{
					value.AsSpan(i, unit).Reverse();
				}
			}

			return value;
		}
	}

	private sealed class TiffWriter
	{
		private readonly List<byte> bytes = new();

		public void WriteHeader()
		{
			this.bytes.AddRange(new byte[] { (byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0 });
		}

		public int Append(byte[] data)
		{
			int offset = this.bytes.Count;
			this.bytes.AddRange(data);
			if ((this.bytes.Count & 1) != 0)
			{
				this.bytes.Add(0);
			}

			return offset;
		}

		/// <summary>Writes an IFD (entries sorted by tag) followed by its out-of-line values; returns its offset.</summary>
		public int WriteIfd(List<PropertyEntry> entries)
		{
			entries.Sort((a, b) => a.Id.CompareTo(b.Id));
			int offset = this.bytes.Count;
			int dataOffset = offset + 2 + (entries.Count * 12) + 4;
			var data = new List<byte>();
			this.U16(entries.Count);
			foreach (PropertyEntry p in entries)
			{
				int size = TypeSize(p.Type);
				this.U16(p.Id);
				this.U16(p.Type);
				this.U32(p.Value.Length / size);
				if (p.Value.Length <= 4)
				{
					this.bytes.AddRange(p.Value);
					for (int i = p.Value.Length; i < 4; i++)
					{
						this.bytes.Add(0);
					}
				}
				else
				{
					this.U32(dataOffset + data.Count);
					data.AddRange(p.Value);
					if ((data.Count & 1) != 0)
					{
						data.Add(0);
					}
				}
			}

			this.U32(0);
			this.bytes.AddRange(data);
			return offset;
		}

		/// <summary>Sets the next-IFD pointer of the IFD at <paramref name="ifdOffset"/>.</summary>
		public void PatchNextIfd(int ifdOffset, int next)
		{
			int count = this.bytes[ifdOffset] | (this.bytes[ifdOffset + 1] << 8);
			this.Set32(ifdOffset + 2 + (count * 12), next);
		}

		/// <summary>Sets the inline value of entry <paramref name="tag"/> of the IFD at <paramref name="ifdOffset"/>.</summary>
		public void PatchValue(int ifdOffset, int tag, int value)
		{
			int count = this.bytes[ifdOffset] | (this.bytes[ifdOffset + 1] << 8);
			for (int i = 0; i < count; i++)
			{
				int e = ifdOffset + 2 + (i * 12);
				if ((this.bytes[e] | (this.bytes[e + 1] << 8)) == tag)
				{
					this.Set32(e + 8, value);
				}
			}
		}

		public byte[] ToArray() => this.bytes.ToArray();

		private void U16(int value)
		{
			this.bytes.Add((byte)value);
			this.bytes.Add((byte)(value >> 8));
		}

		private void U32(int value)
		{
			this.U16(value & 0xFFFF);
			this.U16((value >> 16) & 0xFFFF);
		}

		private void Set32(int at, int value)
		{
			this.bytes[at] = (byte)value;
			this.bytes[at + 1] = (byte)(value >> 8);
			this.bytes[at + 2] = (byte)(value >> 16);
			this.bytes[at + 3] = (byte)(value >> 24);
		}
	}
}
