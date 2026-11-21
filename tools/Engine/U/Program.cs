// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Unicode;
using System.Globalization;
using System.Net.Http;
using System.Text;

namespace System.Drawing.Engine.Tools.Unicode;

/// <summary>
/// Generates the engine's Unicode property tables (three-stage tries as C# <c>ReadOnlySpan&lt;byte&gt;</c> data) from
/// the Unicode Character Database. Usage:
/// <c>dotnet run --project tools/Engine/U -- [--version 18.0.0] [--cache dir] [--out dir] [--offline] [--no-script-class]</c>.
/// Also regenerates the public <c>System.Drawing.Text.ScriptClass</c> enum and its map from <c>UnicodeScript</c>
/// (see <see cref="ScriptClassGenerator"/>).
/// </summary>
internal static class Program
{
	/// <summary>The number of code points.</summary>
	private const int CodeSpace = 0x110000;

	private static readonly string[] Files =
	{
		"UnicodeData.txt",
		"extracted/DerivedBidiClass.txt",
		"extracted/DerivedGeneralCategory.txt",
		"BidiBrackets.txt",
		"BidiMirroring.txt",
		"LineBreak.txt",
		"EastAsianWidth.txt",
		"Scripts.txt",
		"ScriptExtensions.txt",
		"auxiliary/GraphemeBreakProperty.txt",
		"auxiliary/WordBreakProperty.txt",
		"emoji/emoji-data.txt",
		"DerivedCoreProperties.txt",
		"PropertyValueAliases.txt",
		"DerivedNormalizationProps.txt",
	};

	private static Dictionary<string, List<string[]>> aliases = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Entry point.</summary>
	public static int Main(string[] args)
	{
		string version = "18.0.0";
		string? cache = null;
		string? output = null;
		bool offline = false;
		bool scriptClass = true;
		for (int i = 0; i < args.Length; i++)
		{
			switch (args[i])
			{
				case "--version": version = args[++i]; break;
				case "--cache": cache = args[++i]; break;
				case "--out": output = args[++i]; break;
				case "--offline": offline = true; break;
				case "--no-script-class": scriptClass = false; break;
				default:
					Console.Error.WriteLine($"Unknown argument {args[i]}");
					return 1;
			}
		}

		string root = FindRepositoryRoot();
		cache ??= Path.Combine(root, "tests", ".cache", "unicode", version, "ucd");
		output ??= Path.Combine(root, "NET", "System", "Drawing", "Engine", "Text", "Unicode");
		string scriptClassFile = Path.Combine(root, "Shared", "System", "Drawing", "Text", "ScriptClass.cs");
		string scriptClassMapFile = Path.Combine(root, "NET", "System", "Drawing", "Text", "ScriptClassMap.g.cs");

		try
		{
			Download(version, cache, offline);
		}
		catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException)
		{
			Console.Error.WriteLine($"Cannot download the UCD {version} (network unavailable?): {e.Message}");
			return 2;
		}

		Generate(version, cache, output, scriptClass ? scriptClassFile : null, scriptClassMapFile);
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

	private static void Download(string version, string cache, bool offline)
	{
		// Keeps the cache out of git without touching the repository's .gitignore.
		string cacheRoot = Path.GetFullPath(Path.Combine(cache, "..", "..", ".."));
		Directory.CreateDirectory(cacheRoot);
		string ignore = Path.Combine(cacheRoot, ".gitignore");
		if (!File.Exists(ignore))
		{
			File.WriteAllText(ignore, "*\n");
		}

		using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
		foreach (string file in Files)
		{
			string local = Path.Combine(cache, file);
			if (File.Exists(local))
			{
				continue;
			}

			if (offline)
			{
				throw new IOException($"{local} is missing and --offline was given.");
			}

			string url = $"https://www.unicode.org/Public/{version}/ucd/{file}";
			Console.WriteLine($"Downloading {url}");
			byte[] data = http.GetByteArrayAsync(url).GetAwaiter().GetResult();
			Directory.CreateDirectory(Path.GetDirectoryName(local)!);
			File.WriteAllBytes(local + ".tmp", data);
			File.Move(local + ".tmp", local, true);
		}
	}

	private static void Generate(string version, string cache, string output, string? scriptClassFile, string? scriptClassMapFile)
	{
		string F(string name) => Path.Combine(cache, name);

		LoadAliases(F("PropertyValueAliases.txt"));

		// General category and East Asian width.
		byte[] gc = Fill((byte)UnicodeCategory.OtherNotAssigned);
		LoadProperty(F("extracted/DerivedGeneralCategory.txt"), null, v => (byte)MapGeneralCategory(v), gc);
		byte[] eaw = Fill((byte)EastAsianWidth.Neutral);
		LoadProperty(F("EastAsianWidth.txt"), null, v => (byte)Map<EastAsianWidth>("ea", v), eaw);

		// Bidi.
		byte[] bc = Fill((byte)BidiClass.L);
		LoadProperty(F("extracted/DerivedBidiClass.txt"), null, v => (byte)Map<BidiClass>("bc", v), bc);
		byte[] mirrored = new byte[CodeSpace];
		foreach (string[] f in UnicodeDataRows(F("UnicodeData.txt")))
		{
			if (f[9] == "Y")
			{
				mirrored[int.Parse(f[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture)] = 1;
			}
		}

		byte[] bpt = new byte[CodeSpace];
		int[] bpb = new int[CodeSpace];
		foreach (string[] f in DataRows(F("BidiBrackets.txt")))
		{
			int cp = ParseCodePoint(f[0]);
			bpb[cp] = ParseCodePoint(f[1]);
			bpt[cp] = (byte)Map<BidiPairedBracketType>("bpt", f[2]);
		}

		int[] bmg = new int[CodeSpace];
		foreach (string[] f in DataRows(F("BidiMirroring.txt")))
		{
			bmg[ParseCodePoint(f[0])] = ParseCodePoint(f[1]);
		}

		for (int cp = 0; cp < CodeSpace; cp++)
		{
			if (bpt[cp] != 0 && bpb[cp] != bmg[cp])
			{
				throw new InvalidDataException($"U+{cp:X4}: Bidi_Paired_Bracket differs from Bidi_Mirroring_Glyph; the engine assumes they are equal.");
			}
		}

		// Line breaking.
		byte[] lb = Fill((byte)LineBreakClass.XX);
		LoadProperty(F("LineBreak.txt"), null, v => (byte)Map<LineBreakClass>("lb", v), lb);

		// Segmentation.
		byte[] extPict = new byte[CodeSpace];
		LoadProperty(F("emoji/emoji-data.txt"), "Extended_Pictographic", _ => 1, extPict);
		byte[] emojiPresentation = new byte[CodeSpace];
		LoadProperty(F("emoji/emoji-data.txt"), "Emoji_Presentation", _ => 1, emojiPresentation);
		byte[] gcb = Fill((byte)GraphemeClusterBreak.Other);
		LoadProperty(F("auxiliary/GraphemeBreakProperty.txt"), null, v => (byte)Map<GraphemeClusterBreak>("GCB", v), gcb);
		byte[] incb = Fill((byte)IndicConjunctBreak.None);
		LoadProperty(F("DerivedCoreProperties.txt"), "InCB", v => (byte)Map<IndicConjunctBreak>("InCB", v), incb);
		byte[] wb = Fill((byte)WordBreakProperty.Other);
		LoadProperty(F("auxiliary/WordBreakProperty.txt"), null, v => (byte)Map<WordBreakProperty>("WB", v), wb);

		// Scripts.
		List<string[]> scripts = BuildScriptList();
		var scriptByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < scripts.Count; i++)
		{
			foreach (string name in scripts[i])
			{
				scriptByName[Normalize(name)] = i;
			}
		}

		if (scripts.Count > 255)
		{
			throw new InvalidDataException("More than 255 scripts: the script table needs wider values.");
		}

		byte[] sc = Fill(0);
		LoadProperty(F("Scripts.txt"), null, v => (byte)scriptByName[Normalize(v)], sc);

		byte[] scxIndex = new byte[CodeSpace];
		var scxSets = new List<byte[]>();
		var scxIds = new Dictionary<string, int>();
		foreach (string[] f in DataRows(F("ScriptExtensions.txt")))
		{
			byte[] set = f[1].Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(s => (byte)scriptByName[Normalize(s)]).ToArray();
			string key = string.Join(",", set);
			if (!scxIds.TryGetValue(key, out int id))
			{
				scxSets.Add(set);
				id = scxSets.Count;
				scxIds.Add(key, id);
			}

			if (id > 255)
			{
				throw new InvalidDataException("More than 255 script extension sets.");
			}

			ParseRange(f[0], out int first, out int last);
			for (int cp = first; cp <= last; cp++)
			{
				scxIndex[cp] = (byte)id;
			}
		}

		// Mirroring glyph deltas.
		var deltas = new List<int> { 0 };
		byte[] mirrorIndex = new byte[CodeSpace];
		for (int cp = 0; cp < CodeSpace; cp++)
		{
			if (bmg[cp] != 0)
			{
				int delta = bmg[cp] - cp;
				int id = deltas.IndexOf(delta);
				if (id < 0)
				{
					deltas.Add(delta);
					id = deltas.Count - 1;
				}

				mirrorIndex[cp] = checked((byte)id);
			}
		}

		// Packed tries.
		byte[] gcEaw = new byte[CodeSpace];
		byte[] bidi = new byte[CodeSpace];
		byte[] lineBreak = new byte[CodeSpace];
		byte[] grapheme = new byte[CodeSpace];
		for (int cp = 0; cp < CodeSpace; cp++)
		{
			gcEaw[cp] = (byte)(gc[cp] | (eaw[cp] << 5));
			bidi[cp] = (byte)(bc[cp] | (mirrored[cp] << 5) | (bpt[cp] << 6));
			lineBreak[cp] = (byte)(lb[cp] | (emojiPresentation[cp] << 6) | (extPict[cp] << 7));
			grapheme[cp] = (byte)(gcb[cp] | (incb[cp] << 4) | (extPict[cp] << 6));
		}

		var sb = new StringBuilder();
		sb.Append("// Copyright (c) Ice Tea Group LLC.\n\n");
		sb.Append("// <auto-generated>\n");
		sb.Append($"// Generated by tools/Engine/U from the Unicode Character Database {version} (Unicode License v3, see\n");
		sb.Append("// LICENSE-UNICODE.md). Do not edit: regenerate with `dotnet run --project tools/Engine/U`.\n");
		sb.Append("// </auto-generated>\n\n");
		sb.Append("namespace System.Drawing.Engine.Text.Unicode;\n\n");
		sb.Append("/// <summary>Generated Unicode property tables (three-stage tries).</summary>\n");
		sb.Append("internal static partial class UnicodeTables\n{\n");
		sb.Append($"\t/// <summary>The version of the Unicode Character Database the tables were generated from.</summary>\n");
		sb.Append($"\tinternal const string UnicodeVersion = \"{version}\";\n");

		int total = 0;
		total += EmitTrie(sb, "GcEaw", "General_Category (bits 0-4, UnicodeCategory) and East_Asian_Width (bits 5-7)", gcEaw);
		total += EmitTrie(sb, "Bidi", "Bidi_Class (bits 0-4), Bidi_Mirrored (bit 5) and Bidi_Paired_Bracket_Type (bits 6-7)", bidi);
		total += EmitTrie(sb, "LineBreak", "Line_Break (bits 0-5), Emoji_Presentation (bit 6) and Extended_Pictographic (bit 7)", lineBreak);
		total += EmitTrie(sb, "Grapheme", "Grapheme_Cluster_Break (bits 0-3), Indic_Conjunct_Break (bits 4-5) and Extended_Pictographic (bit 6)", grapheme);
		total += EmitTrie(sb, "WordBreak", "Word_Break", wb);
		total += EmitTrie(sb, "Script", "Script", sc);
		total += EmitTrie(sb, "ScriptExtensionSet", "Script_Extensions set number (0 = the Script value alone)", scxIndex);
		total += EmitTrie(sb, "Mirror", "index into MirrorDeltas (0 = no Bidi_Mirroring_Glyph)", mirrorIndex);

		var deltaBytes = new List<byte>();
		foreach (int d in deltas)
		{
			deltaBytes.AddRange(BitConverter.GetBytes(d));
		}

		EmitSpan(sb, "MirrorDeltas", "Bidi_Mirroring_Glyph minus the code point, as little-endian Int32 values", deltaBytes);
		total += deltaBytes.Count;

		var offsets = new List<byte>();
		var data = new List<byte>();
		foreach (byte[] set in scxSets)
		{
			offsets.AddRange(BitConverter.GetBytes((ushort)data.Count));
			data.AddRange(set);
		}

		offsets.AddRange(BitConverter.GetBytes((ushort)data.Count));
		EmitSpan(sb, "ScriptExtensionOffsets", "Start of each Script_Extensions set (1-based set number - 1) in ScriptExtensionData, little-endian UInt16, plus the end", offsets);
		EmitSpan(sb, "ScriptExtensionData", "The scripts of each Script_Extensions set", data);
		EmitSpan(sb, "ScriptIdentity", "The values 0..N-1, so one script can be returned as a span", Enumerable.Range(0, scripts.Count).Select(i => (byte)i).ToList());
		total += offsets.Count + data.Count + scripts.Count;

		sb.Append("\n\t/// <summary>The ISO 15924 code of each <see cref=\"UnicodeScript\"/>, four characters per script.</summary>\n");
		sb.Append("\tinternal const string ScriptCodes =\n");
		for (int i = 0; i < scripts.Count; i += 24)
		{
			string chunk = string.Concat(scripts.Skip(i).Take(24).Select(s => s[0]));
			sb.Append($"\t\t\"{chunk}\"{(i + 24 >= scripts.Count ? ";" : " +")}\n");
		}

		sb.Append("}\n");
		WriteFile(Path.Combine(output, "UnicodeTables.g.cs"), sb.ToString());

		// The script enum.
		var se = new StringBuilder();
		se.Append("// Copyright (c) Ice Tea Group LLC.\n\n");
		se.Append("// <auto-generated>\n");
		se.Append($"// Generated by tools/Engine/U from PropertyValueAliases.txt of the Unicode Character Database {version}.\n");
		se.Append("// </auto-generated>\n\n");
		se.Append("namespace System.Drawing.Engine.Text.Unicode;\n\n");
		se.Append("/// <summary>The Script property (UAX #24); the ISO 15924 code is in <see cref=\"UnicodeTables.ScriptCodes\"/>.</summary>\n");
		se.Append("internal enum UnicodeScript : byte\n{\n");
		for (int i = 0; i < scripts.Count; i++)
		{
			if (i > 0)
			{
				se.Append('\n');
			}

			se.Append($"\t/// <summary>{scripts[i][1]} ({scripts[i][0]}).</summary>\n");
			se.Append($"\t{scripts[i][1].Replace("_", string.Empty, StringComparison.Ordinal)},\n");
		}

		se.Append("}\n");
		WriteFile(Path.Combine(output, "UnicodeScript.g.cs"), se.ToString());

		WriteCompositions(version, F("UnicodeData.txt"), F("DerivedNormalizationProps.txt"), output);

		if (scriptClassFile != null)
		{
			ScriptClassGenerator.Generate(version, scripts, scriptClassFile, scriptClassMapFile!);
		}

		Console.WriteLine($"UCD {version}: {scripts.Count} scripts, {scxSets.Count} script extension sets, {deltas.Count - 1} mirror deltas, {total} bytes of table data.");
	}

	/// <summary>
	/// Writes <c>UnicodeComposition.g.cs</c>: the canonical compositions of two code points (the canonical
	/// decompositions of UnicodeData.txt into two code points, without the Full_Composition_Exclusion ones), sorted by
	/// the pair. Hangul syllables compose algorithmically and are not listed.
	/// </summary>
	private static void WriteCompositions(string version, string unicodeData, string normalizationProps, string output)
	{
		var excluded = new HashSet<int>();
		foreach (string[] f in DataRows(normalizationProps))
		{
			if (f.Length >= 2 && f[1] == "Full_Composition_Exclusion")
			{
				string[] range = f[0].Split("..");
				int first = int.Parse(range[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
				int last = range.Length > 1 ? int.Parse(range[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture) : first;
				for (int cp = first; cp <= last; cp++)
				{
					excluded.Add(cp);
				}
			}
		}

		var pairs = new SortedDictionary<long, int>();
		foreach (string[] f in UnicodeDataRows(unicodeData))
		{
			string decomposition = f[5];
			if (decomposition.Length == 0 || decomposition[0] == '<')
			{
				continue;
			}

			string[] parts = decomposition.Split(' ');
			int composite = int.Parse(f[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
			if (parts.Length != 2 || excluded.Contains(composite))
			{
				continue;
			}

			long a = int.Parse(parts[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
			long b = int.Parse(parts[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
			pairs.Add((a << 21) | b, composite);
		}

		var sb = new StringBuilder();
		sb.Append("// Copyright (c) Ice Tea Group LLC.\n\n");
		sb.Append("// <auto-generated>\n");
		sb.Append($"// Generated by tools/Engine/U from the Unicode Character Database {version} (Unicode License v3, see\n");
		sb.Append("// LICENSE-UNICODE.md). Do not edit: regenerate with `dotnet run --project tools/Engine/U`.\n");
		sb.Append("// </auto-generated>\n\n");
		sb.Append("namespace System.Drawing.Engine.Text.Unicode;\n\n");
		sb.Append("/// <summary>The canonical compositions of two code points (Hangul syllables excepted).</summary>\n");
		sb.Append("internal static partial class UnicodeComposition\n{\n");
		sb.Append("\t/// <summary>The pairs (first code point &lt;&lt; 21 | second), ascending.</summary>\n");
		sb.Append("\tprivate static readonly long[] Pairs =\n\t[\n");
		AppendValues(sb, pairs.Keys.Select(k => "0x" + k.ToString("X", CultureInfo.InvariantCulture)));
		sb.Append("\t];\n\n");
		sb.Append("\t/// <summary>The composite of each pair.</summary>\n");
		sb.Append("\tprivate static readonly int[] Composites =\n\t[\n");
		AppendValues(sb, pairs.Values.Select(v => "0x" + v.ToString("X4", CultureInfo.InvariantCulture)));
		sb.Append("\t];\n}\n");
		WriteFile(Path.Combine(output, "UnicodeComposition.g.cs"), sb.ToString());

		static void AppendValues(StringBuilder sb, IEnumerable<string> values)
		{
			string[] all = values.ToArray();
			for (int i = 0; i < all.Length; i += 8)
			{
				sb.Append("\t\t").Append(string.Join(", ", all.Skip(i).Take(8))).Append(",\n");
			}
		}
	}

	private static void WriteFile(string path, string text)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, text, new UTF8Encoding(false));
		Console.WriteLine($"Wrote {path}");
	}

	private static byte[] Fill(byte value)
	{
		byte[] a = new byte[CodeSpace];
		Array.Fill(a, value);
		return a;
	}

	// ---- Parsing --------------------------------------------------------------------------------------------------

	private static IEnumerable<string[]> DataRows(string path)
	{
		foreach (string line in File.ReadLines(path))
		{
			int hash = line.IndexOf('#');
			string data = (hash >= 0 ? line.Substring(0, hash) : line).Trim();
			if (data.Length == 0)
			{
				continue;
			}

			yield return data.Split(';').Select(s => s.Trim()).ToArray();
		}
	}

	private static IEnumerable<string[]> MissingRows(string path)
	{
		const string Prefix = "# @missing:";
		foreach (string line in File.ReadLines(path))
		{
			if (line.StartsWith(Prefix, StringComparison.Ordinal))
			{
				yield return line.Substring(Prefix.Length).Split(';').Select(s => s.Trim()).ToArray();
			}
		}
	}

	private static IEnumerable<string[]> UnicodeDataRows(string path)
	{
		foreach (string line in File.ReadLines(path))
		{
			if (line.Length > 0)
			{
				yield return line.Split(';');
			}
		}
	}

	/// <summary>
	/// Loads a "code point range ; [property ;] value" file: first the <c>@missing</c> defaults in file order (later lines
	/// override earlier ones, per UAX #44 section 4.2.10), then the explicit data lines.
	/// </summary>
	private static void LoadProperty(string path, string? property, Func<string, byte> map, byte[] target)
	{
		int valueField = property == null ? 1 : 2;
		foreach (string[] f in MissingRows(path))
		{
			if (property != null && (f.Length < 3 || !string.Equals(f[1], property, StringComparison.Ordinal)))
			{
				continue;
			}

			if (property == null && f.Length != 2)
			{
				continue;
			}

			ParseRange(f[0], out int first, out int last);
			byte value = map(f[valueField]);
			for (int cp = first; cp <= last; cp++)
			{
				target[cp] = value;
			}
		}

		foreach (string[] f in DataRows(path))
		{
			if (property != null && !string.Equals(f[1], property, StringComparison.Ordinal))
			{
				continue;
			}

			ParseRange(f[0], out int first, out int last);
			byte value = map(valueField < f.Length ? f[valueField] : string.Empty);
			for (int cp = first; cp <= last; cp++)
			{
				target[cp] = value;
			}
		}
	}

	private static int ParseCodePoint(string s) => int.Parse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture);

	private static void ParseRange(string s, out int first, out int last)
	{
		int dots = s.IndexOf("..", StringComparison.Ordinal);
		if (dots < 0)
		{
			first = last = ParseCodePoint(s);
		}
		else
		{
			first = ParseCodePoint(s.Substring(0, dots));
			last = ParseCodePoint(s.Substring(dots + 2));
		}

		if (first < 0 || last >= CodeSpace || first > last)
		{
			throw new InvalidDataException($"Bad range {s}");
		}
	}

	private static void LoadAliases(string path)
	{
		aliases = new Dictionary<string, List<string[]>>(StringComparer.OrdinalIgnoreCase);
		foreach (string[] f in DataRows(path))
		{
			if (!aliases.TryGetValue(f[0], out var list))
			{
				aliases[f[0]] = list = new List<string[]>();
			}

			list.Add(f.Skip(1).ToArray());
		}
	}

	/// <summary>Loose matching per UAX #44-LM3: ignore case, whitespace, underscores and hyphens.</summary>
	private static string Normalize(string s)
	{
		var sb = new StringBuilder(s.Length);
		foreach (char c in s)
		{
			if (c != '_' && c != ' ' && c != '-')
			{
				sb.Append(char.ToLowerInvariant(c));
			}
		}

		return sb.ToString();
	}

	private static readonly Dictionary<string, object> MapCache = new();

	private static T Map<T>(string property, string value)
		where T : struct, Enum
	{
		string key = typeof(T).Name + "|" + value;
		if (MapCache.TryGetValue(key, out object? cached))
		{
			return (T)cached;
		}

		string n = Normalize(value);
		string[] row = aliases[property].FirstOrDefault(r => r.Any(a => Normalize(a) == n)) ?? new[] { value };
		foreach (T member in Enum.GetValues<T>())
		{
			string m = Normalize(member.ToString());
			if (row.Any(a => Normalize(a) == m))
			{
				MapCache[key] = member;
				return member;
			}
		}

		throw new InvalidDataException($"The {property} value '{value}' has no member in {typeof(T).Name}: add it and update the algorithms.");
	}

	private static UnicodeCategory MapGeneralCategory(string value)
	{
		return value switch
		{
			"Lu" => UnicodeCategory.UppercaseLetter,
			"Ll" => UnicodeCategory.LowercaseLetter,
			"Lt" => UnicodeCategory.TitlecaseLetter,
			"Lm" => UnicodeCategory.ModifierLetter,
			"Lo" => UnicodeCategory.OtherLetter,
			"Mn" => UnicodeCategory.NonSpacingMark,
			"Mc" => UnicodeCategory.SpacingCombiningMark,
			"Me" => UnicodeCategory.EnclosingMark,
			"Nd" => UnicodeCategory.DecimalDigitNumber,
			"Nl" => UnicodeCategory.LetterNumber,
			"No" => UnicodeCategory.OtherNumber,
			"Zs" => UnicodeCategory.SpaceSeparator,
			"Zl" => UnicodeCategory.LineSeparator,
			"Zp" => UnicodeCategory.ParagraphSeparator,
			"Cc" => UnicodeCategory.Control,
			"Cf" => UnicodeCategory.Format,
			"Cs" => UnicodeCategory.Surrogate,
			"Co" => UnicodeCategory.PrivateUse,
			"Pc" => UnicodeCategory.ConnectorPunctuation,
			"Pd" => UnicodeCategory.DashPunctuation,
			"Ps" => UnicodeCategory.OpenPunctuation,
			"Pe" => UnicodeCategory.ClosePunctuation,
			"Pi" => UnicodeCategory.InitialQuotePunctuation,
			"Pf" => UnicodeCategory.FinalQuotePunctuation,
			"Po" => UnicodeCategory.OtherPunctuation,
			"Sm" => UnicodeCategory.MathSymbol,
			"Sc" => UnicodeCategory.CurrencySymbol,
			"Sk" => UnicodeCategory.ModifierSymbol,
			"So" => UnicodeCategory.OtherSymbol,
			"Cn" => UnicodeCategory.OtherNotAssigned,
			_ => throw new InvalidDataException($"Unknown General_Category {value}"),
		};
	}

	/// <summary>
	/// Returns [short, long] names of every script in the order of the <c>UnicodeScript</c> enum: Unknown (Zzzz) first,
	/// so that <c>default(UnicodeScript)</c> is Unknown, then every other <c>sc</c> line in the order of
	/// PropertyValueAliases.txt.
	/// </summary>
	private static List<string[]> BuildScriptList()
	{
		var rows = aliases["sc"].Select(r => new[] { r[0], r[1] }).ToList();
		var result = rows.Where(r => r[0] == "Zzzz").ToList();
		if (result.Count != 1)
		{
			throw new InvalidDataException("PropertyValueAliases.txt has no single sc=Zzzz line.");
		}

		result.AddRange(rows.Where(r => r[0] != "Zzzz"));
		return result;
	}

	// ---- Tries ----------------------------------------------------------------------------------------------------

	/// <summary>Builds the smallest three-stage trie over <paramref name="values"/> and emits it; returns its size.</summary>
	private static int EmitTrie(StringBuilder sb, string name, string description, byte[] values)
	{
		int bestSize = int.MaxValue;
		(int Shift1, int Shift2, ushort[] Index1, ushort[] Index2, byte[] Leaves) best = (0, 0, Array.Empty<ushort>(), Array.Empty<ushort>(), Array.Empty<byte>());
		for (int shift2 = 3; shift2 <= 9; shift2++)
		{
			// Stage 3: unique leaf blocks.
			int leafSize = 1 << shift2;
			var leafIds = new Dictionary<string, int>();
			var leaves = new List<byte>();
			int[] blockLeaf = new int[CodeSpace >> shift2];
			for (int b = 0; b < blockLeaf.Length; b++)
			{
				string key = Convert.ToBase64String(values, b << shift2, leafSize);
				if (!leafIds.TryGetValue(key, out int id))
				{
					id = leafIds.Count;
					leafIds.Add(key, id);
					leaves.AddRange(new ArraySegment<byte>(values, b << shift2, leafSize));
				}

				blockLeaf[b] = id;
			}

			for (int shift1 = 1; shift1 + shift2 <= 16; shift1++)
			{
				// Stage 2: unique blocks of leaf numbers.
				int midSize = 1 << shift1;
				var midIds = new Dictionary<string, int>();
				var index2 = new List<ushort>();
				ushort[] index1 = new ushort[blockLeaf.Length >> shift1];
				for (int m = 0; m < index1.Length; m++)
				{
					string key = string.Join(",", blockLeaf.Skip(m << shift1).Take(midSize));
					if (!midIds.TryGetValue(key, out int id))
					{
						id = midIds.Count;
						midIds.Add(key, id);
						for (int k = 0; k < midSize; k++)
						{
							index2.Add(checked((ushort)blockLeaf[(m << shift1) + k]));
						}
					}

					index1[m] = checked((ushort)id);
				}

				int size = (index1.Length * 2) + (index2.Count * 2) + leaves.Count;
				if (size < bestSize)
				{
					bestSize = size;
					best = (shift1, shift2, index1, index2.ToArray(), leaves.ToArray());
				}
			}
		}

		// Verify.
		for (int cp = 0; cp < CodeSpace; cp++)
		{
			int i1 = best.Index1[cp >> (best.Shift1 + best.Shift2)];
			int i2 = best.Index2[(i1 << best.Shift1) + ((cp >> best.Shift2) & ((1 << best.Shift1) - 1))];
			if (best.Leaves[(i2 << best.Shift2) + (cp & ((1 << best.Shift2) - 1))] != values[cp])
			{
				throw new InvalidOperationException($"Trie {name} is wrong at U+{cp:X4}");
			}
		}

		sb.Append($"\n\t// {name}: {description}. {bestSize} bytes.\n");
		sb.Append($"\tprivate const int {name}Shift1 = {best.Shift1};\n");
		sb.Append($"\tprivate const int {name}Shift2 = {best.Shift2};\n");
		EmitSpan(sb, name + "Index1", $"Stage 1 of the {name} trie: stage 2 block per 2^{best.Shift1 + best.Shift2} code points (UInt16 LE)", best.Index1.SelectMany(BitConverter.GetBytes).ToList());
		EmitSpan(sb, name + "Index2", $"Stage 2 of the {name} trie: leaf block per 2^{best.Shift2} code points (UInt16 LE)", best.Index2.SelectMany(BitConverter.GetBytes).ToList());
		EmitSpan(sb, name + "Leaves", $"Stage 3 of the {name} trie: the values", best.Leaves.ToList());
		sb.Append($"\n\t/// <summary>Looks up the {name} value of a code point (0..10FFFF).</summary>\n");
		sb.Append($"\t[global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]\n");
		sb.Append($"\tinternal static byte Get{name}(int codePoint) => UnicodeTrie.Get({name}Index1, {name}Index2, {name}Leaves, codePoint, {name}Shift1, {name}Shift2);\n");
		Console.WriteLine($"{name}: shifts {best.Shift1}/{best.Shift2}, {bestSize} bytes");
		return bestSize;
	}

	private static void EmitSpan(StringBuilder sb, string name, string description, IList<byte> bytes)
	{
		sb.Append($"\n\t/// <summary>{description}.</summary>\n");
		sb.Append($"\tinternal static ReadOnlySpan<byte> {name} => new byte[]\n\t{{\n");
		var line = new StringBuilder();
		foreach (byte b in bytes)
		{
			string item = b.ToString(CultureInfo.InvariantCulture) + ",";
			if (line.Length + item.Length > 116)
			{
				sb.Append("\t\t").Append(line.ToString().TrimEnd()).Append('\n');
				line.Clear();
			}

			line.Append(item);
		}

		if (line.Length > 0)
		{
			sb.Append("\t\t").Append(line.ToString().TrimEnd()).Append('\n');
		}

		sb.Append("\t};\n");
	}
}
