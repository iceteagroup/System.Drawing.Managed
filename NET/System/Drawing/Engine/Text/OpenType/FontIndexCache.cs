// Copyright (c) Ice Tea Group LLC.

using System.Runtime.InteropServices;
using System.Text;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The index records of the installed font files, kept on disk between processes: a process reads the font files that
/// are new or changed since the cache was written (by size and modification time) and takes the others from the cache.
/// </summary>
/// <remarks>
/// <para>
/// Every process built the index by reading the naming tables of every installed font file (384 files: 1.3 MB of
/// reads, tens of milliseconds warm, more from a cold disk), like a per-process fc-cache. The cache is a file per set
/// of font directories (a host that sets its own gets a cache of its own), in the user's cache directory:
/// <c>$XDG_CACHE_HOME/systemdrawing-nt</c> (Linux), <c>~/Library/Caches/SystemDrawing-NT</c> (macOS),
/// <c>%LOCALAPPDATA%\SystemDrawing-NT</c> (Windows).
/// </para>
/// <para>
/// A cache that cannot be read (missing, truncated, another format version or build of SDM) is ignored and written again; one that
/// cannot be written (a read-only home) is not used. It is written to a temporary file and renamed, so that processes
/// starting together never read a partial file. The AppContext switch <see cref="DisableSwitch"/> turns it off.
/// </para>
/// </remarks>
internal sealed class FontIndexCache
{
	/// <summary>The AppContext switch that turns the cache off.</summary>
	public const string DisableSwitch = "System.Drawing.Managed.DisableFontIndexCache";

	// The format version: change it with any change to the records or to what FontInfoReader reads.
	internal const int FormatVersion = 1;

	private const uint Magic = 0x58444946; // "FIDX"

	// Sanity limits for a damaged file.
	private const int MaxCount = 1 << 20;

	// The cache of a set of directories not used for this long is deleted.
	private const int StaleDays = 30;

	// The build of SDM that wrote the cache: another build may read the fonts otherwise (a fix in FontInfoReader), so it
	// reads them again (once) rather than trust FormatVersion to be changed with every such fix.
	private static readonly Guid Build = typeof(FontIndexCache).Assembly.ManifestModule.ModuleVersionId;

	private readonly Dictionary<string, Entry> entries;

	private FontIndexCache(Dictionary<string, Entry> entries) => this.entries = entries;

	/// <summary>Gets the number of files in the cache.</summary>
	public int Count => this.entries.Count;

	/// <summary>
	/// Returns the cache file of the index of <paramref name="directories"/>, or null when the cache is off or the OS
	/// has no user cache directory.
	/// </summary>
	/// <param name="directories">The font directories of the index.</param>
	/// <returns>The path, or null.</returns>
	public static string? GetPath(IReadOnlyList<string> directories)
	{
		if (AppContext.TryGetSwitch(DisableSwitch, out bool disabled) && disabled)
		{
			return null;
		}

		string? root = GetFolder();
		if (root is null)
		{
			return null;
		}

		// FNV-1a of the directories: a cache per set of directories.
		uint hash = 2166136261;
		foreach (char c in string.Join("\n", directories))
		{
			hash = (hash ^ c) * 16777619;
		}

		return Path.Combine(root, $"fonts-v{FormatVersion}-{hash:x8}.bin");
	}

	/// <summary>Returns SDM's folder in the user's cache directory, or null when the OS has none.</summary>
	/// <returns>The path, or null. It may not exist yet.</returns>
	internal static string? GetFolder()
	{
		string? root;
		try
		{
			string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
			if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
			{
				string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
				root = local.Length > 0 ? Path.Combine(local, "SystemDrawing-NT") : null;
			}
			else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
			{
				root = home.Length > 0 ? Path.Combine(home, "Library", "Caches", "SystemDrawing-NT") : null;
			}
			else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && !OperatingSystem.IsAndroid())
			{
				string? xdg = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
				root = xdg is { Length: > 0 } ? Path.Combine(xdg, "systemdrawing-nt")
					: home.Length > 0 ? Path.Combine(home, ".cache", "systemdrawing-nt")
					: null;
			}
			else
			{
				// Mobile: the fonts of the OS image, read once per app start anyway.
				root = null;
			}
		}
		catch (Exception ex) when (ex is PlatformNotSupportedException or ArgumentException)
		{
			root = null;
		}

		return root;
	}

	/// <summary>Reads a cache file, or returns null when it is missing or cannot be read.</summary>
	/// <param name="path">The file.</param>
	/// <returns>The cache, or null.</returns>
	public static FontIndexCache? Load(string path)
	{
		try
		{
			if (!File.Exists(path))
			{
				return null;
			}

			using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan);
			using var reader = new BinaryReader(stream, Encoding.UTF8);
			if (reader.ReadUInt32() != Magic || reader.ReadInt32() != FormatVersion || new Guid(reader.ReadBytes(16)) != Build)
			{
				return null;
			}

			int files = ReadCount(reader);
			var entries = new Dictionary<string, Entry>(files, StringComparer.Ordinal);
			for (int i = 0; i < files; i++)
			{
				string file = reader.ReadString();
				long length = reader.ReadInt64();
				long time = reader.ReadInt64();
				bool font = reader.ReadBoolean();
				FontFaceInfo[]? faces = null;
				if (font)
				{
					var handle = new FontFileHandle(file);
					var names = new NameTable[ReadCount(reader)];
					for (int n = 0; n < names.Length; n++)
					{
						names[n] = ReadNames(reader);
					}

					faces = new FontFaceInfo[ReadCount(reader)];
					for (int f = 0; f < faces.Length; f++)
					{
						faces[f] = ReadFace(reader, handle, names);
					}
				}

				entries[file] = new Entry(length, time, faces);
			}

			return entries.Count == files ? new FontIndexCache(entries) : null;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or IndexOutOfRangeException or NotSupportedException)
		{
			return null;
		}
	}

	/// <summary>
	/// Writes the records of <paramref name="files"/> (null: not a usable font) to a cache file, replacing it at once;
	/// returns false when it cannot be written.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <param name="files">The files, their size and modification time, and their faces.</param>
	/// <returns>Whether the cache was written.</returns>
	public static bool Save(string path, IEnumerable<(string Path, long Length, long Time, IReadOnlyList<FontFaceInfo>? Faces)> files)
	{
		string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			var list = files.ToList();
			using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16))
			using (var writer = new BinaryWriter(stream, Encoding.UTF8))
			{
				writer.Write(Magic);
				writer.Write(FormatVersion);
				writer.Write(Build.ToByteArray());
				writer.Write(list.Count);
				foreach ((string file, long length, long time, IReadOnlyList<FontFaceInfo>? faces) in list)
				{
					writer.Write(file);
					writer.Write(length);
					writer.Write(time);
					writer.Write(faces is not null);
					if (faces is null)
					{
						continue;
					}

					// The faces of a variable font share the name table of the file.
					var names = new List<NameTable>();
					foreach (FontFaceInfo face in faces)
					{
						if (face.Names is { } n && !names.Contains(n))
						{
							names.Add(n);
						}
					}

					writer.Write(names.Count);
					foreach (NameTable n in names)
					{
						WriteNames(writer, n);
					}

					writer.Write(faces.Count);
					foreach (FontFaceInfo face in faces)
					{
						WriteFace(writer, face, face.Names is { } n ? names.IndexOf(n) : -1);
					}
				}
			}

			Prune(path);
#if NET
			File.Move(temp, path, overwrite: true);
#else
			if (File.Exists(path))
			{
				File.Replace(temp, path, null);
			}
			else
			{
				File.Move(temp, path);
			}
#endif
			return true;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
		{
			try
			{
				File.Delete(temp);
			}
			catch (Exception ex2) when (ex2 is IOException or UnauthorizedAccessException)
			{
			}

			return false;
		}
	}

	/// <summary>
	/// Deletes the other cache files of the directory that are stale: another format version, not written for
	/// <see cref="StaleDays"/> days (the cache of directories a host no longer uses), temporary files left by a process
	/// that ended while writing.
	/// </summary>
	private static void Prune(string path)
	{
		try
		{
			DateTime now = DateTime.UtcNow;
			string current = Path.GetFileName(path);
			foreach (string file in Directory.EnumerateFiles(Path.GetDirectoryName(path)!, "fonts-v*"))
			{
				string name = Path.GetFileName(file);
				if (name == current)
				{
					continue;
				}

				TimeSpan age = now - File.GetLastWriteTimeUtc(file);
				bool stale = name.EndsWith(".tmp", StringComparison.Ordinal) ? age.TotalDays > 1
					: !name.StartsWith($"fonts-v{FormatVersion}-", StringComparison.Ordinal) || age.TotalDays > StaleDays;
				if (stale)
				{
					File.Delete(file);
				}
			}
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// Another process pruning or writing: the next save prunes.
		}
	}

	/// <summary>Returns the size and modification time of a file, or null when it cannot be read.</summary>
	/// <param name="path">The file.</param>
	/// <returns>The stamp, or null.</returns>
	public static (long Length, long Time)? Stamp(string path)
	{
		try
		{
			var info = new FileInfo(path);
			return info.Exists ? (info.Length, info.LastWriteTimeUtc.Ticks) : null;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
		{
			return null;
		}
	}

	/// <summary>
	/// Returns whether the cache has a file with the same size and modification time, and its faces (null: not a
	/// usable font); false when the file must be read.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <param name="stamp">Its size and modification time.</param>
	/// <param name="faces">The faces, or null for a file that is not a usable font.</param>
	/// <returns>Whether the cache has the file.</returns>
	public bool TryGet(string path, (long Length, long Time) stamp, out IReadOnlyList<FontFaceInfo>? faces)
	{
		if (this.entries.TryGetValue(path, out Entry entry) && entry.Length == stamp.Length && entry.Time == stamp.Time)
		{
			faces = entry.Faces;
			return true;
		}

		faces = null;
		return false;
	}

	private static int ReadCount(BinaryReader reader)
	{
		int count = reader.ReadInt32();
		return count is >= 0 and <= MaxCount ? count : throw new InvalidDataException("Damaged font index cache.");
	}

	private static void WriteNames(BinaryWriter writer, NameTable names)
	{
		writer.Write(names.LanguageTags.Count);
		foreach (string tag in names.LanguageTags)
		{
			writer.Write(tag);
		}

		writer.Write(names.Records.Count);
		foreach (NameRecord r in names.Records)
		{
			writer.Write((ushort)r.PlatformId);
			writer.Write((ushort)r.EncodingId);
			writer.Write((ushort)r.LanguageId);
			writer.Write((ushort)r.NameId);
			writer.Write(r.Value);
		}
	}

	private static NameTable ReadNames(BinaryReader reader)
	{
		var tags = new string[ReadCount(reader)];
		for (int i = 0; i < tags.Length; i++)
		{
			tags[i] = reader.ReadString();
		}

		var records = new NameRecord[ReadCount(reader)];
		for (int i = 0; i < records.Length; i++)
		{
			records[i] = new NameRecord(reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadUInt16(), reader.ReadString());
		}

		return NameTable.Create(records, tags);
	}

	private static void WriteFace(BinaryWriter writer, FontFaceInfo face, int names)
	{
		writer.Write(face.FaceIndex);
		writer.Write(face.FamilyName);
		WriteList(writer, face.FamilyNames);
		WriteList(writer, face.TypographicFamilyNames);
		WriteList(writer, face.WwsFamilyNames);
		WriteList(writer, face.FullNames);
		writer.Write(face.SubfamilyName);
		writer.Write(face.TypographicSubfamilyName);
		writer.Write(face.PostScriptName is not null);
		writer.Write(face.PostScriptName ?? string.Empty);
		writer.Write(names);
		writer.Write(face.Weight);
		writer.Write(face.WidthClass);
		writer.Write((byte)((face.IsBold ? 1 : 0) | (face.IsItalic ? 2 : 0) | (face.IsSymbol ? 4 : 0) | (face.IsVariable ? 8 : 0) | (face.IsFixedPitch ? 16 : 0)));
		writer.Write((int)face.OutlineFormat);
		writer.Write(face.Panose.Length);
		writer.Write(face.Panose);
		writer.Write(face.Coordinates?.Length ?? -1);
		foreach (float c in face.Coordinates ?? [])
		{
			writer.Write(c);
		}

		writer.Write(face.Metrics is not null);
		if (face.Metrics is { } m)
		{
			foreach (int v in (int[])[m.EmHeight, m.CellAscent, m.CellDescent, m.ExternalLeading, m.LineSpacing, m.UnderlinePosition, m.UnderlineThickness, m.StrikeoutPosition, m.StrikeoutThickness, m.XHeight, m.CapHeight, m.AverageCharWidth, m.MaxAdvanceWidth])
			{
				writer.Write(v);
			}

			writer.Write(m.ItalicAngle);
		}
	}

	private static FontFaceInfo ReadFace(BinaryReader reader, FontFileHandle handle, NameTable[] names)
	{
		int faceIndex = reader.ReadInt32();
		string family = reader.ReadString();
		string[] familyNames = ReadList(reader), typographic = ReadList(reader), wws = ReadList(reader), full = ReadList(reader);
		string subfamily = reader.ReadString(), typographicSubfamily = reader.ReadString();
		bool hasPostScript = reader.ReadBoolean();
		string postScript = reader.ReadString();
		int nameIndex = reader.ReadInt32();
		int weight = reader.ReadInt32(), width = reader.ReadInt32();
		byte flags = reader.ReadByte();
		int outlines = reader.ReadInt32();
		byte[] panose = reader.ReadBytes(ReadCount(reader));
		int coordinateCount = reader.ReadInt32();
		float[]? coordinates = null;
		if (coordinateCount >= 0)
		{
			coordinates = new float[Math.Min(coordinateCount, MaxCount)];
			for (int i = 0; i < coordinates.Length; i++)
			{
				coordinates[i] = reader.ReadSingle();
			}
		}

		GdiFontMetrics? metrics = null;
		if (reader.ReadBoolean())
		{
			int[] v = new int[13];
			for (int i = 0; i < v.Length; i++)
			{
				v[i] = reader.ReadInt32();
			}

			metrics = new GdiFontMetrics
			{
				EmHeight = v[0], CellAscent = v[1], CellDescent = v[2], ExternalLeading = v[3], LineSpacing = v[4],
				UnderlinePosition = v[5], UnderlineThickness = v[6], StrikeoutPosition = v[7], StrikeoutThickness = v[8],
				XHeight = v[9], CapHeight = v[10], AverageCharWidth = v[11], MaxAdvanceWidth = v[12],
				ItalicAngle = reader.ReadSingle(),
			};
		}

		return new FontFaceInfo(handle, faceIndex)
		{
			FamilyName = family,
			FamilyNames = familyNames,
			TypographicFamilyNames = typographic,
			WwsFamilyNames = wws,
			FullNames = full,
			SubfamilyName = subfamily,
			TypographicSubfamilyName = typographicSubfamily,
			PostScriptName = hasPostScript ? postScript : null,
			Names = nameIndex < 0 ? null : names[nameIndex],
			Weight = weight,
			WidthClass = width,
			IsBold = (flags & 1) != 0,
			IsItalic = (flags & 2) != 0,
			IsSymbol = (flags & 4) != 0,
			IsVariable = (flags & 8) != 0,
			IsFixedPitch = (flags & 16) != 0,
			OutlineFormat = (OutlineFormat)outlines,
			Panose = panose,
			Coordinates = coordinates,
			Metrics = metrics,
		};
	}

	private static void WriteList(BinaryWriter writer, IReadOnlyList<string> list)
	{
		writer.Write(list.Count);
		foreach (string s in list)
		{
			writer.Write(s);
		}
	}

	private static string[] ReadList(BinaryReader reader)
	{
		var list = new string[ReadCount(reader)];
		for (int i = 0; i < list.Length; i++)
		{
			list[i] = reader.ReadString();
		}

		return list;
	}

	private readonly record struct Entry(long Length, long Time, FontFaceInfo[]? Faces);
}
