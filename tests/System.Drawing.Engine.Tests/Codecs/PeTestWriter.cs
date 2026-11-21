// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Text;

namespace System.Drawing.Engine.Tests.Codecs;

/// <summary>
/// Builds minimal PE images (PE32 or PE32+, one ".rsrc" section) holding icon resources, from the "PE Format"
/// specification: MS-DOS header with e_lfanew, PE signature, COFF header, optional header with 16 data directories,
/// section table, resource directory tables (type, name, language), data entries and the data. Each icon group is
/// given as an ICO file and stored as RT_GROUP_ICON plus one RT_ICON per image.
/// </summary>
public static class PeTestWriter
{
	/// <summary>The RVA of the resource section.</summary>
	public const int SectionRva = 0x1000;

	/// <summary>The file offset of the resource section.</summary>
	public const int SectionOffset = 0x200;

	/// <summary>
	/// Builds a PE image.
	/// </summary>
	/// <param name="groups">The icon groups: an integer id (used when <c>Name</c> is null) or a name, and an ICO file.</param>
	/// <param name="pe32Plus">Whether to write a PE32+ (64-bit) optional header.</param>
	/// <param name="skipIconId">An RT_ICON id to leave out (a group referencing a missing image), or 0.</param>
	/// <returns>The file.</returns>
	public static byte[] Build(IReadOnlyList<(int Id, string? Name, byte[] Ico)> groups, bool pe32Plus = false, int skipIconId = 0)
	{
		// split every ICO file into a GRPICONDIR and RT_ICON images with ids 1, 2, 3...
		List<(int Id, byte[] Data)> icons = new();
		List<(int Id, string? Name, byte[] Data)> groupData = new();
		foreach ((int id, string? name, byte[] ico) in groups)
		{
			int count = BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(4));
			byte[] grp = new byte[6 + (14 * count)];
			ico.AsSpan(0, 6).CopyTo(grp);
			for (int i = 0; i < count; i++)
			{
				ReadOnlySpan<byte> e = ico.AsSpan(6 + (16 * i), 16);
				int size = BinaryPrimitives.ReadInt32LittleEndian(e.Slice(8));
				int offset = BinaryPrimitives.ReadInt32LittleEndian(e.Slice(12));
				int iconId = icons.Count + 1;
				e.Slice(0, 8).CopyTo(grp.AsSpan(6 + (14 * i)));
				BinaryPrimitives.WriteUInt32LittleEndian(grp.AsSpan(6 + (14 * i) + 8), (uint)size);
				BinaryPrimitives.WriteUInt16LittleEndian(grp.AsSpan(6 + (14 * i) + 12), (ushort)iconId);
				icons.Add((iconId, ico.AsSpan(offset, size).ToArray()));
			}

			groupData.Add((id, name, grp));
		}

		icons.RemoveAll(i => i.Id == skipIconId);

		// the PE format sorts named entries first (by name), then ids ascending.
		groupData = groupData.Where(g => g.Name != null).OrderBy(g => g.Name, StringComparer.Ordinal)
			.Concat(groupData.Where(g => g.Name == null).OrderBy(g => g.Id)).ToList();
		int named = groupData.Count(g => g.Name != null);

		int root = 0;
		int iconDir = root + 16 + 16;
		int groupDir = iconDir + 16 + (8 * icons.Count);
		int langDirs = groupDir + 16 + (8 * groupData.Count);
		int leaves = icons.Count + groupData.Count;
		int dataEntries = langDirs + (24 * leaves);
		int strings = dataEntries + (16 * leaves);
		List<byte[]> nameBlobs = groupData.Where(g => g.Name != null).Select(g =>
		{
			byte[] text = Encoding.Unicode.GetBytes(g.Name!);
			byte[] blob = new byte[2 + text.Length];
			BinaryPrimitives.WriteUInt16LittleEndian(blob, (ushort)g.Name!.Length);
			text.CopyTo(blob, 2);
			return blob;
		}).ToList();
		int data = Align(strings + nameBlobs.Sum(b => b.Length));
		List<byte[]> blobs = icons.Select(i => i.Data).Concat(groupData.Select(g => g.Data)).ToList();
		int sectionSize = data + blobs.Sum(b => Align(b.Length));
		byte[] rsrc = new byte[sectionSize];

		// root: two id entries, RT_ICON (3) and RT_GROUP_ICON (14).
		WriteDirectory(rsrc, root, 0, 2);
		WriteEntry(rsrc, root + 16, 3, iconDir, directory: true);
		WriteEntry(rsrc, root + 24, 14, groupDir, directory: true);
		WriteDirectory(rsrc, iconDir, 0, icons.Count);
		WriteDirectory(rsrc, groupDir, named, groupData.Count - named);

		int leaf = 0;
		int stringOffset = strings;
		int dataOffset = data;
		int nameIndex = 0;
		for (int i = 0; i < leaves; i++)
		{
			bool isIcon = i < icons.Count;
			int entry = isIcon ? iconDir + 16 + (8 * i) : groupDir + 16 + (8 * (i - icons.Count));
			if (isIcon)
			{
				WriteEntry(rsrc, entry, icons[i].Id, langDirs + (24 * leaf), directory: true);
			}
			else if (groupData[i - icons.Count].Name != null)
			{
				BinaryPrimitives.WriteUInt32LittleEndian(rsrc.AsSpan(entry), 0x80000000u | (uint)stringOffset);
				BinaryPrimitives.WriteUInt32LittleEndian(rsrc.AsSpan(entry + 4), 0x80000000u | (uint)(langDirs + (24 * leaf)));
				nameBlobs[nameIndex].CopyTo(rsrc, stringOffset);
				stringOffset += nameBlobs[nameIndex++].Length;
			}
			else
			{
				WriteEntry(rsrc, entry, groupData[i - icons.Count].Id, langDirs + (24 * leaf), directory: true);
			}

			int lang = langDirs + (24 * leaf);
			WriteDirectory(rsrc, lang, 0, 1);
			WriteEntry(rsrc, lang + 16, 1033, dataEntries + (16 * leaf), directory: false);
			byte[] blob = blobs[i];
			int dataEntry = dataEntries + (16 * leaf);
			BinaryPrimitives.WriteUInt32LittleEndian(rsrc.AsSpan(dataEntry), (uint)(SectionRva + dataOffset));
			BinaryPrimitives.WriteUInt32LittleEndian(rsrc.AsSpan(dataEntry + 4), (uint)blob.Length);
			blob.CopyTo(rsrc, dataOffset);
			dataOffset += Align(blob.Length);
			leaf++;
		}

		return Image(rsrc, pe32Plus);
	}

	/// <summary>Wraps a resource section into a PE image.</summary>
	/// <param name="rsrc">The section content (RVA <see cref="SectionRva"/>).</param>
	/// <param name="pe32Plus">Whether to write a PE32+ optional header.</param>
	/// <returns>The file.</returns>
	public static byte[] Image(byte[] rsrc, bool pe32Plus = false)
	{
		int optionalSize = pe32Plus ? 240 : 224;
		int directories = pe32Plus ? 112 : 96;
		byte[] file = new byte[SectionOffset + Align(rsrc.Length, 0x200)];
		file[0] = (byte)'M';
		file[1] = (byte)'Z';
		BinaryPrimitives.WriteInt32LittleEndian(file.AsSpan(0x3C), 0x40);
		"PE\0\0"u8.CopyTo(file.AsSpan(0x40));
		int coff = 0x44;
		BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(coff), (ushort)(pe32Plus ? 0x8664 : 0x14C));
		BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(coff + 2), 1);
		BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(coff + 16), (ushort)optionalSize);
		BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(coff + 18), 0x2102);
		int optional = coff + 20;
		BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(optional), (ushort)(pe32Plus ? 0x20B : 0x10B));
		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(optional + directories - 4), 16);
		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(optional + directories + 16), SectionRva);
		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(optional + directories + 20), (uint)rsrc.Length);
		int section = optional + optionalSize;
		".rsrc"u8.CopyTo(file.AsSpan(section));
		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(section + 8), (uint)rsrc.Length);
		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(section + 12), SectionRva);
		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(section + 16), (uint)Align(rsrc.Length, 0x200));
		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(section + 20), SectionOffset);
		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(section + 36), 0x40000040);
		rsrc.CopyTo(file, SectionOffset);
		return file;
	}

	private static void WriteDirectory(byte[] b, int offset, int named, int ids)
	{
		BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(offset + 12), (ushort)named);
		BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(offset + 14), (ushort)ids);
	}

	private static void WriteEntry(byte[] b, int offset, int id, int target, bool directory)
	{
		BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(offset), (uint)id);
		BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(offset + 4), (uint)target | (directory ? 0x80000000u : 0u));
	}

	private static int Align(int value, int alignment = 4) => (value + alignment - 1) / alignment * alignment;
}
