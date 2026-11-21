// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;

namespace System.Drawing.Engine.Codecs.Ico;

/// <summary>
/// Reads icon resources from Portable Executable files (.exe, .dll): the RT_GROUP_ICON directories and the RT_ICON
/// images they reference, rebuilt as ICO files (Microsoft "PE Format" specification: MS-DOS stub and signature, COFF
/// file header, optional header data directories, section table, ".rsrc" resource directory tables, entries and data
/// entries; "Icons" documentation: GRPICONDIR and GRPICONDIRENTRY).
/// </summary>
/// <remarks>
/// The input is untrusted: every offset is bounds-checked against the file, arithmetic is checked, the walk descends
/// exactly three levels (type, name, language) so it cannot loop, and the counts are limited. A malformed file throws
/// <see cref="InvalidDataException"/>; a well-formed file without the wanted icon returns <see langword="null"/>.
/// </remarks>
internal static class PeIconReader
{
	/// <summary>RT_ICON: one icon image.</summary>
	public const int ResourceTypeIcon = 3;

	/// <summary>RT_GROUP_ICON: an icon directory referencing RT_ICON images by id.</summary>
	public const int ResourceTypeGroupIcon = 14;

	/// <summary>The most entries read from one resource directory table.</summary>
	public const int MaxDirectoryEntries = 4096;

	/// <summary>The most images in one icon group.</summary>
	public const int MaxGroupImages = 256;

	/// <summary>The largest icon file rebuilt from a group (bytes).</summary>
	public const int MaxIconBytes = 64 << 20;

	/// <summary>The most sections in the section table.</summary>
	private const int MaxSections = 96;

	/// <summary>Returns whether the bytes start like a PE file (MZ header pointing at a PE signature).</summary>
	/// <param name="data">The file bytes.</param>
	/// <returns><see langword="true"/> for a PE image.</returns>
	public static bool IsPe(ReadOnlySpan<byte> data)
	{
		if (data.Length < 0x40 || data[0] != (byte)'M' || data[1] != (byte)'Z')
		{
			return false;
		}

		uint peOffset = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(0x3C));
		return peOffset <= (uint)data.Length - 4
			&& data[(int)peOffset] == (byte)'P' && data[(int)peOffset + 1] == (byte)'E' && data[(int)peOffset + 2] == 0 && data[(int)peOffset + 3] == 0;
	}

	/// <summary>Returns the number of icon groups (RT_GROUP_ICON resources) of a PE file.</summary>
	/// <param name="data">The file bytes.</param>
	/// <returns>The number of icon groups; 0 for a PE file without resources.</returns>
	public static int CountIconGroups(ReadOnlySpan<byte> data)
	{
		PeImage pe = PeImage.Parse(data);
		if (pe.ResourceOffset < 0)
		{
			return 0;
		}

		int typeDir = FindEntry(data, pe, pe.ResourceOffset, ResourceTypeGroupIcon, out bool isDirectory);
		if (typeDir < 0 || !isDirectory)
		{
			return 0;
		}

		ReadDirectoryHeader(data, pe, typeDir, out int named, out int ids);
		return named + ids;
	}

	/// <summary>
	/// Extracts one icon group as an ICO file.
	/// </summary>
	/// <param name="data">The file bytes.</param>
	/// <param name="id">
	/// Zero or positive: the index of the group in the resource directory order (named groups first, then ids in
	/// ascending order, as the PE format sorts them). Negative: the resource id <c>-id</c>.
	/// </param>
	/// <returns>The ICO file, or <see langword="null"/> when the group does not exist or none of its images exist.</returns>
	public static byte[]? ExtractIconGroup(ReadOnlySpan<byte> data, int id)
	{
		PeImage pe = PeImage.Parse(data);
		if (pe.ResourceOffset < 0)
		{
			return null;
		}

		int groupTypeDir = FindEntry(data, pe, pe.ResourceOffset, ResourceTypeGroupIcon, out bool isDirectory);
		if (groupTypeDir < 0 || !isDirectory)
		{
			return null;
		}

		int nameEntry;
		if (id >= 0)
		{
			ReadDirectoryHeader(data, pe, groupTypeDir, out int named, out int ids);
			if (id >= named + ids)
			{
				return null;
			}

			nameEntry = checked(groupTypeDir + 16 + (id * 8));
			uint target = ReadU32(data, nameEntry + 4);
			isDirectory = (target & 0x80000000u) != 0;
			nameEntry = Resolve(pe, target);
		}
		else
		{
			if (id == int.MinValue || -id > 0xFFFF)
			{
				return null;
			}

			nameEntry = FindEntry(data, pe, groupTypeDir, -id, out isDirectory);
			if (nameEntry < 0)
			{
				return null;
			}
		}

		(int groupOffset, int groupLength) = FirstLanguageData(data, pe, nameEntry, isDirectory);
		return BuildIcon(data, pe, data.Slice(groupOffset, groupLength));
	}

	/// <summary>Rebuilds an ICO file from a GRPICONDIR and the RT_ICON images it references.</summary>
	private static byte[]? BuildIcon(ReadOnlySpan<byte> data, PeImage pe, ReadOnlySpan<byte> group)
	{
		if (group.Length < 6)
		{
			throw new InvalidDataException("Icon group too short.");
		}

		int count = BinaryPrimitives.ReadUInt16LittleEndian(group.Slice(4));
		if (count > MaxGroupImages || group.Length < 6 + (count * 14))
		{
			throw new InvalidDataException("Invalid icon group.");
		}

		int iconTypeDir = FindEntry(data, pe, pe.ResourceOffset, ResourceTypeIcon, out bool iconsAreDirectory);
		if (iconTypeDir < 0 || !iconsAreDirectory)
		{
			return null;
		}

		List<(int Entry, int Offset, int Length)> images = new(count);
		long total = 0;
		for (int i = 0; i < count; i++)
		{
			ReadOnlySpan<byte> entry = group.Slice(6 + (i * 14), 14);
			int nId = BinaryPrimitives.ReadUInt16LittleEndian(entry.Slice(12));
			int imageEntry = FindEntry(data, pe, iconTypeDir, nId, out bool isDirectory);
			if (imageEntry < 0)
			{
				// a missing image is skipped, like a loader that cannot find it.
				continue;
			}

			(int offset, int length) = FirstLanguageData(data, pe, imageEntry, isDirectory);
			if (length == 0)
			{
				continue;
			}

			total = checked(total + length);
			if (total > MaxIconBytes)
			{
				throw new InvalidDataException("Icon group too large.");
			}

			images.Add((6 + (i * 14), offset, length));
		}

		if (images.Count == 0)
		{
			return null;
		}

		int headerSize = 6 + (16 * images.Count);
		byte[] ico = new byte[checked(headerSize + (int)total)];
		ico[2] = 1;
		BinaryPrimitives.WriteUInt16LittleEndian(ico.AsSpan(4), (ushort)images.Count);
		int position = headerSize;
		for (int i = 0; i < images.Count; i++)
		{
			(int entryOffset, int imageOffset, int length) = images[i];
			ReadOnlySpan<byte> source = group.Slice(entryOffset, 14);
			Span<byte> target = ico.AsSpan(6 + (i * 16), 16);

			// GRPICONDIRENTRY is ICONDIRENTRY with the 4-byte file offset replaced by a 2-byte resource id.
			source.Slice(0, 8).CopyTo(target);
			BinaryPrimitives.WriteUInt32LittleEndian(target.Slice(8), (uint)length);
			BinaryPrimitives.WriteUInt32LittleEndian(target.Slice(12), (uint)position);
			data.Slice(imageOffset, length).CopyTo(ico.AsSpan(position));
			position += length;
		}

		return ico;
	}

	/// <summary>
	/// Descends from a name-level entry to its first language and returns the resource data. A name entry that points
	/// straight at a data entry (no language level) is accepted too.
	/// </summary>
	/// <returns>The file offset and length of the data (length 0 when the name has no language).</returns>
	private static (int Offset, int Length) FirstLanguageData(ReadOnlySpan<byte> data, PeImage pe, int target, bool isDirectory)
	{
		int dataEntry = target;
		if (isDirectory)
		{
			ReadDirectoryHeader(data, pe, target, out int named, out int ids);
			if (named + ids == 0)
			{
				return (0, 0);
			}

			uint languageTarget = ReadU32(data, checked(target + 16 + 4));
			if ((languageTarget & 0x80000000u) != 0)
			{
				// a fourth level does not exist in a valid resource tree.
				throw new InvalidDataException("Resource tree too deep.");
			}

			dataEntry = Resolve(pe, languageTarget);
		}

		// IMAGE_RESOURCE_DATA_ENTRY: OffsetToData (an RVA), Size, CodePage, Reserved.
		uint rva = ReadU32(data, dataEntry);
		uint size = ReadU32(data, checked(dataEntry + 4));
		long offset = pe.RvaToOffset(rva, size);
		if (offset < 0 || offset + size > data.Length)
		{
			throw new InvalidDataException("Resource data outside the file.");
		}

		return ((int)offset, (int)size);
	}

	/// <summary>Finds the entry with integer id <paramref name="id"/> in a resource directory table.</summary>
	/// <returns>The file offset of the subdirectory or data entry it points at, or -1.</returns>
	private static int FindEntry(ReadOnlySpan<byte> data, PeImage pe, int directory, int id, out bool isDirectory)
	{
		ReadDirectoryHeader(data, pe, directory, out int named, out int ids);
		isDirectory = false;
		for (int i = named; i < named + ids; i++)
		{
			int entry = checked(directory + 16 + (i * 8));
			uint name = ReadU32(data, entry);
			if ((name & 0x80000000u) == 0 && name == (uint)id)
			{
				uint target = ReadU32(data, entry + 4);
				isDirectory = (target & 0x80000000u) != 0;
				return Resolve(pe, target);
			}
		}

		return -1;
	}

	/// <summary>Reads the counts of an IMAGE_RESOURCE_DIRECTORY and checks its entries lie in the resource section.</summary>
	private static void ReadDirectoryHeader(ReadOnlySpan<byte> data, PeImage pe, int directory, out int named, out int ids)
	{
		if (directory < pe.ResourceOffset || directory > data.Length - 16)
		{
			throw new InvalidDataException("Resource directory outside the file.");
		}

		named = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(directory + 12));
		ids = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(directory + 14));
		if (named + ids > MaxDirectoryEntries)
		{
			throw new InvalidDataException("Too many resource directory entries.");
		}

		if (checked(directory + 16 + ((named + ids) * 8)) > data.Length)
		{
			throw new InvalidDataException("Resource directory outside the file.");
		}
	}

	/// <summary>Converts an entry's target (an offset from the start of the resource section) to a file offset.</summary>
	private static int Resolve(PeImage pe, uint target)
	{
		long offset = (long)pe.ResourceOffset + (target & 0x7FFFFFFFu);
		if (offset >= pe.ResourceEnd)
		{
			throw new InvalidDataException("Resource entry outside the resource section.");
		}

		return (int)offset;
	}

	private static uint ReadU32(ReadOnlySpan<byte> data, int offset)
	{
		if (offset < 0 || offset > data.Length - 4)
		{
			throw new InvalidDataException("Unexpected end of data.");
		}

		return BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(offset));
	}

	/// <summary>The parts of a PE image the reader needs: the section table and the resource section.</summary>
	private readonly struct PeImage
	{
		private readonly (uint VirtualAddress, uint VirtualSize, uint RawSize, uint RawOffset)[] sections;

		private PeImage((uint, uint, uint, uint)[] sections, int resourceOffset, long resourceEnd)
		{
			this.sections = sections;
			this.ResourceOffset = resourceOffset;
			this.ResourceEnd = resourceEnd;
		}

		/// <summary>Gets the file offset of the root resource directory, or -1 when the image has none.</summary>
		public int ResourceOffset { get; }

		/// <summary>Gets the end of the resource section in the file.</summary>
		public long ResourceEnd { get; }

		/// <summary>Parses the headers and section table.</summary>
		public static PeImage Parse(ReadOnlySpan<byte> data)
		{
			if (!IsPe(data))
			{
				throw new InvalidDataException("Not a PE file.");
			}

			int pe = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(0x3C));
			int coff = pe + 4;
			if (coff > data.Length - 20)
			{
				throw new InvalidDataException("Truncated COFF header.");
			}

			int sectionCount = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(coff + 2));
			int optionalSize = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(coff + 16));
			int optional = coff + 20;
			if (sectionCount > MaxSections || optionalSize < 2 || optional > data.Length - optionalSize)
			{
				throw new InvalidDataException("Invalid PE headers.");
			}

			ushort magic = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(optional));
			int directories = magic switch
			{
				0x10B => 96, // PE32: the data directories follow 96 bytes of fields.
				0x20B => 112, // PE32+.
				_ => throw new InvalidDataException("Unknown optional header."),
			};

			uint resourceRva = 0;
			uint resourceSize = 0;
			if (optionalSize >= directories + 4)
			{
				uint directoryCount = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(optional + directories - 4));

				// the resource table is data directory 2 (8 bytes each: RVA and size).
				if (directoryCount > 2 && optionalSize >= directories + 24)
				{
					resourceRva = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(optional + directories + 16));
					resourceSize = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(optional + directories + 20));
				}
			}

			int table = optional + optionalSize;
			if ((long)table + (sectionCount * 40L) > data.Length)
			{
				throw new InvalidDataException("Truncated section table.");
			}

			var sections = new (uint, uint, uint, uint)[sectionCount];
			for (int i = 0; i < sectionCount; i++)
			{
				ReadOnlySpan<byte> s = data.Slice(table + (i * 40), 40);
				sections[i] = (
					BinaryPrimitives.ReadUInt32LittleEndian(s.Slice(12)),
					BinaryPrimitives.ReadUInt32LittleEndian(s.Slice(8)),
					BinaryPrimitives.ReadUInt32LittleEndian(s.Slice(16)),
					BinaryPrimitives.ReadUInt32LittleEndian(s.Slice(20)));
			}

			PeImage image = new(sections, -1, 0);
			if (resourceRva == 0 || resourceSize < 16)
			{
				return image;
			}

			long offset = image.RvaToOffset(resourceRva, 16);
			if (offset < 0 || offset > data.Length - 16)
			{
				throw new InvalidDataException("Resource directory outside the file.");
			}

			long end = Math.Min(data.Length, offset + resourceSize);
			return new PeImage(sections, (int)offset, end);
		}

		/// <summary>Maps an RVA range to a file offset through the section holding it.</summary>
		/// <returns>The file offset, or -1 when the range is not backed by file data.</returns>
		public long RvaToOffset(uint rva, uint size)
		{
			foreach ((uint va, uint virtualSize, uint rawSize, uint rawOffset) in this.sections)
			{
				uint extent = Math.Max(virtualSize, rawSize);
				if (rva >= va && rva - va < extent)
				{
					ulong inSection = rva - va;
					if (inSection + size > rawSize)
					{
						return -1;
					}

					return (long)rawOffset + (long)inSection;
				}
			}

			return -1;
		}
	}
}
