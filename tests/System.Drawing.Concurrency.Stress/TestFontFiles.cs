// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Text;

namespace System.Drawing.Concurrency;

/// <summary>
/// Test fonts with their own family names: a TrueType/OpenType file whose <c>name</c> table is replaced (OpenType
/// specification, "name" table format 0, Windows platform, Unicode BMP encoding, US English), so the fonts can be
/// registered without clashing with installed families. Shared by the stress runner and the WinForms API tests.
/// </summary>
public static class TestFontFiles
{
	/// <summary>Finds a file of the repository (for example <c>Resources/LiberationSans-Regular.ttf</c>) above the test binaries.</summary>
	/// <param name="relativePath">The path relative to the repository root.</param>
	/// <returns>The full path.</returns>
	/// <exception cref="FileNotFoundException">The file is not found.</exception>
	public static string FindRepositoryFile(string relativePath)
	{
		for (string? dir = AppContext.BaseDirectory; dir != null; dir = Path.GetDirectoryName(dir))
		{
			string candidate = Path.Combine(dir, relativePath);
			if (File.Exists(candidate) && File.Exists(Path.Combine(dir, "System.Drawing.Managed.csproj")))
			{
				return candidate;
			}
		}

		throw new FileNotFoundException("Repository file not found: " + relativePath);
	}

	/// <summary>Returns the regular Liberation Sans face of the repository with a new family name.</summary>
	/// <param name="family">The family name.</param>
	/// <returns>The font file bytes.</returns>
	public static byte[] LiberationSansAs(string family)
		=> WithFamilyName(File.ReadAllBytes(FindRepositoryFile(Path.Combine("Resources", "LiberationSans-Regular.ttf"))), family);

	/// <summary>Replaces the <c>name</c> table of a single-face sfnt file.</summary>
	/// <param name="sfnt">The font file.</param>
	/// <param name="family">The new family name (name IDs 1, 4 and 6 are derived from it; 2 is "Regular").</param>
	/// <param name="localized">Family names (ID 1) in other languages, by Windows LCID.</param>
	/// <returns>The new font file.</returns>
	public static byte[] WithFamilyName(byte[] sfnt, string family, IReadOnlyDictionary<int, string>? localized = null)
	{
		int numTables = BinaryPrimitives.ReadUInt16BigEndian(sfnt.AsSpan(4));
		var tables = new List<(uint Tag, byte[] Data)>();
		for (int i = 0; i < numTables; i++)
		{
			int record = 12 + (16 * i);
			uint tag = BinaryPrimitives.ReadUInt32BigEndian(sfnt.AsSpan(record));
			int offset = (int)BinaryPrimitives.ReadUInt32BigEndian(sfnt.AsSpan(record + 8));
			int length = (int)BinaryPrimitives.ReadUInt32BigEndian(sfnt.AsSpan(record + 12));
			byte[] data = tag == 0x6E616D65 ? NameTable(family, localized) : sfnt.AsSpan(offset, length).ToArray();
			tables.Add((tag, data));
		}

		using var ms = new MemoryStream();
		ms.Write(sfnt, 0, 12);
		int dataOffset = 12 + (16 * numTables);
		var directory = new byte[16 * numTables];
		var body = new MemoryStream();
		for (int i = 0; i < tables.Count; i++)
		{
			(uint tag, byte[] data) = tables[i];
			Span<byte> entry = directory.AsSpan(16 * i, 16);
			BinaryPrimitives.WriteUInt32BigEndian(entry, tag);
			BinaryPrimitives.WriteUInt32BigEndian(entry.Slice(4), Checksum(data));
			BinaryPrimitives.WriteUInt32BigEndian(entry.Slice(8), (uint)(dataOffset + body.Length));
			BinaryPrimitives.WriteUInt32BigEndian(entry.Slice(12), (uint)data.Length);
			body.Write(data);
			while (body.Length % 4 != 0)
			{
				body.WriteByte(0);
			}
		}

		ms.Write(directory);
		body.Position = 0;
		body.CopyTo(ms);
		return ms.ToArray();
	}

	private static byte[] NameTable(string family, IReadOnlyDictionary<int, string>? localized)
	{
		// Records sorted by language, then name ID (the platform and encoding are the same).
		(int Language, int Id, string Value)[] names =
		[
			(0x0409, 1, family),
			(0x0409, 2, "Regular"),
			(0x0409, 4, family + " Regular"),
			(0x0409, 6, family.Replace(" ", string.Empty, StringComparison.Ordinal) + "-Regular"),
			.. (localized ?? new Dictionary<int, string>()).Select(l => (l.Key, 1, l.Value)),
		];
		names = names.OrderBy(n => n.Language).ThenBy(n => n.Id).ToArray();
		var strings = new MemoryStream();
		var table = new MemoryStream();
		void U16(int v)
		{
			table.WriteByte((byte)(v >> 8));
			table.WriteByte((byte)v);
		}

		U16(0);
		U16(names.Length);
		U16(6 + (12 * names.Length));
		foreach ((int language, int id, string value) in names)
		{
			byte[] text = Encoding.BigEndianUnicode.GetBytes(value);
			U16(3);
			U16(1);
			U16(language);
			U16(id);
			U16(text.Length);
			U16((int)strings.Length);
			strings.Write(text);
		}

		strings.Position = 0;
		strings.CopyTo(table);
		return table.ToArray();
	}

	private static uint Checksum(byte[] data)
	{
		uint sum = 0;
		for (int i = 0; i < data.Length; i += 4)
		{
			uint word = 0;
			for (int k = 0; k < 4; k++)
			{
				word = (word << 8) | (i + k < data.Length ? data[i + k] : 0u);
			}

			sum = unchecked(sum + word);
		}

		return sum;
	}
}
