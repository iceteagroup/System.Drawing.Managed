// Copyright (c) Ice Tea Group LLC.

using System.Formats.Tar;
using System.IO.Compression;
using System.Drawing.Svg.Tests.Infrastructure;
using System.Text.Json;
using Xunit;

namespace System.Drawing.Svg.Tests.Conformance;

public sealed class HarnessTests : IDisposable
{
	private readonly string temp = Path.Combine(Path.GetTempPath(), "svg-h-" + Guid.NewGuid().ToString("N"));

	public HarnessTests()
	{
		Directory.CreateDirectory(this.temp);
	}

	public void Dispose()
	{
		try
		{
			Directory.Delete(this.temp, recursive: true);
		}
		catch (IOException)
		{
		}
	}

	[Theory]
	[InlineData("animate-elem-02-t", true)]
	[InlineData("interact-cursor-01-f", true)]
	[InlineData("script-handle-01-b", true)]
	[InlineData("types-dom-01-b", true)]
	[InlineData("struct-dom-01-b", true)]
	[InlineData("fonts-glyph-02-t", true)]
	[InlineData("fonts-elem-01-t", true)]
	[InlineData("color-prof-01-f", true)]
	[InlineData("masking-path-12-f", true)]
	[InlineData("shapes-rect-01-t", false)]
	[InlineData("types-basic-01-f", false)]
	[InlineData("struct-use-01-t", false)]
	[InlineData("masking-path-1-b", false)]
	public void ExclusionsMatchPrefixesAndNames(string name, bool excluded)
	{
		Assert.Equal(excluded, W3CExclusions.GetReason(name) != null);
	}

	[Fact]
	public void EveryExclusionHasAReason()
	{
		var seen = new HashSet<string>(StringComparer.Ordinal);
		foreach ((string pattern, string reason) in W3CExclusions.Entries)
		{
			Assert.False(string.IsNullOrWhiteSpace(reason), pattern);
			Assert.True(seen.Add(pattern), "duplicate " + pattern);
		}
	}

	[Fact]
	public void BaselineParsesIgnoresCommentsAndRoundTrips()
	{
		W3CBaseline baseline = W3CBaseline.Parse("# comment\n\nshapes-rect-01-t 0.25\r\nbad line\npaths-data-01-t\t1.5\nnegative -1\n");
		Assert.Equal(2, baseline.Entries.Count);
		Assert.True(baseline.TryGetMax("shapes-rect-01-t", out double max));
		Assert.Equal(0.25, max);
		W3CBaseline again = W3CBaseline.Parse(baseline.ToText());
		Assert.Equal(baseline.Entries, again.Entries);
		Assert.StartsWith("#", baseline.ToText());
	}

	[Fact]
	public void BaselineUpdateOnlyAddsPassingTestsAndTightens()
	{
		W3CBaseline baseline = W3CBaseline.Parse("a 1.00\nb 0.50\nc 0.30\n");
		(int added, int tightened) = baseline.Update(new[]
		{
			Result("a", W3CStatus.Pass, 0.10),   // tightened to 0.15
			Result("b", W3CStatus.Fail, 4.00),   // never loosened
			Result("c", W3CStatus.Crash, null),  // kept
			Result("d", W3CStatus.Pass, 0.20),   // added
			Result("e", W3CStatus.Fail, 3.00),   // not added
			Result("f", W3CStatus.Timeout, null), // not added
		});

		Assert.Equal(1, added);
		Assert.Equal(1, tightened);
		Assert.Equal(0.15, baseline.Entries["a"], 6);
		Assert.Equal(0.50, baseline.Entries["b"], 6);
		Assert.Equal(0.30, baseline.Entries["c"], 6);
		Assert.Equal(0.25, baseline.Entries["d"], 6);
		Assert.False(baseline.Entries.ContainsKey("e"));
		Assert.False(baseline.Entries.ContainsKey("f"));
	}

	[Fact]
	public void BaselineRegressionRules()
	{
		Assert.False(W3CBaseline.IsRegression(Result("a", W3CStatus.Pass, 0.5), 0.5));
		Assert.True(W3CBaseline.IsRegression(Result("a", W3CStatus.Fail, 0.51), 0.5));
		Assert.True(W3CBaseline.IsRegression(Result("a", W3CStatus.Crash, null), 10));
		Assert.True(W3CBaseline.IsRegression(Result("a", W3CStatus.Timeout, null), 10));
	}

	[Fact]
	public void ExtractKeepsOnlyWantedFoldersAndRejectsTraversal()
	{
		using var archive = new MemoryStream();
		using (var gzip = new GZipStream(archive, CompressionLevel.Fastest, leaveOpen: true))
		using (var writer = new TarWriter(gzip))
		{
			Add(writer, "svg/a.svg", "<svg/>");
			Add(writer, "png/a.png", "png");
			Add(writer, "./images/i.png", "img");
			Add(writer, "harness/x.html", "skip");
			Add(writer, "svg/../../evil.txt", "evil");
			Add(writer, "/svg/rooted.svg", "rooted");
			writer.WriteEntry(new PaxTarEntry(TarEntryType.SymbolicLink, "svg/link.svg") { LinkName = "/etc/passwd" });
		}

		archive.Position = 0;
		string target = Path.Combine(this.temp, "out");
		int count = W3CSuite.Extract(archive, target, new[] { "svg", "png", "images" });

		Assert.Equal(3, count);
		Assert.Equal("<svg/>", File.ReadAllText(Path.Combine(target, "svg", "a.svg")));
		Assert.True(File.Exists(Path.Combine(target, "images", "i.png")));
		Assert.False(Directory.Exists(Path.Combine(target, "harness")));
		Assert.False(File.Exists(Path.Combine(this.temp, "evil.txt")));
		Assert.False(File.Exists(Path.Combine(target, "svg", "link.svg")));
	}

	[Fact]
	public void SuiteListsTestsWithCategoriesAndExclusions()
	{
		W3CSuite suite = this.CreateSuite("shapes-rect-01-t", "animate-elem-02-t", "conform-viewers-01-t.svgz");
		IReadOnlyList<W3CTestCase> all = suite.GetAllTests();
		Assert.Equal(new[] { "animate-elem-02-t", "conform-viewers-01-t", "shapes-rect-01-t" }, all.Select(t => t.Name));
		Assert.Equal(new[] { "conform-viewers-01-t", "shapes-rect-01-t" }, suite.GetTests().Select(t => t.Name));
		Assert.Equal("shapes", suite.Find("shapes-rect-01-t")!.Category);
	}

	[Fact]
	public void RunnerRecordsCrashWithReferenceAndWarnings()
	{
		W3CSuite suite = this.CreateSuite("shapes-rect-01-t");
		string output = Path.Combine(this.temp, "report");
		var runner = new W3CTestRunner(suite)
		{
			OutputDirectory = output,
			RenderOverride = (path, o) =>
			{
				o.Notes.Add("note");
				throw new NotImplementedException("stub");
			},
		};

		W3CTestResult result = runner.Run(suite.GetTests()[0]);
		Assert.Equal(W3CStatus.Crash, result.Status);
		Assert.Contains("NotImplementedException: stub", result.Error);
		Assert.Contains("harness: note", result.Warnings);
		Assert.Equal("images/shapes-rect-01-t.ref.png", result.ReferenceImage);
		Assert.True(File.Exists(Path.Combine(output, "images", "shapes-rect-01-t.ref.png")));
		Assert.Null(result.ActualImage);
		Assert.Null(result.Score);
	}

	[Fact]
	public void RunnerTimesOut()
	{
		W3CSuite suite = this.CreateSuite("shapes-rect-01-t");
		using var release = new ManualResetEventSlim();
		var runner = new W3CTestRunner(suite)
		{
			Timeout = TimeSpan.FromMilliseconds(200),
			RenderOverride = (path, o) =>
			{
				release.Wait();
				return RgbaImage.Filled(480, 360, 0xFFFFFFFF);
			},
		};

		W3CTestResult result = runner.Run(suite.GetTests()[0]);
		release.Set();
		Assert.Equal(W3CStatus.Timeout, result.Status);
		Assert.True(result.DurationMs < 5000);
	}

	[Fact]
	public void RunnerComparesAndWritesImagesAndFlagsRegressions()
	{
		W3CSuite suite = this.CreateSuite("shapes-rect-01-t", "shapes-rect-02-t");
		string output = Path.Combine(this.temp, "report");
		var runner = new W3CTestRunner(suite)
		{
			OutputDirectory = output,
			Baseline = W3CBaseline.Parse("shapes-rect-01-t 0.1\nshapes-rect-02-t 0.1\n"),
			RenderOverride = (path, o) => Path.GetFileName(path).StartsWith("shapes-rect-01", StringComparison.Ordinal)
				? RgbaImage.Filled(480, 360, 0xFFFFFFFF)
				: RgbaImage.Filled(480, 360, 0xFF000000),
		};

		W3CTestResult pass = runner.Run(suite.Find("shapes-rect-01-t")!);
		Assert.Equal(W3CStatus.Pass, pass.Status);
		Assert.Equal(0, pass.Score);
		Assert.False(pass.Regressed);
		Assert.True(File.Exists(Path.Combine(output, pass.ActualImage!)));
		Assert.True(File.Exists(Path.Combine(output, pass.DiffImage!)));

		W3CTestResult fail = runner.Run(suite.Find("shapes-rect-02-t")!);
		Assert.Equal(W3CStatus.Fail, fail.Status);
		Assert.Equal(100, fail.Score);
		Assert.True(fail.Regressed);
	}

	[Fact]
	public void ReportIsSelfContained()
	{
		W3CSuite suite = this.CreateSuite("shapes-rect-01-t", "paths-data-01-t", "animate-elem-02-t");
		var runner = new W3CTestRunner(suite)
		{
			OutputDirectory = Path.Combine(this.temp, "report"),
			RenderOverride = (path, o) => throw new NotImplementedException("<stub & co>"),
		};

		var results = suite.GetTests().Select(runner.Run).ToList();
		W3CRunSummary summary = W3CRunSummary.Create(suite, results, TimeSpan.FromSeconds(1.5), runner);
		Assert.Equal(2, summary.Totals["crash"]);
		Assert.Equal(0, summary.Totals["pass"]);
		Assert.Equal(1, summary.Categories["shapes"].Crash);
		Assert.Single(summary.Excluded);

		W3CReport.Write(summary, runner.OutputDirectory!);
		string html = File.ReadAllText(Path.Combine(runner.OutputDirectory!, "index.html"));
		Assert.Contains("data-cat=\"paths\"", html);
		Assert.Contains("&lt;stub &amp; co&gt;", html);
		Assert.Contains("images/shapes-rect-01-t.ref.png", html);
		Assert.DoesNotContain("<script src", html);
		Assert.DoesNotContain("http://", html);
		Assert.DoesNotContain("https://", html);

		using JsonDocument json = JsonDocument.Parse(File.ReadAllText(Path.Combine(runner.OutputDirectory!, "summary.json")));
		Assert.Equal(2, json.RootElement.GetProperty("results").GetArrayLength());
		Assert.Equal("crash", json.RootElement.GetProperty("results")[0].GetProperty("status").GetString());
	}

	private static W3CTestResult Result(string name, W3CStatus status, double? score)
		=> new() { Name = name, Status = status, Score = score, TextFreeScore = score };

	private static void Add(TarWriter writer, string name, string content)
	{
		var entry = new PaxTarEntry(TarEntryType.RegularFile, name)
		{
			DataStream = new MemoryStream(global::System.Text.Encoding.UTF8.GetBytes(content)),
		};
		writer.WriteEntry(entry);
	}

	private W3CSuite CreateSuite(params string[] files)
	{
		string root = Path.Combine(this.temp, "suite");
		Directory.CreateDirectory(Path.Combine(root, "svg"));
		Directory.CreateDirectory(Path.Combine(root, "png"));
		foreach (string file in files)
		{
			string name = file.EndsWith(".svgz", StringComparison.Ordinal) ? file : file + ".svg";
			File.WriteAllText(Path.Combine(root, "svg", name), "<svg xmlns='http://www.w3.org/2000/svg'/>");
			RgbaImage.Filled(480, 360, 0xFFFFFFFF).SavePng(Path.Combine(root, "png", Path.GetFileNameWithoutExtension(name) + ".png"));
		}

		return new W3CSuite(root);
	}
}
