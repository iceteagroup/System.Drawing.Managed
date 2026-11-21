// Copyright (c) Ice Tea Group LLC.

using System.IO.Compression;
using System.Net.Http;
using System.Text;

namespace System.Drawing.Engine.Tools.Dictionaries;

/// <summary>
/// Generates the word lists of the dictionary-based line breaking (<c>WordDictionary</c> in the engine) from the ICU
/// dictionary sources (<c>icu4c/source/data/brkitr/dictionaries/*.txt</c>, Unicode License v3). Usage:
/// <c>dotnet run --project tools/Engine/Dictionaries -- [--release release-76-1] [--chromium commit|--full] [--cache dir] [--out dir] [--offline]</c>.
/// </summary>
/// <remarks>
/// The output format (zlib-compressed, little endian): the magic <c>SDMW</c>, the format version (1), the alphabet
/// size A (one byte), the A UTF-16 code units of the alphabet in ascending order (symbol k + 1 is code unit k), the
/// word count N (int32), then the N words in ascending order of their symbols, each as the length of the prefix it
/// shares with the previous word (one byte), the length of the rest (one byte) and the symbols of the rest.
/// <para>
/// Chromium ships older, smaller Lao and Khmer lists (in its ICU copy, chromium/deps/icu) without most of the compound
/// words of the current ICU lists, so it breaks compounds that the current lists keep whole. Unless <c>--full</c> is
/// given, the Lao and Khmer lists keep only the words that the lists of Chromium (at the pinned commit) also contain;
/// every word still comes from the ICU release.
/// </para>
/// </remarks>
internal static class Program
{
	private static readonly (string Source, string Output, bool ChromiumSubset)[] Lists =
	{
		("thaidict.txt", "Thai.bin", false),
		("laodict.txt", "Lao.bin", true),
		("khmerdict.txt", "Khmer.bin", true),
		("burmesedict.txt", "Myanmar.bin", false),
	};

	/// <summary>The commit of chromium/deps/icu whose Lao and Khmer lists restrict the ICU lists.</summary>
	private const string ChromiumCommit = "34e7528a4972e78a1b7404708ef613b8040d8091";

	/// <summary>Entry point.</summary>
	public static int Main(string[] args)
	{
		string release = "release-76-1";
		string? chromium = ChromiumCommit;
		string? cache = null;
		string? output = null;
		bool offline = false;
		for (int i = 0; i < args.Length; i++)
		{
			switch (args[i])
			{
				case "--release": release = args[++i]; break;
				case "--cache": cache = args[++i]; break;
				case "--out": output = args[++i]; break;
				case "--offline": offline = true; break;
				case "--chromium": chromium = args[++i]; break;
				case "--full": chromium = null; break;
				default:
					Console.Error.WriteLine($"Unknown argument {args[i]}");
					return 1;
			}
		}

		string root = FindRepositoryRoot();
		cache ??= Path.Combine(root, "tests", ".cache", "icu");
		output ??= Path.Combine(root, "NET", "System", "Drawing", "Engine", "Text", "Unicode", "Dictionaries");
		try
		{
			foreach ((string source, _, bool subset) in Lists)
			{
				Download($"https://raw.githubusercontent.com/unicode-org/icu/{release}/icu4c/source/data/brkitr/dictionaries/{source}", Path.Combine(cache, release, source), false, offline);
				if (subset && chromium != null)
				{
					Download($"https://chromium.googlesource.com/chromium/deps/icu/+/{chromium}/source/data/brkitr/dictionaries/{source}?format=TEXT", Path.Combine(cache, "chromium-" + chromium, source), true, offline);
				}
			}
		}
		catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException)
		{
			Console.Error.WriteLine($"Cannot download the ICU dictionaries of {release} (network unavailable?): {e.Message}");
			return 2;
		}

		Directory.CreateDirectory(output);
		foreach ((string source, string name, bool subset) in Lists)
		{
			List<string> words = Read(Path.Combine(cache, release, source));
			if (subset && chromium != null)
			{
				var keep = new HashSet<string>(Read(Path.Combine(cache, "chromium-" + chromium, source)), StringComparer.Ordinal);
				words = words.Where(keep.Contains).ToList();
			}

			byte[] data = Encode(words, out int alphabet);
			File.WriteAllBytes(Path.Combine(output, name), data);
			Console.WriteLine($"{name}: {words.Count} words, {alphabet} symbols, {data.Length} bytes");
		}

		return 0;
	}

	private static string FindRepositoryRoot()
	{
		foreach (string start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
		{
			for (string? dir = start; dir != null; dir = Path.GetDirectoryName(dir))
			{
				if (File.Exists(Path.Combine(dir, "System.Drawing.Managed.csproj")))
				{
					return dir;
				}
			}
		}

		throw new InvalidOperationException("Run the generator inside the System.Drawing.Managed repository.");
	}

	private static void Download(string url, string local, bool base64, bool offline)
	{
		if (File.Exists(local))
		{
			return;
		}

		if (offline)
		{
			throw new IOException($"{local} is missing and --offline was given.");
		}

		// Keeps the cache out of git without touching the repository's .gitignore.
		string cacheRoot = Path.GetDirectoryName(Path.GetDirectoryName(local)!)!;
		Directory.CreateDirectory(Path.GetDirectoryName(local)!);
		string ignore = Path.Combine(cacheRoot, ".gitignore");
		if (!File.Exists(ignore))
		{
			File.WriteAllText(ignore, "*\n");
		}

		Console.WriteLine($"Downloading {url}");
		using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
		byte[] data = http.GetByteArrayAsync(url).GetAwaiter().GetResult();
		if (base64)
		{
			// Gitiles serves file contents base64-encoded.
			data = Convert.FromBase64String(Encoding.ASCII.GetString(data));
		}

		File.WriteAllBytes(local + ".tmp", data);
		File.Move(local + ".tmp", local, true);
	}

	/// <summary>Reads the words of a source file: one per line, <c>#</c> comments, an optional value after a tab.</summary>
	private static List<string> Read(string path)
	{
		var words = new SortedSet<string>(StringComparer.Ordinal);
		foreach (string line in File.ReadLines(path, Encoding.UTF8))
		{
			string word = line.Trim().TrimStart('﻿').Trim();
			int tab = word.IndexOf('\t');
			if (tab >= 0)
			{
				word = word.Substring(0, tab);
			}

			if (word.Length == 0 || word[0] == '#')
			{
				continue;
			}

			if (word.Length > byte.MaxValue || word.Any(char.IsSurrogate))
			{
				throw new InvalidDataException($"{path}: unsupported word {word}.");
			}

			words.Add(word);
		}

		return words.ToList();
	}

	private static byte[] Encode(List<string> words, out int alphabetSize)
	{
		char[] alphabet = words.SelectMany(w => w).Distinct().OrderBy(c => c).ToArray();
		if (alphabet.Length > byte.MaxValue)
		{
			throw new InvalidDataException("Too many distinct characters for one-byte symbols.");
		}

		alphabetSize = alphabet.Length;
		var raw = new MemoryStream();
		var w = new BinaryWriter(raw);
		w.Write("SDMW"u8.ToArray());
		w.Write((byte)1);
		w.Write((byte)alphabet.Length);
		foreach (char c in alphabet)
		{
			w.Write((ushort)c);
		}

		w.Write(words.Count);
		string previous = string.Empty;
		foreach (string word in words)
		{
			int shared = 0;
			while (shared < word.Length && shared < previous.Length && word[shared] == previous[shared])
			{
				shared++;
			}

			w.Write((byte)shared);
			w.Write((byte)(word.Length - shared));
			for (int i = shared; i < word.Length; i++)
			{
				w.Write((byte)(Array.BinarySearch(alphabet, word[i]) + 1));
			}

			previous = word;
		}

		w.Flush();
		var compressed = new MemoryStream();
		using (var z = new ZLibStream(compressed, CompressionLevel.SmallestSize, leaveOpen: true))
		{
			raw.Position = 0;
			raw.CopyTo(z);
		}

		return compressed.ToArray();
	}
}
