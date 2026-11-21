// Copyright (c) Ice Tea Group LLC.

using System.Formats.Tar;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;

namespace System.Drawing.Svg.Tests.Infrastructure;

/// <summary>
/// The W3C SVG 1.1 Second Edition test suite on disk (<c>svg/</c>, <c>png/</c>, <c>images/</c>, <c>resources/</c>).
/// </summary>
/// <remarks>
/// The suite is © W3C (MIT, ERCIM, Keio) and is never committed: it is downloaded on first use into
/// <c>tests/.cache/w3c/</c> (git-ignored), or taken from the folder named by <c>SVG_W3C_DIR</c>.
/// </remarks>
internal sealed class W3CSuite
{
	/// <summary>
	/// The archive URL.
	/// </summary>
	public const string ArchiveUrl = "https://www.w3.org/Graphics/SVG/Test/20110816/archives/W3C_SVG_11_TestSuite.tar.gz";

	/// <summary>
	/// The SHA-256 of the archive, pinned when this code was written (14,651,624 bytes).
	/// </summary>
	public const string ArchiveSha256 = "b5f46cca1ad79b670f9179770b2366c57efd5c671d084144090feab4b7ff1030";

	/// <summary>
	/// The environment variable that names an already extracted suite folder.
	/// </summary>
	public const string DirectoryVariable = "SVG_W3C_DIR";

	private const string CompleteMarker = ".complete";

	private static readonly string[] ExtractedFolders = { "svg", "png", "images", "resources" };

	private static readonly object DefaultLock = new();

	private static W3CSuite? defaultSuite;

	private static string? defaultError;

	private readonly Lazy<IReadOnlyList<W3CTestCase>> allTests;

	/// <summary>
	/// Initializes a new instance of the <see cref="W3CSuite"/> class over an extracted folder.
	/// </summary>
	/// <param name="root">The folder that contains <c>svg/</c> and <c>png/</c>.</param>
	public W3CSuite(string root)
	{
		this.Root = Path.GetFullPath(root);
		this.allTests = new Lazy<IReadOnlyList<W3CTestCase>>(this.ListTests);
	}

	/// <summary>
	/// Gets the suite folder.
	/// </summary>
	public string Root { get; }

	/// <summary>
	/// Gets the folder with the test documents.
	/// </summary>
	public string SvgDirectory => Path.Combine(this.Root, "svg");

	/// <summary>
	/// Gets the folder with the reference images.
	/// </summary>
	public string PngDirectory => Path.Combine(this.Root, "png");

	/// <summary>
	/// Returns the suite used by the tests: <c>SVG_W3C_DIR</c> when set, otherwise the cache, downloading it on first use.
	/// The result is computed once per process.
	/// </summary>
	/// <param name="error">Why the suite is not available.</param>
	/// <returns>The suite, or <c>null</c>.</returns>
	public static W3CSuite? TryGetDefault(out string? error)
	{
		lock (DefaultLock)
		{
			if (defaultSuite == null && defaultError == null)
			{
				try
				{
					defaultSuite = Acquire(RepositoryPaths.W3CCacheDirectory, Console.Error);
				}
				catch (Exception ex)
				{
					defaultError = ex.GetType().Name + ": " + ex.Message;
				}
			}

			error = defaultError;
			return defaultSuite;
		}
	}

	/// <summary>
	/// Returns the suite from <c>SVG_W3C_DIR</c>, or from <paramref name="cacheDirectory"/>, downloading and extracting it when missing.
	/// </summary>
	/// <param name="cacheDirectory">The cache folder.</param>
	/// <param name="log">Where progress is written, or <c>null</c>.</param>
	/// <returns>The suite.</returns>
	public static W3CSuite Acquire(string cacheDirectory, TextWriter? log = null)
	{
		string? configured = Environment.GetEnvironmentVariable(DirectoryVariable);
		if (!string.IsNullOrWhiteSpace(configured))
		{
			var suite = new W3CSuite(configured!);
			if (!Directory.Exists(suite.SvgDirectory) || !Directory.Exists(suite.PngDirectory))
			{
				throw new DirectoryNotFoundException($"{DirectoryVariable}='{configured}' does not contain svg/ and png/.");
			}

			return suite;
		}

		Directory.CreateDirectory(cacheDirectory);
		string marker = Path.Combine(cacheDirectory, CompleteMarker);
		if (File.Exists(marker))
		{
			return new W3CSuite(cacheDirectory);
		}

		// Serialize concurrent test processes on a lock file.
		using (AcquireLock(Path.Combine(cacheDirectory, ".lock")))
		{
			if (!File.Exists(marker))
			{
				string archive = Path.Combine(cacheDirectory, "W3C_SVG_11_TestSuite.tar.gz");
				if (!File.Exists(archive) || !string.Equals(ComputeSha256(archive), ArchiveSha256, StringComparison.OrdinalIgnoreCase))
				{
					log?.WriteLine($"Downloading the W3C SVG 1.1 test suite from {ArchiveUrl} ...");
					Download(ArchiveUrl, archive);
					string actual = ComputeSha256(archive);
					if (!string.Equals(actual, ArchiveSha256, StringComparison.OrdinalIgnoreCase))
					{
						File.Delete(archive);
						throw new InvalidDataException($"SHA-256 mismatch for {ArchiveUrl}: expected {ArchiveSha256}, got {actual}.");
					}
				}

				log?.WriteLine($"Extracting the W3C SVG 1.1 test suite into {cacheDirectory} ...");
				using (FileStream stream = File.OpenRead(archive))
				{
					Extract(stream, cacheDirectory, ExtractedFolders);
				}

				File.WriteAllText(marker, ArchiveSha256);
			}
		}

		return new W3CSuite(cacheDirectory);
	}

	/// <summary>
	/// Extracts the files of a <c>.tar.gz</c> stream that live under the given top-level folders.
	/// Entries with rooted paths, <c>..</c> segments or non-regular types are skipped.
	/// </summary>
	/// <param name="gzipStream">The compressed archive.</param>
	/// <param name="destination">The target folder.</param>
	/// <param name="topFolders">The top-level folders to keep.</param>
	/// <returns>The number of files written.</returns>
	public static int Extract(Stream gzipStream, string destination, IReadOnlyCollection<string> topFolders)
	{
		string root = Path.GetFullPath(destination);
		int count = 0;
		using var gzip = new GZipStream(gzipStream, CompressionMode.Decompress);
		using var reader = new TarReader(gzip);
		TarEntry? entry;
		while ((entry = reader.GetNextEntry()) != null)
		{
			if (entry.EntryType != TarEntryType.RegularFile && entry.EntryType != TarEntryType.V7RegularFile)
			{
				continue;
			}

			string name = entry.Name.Replace('\\', '/');
			while (name.StartsWith("./", StringComparison.Ordinal))
			{
				name = name.Substring(2);
			}

			string[] segments = name.Split('/');
			if (segments.Length < 2 || name.StartsWith("/", StringComparison.Ordinal) || name.Contains(':')
				|| Array.IndexOf(segments, "..") >= 0 || !topFolders.Contains(segments[0]))
			{
				continue;
			}

			string target = Path.GetFullPath(Path.Combine(root, name));
			if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
			{
				continue;
			}

			Directory.CreateDirectory(Path.GetDirectoryName(target)!);
			entry.ExtractToFile(target, overwrite: true);
			count++;
		}

		return count;
	}

	/// <summary>
	/// Computes the lowercase hex SHA-256 of a file.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <returns>The hash.</returns>
	public static string ComputeSha256(string path)
	{
		using FileStream stream = File.OpenRead(path);
		using var sha = SHA256.Create();
		return Convert.ToHexString(sha.ComputeHash(stream)).ToLowerInvariant();
	}

	/// <summary>
	/// Lists every test of the suite (in scope or not), sorted by name.
	/// </summary>
	/// <returns>The tests.</returns>
	public IReadOnlyList<W3CTestCase> GetAllTests() => this.allTests.Value;

	/// <summary>
	/// Lists the tests in scope, sorted by name.
	/// </summary>
	/// <returns>The tests.</returns>
	public IReadOnlyList<W3CTestCase> GetTests()
		=> this.GetAllTests().Where(t => t.ExclusionReason == null).ToList();

	/// <summary>
	/// Finds one test by name.
	/// </summary>
	/// <param name="name">The test name without extension.</param>
	/// <returns>The test, or <c>null</c>.</returns>
	public W3CTestCase? Find(string name)
		=> this.GetAllTests().FirstOrDefault(t => t.Name == name);

	private IReadOnlyList<W3CTestCase> ListTests()
	{
		var tests = new List<W3CTestCase>();
		foreach (string file in Directory.EnumerateFiles(this.SvgDirectory))
		{
			string extension = Path.GetExtension(file);
			if (!extension.Equals(".svg", StringComparison.OrdinalIgnoreCase) && !extension.Equals(".svgz", StringComparison.OrdinalIgnoreCase))
			{
				continue;
			}

			string name = Path.GetFileNameWithoutExtension(file);
			tests.Add(new W3CTestCase(name, file, Path.Combine(this.PngDirectory, name + ".png"), W3CExclusions.GetReason(name)));
		}

		tests.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
		return tests;
	}

	private static void Download(string url, string target)
	{
		string partial = target + ".part";
		using (var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) })
		using (HttpResponseMessage response = client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult())
		{
			response.EnsureSuccessStatusCode();
			using Stream body = response.Content.ReadAsStreamAsync().GetAwaiter().GetResult();
			using FileStream file = File.Create(partial);
			body.CopyTo(file);
		}

		File.Move(partial, target, overwrite: true);
	}

	private static FileStream AcquireLock(string path)
	{
		DateTime deadline = DateTime.UtcNow.AddMinutes(15);
		while (true)
		{
			try
			{
				return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
			}
			catch (IOException) when (DateTime.UtcNow < deadline)
			{
				Thread.Sleep(500);
			}
		}
	}
}

/// <summary>
/// One test of the W3C suite.
/// </summary>
/// <param name="Name">The test name without extension, e.g. <c>shapes-rect-01-t</c>.</param>
/// <param name="SvgPath">The test document.</param>
/// <param name="ReferencePath">The reference PNG (it may be missing).</param>
/// <param name="ExclusionReason">Why the test is out of scope, or <c>null</c>.</param>
internal sealed record W3CTestCase(string Name, string SvgPath, string ReferencePath, string? ExclusionReason)
{
	/// <summary>
	/// Gets the category: the name up to the first dash (<c>shapes</c>, <c>pservers</c>, …).
	/// </summary>
	public string Category => GetCategory(this.Name);

	/// <summary>
	/// Returns the category of a test name.
	/// </summary>
	/// <param name="name">The test name.</param>
	/// <returns>The category.</returns>
	public static string GetCategory(string name)
	{
		int dash = name.IndexOf('-');
		return dash > 0 ? name.Substring(0, dash) : name;
	}
}
