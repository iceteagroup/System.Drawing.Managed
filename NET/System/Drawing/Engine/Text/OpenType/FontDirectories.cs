// Copyright (c) Ice Tea Group LLC.

using System.Runtime.InteropServices;
using System.Xml;
using System.Xml.Linq;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// Finds the directories and files of the installed fonts: fontconfig configuration plus the usual directories on
/// Linux, <c>%WINDIR%\Fonts</c> and the per-user font folder on Windows, the system, local and user font folders
/// on macOS and Mac Catalyst, <c>/System/Library/Fonts</c> (with its subfolders such as <c>Core</c> and
/// <c>Cache</c>) on iOS and tvOS, and <c>/system/fonts</c> and <c>/product/fonts</c> on Android.
/// </summary>
internal static class FontDirectories
{
	private static readonly string[] FontExtensions = [".ttf", ".otf", ".ttc", ".otc", ".woff", ".woff2"];

	// The directories a host set (SetSystemDirectories), or null for those of the OS.
	private static string[]? hostDirectories;

	/// <summary>
	/// Returns the font directories of the current OS (existing or not), without duplicates, or those a host set with
	/// <see cref="SetSystemDirectories"/>.
	/// </summary>
	public static IReadOnlyList<string> GetSystemDirectories()
		=> Volatile.Read(ref hostDirectories) is { } directories ? directories : GetOSDirectories();

	/// <summary>
	/// Sets the directories <see cref="GetSystemDirectories"/> returns, for a host that knows better font folders than
	/// the defaults (an app sandbox, a simulator); <see langword="null"/> restores those of the OS.
	/// </summary>
	/// <param name="directories">The directories, searched recursively, or <see langword="null"/>.</param>
	/// <remarks>
	/// The installed-font index reads the directories when it is built: set them before the first use of the installed
	/// fonts, or call <see cref="SystemFonts.Reset"/> afterwards. On Windows the fonts of app packages
	/// (<see cref="WindowsFontSources"/>) are indexed as well.
	/// </remarks>
	public static void SetSystemDirectories(IReadOnlyList<string>? directories)
		=> Volatile.Write(ref hostDirectories, directories?.ToArray());

	/// <summary>Returns the font directories of the current OS (existing or not), without duplicates.</summary>
	public static IReadOnlyList<string> GetOSDirectories()
	{
		var result = new List<string>();
		string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
		{
			string windir = Environment.GetEnvironmentVariable("WINDIR") ?? Environment.GetFolderPath(Environment.SpecialFolder.Windows);
			Add(result, Path.Combine(windir, "Fonts"));
			string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
			if (local.Length > 0)
			{
				Add(result, Path.Combine(local, "Microsoft", "Windows", "Fonts"));
			}
		}
		else if (OperatingSystem.IsAndroid())
		{
			// The platform fonts and the fonts of the product partition (Android 10 and later).
			Add(result, "/system/fonts");
			Add(result, "/product/fonts");
		}
		else if ((OperatingSystem.IsIOS() || OperatingSystem.IsTvOS()) && !OperatingSystem.IsMacCatalyst())
		{
			// The system fonts, in subfolders (Core, Cache, ...): the enumeration recurses into them. In the simulator
			// the process runs on the Mac, so /System/Library/Fonts is the Mac's: the simulated system's fonts are
			// below the simulator root.
			Add(result, SimulatorPath("/System/Library/Fonts"));
		}
		else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX) || OperatingSystem.IsMacCatalyst())
		{
			Add(result, "/System/Library/Fonts");
			Add(result, "/Library/Fonts");
			if (home.Length > 0)
			{
				Add(result, Path.Combine(home, "Library", "Fonts"));
			}
		}
		else
		{
			string config = Environment.GetEnvironmentVariable("FONTCONFIG_FILE") ?? "/etc/fonts/fonts.conf";
			foreach (string dir in ParseFontConfig(config))
			{
				Add(result, dir);
			}

			if (home.Length > 0)
			{
				Add(result, Path.Combine(home, ".fonts"));
				Add(result, Path.Combine(XdgDataHome(home), "fonts"));
			}

			Add(result, "/usr/share/fonts");
			Add(result, "/usr/local/share/fonts");
		}

		return result;
	}

	/// <summary>
	/// Parses a fontconfig configuration file and the files it includes, returning the <c>&lt;dir&gt;</c> entries
	/// (with <c>~</c>, <c>prefix="xdg"</c>, <c>prefix="relative"</c> and <c>prefix="default"</c> resolved).
	/// Missing or malformed files are ignored.
	/// </summary>
	public static IReadOnlyList<string> ParseFontConfig(string path)
	{
		var result = new List<string>();
		var visited = new HashSet<string>(StringComparer.Ordinal);
		ParseFontConfig(path, result, visited, 0);
		return result;
	}

	/// <summary>
	/// Returns the families a fontconfig configuration file and the files it includes prefer for a generic family such as
	/// <c>monospace</c>, in order. Missing or malformed files are ignored.
	/// </summary>
	public static IReadOnlyList<string> GetPreferredFamilies(string path, string generic)
	{
		var result = new List<string>();
		ParseFontConfig(path, [], new HashSet<string>(StringComparer.Ordinal), 0, (generic, result));
		return result;
	}

	/// <summary>
	/// Enumerates the font files below <paramref name="directories"/> (recursively, bounded in depth and count,
	/// following each real directory once).
	/// </summary>
	public static IEnumerable<string> EnumerateFontFiles(IEnumerable<string> directories)
	{
		var seen = new HashSet<string>(StringComparer.Ordinal);
		var files = new HashSet<string>(StringComparer.Ordinal);
		var stack = new Stack<(string Path, int Depth)>();
		foreach (string root in directories.Reverse())
		{
			stack.Push((root, 0));
		}

		while (stack.Count > 0)
		{
			(string dir, int depth) = stack.Pop();
			string real = RealPath(dir);
			if (!seen.Add(real) || !Directory.Exists(real))
			{
				continue;
			}

			string[] entries;
			string[] subdirs;
			try
			{
				entries = Directory.GetFiles(dir);
				subdirs = depth < FontLimits.MaxFontDirectoryDepth ? Directory.GetDirectories(dir) : [];
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				continue;
			}

			Array.Sort(entries, StringComparer.Ordinal);
			foreach (string file in entries)
			{
				if (IsFontFile(file) && files.Add(RealPath(file)))
				{
					if (files.Count > FontLimits.MaxIndexedFiles)
					{
						yield break;
					}

					yield return file;
				}
			}

			Array.Sort(subdirs, StringComparer.Ordinal);
			for (int i = subdirs.Length - 1; i >= 0; i--)
			{
				stack.Push((subdirs[i], depth + 1));
			}
		}
	}

	/// <summary>Returns whether <paramref name="path"/> has a font file extension.</summary>
	public static bool IsFontFile(string path)
	{
		string ext = Path.GetExtension(path);
		foreach (string e in FontExtensions)
		{
			if (ext.Equals(e, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}

		return false;
	}

	private static void ParseFontConfig(string path, List<string> result, HashSet<string> visited, int depth, (string Name, List<string> Families)? generic = null)
	{
		if (depth > FontLimits.MaxFontConfigIncludeDepth || !visited.Add(RealPath(path)))
		{
			return;
		}

		if (Directory.Exists(path))
		{
			string[] files;
			try
			{
				files = Directory.GetFiles(path, "*.conf");
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				return;
			}

			Array.Sort(files, StringComparer.Ordinal);
			foreach (string file in files)
			{
				ParseFontConfig(file, result, visited, depth + 1, generic);
			}

			return;
		}

		if (!File.Exists(path))
		{
			return;
		}

		string baseDir = Path.GetDirectoryName(Path.GetFullPath(path)) ?? "/";
		string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
		var settings = new XmlReaderSettings
		{
			DtdProcessing = DtdProcessing.Ignore,
			XmlResolver = null,
			IgnoreComments = true,
			MaxCharactersInDocument = 4 * 1024 * 1024,
		};

		var includes = new List<string>();
		try
		{
			using XmlReader reader = XmlReader.Create(path, settings);
			while (reader.Read())
			{
				if (reader.NodeType != XmlNodeType.Element || reader.IsEmptyElement)
				{
					continue;
				}

				string name = reader.Name;
				if (name == "alias" && generic is { } wanted)
				{
					using XmlReader alias = reader.ReadSubtree();
					AddPreferred(XElement.Load(alias), wanted.Name, wanted.Families);
					continue;
				}

				if (name is not "dir" and not "include")
				{
					continue;
				}

				string? prefix = reader.GetAttribute("prefix");
				string value = reader.ReadElementContentAsString().Trim();
				if (value.Length == 0)
				{
					continue;
				}

				string resolved = Resolve(value, prefix, baseDir, home, name == "include");
				if (name == "dir")
				{
					result.Add(resolved);
				}
				else
				{
					includes.Add(resolved);
				}
			}
		}
		catch (Exception ex) when (ex is XmlException or IOException or UnauthorizedAccessException)
		{
			// A broken configuration file contributes what was read before the error.
		}

		foreach (string include in includes)
		{
			ParseFontConfig(include, result, visited, depth + 1, generic);
		}
	}

	private static void AddPreferred(XElement alias, string generic, List<string> families)
	{
		foreach (XElement family in alias.Elements("family"))
		{
			if (!string.Equals(family.Value.Trim(), generic, StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}

			foreach (XElement preferred in alias.Elements("prefer").Elements("family"))
			{
				families.Add(preferred.Value.Trim());
			}
		}
	}

	private static string Resolve(string value, string? prefix, string baseDir, string home, bool isInclude)
	{
		if (value.StartsWith('~'))
		{
			return home.Length > 0 ? Path.Combine(home, value.TrimStart('~').TrimStart('/')) : value;
		}

		if (prefix == "xdg")
		{
			string root = isInclude ? XdgConfigHome(home) : XdgDataHome(home);
			return Path.Combine(root, value);
		}

		if (Path.IsPathRooted(value))
		{
			return value;
		}

		// "relative" (and includes without prefix) resolve against the configuration file's directory; "default" and
		// "cwd" against the current directory.
		return prefix is "default" or "cwd" && !isInclude ? Path.GetFullPath(value) : Path.Combine(baseDir, value);
	}

	/// <summary>
	/// Returns <paramref name="path"/> below the iOS or tvOS simulator's root (<c>IPHONE_SIMULATOR_ROOT</c>, or
	/// <c>SIMULATOR_ROOT</c>) when the process runs in the simulator and that directory exists, else
	/// <paramref name="path"/>.
	/// </summary>
	internal static string SimulatorPath(string path)
	{
		string? root = Environment.GetEnvironmentVariable("IPHONE_SIMULATOR_ROOT");
		if (root is not { Length: > 0 })
		{
			root = Environment.GetEnvironmentVariable("SIMULATOR_ROOT");
		}

		if (root is not { Length: > 0 })
		{
			return path;
		}

		string simulated = Path.Combine(root, path.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
		return Directory.Exists(simulated) ? simulated : path;
	}

	private static string XdgDataHome(string home)
		=> Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } x ? x : Path.Combine(home, ".local", "share");

	private static string XdgConfigHome(string home)
		=> Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } x ? x : Path.Combine(home, ".config");

	private static void Add(List<string> list, string dir)
	{
		string full = dir.TrimEnd('/', '\\');
		if (full.Length > 0 && !list.Contains(full, StringComparer.Ordinal))
		{
			list.Add(full);
		}
	}

	private static string RealPath(string path)
	{
		try
		{
			FileSystemInfo info = Directory.Exists(path) ? new DirectoryInfo(path) : new FileInfo(path);
#if NET
			FileSystemInfo? target = info.LinkTarget is null ? null : info.ResolveLinkTarget(returnFinalTarget: true);
			return Path.GetFullPath((target ?? info).FullName);
#else
			return Path.GetFullPath(info.FullName);
#endif
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
		{
			return path;
		}
	}
}
