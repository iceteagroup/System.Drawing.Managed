// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The installed fonts, indexed lazily on first use from <see cref="FontDirectories.GetSystemDirectories"/> and, on
/// Windows, <see cref="WindowsFontSources.GetFontFiles"/>. Files that fail to parse are skipped.
/// </summary>
/// <remarks>
/// A host can supply the index instead (<see cref="SetIndexFactory"/>), for example from a persistent cache, and the
/// directories (<see cref="FontDirectories.SetSystemDirectories"/>).
/// </remarks>
internal static class SystemFonts
{
	private static readonly object Sync = new();

	// The factory a host set (SetIndexFactory), or null for BuildInstalled.
	private static Func<FontCollectionIndex>? factory;

	// Hosts that predate SetIndexFactory replace this field by reflection: keep its name and type.
	private static Lazy<FontCollectionIndex> index = new(BuildInstalled, LazyThreadSafetyMode.ExecutionAndPublication);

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

	/// <summary>
	/// Drops the index so that the next access builds it again (rescans the font directories, or calls the factory of
	/// <see cref="SetIndexFactory"/>).
	/// </summary>
	public static void Reset()
	{
		lock (Sync)
		{
			index = NewIndex();
		}
	}

	/// <summary>
	/// Sets the function that builds the index of the installed fonts, for a host that has it already (a persistent
	/// cache, its own font discovery); <see langword="null"/> restores <see cref="BuildInstalled"/>.
	/// </summary>
	/// <param name="indexFactory">The function, called once, on the first use of the installed fonts.</param>
	/// <exception cref="InvalidOperationException">The index is built already: call <see cref="Reset"/> first.</exception>
	public static void SetIndexFactory(Func<FontCollectionIndex>? indexFactory)
	{
		lock (Sync)
		{
			if (index.IsValueCreated)
			{
				throw new InvalidOperationException("The index of the installed fonts is built already: set its factory before the first use of the installed fonts, or call Reset first.");
			}

			factory = indexFactory;
			index = NewIndex();
		}
	}

	/// <summary>
	/// Builds the index of the installed fonts as SDM does without a factory: the files below
	/// <see cref="FontDirectories.GetSystemDirectories"/> and, on Windows, those of <see cref="WindowsFontSources.GetFontFiles"/>.
	/// </summary>
	/// <returns>The index.</returns>
	public static FontCollectionIndex BuildInstalled() => Build(FontDirectories.GetSystemDirectories(), WindowsFontSources.GetFontFiles());

	private static Lazy<FontCollectionIndex> NewIndex()
		=> new(factory ?? BuildInstalled, LazyThreadSafetyMode.ExecutionAndPublication);
}
