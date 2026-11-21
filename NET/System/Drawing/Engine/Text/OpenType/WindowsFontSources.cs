// Copyright (c) Ice Tea Group LLC.

using System.Runtime.InteropServices;
#if NET
using System.Runtime.Versioning;
#endif
using System.Xml;
using Microsoft.Win32;

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// The fonts Windows loads from outside its Fonts folders: the files the font registry names with a full path, and the
/// fonts app packages share with the system (the <c>windows.sharedFonts</c> extension of their manifest; Windows
/// Terminal shares the Cascadia Code and Cascadia Mono fonts this way).
/// </summary>
// GDI+ parity: Wisej QA #3108. On a machine whose registry lists CascadiaMono.ttf without the file in the Fonts folder,
// GDI+ and Chromium still have Cascadia Mono: it comes from the Windows Terminal package (Windows Server 2025:
// Microsoft.WindowsTerminal shares CascadiaCode.ttf, CascadiaCodeItalic.ttf, CascadiaMono.ttf and CascadiaMonoItalic.ttf).
internal static class WindowsFontSources
{
	private const string FontsKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts";
	private const string PackagesKey = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

	/// <summary>The most package manifests looked at.</summary>
	private const int MaxPackages = 2048;

	/// <summary>The largest manifest read.</summary>
	private const long MaxManifestSize = 4 * 1024 * 1024;

	/// <summary>
	/// Returns the font files of the two sources (empty on other systems and when the registry cannot be read): first
	/// the registry's files with a full path, then the packages' shared fonts.
	/// </summary>
	/// <returns>The full paths, each once.</returns>
	public static IReadOnlyList<string> GetFontFiles()
	{
		if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
		{
			return [];
		}

		var result = new List<string>();
		var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		try
		{
#pragma warning disable CA1416 // Windows only: checked above.
			AddRegistryFonts(Registry.LocalMachine, result, seen);
			AddRegistryFonts(Registry.CurrentUser, result, seen);
			AddSharedFonts(result, seen);
#pragma warning restore CA1416
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Security.SecurityException or InvalidOperationException or NotSupportedException)
		{
			// The fonts of the Fonts folders remain.
		}

		return result;
	}

	/// <summary>Returns the font files an app package manifest shares (the <c>File</c> of each <c>Font</c> in <c>SharedFonts</c>).</summary>
	/// <param name="manifest">The text of <c>AppxManifest.xml</c>.</param>
	/// <returns>The file names, relative to the package folder.</returns>
	internal static IReadOnlyList<string> ParseSharedFonts(string manifest)
	{
		var files = new List<string>();
		if (manifest.IndexOf("SharedFonts", StringComparison.Ordinal) < 0)
		{
			return files;
		}

		try
		{
			var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, IgnoreComments = true };
			using var reader = XmlReader.Create(new StringReader(manifest), settings);
			int sharedDepth = -1;
			while (reader.Read())
			{
				if (reader.NodeType == XmlNodeType.Element)
				{
					if (reader.LocalName == "SharedFonts" && !reader.IsEmptyElement)
					{
						sharedDepth = reader.Depth;
					}
					else if (sharedDepth >= 0 && reader.LocalName == "Font" && reader.GetAttribute("File") is { Length: > 0 } file)
					{
						files.Add(file);
					}
				}
				else if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == sharedDepth && reader.LocalName == "SharedFonts")
				{
					sharedDepth = -1;
				}
			}
		}
		catch (XmlException)
		{
			// A malformed manifest: what was read so far.
		}

		return files;
	}

#if NET
	[SupportedOSPlatform("windows")]
#endif
	private static void AddRegistryFonts(RegistryKey hive, List<string> result, HashSet<string> seen)
	{
		using RegistryKey? key = hive.OpenSubKey(FontsKey);
		if (key is null)
		{
			return;
		}

		foreach (string name in key.GetValueNames())
		{
			// A bare file name is a file of the Fonts folder, which is scanned as a directory.
			if (key.GetValue(name) is string path && Path.IsPathRooted(path) && FontDirectories.IsFontFile(path) && File.Exists(path) && seen.Add(path))
			{
				result.Add(path);
			}
		}
	}

#if NET
	[SupportedOSPlatform("windows")]
#endif
	private static void AddSharedFonts(List<string> result, HashSet<string> seen)
	{
		using RegistryKey? packages = Registry.CurrentUser.OpenSubKey(PackagesKey);
		if (packages is null)
		{
			return;
		}

		int count = 0;
		foreach (string name in packages.GetSubKeyNames())
		{
			if (++count > MaxPackages)
			{
				break;
			}

			using RegistryKey? package = packages.OpenSubKey(name);
			if (package?.GetValue("PackageRootFolder") is not string root || root.Length == 0)
			{
				continue;
			}

			string manifestPath = Path.Combine(root, "AppxManifest.xml");
			try
			{
				var info = new FileInfo(manifestPath);
				if (!info.Exists || info.Length > MaxManifestSize)
				{
					continue;
				}

				foreach (string file in ParseSharedFonts(File.ReadAllText(manifestPath)))
				{
					// Inside the package folder only.
					string full = Path.GetFullPath(Path.Combine(root, file));
					if (full.StartsWith(Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase) && FontDirectories.IsFontFile(full) && File.Exists(full) && seen.Add(full))
					{
						result.Add(full);
					}
				}
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Security.SecurityException or ArgumentException or NotSupportedException)
			{
				// A package that cannot be read: the others remain.
			}
		}
	}
}
