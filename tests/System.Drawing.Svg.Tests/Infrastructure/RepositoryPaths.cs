// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Svg.Tests.Infrastructure;

/// <summary>
/// Well-known folders of the repository, found by walking up from the running assembly to <c>System.Drawing.Managed.sln</c>.
/// </summary>
internal static class RepositoryPaths
{
	private static readonly Lazy<string> RootValue = new(FindRoot);

	/// <summary>
	/// Gets the repository root (the current directory when the solution cannot be found).
	/// </summary>
	public static string Root => RootValue.Value;

	/// <summary>
	/// Gets the git-ignored cache for the downloaded W3C suite.
	/// </summary>
	public static string W3CCacheDirectory => Path.Combine(Root, "tests", ".cache", "w3c");

	/// <summary>
	/// Gets the git-ignored output folder of the W3C run (report and summary).
	/// </summary>
	public static string W3COutputDirectory => Path.Combine(Root, "tests", "output", "w3c");

	/// <summary>
	/// Gets the committed baseline file.
	/// </summary>
	public static string W3CBaselineFile => Path.Combine(Root, "tests", "System.Drawing.Svg.Tests", "Conformance", "w3c-baseline.txt");

	private static string FindRoot()
	{
		foreach (string start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
		{
			var directory = new DirectoryInfo(start);
			while (directory != null)
			{
				if (File.Exists(Path.Combine(directory.FullName, "System.Drawing.Managed.sln")))
				{
					return directory.FullName;
				}

				directory = directory.Parent;
			}
		}

		return Directory.GetCurrentDirectory();
	}
}
