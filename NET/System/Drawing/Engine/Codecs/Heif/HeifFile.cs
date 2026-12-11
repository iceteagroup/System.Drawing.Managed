// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Text;

namespace System.Drawing.Engine.Codecs.Heif;

/// <summary>
/// The image items of a HEIF file (ISO/IEC 23008-12, on the ISO base media file format, ISO/IEC 14496-12): AVIF
/// (AV1 items) and HEIC (HEVC items) share it. Only the <c>meta</c> box is read: the primary item, the items, their
/// locations, properties and references.
/// </summary>
/// <remarks>
/// <para>
/// Written from the specifications. Boxes with a 64-bit size and boxes that run to the end of the file are read;
/// unknown boxes and properties are skipped. Every offset and length is checked against the data: a file that refers
/// outside itself throws <see cref="InvalidDataException"/>.
/// </para>
/// <para>
/// Item data is located by <c>iloc</c> versions 0 to 2, in the file (construction method 0) or in the <c>idat</c> box
/// (method 1); method 2 (data in another item) is not supported.
/// </para>
/// </remarks>
internal sealed class HeifFile
{
	/// <summary>The most items, properties and references a file may have.</summary>
	private const int MaxEntries = 1 << 16;

	/// <summary>The most extents all the items of a file may have together (fields of 0 bytes make extents free to read).</summary>
	private const int MaxExtents = MaxEntries;

	private readonly byte[] data;
	private readonly Dictionary<uint, HeifItem> items = new();
	private ReadOnlyMemory<byte> idat;

	private HeifFile(byte[] data)
	{
		this.data = data;
	}

	/// <summary>Gets the major brand of the <c>ftyp</c> box.</summary>
	public string MajorBrand { get; private set; } = string.Empty;

	/// <summary>Gets the compatible brands of the <c>ftyp</c> box.</summary>
	public List<string> CompatibleBrands { get; } = new();

	/// <summary>Gets the id of the primary item.</summary>
	public uint PrimaryItemId { get; private set; }

	/// <summary>Gets the items by id.</summary>
	public IReadOnlyDictionary<uint, HeifItem> Items => this.items;

	/// <summary>Returns whether the data starts like a HEIF image file (an <c>ftyp</c> box with an image brand).</summary>
	/// <param name="data">The first bytes of the file.</param>
	/// <returns>True for AVIF and HEIC files.</returns>
	public static bool IsHeif(ReadOnlySpan<byte> data)
	{
		if (data.Length < 16 || !data.Slice(4, 4).SequenceEqual("ftyp"u8))
		{
			return false;
		}

		uint size = BinaryPrimitives.ReadUInt32BigEndian(data);
		int end = (int)Math.Min(Math.Min(size, (uint)data.Length), 4096u);
		if (end < 16)
		{
			return false;
		}

		if (IsImageBrand(data.Slice(8, 4)))
		{
			return true;
		}

		for (int i = 16; i + 4 <= end; i += 4)
		{
			if (IsImageBrand(data.Slice(i, 4)))
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Reads the items of a HEIF file.</summary>
	/// <param name="data">The whole file.</param>
	/// <returns>The file.</returns>
	/// <exception cref="InvalidDataException">The file is malformed or has no primary image item.</exception>
	public static HeifFile Read(byte[] data)
	{
		var file = new HeifFile(data);
		bool meta = false;
		foreach (Box box in Boxes(data, 0, data.Length))
		{
			if (box.Type == "ftyp")
			{
				file.ReadFtyp(box);
			}
			else if (box.Type == "meta")
			{
				file.ReadMeta(box);
				meta = true;
			}
		}

		if (!meta || !file.items.ContainsKey(file.PrimaryItemId))
		{
			throw new InvalidDataException("The HEIF file has no primary image item.");
		}

		return file;
	}

	/// <summary>Returns the data of an item: its extents, concatenated.</summary>
	/// <remarks>
	/// Every extent is checked against the data it refers to before anything is allocated, and the extents together
	/// cannot be longer than that data (an item cannot be larger than the file, or the <c>idat</c> box, that holds it),
	/// so a few bytes of <c>iloc</c> cannot request gigabytes by repeating or overlapping extents.
	/// </remarks>
	/// <param name="item">The item.</param>
	/// <returns>The data.</returns>
	/// <exception cref="InvalidDataException">An extent lies outside the data, or the item is longer than it.</exception>
	public byte[] GetData(HeifItem item)
	{
		ReadOnlyMemory<byte> source = item.ConstructionMethod switch
		{
			0 => this.data,
			1 => this.idat,
			_ => throw new NotSupportedException($"HEIF item data in construction method {item.ConstructionMethod} is not supported."),
		};

		long total = 0;
		foreach ((long offset, long length) in item.Extents)
		{
			if (offset < 0 || length < 0 || offset > source.Length || length > source.Length - offset)
			{
				throw new InvalidDataException("A HEIF item lies outside the file.");
			}

			total += length;
			if (total > source.Length)
			{
				throw new InvalidDataException("A HEIF item is larger than the data it is stored in.");
			}
		}

		byte[] result = new byte[total];
		int at = 0;
		foreach ((long offset, long length) in item.Extents)
		{
			source.Span.Slice((int)offset, (int)length).CopyTo(result.AsSpan(at));
			at += (int)length;
		}

		return result;
	}

	/// <summary>Returns the items that refer to <paramref name="to"/> with a reference of a type.</summary>
	/// <param name="type">The reference type (<c>auxl</c>, <c>cdsc</c>, <c>thmb</c>).</param>
	/// <param name="to">The id of the item referred to.</param>
	/// <returns>The items.</returns>
	public IEnumerable<HeifItem> ReferencingItems(string type, uint to)
	{
		foreach (HeifItem item in this.items.Values)
		{
			if (item.References.TryGetValue(type, out List<uint>? targets) && targets.Contains(to))
			{
				yield return item;
			}
		}
	}

	/// <summary>Returns the alpha plane item of an image item, or null.</summary>
	/// <param name="image">The image item.</param>
	/// <returns>The alpha item.</returns>
	public HeifItem? AlphaOf(HeifItem image)
	{
		foreach (HeifItem item in this.ReferencingItems("auxl", image.Id))
		{
			if (item.AuxiliaryType is "urn:mpeg:mpegB:cicp:systems:auxiliary:alpha" or "urn:mpeg:hevc:2015:auxid:1")
			{
				return item;
			}
		}

		return null;
	}

	/// <summary>Returns the Exif data of an image item (the TIFF structure, without the item's header), or null.</summary>
	/// <param name="image">The image item.</param>
	/// <returns>The Exif data.</returns>
	public byte[]? ExifOf(HeifItem image)
	{
		foreach (HeifItem item in this.ReferencingItems("cdsc", image.Id))
		{
			if (item.Type != "Exif")
			{
				continue;
			}

			byte[] exif = this.GetData(item);

			// exif_tiff_header_offset, then the data from the offset (usually 6 bytes of "Exif\0\0").
			if (exif.Length < 4)
			{
				return null;
			}

			long start = 4L + BinaryPrimitives.ReadUInt32BigEndian(exif);
			return start < exif.Length ? exif.AsSpan((int)start).ToArray() : null;
		}

		return null;
	}

	private static bool IsImageBrand(ReadOnlySpan<byte> brand)
		=> brand.SequenceEqual("avif"u8) || brand.SequenceEqual("avis"u8) || brand.SequenceEqual("heic"u8)
			|| brand.SequenceEqual("heix"u8) || brand.SequenceEqual("heim"u8) || brand.SequenceEqual("heis"u8)
			|| brand.SequenceEqual("hevc"u8) || brand.SequenceEqual("hevx"u8) || brand.SequenceEqual("mif1"u8)
			|| brand.SequenceEqual("msf1"u8);

	private static string FourCc(ReadOnlySpan<byte> bytes) => Encoding.ASCII.GetString(bytes);

	/// <summary>Enumerates the boxes in a range of the data.</summary>
	private static IEnumerable<Box> Boxes(ReadOnlyMemory<byte> data, int start, int end)
	{
		int position = start;
		int count = 0;
		while (position + 8 <= end)
		{
			if (++count > MaxEntries)
			{
				throw new InvalidDataException("A HEIF box has too many children.");
			}

			ReadOnlySpan<byte> span = data.Span;
			long size = BinaryPrimitives.ReadUInt32BigEndian(span.Slice(position));
			string type = FourCc(span.Slice(position + 4, 4));
			int header = 8;
			if (size == 1)
			{
				if (position + 16 > end)
				{
					throw new InvalidDataException("A HEIF box is truncated.");
				}

				size = (long)BinaryPrimitives.ReadUInt64BigEndian(span.Slice(position + 8));
				header = 16;
			}
			else if (size == 0)
			{
				size = end - position;
			}

			if (size < header || size > end - position)
			{
				throw new InvalidDataException($"The HEIF box '{type}' is truncated.");
			}

			yield return new Box(type, data.Slice(position + header, (int)size - header));
			position += (int)size;
		}
	}

	private void ReadFtyp(Box box)
	{
		ReadOnlySpan<byte> d = box.Data.Span;
		if (d.Length < 8)
		{
			throw new InvalidDataException("The HEIF ftyp box is truncated.");
		}

		this.MajorBrand = FourCc(d.Slice(0, 4));
		for (int i = 8; i + 4 <= d.Length; i += 4)
		{
			this.CompatibleBrands.Add(FourCc(d.Slice(i, 4)));
		}
	}

	private void ReadMeta(Box meta)
	{
		// A full box: version and flags, then the children.
		ReadOnlyMemory<byte> body = meta.Data.Slice(4);
		Box? iloc = null, iinf = null, iprp = null, iref = null;
		foreach (Box box in Boxes(body, 0, body.Length))
		{
			switch (box.Type)
			{
				case "hdlr":
					if (box.Data.Length < 12 || FourCc(box.Data.Span.Slice(8, 4)) != "pict")
					{
						throw new InvalidDataException("The HEIF meta box is not for images.");
					}

					break;
				case "pitm":
					var r = new Reader(box.Data.Span);
					this.PrimaryItemId = r.Version() == 0 ? r.U16() : r.U32();
					break;
				case "iloc":
					iloc = box;
					break;
				case "iinf":
					iinf = box;
					break;
				case "iprp":
					iprp = box;
					break;
				case "iref":
					iref = box;
					break;
				case "idat":
					this.idat = box.Data;
					break;
			}
		}

		if (iinf is not { } infos || iloc is not { } locations)
		{
			throw new InvalidDataException("The HEIF meta box has no items.");
		}

		this.ReadIinf(infos);
		this.ReadIloc(locations);
		if (iprp is { } properties)
		{
			this.ReadIprp(properties);
		}

		if (iref is { } references)
		{
			this.ReadIref(references);
		}
	}

	private void ReadIinf(Box box)
	{
		var r = new Reader(box.Data.Span);
		int version = r.Version();
		uint count = version == 0 ? r.U16() : r.U32();
		if (count > MaxEntries)
		{
			throw new InvalidDataException("The HEIF file has too many items.");
		}

		ReadOnlyMemory<byte> children = box.Data.Slice(r.Position);
		foreach (Box infe in Boxes(children, 0, children.Length))
		{
			if (infe.Type != "infe")
			{
				continue;
			}

			var e = new Reader(infe.Data.Span);
			int v = e.Version();
			if (v < 2)
			{
				// Versions 0 and 1 describe files, not image items.
				continue;
			}

			uint id = v == 2 ? e.U16() : e.U32();
			e.U16();
			var item = new HeifItem(id, FourCc(e.Bytes(4)), (e.Flags & 1) != 0);
			this.items[id] = item;
		}
	}

	private void ReadIloc(Box box)
	{
		var r = new Reader(box.Data.Span);
		int version = r.Version();
		if (version > 2)
		{
			throw new NotSupportedException($"HEIF iloc version {version} is not supported.");
		}

		int sizes = r.U8();
		int offsetSize = sizes >> 4, lengthSize = sizes & 15;
		sizes = r.U8();
		int baseOffsetSize = sizes >> 4, indexSize = version > 0 ? sizes & 15 : 0;
		uint count = version < 2 ? r.U16() : r.U32();
		if (count > MaxEntries)
		{
			throw new InvalidDataException("The HEIF file has too many item locations.");
		}

		long extentCount = 0;
		for (uint i = 0; i < count; i++)
		{
			uint id = version < 2 ? r.U16() : r.U32();
			int method = version > 0 ? r.U16() & 15 : 0;
			r.U16();
			long baseOffset = r.Sized(baseOffsetSize);
			int extents = r.U16();
			extentCount += extents;
			if (extentCount > MaxExtents)
			{
				throw new InvalidDataException("The HEIF file has too many item extents.");
			}

			var list = new List<(long, long)>(extents);
			for (int e = 0; e < extents; e++)
			{
				if (indexSize > 0)
				{
					r.Sized(indexSize);
				}

				long offset = r.Sized(offsetSize);
				long length = r.Sized(lengthSize);
				list.Add((baseOffset + offset, length));
			}

			if (this.items.TryGetValue(id, out HeifItem? item))
			{
				item.ConstructionMethod = method;
				item.Extents.AddRange(list);

				// A length of 0 means "to the end of the file" for a single extent.
				if (list.Count == 1 && list[0].Item2 == 0 && method == 0)
				{
					item.Extents[0] = (list[0].Item1, this.data.Length - list[0].Item1);
				}
			}
		}
	}

	private void ReadIprp(Box box)
	{
		var properties = new List<Box>();
		var associations = new List<Box>();
		foreach (Box child in Boxes(box.Data, 0, box.Data.Length))
		{
			if (child.Type == "ipco")
			{
				properties.AddRange(Boxes(child.Data, 0, child.Data.Length));
			}
			else if (child.Type == "ipma")
			{
				associations.Add(child);
			}
		}

		foreach (Box ipma in associations)
		{
			var r = new Reader(ipma.Data.Span);
			int version = r.Version();
			bool wide = (r.Flags & 1) != 0;
			uint count = r.U32();
			if (count > MaxEntries)
			{
				throw new InvalidDataException("The HEIF file has too many property associations.");
			}

			for (uint i = 0; i < count; i++)
			{
				uint id = version < 1 ? r.U16() : r.U32();
				int n = r.U8();
				for (int a = 0; a < n; a++)
				{
					int value = wide ? r.U16() : r.U8();
					bool essential = (value & (wide ? 0x8000 : 0x80)) != 0;
					int index = value & (wide ? 0x7FFF : 0x7F);
					if (index == 0 || index > properties.Count || !this.items.TryGetValue(id, out HeifItem? item))
					{
						continue;
					}

					item.AddProperty(properties[index - 1].Type, properties[index - 1].Data, essential);
				}
			}
		}
	}

	private void ReadIref(Box box)
	{
		var r = new Reader(box.Data.Span);
		int version = r.Version();
		ReadOnlyMemory<byte> children = box.Data.Slice(r.Position);
		foreach (Box reference in Boxes(children, 0, children.Length))
		{
			var e = new Reader(reference.Data.Span);
			uint from = version == 0 ? e.U16() : e.U32();
			int count = e.U16();
			var targets = new List<uint>(count);
			for (int i = 0; i < count; i++)
			{
				targets.Add(version == 0 ? e.U16() : e.U32());
			}

			if (this.items.TryGetValue(from, out HeifItem? item))
			{
				if (!item.References.TryGetValue(reference.Type, out List<uint>? list))
				{
					item.References[reference.Type] = list = new List<uint>();
				}

				list.AddRange(targets);
			}
		}
	}

	/// <summary>A box: its type and its body (without the header).</summary>
	private readonly record struct Box(string Type, ReadOnlyMemory<byte> Data);

	/// <summary>A big-endian reader of a box body; reads past the end throw <see cref="InvalidDataException"/>.</summary>
	internal ref struct Reader
	{
		private readonly ReadOnlySpan<byte> data;

		public Reader(ReadOnlySpan<byte> data)
		{
			this.data = data;
			this.Position = 0;
			this.Flags = 0;
		}

		public int Position { get; private set; }

		public int Flags { get; private set; }

		public ReadOnlySpan<byte> Bytes(int count)
		{
			if (count < 0 || count > this.data.Length - this.Position)
			{
				throw new InvalidDataException("A HEIF box is truncated.");
			}

			ReadOnlySpan<byte> result = this.data.Slice(this.Position, count);
			this.Position += count;
			return result;
		}

		public int U8() => this.Bytes(1)[0];

		public ushort U16() => BinaryPrimitives.ReadUInt16BigEndian(this.Bytes(2));

		public uint U32() => BinaryPrimitives.ReadUInt32BigEndian(this.Bytes(4));

		public ulong U64() => BinaryPrimitives.ReadUInt64BigEndian(this.Bytes(8));

		/// <summary>Reads the version and flags of a full box.</summary>
		/// <returns>The version.</returns>
		public int Version()
		{
			uint value = this.U32();
			this.Flags = (int)(value & 0xFFFFFF);
			return (int)(value >> 24);
		}

		/// <summary>Reads an unsigned field of 0, 4 or 8 bytes.</summary>
		/// <param name="size">The size in bytes.</param>
		/// <returns>The value.</returns>
		public long Sized(int size) => size switch
		{
			0 => 0,
			4 => this.U32(),
			8 => (long)Math.Min(this.U64(), long.MaxValue),
			_ => throw new InvalidDataException($"A HEIF field size of {size} bytes is not valid."),
		};
	}
}
