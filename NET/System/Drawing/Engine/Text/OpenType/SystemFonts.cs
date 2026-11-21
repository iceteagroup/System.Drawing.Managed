// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The installed fonts, indexed lazily on first use from <see cref="FontDirectories.GetSystemDirectories"/> and, on
/// Windows, <see cref="WindowsFontSources.GetFontFiles"/>. Files that fail to parse are skipped.
/// </summary>
internal static class SystemFonts
{
	private static Lazy<FontCollectionIndex> index = new(BuildSystem, LazyThreadSafetyMode.ExecutionAndPublication);

	/// <summary>Gets the index of the installed fonts (built on first access).</summary>
	public static FontCollectionIndex Index => index.Value;

	/// <summary>Builds an index of the fonts found below <paramref name="directories"/>.</summary>
	public static FontCollectionIndex Build(IEnumerable<string> directories) => Build(directories, []);

	/// <summary>
	/// Builds an index of the fonts found below <paramref name="directories"/> and of <paramref name="files"/>; a file
	/// whose name a directory already gave is skipped (the same font installed twice: Cascadia Code in the Fonts folder
	/// and in the Windows Terminal package).
	/// </summary>
	public static FontCollectionIndex Build(IEnumerable<string> directories, IEnumerable<string> files)
	{
		var result = new FontCollectionIndex();
		var all = new List<FontFaceInfo>();
		var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		IEnumerable<string> fromDirectories = FontDirectories.EnumerateFontFiles(directories).Select(f =>
		{
			names.Add(Path.GetFileName(f));
			return f;
		});
		foreach (string file in fromDirectories.Concat(files.Where(f => names.Add(Path.GetFileName(f)))))
		{
			try
			{
				all.AddRange(FontInfoReader.ReadFile(file));
			}
			catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or IOException or UnauthorizedAccessException)
			{
				// Not a usable font: GDI skips it too.
			}
		}

		result.Add(all);
		return result;
	}

	/// <summary>Drops the index so that the next access rescans the font directories.</summary>
	public static void Reset()
		=> index = new Lazy<FontCollectionIndex>(BuildSystem, LazyThreadSafetyMode.ExecutionAndPublication);

	private static FontCollectionIndex BuildSystem() => Build(FontDirectories.GetSystemDirectories(), WindowsFontSources.GetFontFiles());
}
