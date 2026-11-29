// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;

namespace System.Drawing.Text;

/// <summary>
/// Registers fonts and family aliases for the whole application: an extension of System.Drawing.Managed (GDI+ has
/// no such API; there, fonts are installed in the operating system).
/// </summary>
/// <remarks>
/// <para>
/// Registered fonts join the installed fonts: <c>new Font(name, ...)</c>, <c>new FontFamily(name)</c>,
/// <see cref="FontFamily.Families"/>, <see cref="InstalledFontCollection"/> and the font fallback of
/// <c>DrawString</c>, <c>MeasureString</c> and <c>GraphicsPath.AddString</c> see them as soon as the method returns,
/// also when fonts were used before. A face whose family name is already installed joins that family. Fonts
/// cannot be unregistered: <see cref="Font"/> and <see cref="FontFamily"/> objects keep using the faces they
/// resolved, so removing a face would change text drawn with live objects.
/// </para>
/// <para>
/// Registered families are also the last fonts of the fallback chain, after the fonts for the script of the text,
/// the generic list and the last-resort fonts: characters that no installed font has are drawn with them (a font for
/// a script is used first when its family name is in <see cref="FontScriptMap"/>).
/// </para>
/// <para>
/// All members are thread-safe; drawing on other threads continues during a registration.
/// </para>
/// <para>
/// The SVG renderer reads the installed families once, at its first text: register fonts before the first SVG
/// text that should use them. net48 (GDI+) has no registry: use <see cref="PrivateFontCollection"/> there, or install
/// the fonts.
/// </para>
/// </remarks>
public static class FontRegistry
{
	private static readonly object Sync = new();

	// Registered font files (full paths) and families (in registration order), aliases: immutable snapshots replaced
	// under Sync, read without locking. The predefined alias makes "Arial" name the Liberation Sans faces embedded in
	// the library (metric compatible with Arial) where the system has no Arial (see InstalledFonts).
	private static readonly HashSet<string> Files = new(StringComparer.Ordinal);
	private static volatile string[] families = [];
	private static volatile Dictionary<string, Alias> aliases = new(StringComparer.OrdinalIgnoreCase)
	{
		["Arial"] = new Alias(InstalledFonts.EmbeddedFamily, FontAliasMode.WhenMissing),
	};

	/// <summary>
	/// Gets the families registered so far (by any of the <c>Add</c> methods), in registration order.
	/// </summary>
	public static FontFamily[] RegisteredFamilies
	{
		get
		{
			FontCollectionIndex index = InstalledFonts.Index;
			string[] names = families;
			var result = new FontFamily[names.Length];
			for (int i = 0; i < names.Length; i++)
			{
				result[i] = new FontFamily(names[i], index);
			}

			return result;
		}
	}

	/// <summary>Gets the names of the registered families (snapshot; read by the font fallback).</summary>
	internal static string[] RegisteredFamilyNames => families;

	/// <summary>
	/// Registers the fonts of a font file: TrueType or OpenType (<c>.ttf</c>, <c>.otf</c>), collections
	/// (<c>.ttc</c>, <c>.otc</c>), WOFF or WOFF2.
	/// </summary>
	/// <param name="path">The path of the font file. The file is read again when a face is first drawn: keep it.</param>
	/// <returns>The families of the faces in the file (a file registered before returns its families again).</returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	/// <exception cref="FileNotFoundException">The file does not exist.</exception>
	/// <exception cref="ArgumentException">The file is not a supported font.</exception>
	public static FontFamily[] AddFontFile(string path)
	{
		Arguments.ThrowIfNull(path);
		string full = Path.GetFullPath(path);
		if (!File.Exists(full))
		{
			throw new FileNotFoundException("The font file was not found.", path);
		}

		IReadOnlyList<FontFaceInfo> faces;
		try
		{
			faces = FontInfoReader.ReadFile(full, map: false);
		}
		catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or (IOException and not FileNotFoundException))
		{
			throw new ArgumentException("The file is not a supported font: " + path, nameof(path), ex);
		}

		return Register(faces, full);
	}

	/// <summary>
	/// Registers the fonts of font data in memory (TrueType, OpenType, a collection, WOFF or WOFF2). The data is copied.
	/// </summary>
	/// <param name="data">The font data.</param>
	/// <returns>The families of the faces in the data.</returns>
	/// <exception cref="ArgumentException">The data is empty or not a supported font.</exception>
	public static FontFamily[] AddMemoryFont(ReadOnlySpan<byte> data)
	{
		if (data.IsEmpty)
		{
			throw new ArgumentException("The font data is empty.", nameof(data));
		}

		IReadOnlyList<FontFaceInfo> faces;
		try
		{
			faces = FontInfoReader.ReadMemory(data);
		}
		catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
		{
			throw new ArgumentException("The data is not a supported font.", nameof(data), ex);
		}

		return Register(faces, null);
	}

	/// <summary>
	/// Registers the font files of a directory and its subdirectories (files with a font extension: <c>.ttf</c>,
	/// <c>.otf</c>, <c>.ttc</c>, <c>.otc</c>, <c>.woff</c>, <c>.woff2</c>). Files that are not valid fonts are skipped.
	/// </summary>
	/// <param name="path">The directory.</param>
	/// <returns>The families of the registered faces.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
	/// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
	public static FontFamily[] AddFontDirectory(string path)
	{
		Arguments.ThrowIfNull(path);
		string full = Path.GetFullPath(path);
		if (!Directory.Exists(full))
		{
			throw new DirectoryNotFoundException("The font directory was not found: " + path);
		}

		var result = new List<FontFamily>();
		foreach (string file in FontDirectories.EnumerateFontFiles([full]))
		{
			IReadOnlyList<FontFaceInfo> faces;
			try
			{
				faces = FontInfoReader.ReadFile(Path.GetFullPath(file), map: false);
			}
			catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or IOException or UnauthorizedAccessException)
			{
				// Not a usable font: skipped, like the installed fonts.
				continue;
			}

			foreach (FontFamily family in Register(faces, Path.GetFullPath(file)))
			{
				if (!result.Contains(family))
				{
					result.Add(family);
				}
			}
		}

		return result.ToArray();
	}

	/// <summary>
	/// Makes the installed (or registered) family <paramref name="substituteFamilyName"/> stand in for
	/// <paramref name="familyName"/> in font lookups by name (<c>new Font(name, ...)</c>, <c>new FontFamily(name)</c>
	/// and the names of the font fallback lists), for example <c>AddAlias("Segoe UI", "Selawik")</c>.
	/// </summary>
	/// <param name="familyName">The family name to substitute (case-insensitive).</param>
	/// <param name="substituteFamilyName">The family used instead.</param>
	/// <param name="mode">
	/// <see cref="FontAliasMode.WhenMissing"/> (default): only when <paramref name="familyName"/> is not installed or
	/// registered (fontconfig's "prefer" semantics for a missing family). <see cref="FontAliasMode.Always"/>: also when
	/// it is.
	/// </param>
	/// <remarks>
	/// One alias is predefined: <c>AddAlias("Arial", "Liberation Sans")</c>, for the Liberation Sans faces embedded in the
	/// library, which stand in for Arial where the system has no Arial. Adding an alias for "Arial" replaces it, and
	/// <see cref="RemoveAlias"/> removes it (<c>new Font("Arial", ...)</c> still falls back to Liberation Sans; only
	/// <c>new FontFamily("Arial")</c> then throws where Arial is missing, as in GDI+).
	/// The family created through an alias is the substitute (<see cref="FontFamily.Name"/> is
	/// <paramref name="substituteFamilyName"/>), as with GDI font substitutes. An alias whose substitute is not installed
	/// is ignored until it is. Aliases are not chained (the substitute's own alias does not apply), and they do not apply
	/// to <see cref="PrivateFontCollection"/> lookups. Adding an alias for the same name replaces it; aliases apply from
	/// the next lookup (existing <see cref="Font"/> objects keep their family).
	/// </remarks>
	/// <exception cref="ArgumentNullException">A name is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A name is empty, or <paramref name="mode"/> is not defined.</exception>
	public static void AddAlias(string familyName, string substituteFamilyName, FontAliasMode mode = FontAliasMode.WhenMissing)
	{
		Arguments.ThrowIfNull(familyName);
		Arguments.ThrowIfNull(substituteFamilyName);
		string name = familyName.Trim();
		string substitute = substituteFamilyName.Trim();
		if (name.Length == 0 || substitute.Length == 0)
		{
			throw new ArgumentException("The family names must not be empty.");
		}

		if (mode is not (FontAliasMode.WhenMissing or FontAliasMode.Always))
		{
			throw new ArgumentException("The alias mode is not valid.", nameof(mode));
		}

		lock (Sync)
		{
			aliases = new Dictionary<string, Alias>(aliases, StringComparer.OrdinalIgnoreCase) { [name] = new Alias(substitute, mode) };
		}

		FontFallbackSource.Invalidate();
	}

	/// <summary>
	/// Removes the alias of <paramref name="familyName"/>.
	/// </summary>
	/// <param name="familyName">The family name given to <see cref="AddAlias"/>.</param>
	/// <returns><see langword="true"/> when an alias was removed.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="familyName"/> is <see langword="null"/>.</exception>
	public static bool RemoveAlias(string familyName)
	{
		Arguments.ThrowIfNull(familyName);
		bool removed;
		lock (Sync)
		{
			var copy = new Dictionary<string, Alias>(aliases, StringComparer.OrdinalIgnoreCase);
			removed = copy.Remove(familyName.Trim());
			aliases = copy;
		}

		FontFallbackSource.Invalidate();
		return removed;
	}

	/// <summary>
	/// Resolves a family name in the installed fonts with the aliases applied: returns the family's canonical name, or
	/// <see langword="null"/> when neither the family nor its alias is installed.
	/// </summary>
	/// <param name="name">The requested family name.</param>
	/// <returns>The canonical family name, or <see langword="null"/>.</returns>
	internal static string? ResolveInstalled(string name)
	{
		FontCollectionIndex index = InstalledFonts.Index;
		Dictionary<string, Alias> map = aliases;
		if (map.Count == 0 || !map.TryGetValue(name.Trim(), out Alias alias))
		{
			return FontFamily.Resolve(index, name);
		}

		if (alias.Mode == FontAliasMode.Always)
		{
			return FontFamily.Resolve(index, alias.Substitute) ?? FontFamily.Resolve(index, name);
		}

		return FontFamily.Resolve(index, name) ?? FontFamily.Resolve(index, alias.Substitute);
	}

	/// <summary>
	/// Returns the family name to look up in the installed fonts for a name of a fallback list: the alias's substitute
	/// when the alias applies and the substitute is installed, else the name itself.
	/// </summary>
	/// <param name="name">The name.</param>
	/// <returns>The name to look up.</returns>
	internal static string ApplyAlias(string name)
		=> aliases.Count == 0 ? name : ResolveInstalled(name) ?? name;

	private static FontFamily[] Register(IReadOnlyList<FontFaceInfo> faces, string? file)
	{
		FontCollectionIndex index = InstalledFonts.Index;
		var names = new List<string>();
		foreach (FontFaceInfo face in faces)
		{
			if (face.OutlineFormat != OutlineFormat.None && face.FamilyName.Length > 0 && !names.Contains(face.FamilyName, StringComparer.OrdinalIgnoreCase))
			{
				names.Add(face.FamilyName);
			}
		}

		bool changed = false;
		lock (Sync)
		{
			// A file registered before is not indexed twice.
			if (file is null || Files.Add(file))
			{
				changed = true;
				index.Add(faces);
				var all = new List<string>(families);
				foreach (string name in names)
				{
					if (!all.Contains(name, StringComparer.OrdinalIgnoreCase))
					{
						all.Add(name);
					}
				}

				families = all.ToArray();
			}
		}

		if (changed)
		{
			FontFallbackSource.Invalidate();
		}

		var result = new FontFamily[names.Count];
		for (int i = 0; i < result.Length; i++)
		{
			result[i] = new FontFamily(names[i], index);
		}

		return result;
	}

	/// <summary>An alias: the substitute family and when it applies.</summary>
	private readonly record struct Alias(string Substitute, FontAliasMode Mode);
}
