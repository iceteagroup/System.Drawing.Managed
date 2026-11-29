// Copyright (c) Ice Tea Group LLC.

using System.Collections;
using System.Diagnostics;
using System.Drawing.Engine.Text.OpenType;
using System.Reflection;
using Xunit;
using Xunit.Abstractions;
using EngineSystemFonts = System.Drawing.Engine.Text.OpenType.SystemFonts;

namespace System.Drawing.FontMemory.Tests;

/// <summary>
/// The index of the installed fonts kept on disk between processes (<see cref="FontIndexCache"/>): the same index as
/// reading the files, and only the files added or changed since are read.
/// </summary>
[Collection(InstalledFontsCollection.Name)]
public sealed class FontIndexCacheTests : IDisposable
{
	private readonly ITestOutputHelper output;
	private readonly string directory = Path.Combine(Path.GetTempPath(), "sdm-fontcache-" + Guid.NewGuid().ToString("N"));

	public FontIndexCacheTests(ITestOutputHelper output)
	{
		this.output = output;
		Directory.CreateDirectory(this.directory);
	}

	private string CachePath => Path.Combine(this.directory, "cache", "fonts.bin");

	public void Dispose()
	{
		try
		{
			Directory.Delete(this.directory, recursive: true);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
		}
	}

	[Fact]
	public void IndexFromTheCacheEqualsTheIndexFromTheFiles()
	{
		IReadOnlyList<string> directories = FontDirectories.GetOSDirectories();
		FontCollectionIndex scanned = EngineSystemFonts.Build(directories, [], parallel: true, cachePath: null);
		EngineSystemFonts.Build(directories, [], parallel: true, this.CachePath);
		Assert.True(File.Exists(this.CachePath), "the cache is written");

		int read = EngineSystemFonts.FilesRead;
		Stopwatch watch = Stopwatch.StartNew();
		FontCollectionIndex cached = EngineSystemFonts.Build(directories, [], parallel: true, this.CachePath);
		this.output.WriteLine($"{cached.Faces.Count} faces from a {new FileInfo(this.CachePath).Length / 1024} KB cache in {watch.ElapsedMilliseconds} ms, {EngineSystemFonts.FilesRead - read} files read");
		Assert.Equal(read, EngineSystemFonts.FilesRead);

		Assert.Equal(scanned.Faces.Count, cached.Faces.Count);
		for (int i = 0; i < scanned.Faces.Count; i++)
		{
			AssertSame(scanned.Faces[i], cached.Faces[i]);
		}

		Assert.Equal(scanned.FamilyNames, cached.FamilyNames);
	}

	[Fact]
	public void OnlyAddedAndChangedFilesAreRead()
	{
		string[] fonts = SmallFonts(4);
		if (fonts.Length < 4)
		{
			this.output.WriteLine("Skipped: fewer than 4 font files installed");
			return;
		}

		string dir = Path.Combine(this.directory, "fonts");
		Directory.CreateDirectory(dir);
		string Copy(string f)
		{
			string to = Path.Combine(dir, Path.GetFileName(f));
			File.Copy(f, to, true);
			return to;
		}

		string a = Copy(fonts[0]), b = Copy(fonts[1]), c = Copy(fonts[2]);

		FontCollectionIndex first = this.Build(dir, out int read);
		Assert.Equal(3, read);

		this.Build(dir, out read);
		Assert.Equal(0, read);

		File.SetLastWriteTimeUtc(a, File.GetLastWriteTimeUtc(a).AddMinutes(1));
		File.Delete(b);
		string d = Copy(fonts[3]);
		FontCollectionIndex second = this.Build(dir, out read);
		Assert.Equal(2, read);
		Assert.DoesNotContain(second.Faces, f => f.Path == b);
		Assert.Contains(second.Faces, f => f.Path == d);
		Assert.Equal(first.Faces.Where(f => f.Path == c).Select(f => f.FamilyName), second.Faces.Where(f => f.Path == c).Select(f => f.FamilyName));

		// The removal was written too: nothing is read the next time.
		this.Build(dir, out read);
		Assert.Equal(0, read);
		Assert.Equal(Describe(EngineSystemFonts.Build([dir], [], parallel: false, cachePath: null)), Describe(this.Build(dir, out _)));
	}

	[Theory]
	[InlineData("garbage")]
	[InlineData("truncated")]
	[InlineData("empty")]
	public void DamagedCacheIsReadAgainAndRewritten(string damage)
	{
		string[] fonts = SmallFonts(3);
		if (fonts.Length == 0)
		{
			this.output.WriteLine("Skipped: no font files installed");
			return;
		}

		string dir = Path.Combine(this.directory, "fonts");
		Directory.CreateDirectory(dir);
		foreach (string f in fonts)
		{
			File.Copy(f, Path.Combine(dir, Path.GetFileName(f)));
		}

		string[] expected = Describe(this.Build(dir, out _));
		byte[] bytes = File.ReadAllBytes(this.CachePath);
		File.WriteAllBytes(this.CachePath, damage switch
		{
			"garbage" => bytes.Select((x, i) => i < 8 ? x : (byte)(x ^ 0x5A)).ToArray(),
			"truncated" => bytes.Take(bytes.Length / 2).ToArray(),
			_ => [],
		});

		Assert.Equal(expected, Describe(this.Build(dir, out int read)));
		Assert.Equal(fonts.Length, read);
		this.Build(dir, out read);
		Assert.Equal(0, read);
	}

	[Fact]
	public void ConcurrentWritersLeaveAValidCache()
	{
		string[] fonts = SmallFonts(8);
		if (fonts.Length == 0)
		{
			this.output.WriteLine("Skipped: no font files installed");
			return;
		}

		string dir = Path.Combine(this.directory, "fonts");
		Directory.CreateDirectory(dir);
		foreach (string f in fonts)
		{
			File.Copy(f, Path.Combine(dir, Path.GetFileName(f)));
		}

		string[] expected = Describe(EngineSystemFonts.Build([dir], [], parallel: false, cachePath: null));
		for (int round = 0; round < 5; round++)
		{
			if (File.Exists(this.CachePath))
			{
				File.Delete(this.CachePath);
			}

			Parallel.For(0, 8, _ => Assert.Equal(expected, Describe(EngineSystemFonts.Build([dir], [], parallel: false, this.CachePath))));
			Assert.Equal(expected, Describe(this.Build(dir, out int read)));
			Assert.Equal(0, read);
		}

		Assert.Single(Directory.GetFiles(Path.GetDirectoryName(this.CachePath)!));
	}

	[Fact]
	public void InstanceCoordinatesAndMissingMetricsRoundTrip()
	{
		string? file = SmallFonts(1).FirstOrDefault();
		if (file is null)
		{
			this.output.WriteLine("Skipped: no font files installed");
			return;
		}

		FontFaceInfo face = FontInfoReader.ReadFile(file)[0];
		FontFaceInfo instance = new(face.Handle, face.FaceIndex)
		{
			FamilyName = face.FamilyName + " SemiBold",
			FamilyNames = [face.FamilyName + " SemiBold"],
			Names = face.Names,
			IsVariable = true,
			Coordinates = [600F, 87.5F],
			Panose = face.Panose,
			Metrics = null,
		};

		FileInfo info = new(file);
		Assert.True(FontIndexCache.Save(this.CachePath, [(file, info.Length, info.LastWriteTimeUtc.Ticks, (IReadOnlyList<FontFaceInfo>)[face, instance])]));
		FontIndexCache cache = Assert.IsType<FontIndexCache>(FontIndexCache.Load(this.CachePath));
		Assert.True(cache.TryGet(file, (info.Length, info.LastWriteTimeUtc.Ticks), out IReadOnlyList<FontFaceInfo>? faces));
		Assert.NotNull(faces);
		AssertSame(face, faces[0]);
		AssertSame(instance, faces[1]);
		Assert.Same(faces[0].Names, faces[1].Names);
		Assert.Same(faces[0].Handle, faces[1].Handle);
		Assert.False(cache.TryGet(file, (info.Length + 1, info.LastWriteTimeUtc.Ticks), out _));
	}

	[Fact]
	public void StaleCachesAreDeletedWhenTheCacheIsWritten()
	{
		string dir = Path.GetDirectoryName(this.CachePath)!;
		Directory.CreateDirectory(dir);
		string recent = Path.Combine(dir, $"fonts-v{FontIndexCache.FormatVersion}-00000001.bin");
		string old = Path.Combine(dir, $"fonts-v{FontIndexCache.FormatVersion}-00000002.bin");
		string otherVersion = Path.Combine(dir, $"fonts-v{FontIndexCache.FormatVersion + 1000}-00000003.bin");
		string leftover = Path.Combine(dir, $"fonts-v{FontIndexCache.FormatVersion}-0000000f.bin.0123abcd.tmp");
		string unrelated = Path.Combine(dir, "readme.txt");
		foreach (string f in new[] { recent, old, otherVersion, leftover, unrelated })
		{
			File.WriteAllText(f, "x");
		}

		File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-40));
		File.SetLastWriteTimeUtc(leftover, DateTime.UtcNow.AddDays(-2));
		string cache = Path.Combine(dir, $"fonts-v{FontIndexCache.FormatVersion}-0000000f.bin");
		Assert.True(FontIndexCache.Save(cache, []));

		Assert.True(File.Exists(cache));
		Assert.True(File.Exists(recent), "a recent cache of other directories is kept");
		Assert.True(File.Exists(unrelated));
		Assert.False(File.Exists(old), "a cache not written for 40 days is deleted");
		Assert.False(File.Exists(otherVersion), "a cache of another format version is deleted");
		Assert.False(File.Exists(leftover), "an old temporary file is deleted");
	}

	/// <summary>Every property of a face record (the cache must keep each: a new one fails here until it is written).</summary>
	private static void AssertSame(FontFaceInfo expected, FontFaceInfo actual)
	{
		foreach (PropertyInfo p in typeof(FontFaceInfo).GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
		{
			if (p.Name == nameof(FontFaceInfo.Handle))
			{
				continue;
			}

			Assert.True(Same(p.GetValue(expected), p.GetValue(actual)), $"{expected}: {p.Name} differs in the cache");
		}
	}

	private static bool Same(object? a, object? b) => (a, b) switch
	{
		(null, null) => true,
		(null, _) or (_, null) => false,
		(string x, string y) => x == y,
		(NameTable x, NameTable y) => x.Records.SequenceEqual(y.Records) && x.LanguageTags.SequenceEqual(y.LanguageTags),
		(GdiFontMetrics, GdiFontMetrics) => typeof(GdiFontMetrics).GetProperties().All(p => Equals(p.GetValue(a), p.GetValue(b))),
		(IEnumerable x, IEnumerable y) => x.Cast<object?>().SequenceEqual(y.Cast<object?>()),
		_ => Equals(a, b),
	};

	private static string[] Describe(FontCollectionIndex index) => index.Faces
		.Select(f => $"{f.Path}#{f.FaceIndex} {f.FamilyName}|{f.SubfamilyName}|{f.Weight}|{f.IsBold}|{f.IsItalic}|{f.Metrics?.LineSpacing}")
		.ToArray();

	/// <summary>The smallest installed font files that are fonts.</summary>
	private static string[] SmallFonts(int count) => InstalledFontsCollection.Fonts.OSFontFiles()
		.Where(f => f.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase))
		.OrderBy(f => new FileInfo(f).Length)
		.Where(f =>
		{
			try
			{
				return FontInfoReader.ReadFile(f, map: false).Count > 0;
			}
			catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or IOException)
			{
				return false;
			}
		})
		.GroupBy(Path.GetFileName)
		.Select(g => g.First())
		.Take(count)
		.ToArray();

	private FontCollectionIndex Build(string dir, out int read)
	{
		int before = EngineSystemFonts.FilesRead;
		FontCollectionIndex index = EngineSystemFonts.Build([dir], [], parallel: true, this.CachePath);
		read = EngineSystemFonts.FilesRead - before;
		return index;
	}
}
