// Copyright (c) Ice Tea Group LLC.

using System.Globalization;
using System.Text;

namespace System.Drawing.Svg.Tests.Infrastructure;

/// <summary>
/// The committed list of W3C tests that must not regress: test name and maximum allowed score.
/// </summary>
/// <remarks>
/// File format: one <c>name score</c> pair per line (score = percentage of differing pixels over the
/// whole image, invariant culture); blank lines and lines starting with <c>#</c> are ignored.
/// </remarks>
internal sealed class W3CBaseline
{
	/// <summary>
	/// The margin added to a measured score when it is written to the baseline.
	/// </summary>
	public const double DefaultMargin = 0.05;

	private const double Epsilon = 1e-9;

	private static readonly string[] Header =
	{
		"# W3C SVG 1.1 SE conformance baseline (see tests/README.md).",
		"# Each line: <test name> <maximum score in % of differing pixels over the whole 480x360 image>.",
		"# A listed test fails when it crashes, times out or scores above its maximum.",
		"# Regenerate with SVG_UPDATE_BASELINE=1: that only adds passing tests or tightens scores.",
	};

	private readonly SortedDictionary<string, double> entries = new(StringComparer.Ordinal);

	/// <summary>
	/// Gets the entries by test name.
	/// </summary>
	public IReadOnlyDictionary<string, double> Entries => this.entries;

	/// <summary>
	/// Loads a baseline file; a missing file gives an empty baseline.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <returns>The baseline.</returns>
	public static W3CBaseline Load(string path)
		=> File.Exists(path) ? Parse(File.ReadAllText(path)) : new W3CBaseline();

	/// <summary>
	/// Parses baseline text. Malformed lines are ignored.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <returns>The baseline.</returns>
	public static W3CBaseline Parse(string text)
	{
		var baseline = new W3CBaseline();
		foreach (string rawLine in text.Split('\n'))
		{
			string line = rawLine.Trim();
			if (line.Length == 0 || line[0] == '#')
			{
				continue;
			}

			string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
			if (parts.Length >= 2 && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double max) && max >= 0)
			{
				baseline.entries[parts[0]] = max;
			}
		}

		return baseline;
	}

	/// <summary>
	/// Returns whether a result breaks its baseline entry.
	/// </summary>
	/// <param name="result">The result.</param>
	/// <param name="max">The maximum allowed score.</param>
	/// <returns><c>true</c> for a regression.</returns>
	public static bool IsRegression(W3CTestResult result, double max)
		=> result.Score == null || result.Score.Value > max + Epsilon;

	/// <summary>
	/// Gets the maximum score of a test.
	/// </summary>
	/// <param name="name">The test name.</param>
	/// <param name="max">The maximum score.</param>
	/// <returns>Whether the test is listed.</returns>
	public bool TryGetMax(string name, out double max) => this.entries.TryGetValue(name, out max);

	/// <summary>
	/// Merges results: adds passing tests that are not listed and tightens listed scores that improved.
	/// It never removes a test and never raises a maximum.
	/// </summary>
	/// <param name="results">The results.</param>
	/// <param name="margin">The margin added to a measured score.</param>
	/// <returns>The number of added and tightened entries.</returns>
	public (int Added, int Tightened) Update(IEnumerable<W3CTestResult> results, double margin = DefaultMargin)
	{
		int added = 0;
		int tightened = 0;
		foreach (W3CTestResult result in results)
		{
			if (result.Score == null)
			{
				continue;
			}

			double candidate = Math.Ceiling(((result.Score.Value + margin) * 100) - 1e-6) / 100;
			if (this.entries.TryGetValue(result.Name, out double current))
			{
				if (candidate < current - Epsilon)
				{
					this.entries[result.Name] = candidate;
					tightened++;
				}
			}
			else if (result.Status == W3CStatus.Pass)
			{
				this.entries[result.Name] = candidate;
				added++;
			}
		}

		return (added, tightened);
	}

	/// <summary>
	/// Formats the baseline as file text.
	/// </summary>
	/// <returns>The text.</returns>
	public string ToText()
	{
		var builder = new StringBuilder();
		foreach (string line in Header)
		{
			builder.Append(line).Append('\n');
		}

		foreach (KeyValuePair<string, double> entry in this.entries)
		{
			builder.Append(entry.Key).Append(' ').Append(entry.Value.ToString("0.00", CultureInfo.InvariantCulture)).Append('\n');
		}

		return builder.ToString();
	}

	/// <summary>
	/// Writes the baseline file.
	/// </summary>
	/// <param name="path">The file.</param>
	public void Save(string path) => File.WriteAllText(path, this.ToText());
}
