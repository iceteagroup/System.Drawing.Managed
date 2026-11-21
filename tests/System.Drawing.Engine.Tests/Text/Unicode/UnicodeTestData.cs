// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Unicode;
using Xunit;

namespace System.Drawing.Engine.Tests.Text.Unicode;

/// <summary>
/// Downloads the official Unicode conformance files once into <c>tests/.cache/unicode/&lt;version&gt;/</c> (git-ignored
/// through a generated <c>.gitignore</c>) for the version the engine tables were generated from.
/// </summary>
internal static class UnicodeTestData
{
	private static readonly object Sync = new();
	private static readonly Dictionary<string, (string? Path, string? Error)> Results = new();

	/// <summary>Gets the local path of a UCD file (relative to ucd/), downloading it when missing.</summary>
	public static string? TryGet(string relativePath, out string? error)
	{
		lock (Sync)
		{
			if (!Results.TryGetValue(relativePath, out var result))
			{
				result = Download(relativePath);
				Results[relativePath] = result;
			}

			error = result.Error;
			return result.Path;
		}
	}

	/// <summary>Gets the lines of a conformance file without comments and blank lines.</summary>
	public static IEnumerable<string> DataLines(string path)
	{
		foreach (string line in File.ReadLines(path))
		{
			int hash = line.IndexOf('#');
			string data = (hash >= 0 ? line.Substring(0, hash) : line).Trim();
			if (data.Length > 0)
			{
				yield return data;
			}
		}
	}

	private static (string? Path, string? Error) Download(string relativePath)
	{
		string? root = FindRoot();
		if (root == null)
		{
			return (null, "repository root not found");
		}

		string version = UnicodeTables.UnicodeVersion;
		string cacheRoot = Path.Combine(root, "tests", ".cache");
		string local = Path.Combine(cacheRoot, "unicode", version, relativePath.Replace('/', Path.DirectorySeparatorChar));
		if (File.Exists(local))
		{
			return (local, null);
		}

		try
		{
			Directory.CreateDirectory(Path.GetDirectoryName(local)!);
			string ignore = Path.Combine(cacheRoot, ".gitignore");
			if (!File.Exists(ignore))
			{
				File.WriteAllText(ignore, "*\n");
			}

			using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
			string url = $"https://www.unicode.org/Public/{version}/ucd/{relativePath}";
			byte[] data = http.GetByteArrayAsync(url).GetAwaiter().GetResult();
			File.WriteAllBytes(local + ".tmp", data);
			File.Move(local + ".tmp", local, true);
			return (local, null);
		}
		catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException or UnauthorizedAccessException)
		{
			return (null, $"Unicode conformance file {relativePath} ({version}) is not cached and cannot be downloaded (offline?): {e.Message}");
		}
	}

	private static string? FindRoot()
	{
		for (string? dir = AppContext.BaseDirectory; dir != null; dir = Path.GetDirectoryName(dir))
		{
			if (File.Exists(Path.Combine(dir, "System.Drawing.Managed.csproj")))
			{
				return dir;
			}
		}

		return null;
	}
}

/// <summary>A fact that is skipped, with the reason, when its Unicode conformance file cannot be obtained.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class UnicodeConformanceFactAttribute : FactAttribute
{
	/// <summary>Initializes the attribute for a file relative to the UCD folder (for example "BidiTest.txt").</summary>
	public UnicodeConformanceFactAttribute(string relativePath)
	{
		if (UnicodeTestData.TryGet(relativePath, out string? error) == null)
		{
			this.Skip = error;
		}
	}
}
