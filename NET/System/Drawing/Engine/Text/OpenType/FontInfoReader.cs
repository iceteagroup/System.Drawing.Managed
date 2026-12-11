// Copyright (c) Ice Tea Group LLC.

using Microsoft.Win32.SafeHandles;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>Reads <see cref="FontFaceInfo"/> records from font files or memory.</summary>
internal static class FontInfoReader
{
	/// <summary>The longest family name GDI lists (LF_FACESIZE less the terminating null).</summary>
	private const int MaxGdiFamilyLength = 31;

	/// <summary>
	/// Reads the faces of a font file. WOFF/WOFF2 files are decoded completely; sfnt files and collections only read
	/// the tables needed for naming and matching.
	/// </summary>
	/// <exception cref="InvalidDataException">The file is not a valid font.</exception>
	/// <exception cref="NotSupportedException">The font flavour is not supported.</exception>
	/// <exception cref="IOException">The file cannot be read.</exception>
	public static IReadOnlyList<FontFaceInfo> ReadFile(string path) => ReadFile(path, map: true);

	/// <summary>
	/// Reads the faces of a font file; <paramref name="map"/> tells whether the file is mapped when a face is loaded
	/// (installed fonts) or read into memory (fonts an application registers or loads privately).
	/// </summary>
	/// <exception cref="InvalidDataException">The file is not a valid font.</exception>
	/// <exception cref="NotSupportedException">The font flavour is not supported.</exception>
	/// <exception cref="IOException">The file cannot be read.</exception>
	public static IReadOnlyList<FontFaceInfo> ReadFile(string path, bool map)
	{
#if NET
		using SafeFileHandle handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read, FileOptions.RandomAccess);
#else
		using SafeFileHandle handle = RandomAccess.OpenRead(path);
#endif
		long length = RandomAccess.GetLength(handle);
		if (length > FontLimits.MaxFontFileSize || length < 12)
		{
			throw new InvalidDataException("Not a font file.");
		}

		Span<byte> header = stackalloc byte[4];
		RandomAccess.Read(handle, header, 0);
		uint tag = BigEndian.U32(header, 0);
		var fileHandle = new FontFileHandle(path, map);
		if (tag is WoffDecoder.Signature or Woff2Decoder.Signature)
		{
			return FromFontFile(fileHandle, fileHandle.Load());
		}

		var reader = new RangeReader(handle, length);
		int[] offsets = ReadFaceOffsets(reader);
		var result = new List<FontFaceInfo>(offsets.Length);
		for (int i = 0; i < offsets.Length; i++)
		{
			result.AddRange(Read(fileHandle, i, offsets[i], reader));
		}

		return result;
	}

	/// <summary>
	/// Reads only the <c>cmap</c> table of a face of a font file, for coverage tests without loading the whole file
	/// (<see cref="FontFaceInfo.MayHaveGlyph"/>). Returns <see langword="null"/> for WOFF/WOFF2 files (compressed: the
	/// table cannot be read alone) and for faces without a cmap.
	/// </summary>
	/// <param name="path">The font file.</param>
	/// <param name="faceIndex">The face in the file (collections).</param>
	/// <returns>The parsed cmap, or <see langword="null"/>.</returns>
	/// <exception cref="InvalidDataException">The file is not a valid font.</exception>
	/// <exception cref="IOException">The file cannot be read.</exception>
	public static CmapTable? ReadCmap(string path, int faceIndex)
	{
#if NET
		using SafeFileHandle handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read, FileOptions.RandomAccess);
#else
		using SafeFileHandle handle = RandomAccess.OpenRead(path);
#endif
		long length = RandomAccess.GetLength(handle);
		if (length > FontLimits.MaxFontFileSize || length < 12)
		{
			throw new InvalidDataException("Not a font file.");
		}

		var reader = new RangeReader(handle, length);
		uint tag = BigEndian.U32(reader.Read(0, 4), 0);
		if (tag is WoffDecoder.Signature or Woff2Decoder.Signature)
		{
			return null;
		}

		int[] offsets = ReadFaceOffsets(reader);
		if ((uint)faceIndex >= (uint)offsets.Length)
		{
			return null;
		}

		int offset = offsets[faceIndex];
		int numTables = BigEndian.U16(reader.Read(offset, 12), 4);
		if (numTables == 0 || numTables > FontLimits.MaxTables)
		{
			throw new InvalidDataException("Invalid number of tables.");
		}

		byte[] directory = reader.Read(offset + 12, numTables * 16);
		for (int i = 0; i < numTables; i++)
		{
			if (BigEndian.U32(directory, 16 * i) == Tags.Cmap)
			{
				uint o = BigEndian.U32(directory, (16 * i) + 8);
				uint l = BigEndian.U32(directory, (16 * i) + 12);
				if ((long)o + l > length || l > int.MaxValue)
				{
					throw new InvalidDataException("The cmap table is outside the file.");
				}

				// The array read is the table's own: parsed in place, not copied again.
				return CmapTable.Parse(new FontBytes(reader.Read(o, (int)l)));
			}
		}

		return null;
	}

	/// <summary>Reads the faces of font data in memory (sfnt, collection, WOFF or WOFF2). The array is copied.</summary>
	/// <exception cref="InvalidDataException">The data is not a valid font.</exception>
	/// <exception cref="NotSupportedException">The font flavour is not supported.</exception>
	public static IReadOnlyList<FontFaceInfo> ReadMemory(ReadOnlySpan<byte> data)
	{
		var handle = new FontFileHandle(data.ToArray());
		return FromFontFile(handle, handle.Load());
	}

	/// <summary>
	/// Reads the faces of sfnt or collection data that stays valid and unchanged for the life of the process (a font
	/// embedded in this assembly, see <see cref="FontData.FromPointer"/>). The data is not copied.
	/// </summary>
	/// <exception cref="InvalidDataException">The data is not a valid font.</exception>
	/// <exception cref="NotSupportedException">The font flavour is not supported.</exception>
	public static IReadOnlyList<FontFaceInfo> ReadData(FontData data)
	{
		var handle = new FontFileHandle(data);
		return FromFontFile(handle, handle.Load());
	}

	private static IReadOnlyList<FontFaceInfo> FromFontFile(FontFileHandle handle, FontFile file)
	{
		var result = new List<FontFaceInfo>(file.FaceCount);
		int[] offsets = FontFile.ReadFaceOffsets(file.Data.Span, out _);
		var reader = new RangeReader(file.Data);
		for (int i = 0; i < offsets.Length; i++)
		{
			result.AddRange(Read(handle, i, offsets[i], reader));
		}

		return result;
	}

	private static int[] ReadFaceOffsets(RangeReader reader)
	{
		byte[] header = reader.Read(0, 12);
		if (BigEndian.U32(header, 0) != SfntDirectory.CollectionTag)
		{
			return [0];
		}

		uint count = BigEndian.U32(header, 8);
		if (count == 0 || count > FontLimits.MaxCollectionFaces)
		{
			throw new InvalidDataException("Invalid number of fonts in the collection.");
		}

		byte[] table = reader.Read(12, (int)count * 4);
		var offsets = new int[count];
		for (int i = 0; i < offsets.Length; i++)
		{
			offsets[i] = BigEndian.Offset32(table, 4 * i);
		}

		return offsets;
	}

	private static IReadOnlyList<FontFaceInfo> Read(FontFileHandle handle, int faceIndex, int offset, RangeReader reader)
	{
		byte[] header = reader.Read(offset, 12);
		uint version = BigEndian.U32(header, 0);
		if (version == SfntDirectory.Type1Version)
		{
			throw new NotSupportedException("Type 1 fonts in an sfnt wrapper are not supported.");
		}

		if (version is not SfntDirectory.TrueTypeVersion and not SfntDirectory.CffVersion and not SfntDirectory.AppleTrueVersion)
		{
			throw new InvalidDataException("Not an OpenType font.");
		}

		int numTables = BigEndian.U16(header, 4);
		if (numTables == 0 || numTables > FontLimits.MaxTables)
		{
			throw new InvalidDataException("Invalid number of tables.");
		}

		byte[] directory = reader.Read(offset + 12, numTables * 16);
		var tables = new Dictionary<uint, (long Offset, int Length)>();
		for (int i = 0; i < numTables; i++)
		{
			uint tag = BigEndian.U32(directory, 16 * i);
			uint o = BigEndian.U32(directory, (16 * i) + 8);
			uint l = BigEndian.U32(directory, (16 * i) + 12);
			if ((long)o + l <= reader.Length && l <= int.MaxValue)
			{
				tables.TryAdd(tag, (o, (int)l));
			}
		}

		byte[]? Table(uint tag, int maxLength = int.MaxValue)
			=> tables.TryGetValue(tag, out var r) ? reader.Read(r.Offset, Math.Min(r.Length, maxLength)) : null;

		if (!tables.ContainsKey(Tags.Head) || !tables.ContainsKey(Tags.Maxp) || !tables.ContainsKey(Tags.Hhea))
		{
			throw new InvalidDataException("The font misses a required table.");
		}

		HeadTable head = HeadTable.Parse(Table(Tags.Head, 54));
		Os2Table? os2 = null;
		if (Table(Tags.Os2, 100) is { } os2Data)
		{
			try
			{
				os2 = Os2Table.Parse(os2Data);
			}
			catch (InvalidDataException)
			{
				os2 = null;
			}
		}

		NameTable names = Table(Tags.Name) is { } nameData ? NameTable.Parse(nameData) : NameTable.Parse([0, 0, 0, 0, 0, 6]);
		byte[]? postData = Table(Tags.Post, 32);
		bool fixedPitch = postData is { Length: >= 16 } && BigEndian.U32(postData, 12) != 0;

		// The metrics of the default instance (FontFamily.GetEmHeight, Font.Height...), from the tables the loaded face
		// takes them from: reading them on every family of a font list loaded every face.
		GdiFontMetrics? metrics = null;
		try
		{
			PostTable? post = postData is { Length: >= 32 } ? PostTable.Parse(postData) : null;
			metrics = GdiFontMetrics.Compute(head.UnitsPerEm, HorizontalHeaderTable.Parse(Table(Tags.Hhea, 36)), os2, post);
		}
		catch (InvalidDataException)
		{
			// Computed from the loaded face, which fails the same way.
		}

		bool symbol = false;
		if (Table(Tags.Cmap, 4 + (8 * 64)) is { Length: >= 4 } cmap)
		{
			bool hasSymbol = false, hasUnicode = false;
			int count = Math.Min(BigEndian.U16(cmap, 2), (cmap.Length - 4) / 8);
			for (int i = 0; i < count; i++)
			{
				int platform = BigEndian.U16(cmap, 4 + (8 * i));
				int encoding = BigEndian.U16(cmap, 6 + (8 * i));
				hasSymbol |= platform == 3 && encoding == 0;
				hasUnicode |= platform == 0 || (platform == 3 && encoding is 1 or 10);
			}

			symbol = hasSymbol && !hasUnicode;
		}

		OutlineFormat outlines = tables.ContainsKey(Tags.Glyf) && tables.ContainsKey(Tags.Loca) ? OutlineFormat.TrueType
			: tables.ContainsKey(Tags.Cff2) ? OutlineFormat.Cff2
			: tables.ContainsKey(Tags.Cff) ? OutlineFormat.Cff
			: OutlineFormat.None;

		string family = names.GetName(NameIds.FamilyName) ?? names.GetName(NameIds.TypographicFamilyName) ?? names.GetName(NameIds.FullName) ?? string.Empty;
		int weight = os2 is { WeightClass: > 0 } ? os2.WeightClass : (head.MacStyle & 1) != 0 ? 700 : 400;
		// GDI cuts family names to 31 characters (a LOGFONT face name): Open Sans SemiCondensed SemiCon. The full names
		// stay names of the family.
		IReadOnlyList<string> familyNames = names.GetAllNames(NameIds.FamilyName);
		if (family.Length > MaxGdiFamilyLength || familyNames.Any(n => n.Length > MaxGdiFamilyLength))
		{
			var cut = new List<string>(familyNames.Count + 2);
			foreach (string name in familyNames.Prepend(family))
			{
				string shortName = name.Length > MaxGdiFamilyLength ? name.Substring(0, MaxGdiFamilyLength) : name;
				if (!cut.Contains(shortName))
				{
					cut.Add(shortName);
				}
			}

			cut.AddRange(familyNames.Prepend(family).Where(n => n.Length > MaxGdiFamilyLength && !cut.Contains(n)).Distinct());
			familyNames = cut;
			family = cut[0];
		}

		var face = new FontFaceInfo(handle, faceIndex)
		{
			FamilyName = family,
			FamilyNames = familyNames,
			TypographicFamilyNames = names.GetAllNames(NameIds.TypographicFamilyName),
			WwsFamilyNames = names.GetAllNames(NameIds.WwsFamilyName),
			FullNames = names.GetAllNames(NameIds.FullName),
			SubfamilyName = names.GetName(NameIds.SubfamilyName) ?? string.Empty,
			TypographicSubfamilyName = names.GetName(NameIds.TypographicSubfamilyName) ?? names.GetName(NameIds.SubfamilyName) ?? string.Empty,
			PostScriptName = names.GetName(NameIds.PostScriptName),
			Names = names.NamingOnly(),
			Weight = weight,
			WidthClass = os2?.WidthClass is > 0 and <= 9 ? os2.WidthClass : 5,
			IsBold = os2 is not null ? os2.IsBold || os2.WeightClass >= 600 : (head.MacStyle & 1) != 0,
			IsItalic = os2 is not null ? os2.IsItalic || os2.IsOblique : (head.MacStyle & 2) != 0,
			IsSymbol = symbol,
			OutlineFormat = outlines,
			IsVariable = tables.ContainsKey(Tags.Fvar),
			Panose = os2?.Panose ?? new byte[10],
			IsFixedPitch = fixedPitch || (os2 is not null && os2.Panose[0] == 2 && os2.Panose[3] == 9),
			Metrics = metrics,
		};

		// A TrueType variable font is listed by its named instances, as GDI lists it (see NamedInstances).
		if (outlines is OutlineFormat.TrueType or OutlineFormat.Cff2 && Table(Tags.Fvar) is { } fvarData)
		{
			try
			{
				FvarTable fvar = FvarTable.Parse(fvarData);
				if (fvar.Instances.Count > 0 && fvar.Axes.Count > 0)
				{
					StatTable? stat = null;
					try
					{
						stat = Table(Tags.Stat) is { } statData ? StatTable.Parse(statData) : null;
					}
					catch (InvalidDataException)
					{
						// A malformed STAT: the instances' subfamily names.
					}

					return NamedInstances(face, fvar, names, stat);
				}
			}
			catch (InvalidDataException)
			{
				// A malformed fvar: the default instance only.
			}
		}

		return [face];
	}

	/// <summary>
	/// Returns the named instances of a variable font as faces, named as GDI (DirectWrite's GDI-compatible names) names
	/// them: the typographic family followed by the names of the instance's axis values in the STAT axis ordering (else
	/// the words of its subfamily) other than Regular, Bold, Italic and Oblique ("Light Condensed" is the family
	/// "Bahnschrift Light Condensed", "Bold Italic" the bold italic face of "Cascadia Code"), cut to 31 characters as in
	/// a LOGFONT. Weight and width come from the wght and wdth axes.
	/// </summary>
	// GDI+ parity (Windows Server 2025, InstalledFontCollection): "Segoe UI Variable Display Light" and "Sitka Text
	// Semibold" (optical size first, as the STAT axis ordering says), "Bahnschrift Light SemiCondensed" (weight first),
	// "Segoe UI Variable Display Semib" and "Bahnschrift SemiBold SemiConden" (31 characters); no plain "Segoe UI
	// Variable", whose every instance names an optical size.
	private static IReadOnlyList<FontFaceInfo> NamedInstances(FontFaceInfo face, FvarTable fvar, NameTable names, StatTable? stat)
	{
		var axisTags = new uint[fvar.Axes.Count];
		for (int a = 0; a < axisTags.Length; a++)
		{
			axisTags[a] = fvar.Axes[a].Tag;
		}

		string typographic = names.GetName(NameIds.TypographicFamilyName) ?? face.FamilyName;
		var result = new List<FontFaceInfo>(fvar.Instances.Count);
		var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (NamedInstance instance in fvar.Instances)
		{
			string subfamily = names.GetName(instance.SubfamilyNameId) ?? string.Empty;
			string[] words = subfamily.Split((char[])[' '], StringSplitOptions.RemoveEmptyEntries);
			if (stat?.GetInstanceNames(axisTags, instance.Coordinates) is { Count: > 0 } statNames
				&& statNames.ConvertAll(n => names.GetName(n.NameId)) is var statWords && statWords.TrueForAll(w => !string.IsNullOrEmpty(w)))
			{
				words = string.Join(" ", statWords).Split((char[])[' '], StringSplitOptions.RemoveEmptyEntries);
			}

			bool bold = Array.Exists(words, w => w.Equals("Bold", StringComparison.OrdinalIgnoreCase));
			// An italic font file is italic whatever the names say (Sitka's italic file names it through a STAT axis).
			bool italic = face.IsItalic || Array.Exists(words, w => w.Equals("Italic", StringComparison.OrdinalIgnoreCase) || w.Equals("Oblique", StringComparison.OrdinalIgnoreCase));
			string[] rest = Array.FindAll(words, w => !(w.Equals("Regular", StringComparison.OrdinalIgnoreCase) || w.Equals("Bold", StringComparison.OrdinalIgnoreCase)
				|| w.Equals("Italic", StringComparison.OrdinalIgnoreCase) || w.Equals("Oblique", StringComparison.OrdinalIgnoreCase)));
			string fullFamily = rest.Length == 0 ? typographic : typographic + " " + string.Join(" ", rest);
			string family = fullFamily.Length > MaxGdiFamilyLength ? fullFamily.Substring(0, MaxGdiFamilyLength) : fullFamily;
			if (!seen.Add(family + "|" + bold + "|" + italic))
			{
				continue;
			}

			int weight = bold ? 700 : 400, width = face.WidthClass;
			bool isDefault = true;
			for (int a = 0; a < fvar.Axes.Count; a++)
			{
				VariationAxis axis = fvar.Axes[a];
				float v = a < instance.Coordinates.Length ? instance.Coordinates[a] : axis.Default;
				isDefault &= v == axis.Default;
				switch (axis.Tag)
				{
					case 0x77676874: // wght
						weight = (int)MathF.Round(Math.Min(Math.Max(v, 1F), 1000F));
						break;
					case 0x77647468: // wdth
						width = WidthClass(v);
						break;
					case 0x6974616C: // ital
						italic |= v >= 1F;
						break;
				}
			}

			string style = bold ? italic ? "Bold Italic" : "Bold" : italic ? "Italic" : "Regular";
			result.Add(new FontFaceInfo(face.Handle, face.FaceIndex)
			{
				FamilyName = family,
				FamilyNames = family == fullFamily ? [family] : [family, fullFamily],
				TypographicFamilyNames = face.TypographicFamilyNames.Count > 0 ? face.TypographicFamilyNames : [typographic],
				WwsFamilyNames = face.WwsFamilyNames,
				FullNames = [subfamily.Length == 0 ? typographic : typographic + " " + subfamily],
				SubfamilyName = style,
				TypographicSubfamilyName = subfamily.Length == 0 ? style : subfamily,
				PostScriptName = instance.PostScriptNameId != 0xFFFF ? names.GetName(instance.PostScriptNameId) : null,
				Names = face.Names,
				Weight = weight,
				WidthClass = width,
				IsBold = bold,
				IsItalic = italic,
				IsSymbol = face.IsSymbol,
				OutlineFormat = face.OutlineFormat,
				IsVariable = true,
				Panose = face.Panose,
				IsFixedPitch = face.IsFixedPitch,
				Coordinates = isDefault ? null : instance.Coordinates,

				// MVAR may vary the metrics of an instance: those come from the loaded face.
				Metrics = isDefault ? face.Metrics : null,
			});
		}

		return result.Count > 0 ? result : [face];
	}

	/// <summary>Returns the OS/2 width class (1-9) of a wdth axis value (percent of normal).</summary>
	private static int WidthClass(float wdth)
		=> wdth <= 56F ? 1 : wdth <= 68F ? 2 : wdth <= 81F ? 3 : wdth <= 93F ? 4 : wdth <= 106F ? 5 : wdth <= 118F ? 6 : wdth <= 137F ? 7 : wdth <= 175F ? 8 : 9;

	/// <summary>Reads byte ranges from a file handle or an array, bounds-checked.</summary>
	private sealed class RangeReader
	{
		private readonly SafeFileHandle? handle;
		private readonly FontData? data;

		public RangeReader(SafeFileHandle handle, long length)
		{
			this.handle = handle;
			this.Length = length;
		}

		public RangeReader(FontData data)
		{
			this.data = data;
			this.Length = data.Length;
		}

		public long Length { get; }

		public byte[] Read(long offset, int length)
		{
			if (offset < 0 || length < 0 || offset > this.Length - length)
			{
				throw BigEndian.Truncated();
			}

			var buffer = new byte[length];
			if (this.data is not null)
			{
				this.data.Slice((int)offset, length).CopyTo(buffer);
			}
			else
			{
				int read = 0;
				while (read < length)
				{
					int n = RandomAccess.Read(this.handle!, buffer.AsSpan(read), offset + read);
					if (n <= 0)
					{
						throw BigEndian.Truncated();
					}

					read += n;
				}
			}

			return buffer;
		}
	}
}
