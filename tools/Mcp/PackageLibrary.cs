// Copyright (c) Ice Tea Group LLC.

using System.Reflection;
using System.Runtime.Loader;

namespace SystemDrawing.Mcp;

/// <summary>
/// Loads System.Drawing.Managed from the package the server ships in: the server is in <c>tools/mcp</c> of the
/// SystemDrawing-NT package and the library in <c>lib/netX.0</c>, so the package carries the library once.
/// </summary>
internal static class PackageLibrary
{
	private const string Library = "System.Drawing.Managed";

	/// <summary>
	/// Resolves the library (and its satellite resources) from the package when it is not next to the server.
	/// </summary>
	public static void Register()
	{
		if (File.Exists(Path.Combine(AppContext.BaseDirectory, Library + ".dll")))
		{
			// run from the repository: the library is copied next to the server.
			return;
		}

		string? folder = FindLibFolder();
		if (folder is null)
		{
			return;
		}

		AssemblyLoadContext.Default.Resolving += (context, name) =>
		{
			string? path = name.Name switch
			{
				Library => Path.Combine(folder, Library + ".dll"),
				Library + ".resources" when !string.IsNullOrEmpty(name.CultureName) => Path.Combine(folder, name.CultureName, Library + ".resources.dll"),
				_ => null,
			};
			return path is not null && File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
		};
	}

	/// <summary>
	/// Finds <c>lib/netX.0</c> of the package for the running .NET: the same major version, else the newest older one.
	/// </summary>
	private static string? FindLibFolder()
	{
		string lib = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "lib"));
		if (!Directory.Exists(lib))
		{
			return null;
		}

		int runtime = Environment.Version.Major;
		return Directory.GetDirectories(lib, "net*.0")
			.Select(d => (Path: d, Version: int.TryParse(Path.GetFileName(d).AsSpan(3, Path.GetFileName(d).Length - 5), out int v) ? v : 0))
			.Where(d => d.Version >= 10 && d.Version <= runtime && File.Exists(Path.Combine(d.Path, Library + ".dll")))
			.OrderByDescending(d => d.Version)
			.Select(d => d.Path)
			.FirstOrDefault();
	}
}
