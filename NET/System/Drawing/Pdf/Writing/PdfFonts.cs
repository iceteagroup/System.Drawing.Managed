// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Text.OpenType;
using System.Globalization;
using System.Text;

namespace System.Drawing.Pdf.Writing;

/// <summary>
/// The fonts of a PDF document: TrueType faces embedded as subsets (PDF specification 9.6.3, 9.7 and 9.9: Type 0
/// fonts with a <c>CIDFontType2</c> descendant, <c>Identity-H</c> encoding, glyph ids as character codes and an
/// identity <c>CIDToGIDMap</c>) with a <c>ToUnicode</c> CMap (9.10.3) so that viewers can select, search and copy the
/// text. Each face is written once, by <see cref="WriteAll"/>, with the glyphs every page used.
/// </summary>
internal sealed class PdfFonts
{
	/// <summary>The largest CFF table embedded (CFF faces are embedded whole).</summary>
	private const int MaxCffBytes = 8 * 1024 * 1024;

	private readonly Dictionary<OpenTypeFace, Font> fonts = new();

	/// <summary>Returns whether glyphs of <paramref name="face"/> can be written as text.</summary>
	/// <param name="face">The face.</param>
	/// <returns><see langword="true"/> for TrueType outlines of a face without variations.</returns>
	public static bool CanEmbed(OpenTypeFace face)
		=> !face.IsVariable && (IsTrueType(face) || IsEmbeddableCff(face));

	private static bool IsTrueType(OpenTypeFace face)
		=> face.OutlineFormat == OutlineFormat.TrueType && face.Glyf != null && face.GetTable(Tags.Loca).Length > 0;

	// A CFF face that is not CID-keyed: its glyph indices are the CIDs of a CIDFontType0 font (9.7.4.2).
	private static bool IsEmbeddableCff(OpenTypeFace face)
		=> face.OutlineFormat == OutlineFormat.Cff && !face.Cff.IsCidKeyed && face.GetTable(Tags.Cff).Length is > 0 and <= MaxCffBytes;

	/// <summary>Returns the font object of <paramref name="face"/>, allocating it the first time.</summary>
	/// <param name="writer">The document writer.</param>
	/// <param name="face">The face.</param>
	/// <returns>The font.</returns>
	public Font Get(PdfObjectWriter writer, OpenTypeFace face)
	{
		if (!this.fonts.TryGetValue(face, out Font? font))
		{
			font = new Font(face, writer.Allocate());
			this.fonts.Add(face, font);
		}

		return font;
	}

	/// <summary>Writes every font used.</summary>
	/// <param name="writer">The document writer.</param>
	public void WriteAll(PdfObjectWriter writer)
	{
		foreach (Font font in this.fonts.Values)
		{
			font.Write(writer);
		}

		this.fonts.Clear();
	}

	/// <summary>Builds a TrueType file with the glyphs of <paramref name="keep"/> (and their components); the other glyphs are empty, the glyph ids do not change.</summary>
	/// <param name="face">The face.</param>
	/// <param name="keep">The glyphs used; the components of composite glyphs are added.</param>
	/// <returns>The font file.</returns>
	internal static byte[] Subset(OpenTypeFace face, SortedSet<int> keep)
	{
		ReadOnlySpan<byte> loca = face.GetTable(Tags.Loca);
		ReadOnlySpan<byte> glyf = face.GetTable(Tags.Glyf);
		bool longOffsets = face.Head.IndexToLocFormat != 0;
		int glyphCount = face.GlyphCount;
		int locaEntries = Math.Min(glyphCount + 1, loca.Length / (longOffsets ? 4 : 2));

		// The components of composite glyphs (OpenType glyf table, composite glyph description).
		keep.Add(0);
		Stack<int> pending = new(keep);
		while (pending.Count > 0)
		{
			int glyph = pending.Pop();
			if (!(glyph >= 0 && glyph + 1 < locaEntries))
			{
				continue;
			}

			int start = Offset(loca, glyf, longOffsets, glyph), end = Offset(loca, glyf, longOffsets, glyph + 1);
			if (end - start < 10 || BinaryPrimitives.ReadInt16BigEndian(glyf.Slice(start)) >= 0)
			{
				continue;
			}

			int p = start + 10;
			while (p + 4 <= end)
			{
				ushort flags = BinaryPrimitives.ReadUInt16BigEndian(glyf.Slice(p));
				int component = BinaryPrimitives.ReadUInt16BigEndian(glyf.Slice(p + 2));
				if (keep.Add(component))
				{
					pending.Push(component);
				}

				p += 4 + ((flags & 0x0001) != 0 ? 4 : 2) + ((flags & 0x0008) != 0 ? 2 : (flags & 0x0040) != 0 ? 4 : (flags & 0x0080) != 0 ? 8 : 0);
				if ((flags & 0x0020) == 0)
				{
					break;
				}
			}
		}

		// glyf and loca (long offsets), each kept glyph 4-byte aligned.
		using MemoryStream newGlyf = new();
		byte[] newLoca = new byte[(glyphCount + 1) * 4];
		for (int glyph = 0; glyph < glyphCount; glyph++)
		{
			BinaryPrimitives.WriteUInt32BigEndian(newLoca.AsSpan(glyph * 4), (uint)newGlyf.Length);
			if (keep.Contains(glyph) && (glyph >= 0 && glyph + 1 < locaEntries))
			{
				int start = Offset(loca, glyf, longOffsets, glyph), end = Offset(loca, glyf, longOffsets, glyph + 1);
				if (end > start)
				{
					newGlyf.Write(glyf.Slice(start, end - start).ToArray(), 0, end - start);
					while ((newGlyf.Length & 3) != 0)
					{
						newGlyf.WriteByte(0);
					}
				}
			}
		}

		BinaryPrimitives.WriteUInt32BigEndian(newLoca.AsSpan(glyphCount * 4), (uint)newGlyf.Length);

		byte[] head = face.GetTable(Tags.Head).ToArray();
		BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(8), 0);
		BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(50), 1);

		const uint Cvt = 0x63767420, Fpgm = 0x6670676D, Prep = 0x70726570;
		SortedDictionary<uint, byte[]> tables = new()
		{
			[Tags.Head] = head,
			[Tags.Hhea] = face.GetTable(Tags.Hhea).ToArray(),
			[Tags.Hmtx] = face.GetTable(Tags.Hmtx).ToArray(),
			[Tags.Maxp] = face.GetTable(Tags.Maxp).ToArray(),
			[Tags.Loca] = newLoca,
			[Tags.Glyf] = newGlyf.ToArray(),
		};

		// post version 3 (no glyph names): the header only.
		ReadOnlySpan<byte> post = face.GetTable(Tags.Post);
		if (post.Length >= 32)
		{
			byte[] header = post.Slice(0, 32).ToArray();
			BinaryPrimitives.WriteUInt32BigEndian(header, 0x00030000);
			tables[Tags.Post] = header;
		}

		foreach (uint tag in new[] { Cvt, Fpgm, Prep, Tags.Name, Tags.Os2 })
		{
			ReadOnlySpan<byte> table = face.GetTable(tag);
			if (table.Length > 0)
			{
				tables[tag] = table.ToArray();
			}
		}

		return WriteSfnt(tables);
	}

	private static int Offset(ReadOnlySpan<byte> loca, ReadOnlySpan<byte> glyf, bool longOffsets, int glyph)
	{
		int offset = longOffsets ? (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(loca.Slice(glyph * 4)), int.MaxValue) : BinaryPrimitives.ReadUInt16BigEndian(loca.Slice(glyph * 2)) * 2;
		return Math.Min(offset, glyf.Length);
	}

	/// <summary>Builds an OpenType file with the CFF outlines and the tables a viewer may read (the face whole, not subset).</summary>
	/// <param name="face">The face.</param>
	/// <returns>The font file.</returns>
	internal static byte[] WholeCffFont(OpenTypeFace face)
	{
		SortedDictionary<uint, byte[]> tables = new();
		foreach (uint tag in new[] { Tags.Cff, Tags.Cmap, Tags.Head, Tags.Hhea, Tags.Hmtx, Tags.Maxp, Tags.Name, Tags.Os2, Tags.Post })
		{
			ReadOnlySpan<byte> table = face.GetTable(tag);
			if (table.Length > 0)
			{
				tables[tag] = table.ToArray();
			}
		}

		if (tables.TryGetValue(Tags.Head, out byte[]? head) && head.Length >= 12)
		{
			BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(8), 0);
		}

		return WriteSfnt(tables, 0x4F54544F);
	}

	/// <summary>Writes an sfnt file (OpenType specification, table directory) with its checksums.</summary>
	private static byte[] WriteSfnt(SortedDictionary<uint, byte[]> tables, uint version = 0x00010000)
	{
		int count = tables.Count;
		int entrySelector = 0;
		while ((2 << entrySelector) <= count)
		{
			entrySelector++;
		}

		int searchRange = (1 << entrySelector) * 16;
		int size = 12 + (16 * count);
		foreach (byte[] table in tables.Values)
		{
			size += (table.Length + 3) & ~3;
		}

		byte[] file = new byte[size];
		Span<byte> s = file;
		BinaryPrimitives.WriteUInt32BigEndian(s, version);
		BinaryPrimitives.WriteUInt16BigEndian(s.Slice(4), (ushort)count);
		BinaryPrimitives.WriteUInt16BigEndian(s.Slice(6), (ushort)searchRange);
		BinaryPrimitives.WriteUInt16BigEndian(s.Slice(8), (ushort)entrySelector);
		BinaryPrimitives.WriteUInt16BigEndian(s.Slice(10), (ushort)((count * 16) - searchRange));

		int entry = 12, offset = 12 + (16 * count), headOffset = -1;
		foreach (KeyValuePair<uint, byte[]> table in tables)
		{
			table.Value.CopyTo(s.Slice(offset));
			BinaryPrimitives.WriteUInt32BigEndian(s.Slice(entry), table.Key);
			BinaryPrimitives.WriteUInt32BigEndian(s.Slice(entry + 4), Checksum(s.Slice(offset, (table.Value.Length + 3) & ~3)));
			BinaryPrimitives.WriteUInt32BigEndian(s.Slice(entry + 8), (uint)offset);
			BinaryPrimitives.WriteUInt32BigEndian(s.Slice(entry + 12), (uint)table.Value.Length);
			if (table.Key == Tags.Head)
			{
				headOffset = offset;
			}

			entry += 16;
			offset += (table.Value.Length + 3) & ~3;
		}

		if (headOffset >= 0)
		{
			BinaryPrimitives.WriteUInt32BigEndian(s.Slice(headOffset + 8), unchecked(0xB1B0AFBA - Checksum(s)));
		}

		return file;
	}

	private static uint Checksum(ReadOnlySpan<byte> data)
	{
		uint sum = 0;
		int i = 0;
		for (; i + 4 <= data.Length; i += 4)
		{
			sum = unchecked(sum + BinaryPrimitives.ReadUInt32BigEndian(data.Slice(i)));
		}

		if (i < data.Length)
		{
			Span<byte> last = stackalloc byte[4];
			data.Slice(i).CopyTo(last);
			sum = unchecked(sum + BinaryPrimitives.ReadUInt32BigEndian(last));
		}

		return sum;
	}

	/// <summary>A face embedded in the document.</summary>
	internal sealed class Font
	{
		private readonly OpenTypeFace face;
		private readonly SortedDictionary<int, string?> glyphs = new();

		public Font(OpenTypeFace face, int id)
		{
			this.face = face;
			this.Id = id;
			this.UnitsPerEm = face.UnitsPerEm;
		}

		/// <summary>Gets the object number of the Type 0 font.</summary>
		public int Id { get; }

		/// <summary>Gets the units per em of the face.</summary>
		public int UnitsPerEm { get; }

		/// <summary>Returns the advance of a glyph in font units.</summary>
		public int GetAdvance(int glyph) => this.face.GetAdvanceWidth(glyph);

		/// <summary>Marks a glyph used, with the text it shows (the first text recorded for a glyph wins).</summary>
		public void Use(int glyph, string? text)
		{
			if (!this.glyphs.TryGetValue(glyph, out string? known) || (known == null && !string.IsNullOrEmpty(text)))
			{
				this.glyphs[glyph] = string.IsNullOrEmpty(text) ? null : text;
			}
		}

		public void Write(PdfObjectWriter writer)
		{
			bool cff = !IsTrueType(this.face);
			byte[] file = cff ? WholeCffFont(this.face) : Subset(this.face, new SortedSet<int>(this.glyphs.Keys));
			int fileId = writer.Allocate(), descriptorId = writer.Allocate(), cidFontId = writer.Allocate(), toUnicodeId = writer.Allocate();

			// The subset tag names a subset (9.6.4); a CFF face is embedded whole.
			string name = cff ? this.BaseName() : this.SubsetTag() + "+" + this.BaseName();
			double unit = 1000.0 / this.UnitsPerEm;
			string N(double v) => PdfObjectWriter.Number(Math.Round(v, 2));

			writer.WriteStream(fileId, cff ? "/Subtype /OpenType" : "/Length1 " + file.Length.ToString(CultureInfo.InvariantCulture), file);

			HeadTable head = this.face.Head;
			Os2Table? os2 = this.face.Os2;
			double ascent = os2 is { TypoAscender: not 0 } ? os2.TypoAscender : this.face.Hhea.Ascender;
			double descent = os2 is { TypoDescender: not 0 } ? os2.TypoDescender : this.face.Hhea.Descender;
			double capHeight = os2 is { CapHeight: > 0 } ? os2.CapHeight : ascent;
			double italicAngle = this.face.Post?.ItalicAngle ?? 0;
			int flags = 4 | (this.face.Post is { IsFixedPitch: true } ? 1 : 0) | (italicAngle != 0 ? 64 : 0);
			string descriptor =
				"<< /Type /FontDescriptor /FontName " + PdfObjectWriter.Name(name) + " /Flags " + flags.ToString(CultureInfo.InvariantCulture)
				+ " /FontBBox [" + N(head.XMin * unit) + " " + N(head.YMin * unit) + " " + N(head.XMax * unit) + " " + N(head.YMax * unit) + "]"
				+ " /ItalicAngle " + N(italicAngle) + " /Ascent " + N(ascent * unit) + " /Descent " + N(descent * unit)
				+ " /CapHeight " + N(capHeight * unit) + " /StemV " + (this.face.IsBold ? "120" : "80") + (cff ? " /FontFile3 " : " /FontFile2 ") + PdfObjectWriter.Reference(fileId) + " >>";
			writer.WriteObject(descriptorId, descriptor);

			StringBuilder widths = new("[");
			int previous = -2;
			foreach (int glyph in this.glyphs.Keys)
			{
				if (glyph != previous + 1)
				{
					if (previous >= 0)
					{
						widths.Append(']');
					}

					widths.Append(' ').Append(glyph.ToString(CultureInfo.InvariantCulture)).Append(" [");
				}
				else
				{
					widths.Append(' ');
				}

				widths.Append(N(this.GetAdvance(glyph) * unit));
				previous = glyph;
			}

			widths.Append(previous >= 0 ? "] ]" : "]");
			string cidFont =
				"<< /Type /Font /Subtype " + (cff ? "/CIDFontType0" : "/CIDFontType2") + " /BaseFont " + PdfObjectWriter.Name(name)
				+ " /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /FontDescriptor " + PdfObjectWriter.Reference(descriptorId)
				+ " /DW " + N(this.GetAdvance(0) * unit) + " /W " + widths + (cff ? " >>" : " /CIDToGIDMap /Identity >>");
			writer.WriteObject(cidFontId, cidFont);

			writer.WriteStream(toUnicodeId, string.Empty, Encoding.ASCII.GetBytes(this.ToUnicode()));
			string type0 =
				"<< /Type /Font /Subtype /Type0 /BaseFont " + PdfObjectWriter.Name(name) + " /Encoding /Identity-H /DescendantFonts ["
				+ PdfObjectWriter.Reference(cidFontId) + "] /ToUnicode " + PdfObjectWriter.Reference(toUnicodeId) + " >>";
			writer.WriteObject(this.Id, type0);
		}

		private string ToUnicode()
		{
			StringBuilder cmap = new();
			cmap.Append("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n")
				.Append("/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n")
				.Append("/CMapName /Adobe-Identity-UCS def\n/CMapType 2 def\n")
				.Append("1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n");
			List<KeyValuePair<int, string?>> mapped = this.glyphs.Where(g => g.Value != null).ToList();
			for (int i = 0; i < mapped.Count; i += 100)
			{
				int n = Math.Min(100, mapped.Count - i);
				cmap.Append(n.ToString(CultureInfo.InvariantCulture)).Append(" beginbfchar\n");
				for (int k = i; k < i + n; k++)
				{
					cmap.Append('<').Append(mapped[k].Key.ToString("X4", CultureInfo.InvariantCulture)).Append("> <");
					foreach (char c in mapped[k].Value!)
					{
						cmap.Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
					}

					cmap.Append(">\n");
				}

				cmap.Append("endbfchar\n");
			}

			cmap.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n");
			return cmap.ToString();
		}

		private string BaseName()
		{
			string name = this.face.Names.GetName(NameIds.PostScriptName) ?? this.face.FullName;
			StringBuilder result = new();
			foreach (char c in name)
			{
				if (c > ' ' && c < 0x7F && "[](){}<>/%#".IndexOf(c) < 0)
				{
					result.Append(c);
				}
			}

			return result.Length > 0 ? result.ToString() : "Font";
		}

		// Six capital letters derived from the glyphs used (9.6.4).
		private string SubsetTag()
		{
			uint hash = 2166136261;
			foreach (int glyph in this.glyphs.Keys)
			{
				hash = unchecked((hash ^ (uint)glyph) * 16777619);
			}

			hash = unchecked(hash ^ (uint)this.face.Id);
			char[] tag = new char[6];
			for (int i = 0; i < 6; i++)
			{
				tag[i] = (char)('A' + (hash % 26));
				hash /= 26;
			}

			return new string(tag);
		}
	}
}
