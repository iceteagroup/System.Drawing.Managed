// Copyright (c) Ice Tea Group LLC.

using System.Globalization;

namespace DrawingCorpus;

/// <summary>
/// Command line: <c>run</c>, <c>compare</c>, <c>sbs</c> (side by side) and <c>list</c>. See docs/rewrite/HARNESS.md.
/// </summary>
internal static class Program
{
	private const string Usage = """
		DrawingCorpus <command> [options]

		  list    [--filter P] [--exclude P]
		          Prints the case ids and the count per area.
		  run     --engine LABEL [--out DIR] [--filter P] [--exclude P] [--timeout SEC] [--verbose]
		          Runs the corpus against the System.Drawing this runner was built with and writes
		          DIR/LABEL/<id>.png and DIR/LABEL/results.json (DIR defaults to ./out).
		  compare [--golden DIR/LABEL] --actual DIR/LABEL [--report DIR] [--baseline FILE] [--update-baseline] [--filter P]
		          Compares a result set against goldens; HTML report (default ./out/report); with --baseline
		          exits 1 when a listed case regresses. Without --golden: goldens/gdiplus/v1 for a result set
		          recorded on .NET 8 (System.Drawing.Common 8.0), goldens/gdiplus/v1-net9 for .NET 9,
		          goldens/gdiplus/v1-net10 for .NET 10 and later.
		  sbs     --old DIR/LABEL --new DIR/LABEL [--report DIR] [--baseline FILE] [--update-baseline] [--filter P]
		          Side by side: compares two recorded result sets (e.g. today's 4.2 build vs a later build).

		Patterns are comma separated; '*' is a wildcard; a pattern without '*' matches as an id prefix.
		""";

	private static int Main(string[] args)
	{
		CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
		CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
		CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
		if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
		{
			Console.WriteLine(Usage);
			return args.Length == 0 ? 2 : 0;
		}

		Dictionary<string, string?> options;
		try
		{
			options = ParseOptions(args.Skip(1).ToArray());
		}
		catch (ArgumentException ex)
		{
			Console.Error.WriteLine(ex.Message);
			return 2;
		}

		switch (args[0])
		{
			case "list":
				return List(options);
			case "run":
				return Run(options);
			case "compare":
				return CompareSets(options, Get(options, "golden") ?? DefaultGoldens(Get(options, "actual")), Get(options, "actual"), "golden", "ours");
			case "sbs":
				return CompareSets(options, Get(options, "old"), Get(options, "new"), "old build", "new build");
			default:
				Console.Error.WriteLine(Usage);
				return 2;
		}
	}

	private static int List(Dictionary<string, string?> options)
	{
		List<CaseDef> cases = CaseRegistry.Filter(CaseRegistry.All(), Get(options, "filter"), Get(options, "exclude"));
		foreach (CaseDef c in cases)
		{
			Console.WriteLine($"{c.Id}  {c.Width}x{c.Height}");
		}

		foreach (IGrouping<string, CaseDef> area in cases.GroupBy(c => c.Area).OrderBy(g => g.Key, StringComparer.Ordinal))
		{
			Console.WriteLine($"# {area.Key}: {area.Count()}");
		}

		Console.WriteLine($"# total: {cases.Count}");
		return 0;
	}

	private static int Run(Dictionary<string, string?> options)
	{
		string? filter = Get(options, "filter");
		string? exclude = Get(options, "exclude");
		List<CaseDef> cases = CaseRegistry.Filter(CaseRegistry.All(), filter, exclude);
		var runner = new Runner
		{
			Engine = Get(options, "engine") ?? Runner.Flavour,
			OutputRoot = Get(options, "out") ?? "out",
			Timeout = TimeSpan.FromSeconds(double.Parse(Get(options, "timeout") ?? "10", CultureInfo.InvariantCulture)),
			Verbose = options.ContainsKey("verbose"),
		};
		Console.WriteLine($"Running {cases.Count} cases as '{runner.Engine}' into {Path.GetFullPath(Path.Combine(runner.OutputRoot, runner.Engine))}");
		ResultSet set = runner.Run(cases, clean: filter == null && exclude == null);
		Runner.PrintSummary(set);

		// Exit immediately: an abandoned (timed out) script thread must not keep the process alive.
		Console.Out.Flush();
		Environment.Exit(0);
		return 0;
	}

	private static int CompareSets(Dictionary<string, string?> options, string? expected, string? actual, string expectedLabel, string actualLabel)
	{
		if (expected == null || actual == null)
		{
			Console.Error.WriteLine(Usage);
			return 2;
		}

		string report = Get(options, "report") ?? Path.Combine("out", "report");
		string? baselinePath = Get(options, "baseline");
		ResultSet expectedSet = ResultSet.Load(expected);
		ResultSet actualSet = ResultSet.Load(actual);
		expectedLabel += " (" + expectedSet.Engine + ")";
		actualLabel += " (" + actualSet.Engine + ")";
		if (expectedSet.CorpusVersion != actualSet.CorpusVersion)
		{
			Console.WriteLine($"warning: corpus versions differ ({expectedSet.CorpusVersion} vs {actualSet.CorpusVersion}); regenerate the older set.");
		}

		if (RuntimeMajor(expectedSet.Runtime) is int expectedMajor && RuntimeMajor(actualSet.Runtime) is int actualMajor
			&& GoldenSetName(expectedMajor) != GoldenSetName(actualMajor))
		{
			// The System.Drawing.Common versions differ in a few behaviours, and SDM follows the one of its target framework.
			Console.WriteLine($"warning: the sets ran on different .NET versions ({expectedSet.Runtime} vs {actualSet.Runtime}); compare a .NET 8 set with goldens/gdiplus/v1, a .NET 9 set with goldens/gdiplus/v1-net9 and a .NET 10 or later set with goldens/gdiplus/v1-net10.");
		}

		List<CaseComparison> comparisons = ResultComparer.Compare(expected, actual, report, Get(options, "filter"));
		Baseline? baseline = baselinePath != null ? Baseline.Load(baselinePath) : null;
		if (baseline != null)
		{
			foreach (CaseComparison c in comparisons)
			{
				if (baseline.TryGet(c.Id, out (double Score, int Mismatches) entry))
				{
					c.BaselineEntry = entry;
					c.Regressed = Baseline.IsRegression(c, entry);
				}
			}
		}

		Report.Write(report, comparisons, expectedLabel, actualLabel, "System.Drawing corpus: " + actualLabel + " vs " + expectedLabel);
		SortedDictionary<string, int> totals = Report.Totals(comparisons);
		Console.WriteLine($"{comparisons.Count} cases: " + string.Join(", ", totals.Select(t => t.Key + " " + t.Value)));
		foreach (IGrouping<string, CaseComparison> area in comparisons.GroupBy(c => c.Area).OrderBy(g => g.Key, StringComparer.Ordinal))
		{
			Console.WriteLine($"  {area.Key,-14} {area.Count(),5} cases  match {area.Count(c => c.Verdict == "match"),5}  differ {area.Count(c => c.Verdict == "differ"),5}  mean score {area.Average(c => c.Score),7:0.000}%  value mismatches {area.Sum(c => c.MismatchCount),5}");
		}

		foreach (CaseComparison c in comparisons.Where(c => c.Regressed))
		{
			Console.WriteLine($"REGRESSED {c.Id}: score {c.Score:0.###}% (max {c.BaselineEntry!.Value.Score:0.##}), mismatches {c.MismatchCount} (max {c.BaselineEntry!.Value.Mismatches})");
		}

		Console.WriteLine("Report: " + Path.GetFullPath(Path.Combine(report, "index.html")));
		if (baseline != null && options.ContainsKey("update-baseline"))
		{
			(int added, int tightened) = baseline.Update(comparisons.Where(c => c.Expected != null && c.Actual != null));
			baseline.Save(baselinePath!);
			Console.WriteLine($"Baseline {baselinePath}: {added} added, {tightened} tightened.");
			return 0;
		}

		return comparisons.Any(c => c.Regressed) ? 1 : 0;
	}

	/// <summary>
	/// Returns the golden set that matches a result set (see <see cref="GoldenSetName"/>), found above the current
	/// directory or the runner; <see langword="null"/> when there is none.
	/// </summary>
	/// <param name="actual">The folder of the result set.</param>
	/// <returns>The folder of the golden set, or <see langword="null"/>.</returns>
	private static string? DefaultGoldens(string? actual)
	{
		if (actual == null || !File.Exists(Path.Combine(actual, "results.json")))
		{
			return null;
		}

		string name = GoldenSetName(RuntimeMajor(ResultSet.Load(actual).Runtime));
		foreach (string start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
		{
			for (DirectoryInfo? dir = new(start); dir != null; dir = dir.Parent)
			{
				foreach (string candidate in new[] { Path.Combine(dir.FullName, "goldens", "gdiplus", name), Path.Combine(dir.FullName, "tests", "System.Drawing.Corpus", "goldens", "gdiplus", name) })
				{
					if (File.Exists(Path.Combine(candidate, "results.json")))
					{
						Console.WriteLine("Goldens: " + candidate);
						return candidate;
					}
				}
			}
		}

		return null;
	}

	/// <summary>
	/// Returns the name of the golden set for a .NET major version: <c>v1</c> (System.Drawing.Common 8.0 on .NET 8),
	/// <c>v1-net9</c> (9.0 on .NET 9) or <c>v1-net10</c> (10.0 on .NET 10, and .NET 11 and later: System.Drawing.Common
	/// 11.0 gives the same values and images as 10.0).
	/// </summary>
	/// <param name="major">The major version; <see langword="null"/> when unknown (taken as .NET 8).</param>
	/// <returns>The folder name of the golden set.</returns>
	private static string GoldenSetName(int? major) => major switch
	{
		>= 10 => "v1-net10",
		9 => "v1-net9",
		_ => "v1",
	};

	/// <summary>Returns the major version of a runtime description such as ".NET 9.0.23", or <see langword="null"/>.</summary>
	/// <param name="runtime">The description.</param>
	/// <returns>The major version, or <see langword="null"/>.</returns>
	private static int? RuntimeMajor(string runtime)
	{
		string[] words = runtime.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		return words.Length >= 2 && words[0] == ".NET" && int.TryParse(words[1].Split('.')[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int major) ? major : null;
	}

	private static Dictionary<string, string?> ParseOptions(string[] args)
	{
		var options = new Dictionary<string, string?>(StringComparer.Ordinal);
		for (int i = 0; i < args.Length; i++)
		{
			if (!args[i].StartsWith("--", StringComparison.Ordinal))
			{
				throw new ArgumentException("Unexpected argument: " + args[i]);
			}

			string name = args[i][2..];
			string? value = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[++i] : null;
			options[name] = value;
		}

		return options;
	}

	private static string? Get(Dictionary<string, string?> options, string name) => options.TryGetValue(name, out string? v) ? v : null;
}
