// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;

namespace System.Drawing.Engine.Tests.Text.OpenType;

/// <summary>
/// Locates the fonts installed on the test machine: those of the font folders of the operating system (the Linux font
/// directories, the Windows fonts folder).
/// </summary>
internal static class TestFonts
{
	private static readonly Lazy<string[]> All = new(() =>
	{
		var result = new List<string>();
		foreach (string root in Roots())
		{
			if (!Directory.Exists(root))
			{
				continue;
			}

			foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
			{
				string ext = Path.GetExtension(file).ToLowerInvariant();
				if (ext is ".ttf" or ".otf" or ".ttc" or ".otc")
				{
					result.Add(file);
				}
			}
		}

		result.Sort(StringComparer.Ordinal);
		return result.ToArray();
	});

	/// <summary>Gets every installed TrueType/OpenType file.</summary>
	public static string[] Installed => All.Value;

	/// <summary>Returns the path of an installed font by file name, or null.</summary>
	public static string? Find(string fileName)
		=> Array.Find(Installed, x => Path.GetFileName(x).Equals(fileName, StringComparison.OrdinalIgnoreCase));

	/// <summary>Loads an installed font by file name, or returns null when it is not installed.</summary>
	public static OpenTypeFace? Load(string fileName, int face = 0)
	{
		string? path = Find(fileName);
		return path is null ? null : FontFile.Load(path).GetFace(face);
	}

	/// <summary>Returns the folders that hold the installed fonts of the operating system.</summary>
	private static string[] Roots()
		=> OperatingSystem.IsWindows() ? [Environment.GetFolderPath(Environment.SpecialFolder.Fonts)] : ["/usr/share/fonts", "/usr/local/share/fonts"];
}
