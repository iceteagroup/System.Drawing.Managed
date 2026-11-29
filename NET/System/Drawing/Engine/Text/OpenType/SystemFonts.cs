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
	/// <summary>The AppContext switch that reads the font files on one thread when the index is built.</summary>
	public const string DisableParallelScanSwitch = "System.Drawing.Managed.DisableParallelFontScan";

	// Font files are read from disk: more threads mostly queue on the device.
	private const int MaxScanThreads = 4;

	// Fewer files are read on the calling thread.
	private const int MinParallelFiles = 32;

	private static readonly object Sync = new();

	private static int filesRead;

	// The factory a host set (SetIndexFactory), or null for BuildInstalled.
	private static Func<FontCollectionIndex>? factory;

	// Hosts that predate SetIndexFactory replace this field by reflection: keep its name and type.
	private static Lazy<FontCollectionIndex> index = new(BuildInstalled, LazyThreadSafetyMode.ExecutionAndPublication);

	/// <summary>Gets the number of font files read to index them (not taken from the cache), for tests.</summary>
	internal static int FilesRead => Volatile.Read(ref filesRead);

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
		=> Build(directories, files, parallel: !AppContext.TryGetSwitch(DisableParallelScanSwitch, out bool disabled) || !disabled);

	/// <summary>
	/// Builds an index of the fonts found below <paramref name="directories"/> and of <paramref name="files"/>, reading
	/// the files on a few threads when <paramref name="parallel"/> is set. The index is the same either way: the faces
	/// are added in the order of the files.
	/// </summary>
	internal static FontCollectionIndex Build(IEnumerable<string> directories, IEnumerable<string> files, bool parallel)
		=> Build(directories, files, parallel, cachePath: null);

	/// <summary>
	/// Builds an index of the fonts found below <paramref name="directories"/> and of <paramref name="files"/>, taking
	/// the records of the files that did not change from the cache file <paramref name="cachePath"/>
	/// (<see cref="FontIndexCache"/>) and writing it again when files were added, changed or removed.
	/// </summary>
	internal static FontCollectionIndex Build(IEnumerable<string> directories, IEnumerable<string> files, bool parallel, string? cachePath)
	{
		var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		IEnumerable<string> fromDirectories = FontDirectories.EnumerateFontFiles(directories).Select(f =>
		{
			names.Add(Path.GetFileName(f));
			return f;
		});
		List<string> list = fromDirectories.Concat(files.Where(f => names.Add(Path.GetFileName(f)))).ToList();

		// Reading the files is most of the time of the first text of a process (from a cold disk: seconds); the files
		// are independent.
		var read = new IReadOnlyList<FontFaceInfo>?[list.Count];
		var stamps = new (long Length, long Time)?[list.Count];
		FontIndexCache? cache = cachePath is null ? null : FontIndexCache.Load(cachePath);
		int hits = 0;
		var misses = new List<int>(cache is null ? list.Count : 0);
		for (int i = 0; i < list.Count; i++)
		{
			stamps[i] = cachePath is null ? null : FontIndexCache.Stamp(list[i]);
			if (cache is not null && stamps[i] is { } stamp && cache.TryGet(list[i], stamp, out IReadOnlyList<FontFaceInfo>? cached))
			{
				read[i] = cached;
				hits++;
			}
			else
			{
				misses.Add(i);
			}
		}

		// Threads only for many files (no cache yet, a font package installed): each pool thread reserves its stack,
		// which hosts that watch the private memory of their processes count.
		int threads = Math.Min(MaxScanThreads, Environment.ProcessorCount);
		if (parallel && threads > 1 && misses.Count >= MinParallelFiles)
		{
			Parallel.For(0, misses.Count, new ParallelOptions { MaxDegreeOfParallelism = threads }, m => read[misses[m]] = TryRead(list[misses[m]]));
		}
		else
		{
			foreach (int i in misses)
			{
				read[i] = TryRead(list[i]);
			}
		}

		// Written again when a file was added, changed or removed (files whose stamp cannot be read are left out).
		if (cachePath is not null && (cache is null || hits != list.Count || cache.Count != list.Count))
		{
			FontIndexCache.Save(cachePath, Enumerable.Range(0, list.Count)
				.Where(i => stamps[i] is not null)
				.Select(i => (list[i], stamps[i]!.Value.Length, stamps[i]!.Value.Time, read[i])));
		}

		var all = new List<FontFaceInfo>();
		foreach (IReadOnlyList<FontFaceInfo>? faces in read)
		{
			if (faces is not null)
			{
				all.AddRange(faces);
			}
		}

		var result = new FontCollectionIndex();
		result.Add(all);
		return result;
	}

	private static IReadOnlyList<FontFaceInfo>? TryRead(string file)
	{
		Interlocked.Increment(ref filesRead);
		try
		{
			return FontInfoReader.ReadFile(file);
		}
		catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or IOException or UnauthorizedAccessException)
		{
			// Not a usable font: GDI skips it too.
			return null;
		}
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
	public static FontCollectionIndex BuildInstalled()
	{
		IReadOnlyList<string> directories = FontDirectories.GetSystemDirectories();
		return Build(directories, WindowsFontSources.GetFontFiles(), parallel: !AppContext.TryGetSwitch(DisableParallelScanSwitch, out bool disabled) || !disabled, FontIndexCache.GetPath(directories));
	}

	private static Lazy<FontCollectionIndex> NewIndex()
		=> new(factory ?? BuildInstalled, LazyThreadSafetyMode.ExecutionAndPublication);
}
