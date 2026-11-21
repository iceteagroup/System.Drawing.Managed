// Copyright (c) Ice Tea Group LLC.

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing.Svg.Tests.Infrastructure;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Svg.Tests.Conformance;

/// <summary>
/// Shared state of one W3C run: the suite, the runner, the collected results. On dispose (after the
/// last test of the class) it writes <c>tests/output/w3c/summary.json</c> and <c>index.html</c>, and
/// updates the baseline when <c>SVG_UPDATE_BASELINE=1</c>.
/// </summary>
public sealed class W3CSuiteFixture : IDisposable
{
	private readonly Stopwatch stopwatch = Stopwatch.StartNew();

	/// <summary>
	/// Initializes a new instance of the <see cref="W3CSuiteFixture"/> class.
	/// </summary>
	public W3CSuiteFixture()
	{
		this.Suite = W3CSuite.TryGetDefault(out string? error);
		this.SuiteError = error;
		this.Baseline = W3CBaseline.Load(RepositoryPaths.W3CBaselineFile);
		if (this.Suite != null)
		{
			this.Runner = new W3CTestRunner(this.Suite)
			{
				OutputDirectory = RepositoryPaths.W3COutputDirectory,
				Timeout = W3CTestRunner.GetConfiguredTimeout(),
				Baseline = this.Baseline,
			};
		}
	}

	internal W3CSuite? Suite { get; }

	internal string? SuiteError { get; }

	internal W3CBaseline Baseline { get; }

	internal W3CTestRunner? Runner { get; }

	internal ConcurrentDictionary<string, W3CTestResult> Results { get; } = new(StringComparer.Ordinal);

	/// <inheritdoc/>
	public void Dispose()
	{
		if (this.Suite == null || this.Runner == null || this.Results.IsEmpty)
		{
			return;
		}

		var summary = W3CRunSummary.Create(this.Suite, this.Results.Values, this.stopwatch.Elapsed, this.Runner);
		W3CReport.Write(summary, RepositoryPaths.W3COutputDirectory);

		if (Environment.GetEnvironmentVariable("SVG_UPDATE_BASELINE") == "1")
		{
			(int added, int tightened) = this.Baseline.Update(this.Results.Values);
			if (added > 0 || tightened > 0 || !File.Exists(RepositoryPaths.W3CBaselineFile))
			{
				this.Baseline.Save(RepositoryPaths.W3CBaselineFile);
			}
		}
	}
}

/// <summary>
/// Runs every in-scope W3C SVG 1.1 SE test: render, compare to the reference, and fail only when a
/// test listed in <c>w3c-baseline.txt</c> regresses. Other tests are reported, not failed.
/// </summary>
public sealed class W3CSuiteTests : IClassFixture<W3CSuiteFixture>
{
	private const string Unavailable = "(suite unavailable)";

	private readonly W3CSuiteFixture fixture;

	private readonly ITestOutputHelper output;

	/// <summary>
	/// Initializes a new instance of the <see cref="W3CSuiteTests"/> class.
	/// </summary>
	/// <param name="fixture">The run state.</param>
	/// <param name="output">The test output.</param>
	public W3CSuiteTests(W3CSuiteFixture fixture, ITestOutputHelper output)
	{
		this.fixture = fixture;
		this.output = output;
	}

	/// <summary>
	/// Gets the in-scope test names (downloads the suite on first use).
	/// </summary>
	public static IEnumerable<object[]> TestNames
	{
		get
		{
			W3CSuite? suite = W3CSuite.TryGetDefault(out _);
			if (suite == null)
			{
				yield return new object[] { Unavailable };
				yield break;
			}

			foreach (W3CTestCase test in suite.GetTests())
			{
				yield return new object[] { test.Name };
			}
		}
	}

	/// <summary>
	/// Renders one W3C test and compares it to its reference.
	/// </summary>
	/// <param name="name">The test name.</param>
	[Theory]
	[MemberData(nameof(TestNames))]
	public void W3C(string name)
	{
		if (this.fixture.Suite == null || this.fixture.Runner == null || name == Unavailable)
		{
			string message = "The W3C suite is not available: " + this.fixture.SuiteError;
			if (Environment.GetEnvironmentVariable("SVG_W3C_REQUIRED") == "1")
			{
				Assert.Fail(message);
			}

			this.output.WriteLine(message + " (set SVG_W3C_REQUIRED=1 to fail instead).");
			return;
		}

		W3CTestCase? test = this.fixture.Suite.Find(name);
		Assert.NotNull(test);

		W3CTestResult result = this.fixture.Runner.Run(test!);
		this.fixture.Results[name] = result;

		this.output.WriteLine($"{name}: {result.Status.ToString().ToLowerInvariant()}, score {Format(result.Score)}, text-free {Format(result.TextFreeScore)}, baseline {Format(result.BaselineMax)}, {result.DurationMs} ms");
		if (result.Error != null)
		{
			this.output.WriteLine(result.Error);
		}

		foreach (string warning in result.Warnings)
		{
			this.output.WriteLine("warning: " + warning);
		}

		Assert.False(
			result.Regressed,
			$"{name} regressed: {result.Status.ToString().ToLowerInvariant()}, score {Format(result.Score)} > baseline {Format(result.BaselineMax)}. {result.Error}");
	}

	private static string Format(double? value)
		=> value == null ? "-" : value.Value.ToString("0.###", global::System.Globalization.CultureInfo.InvariantCulture) + "%";
}
