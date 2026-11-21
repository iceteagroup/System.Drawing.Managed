// Copyright (c) Ice Tea Group LLC.

using System.Globalization;

namespace DrawingCorpus;

/// <summary>
/// One compared value.
/// </summary>
/// <param name="Key">The key.</param>
/// <param name="Expected">The expected value (formatted), or <c>null</c> when missing.</param>
/// <param name="Actual">The actual value (formatted), or <c>null</c> when missing.</param>
/// <param name="Tolerance">The tolerance used.</param>
/// <param name="Ok">Whether the values match.</param>
internal sealed record ValueComparison(string Key, string? Expected, string? Actual, double Tolerance, bool Ok);

/// <summary>
/// The comparison of one case between two result sets.
/// </summary>
internal sealed class CaseComparison
{
	/// <summary>
	/// Gets or sets the case id.
	/// </summary>
	public string Id { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets the area.
	/// </summary>
	public string Area { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets the expected result (golden or older set); <c>null</c> when the case is missing there.
	/// </summary>
	public CaseResult? Expected { get; set; }

	/// <summary>
	/// Gets or sets the actual result; <c>null</c> when the case is missing there.
	/// </summary>
	public CaseResult? Actual { get; set; }

	/// <summary>
	/// Gets or sets the image score (percentage of differing pixels; 100 when only one side has an image).
	/// </summary>
	public double Score { get; set; }

	/// <summary>
	/// Gets or sets the largest pixel distance.
	/// </summary>
	public int MaxDistance { get; set; }

	/// <summary>
	/// Gets or sets the image-match threshold.
	/// </summary>
	public double Threshold { get; set; }

	/// <summary>
	/// Gets or sets the compared values (status first, then the union of keys).
	/// </summary>
	public List<ValueComparison> Values { get; set; } = new();

	/// <summary>
	/// Gets the number of mismatching values (a differing status or exception counts as one).
	/// </summary>
	public int MismatchCount => this.Values.Count(v => !v.Ok);

	/// <summary>
	/// Gets or sets the heat map path relative to the report folder.
	/// </summary>
	public string? DiffImage { get; set; }

	/// <summary>
	/// Gets or sets the expected image path relative to the report folder.
	/// </summary>
	public string? ExpectedImage { get; set; }

	/// <summary>
	/// Gets or sets the actual image path relative to the report folder.
	/// </summary>
	public string? ActualImage { get; set; }

	/// <summary>
	/// Gets or sets the baseline entry, if listed.
	/// </summary>
	public (double Score, int Mismatches)? BaselineEntry { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the case exceeds its baseline entry.
	/// </summary>
	public bool Regressed { get; set; }

	/// <summary>
	/// Gets the verdict: <c>match</c>, <c>differ</c> or <c>missing</c>.
	/// </summary>
	public string Verdict => this.Expected == null || this.Actual == null ? "missing"
		: this.Score <= this.Threshold && this.MismatchCount == 0 ? "match" : "differ";
}

/// <summary>
/// Compares two result sets (golden vs ours, or an older SDM build vs a newer one).
/// </summary>
internal static class ResultComparer
{
	/// <summary>
	/// Compares two result sets and writes the heat maps into the report folder.
	/// </summary>
	/// <param name="expectedFolder">The engine folder of the expected set.</param>
	/// <param name="actualFolder">The engine folder of the actual set.</param>
	/// <param name="reportFolder">The report folder (heat maps go to <c>diff/</c>).</param>
	/// <param name="filter">An optional id filter.</param>
	/// <returns>The comparisons, sorted by id.</returns>
	public static List<CaseComparison> Compare(string expectedFolder, string actualFolder, string reportFolder, string? filter)
	{
		ResultSet expected = ResultSet.Load(expectedFolder);
		ResultSet actual = ResultSet.Load(actualFolder);
		var expectedById = expected.Cases.ToDictionary(c => c.Id, StringComparer.Ordinal);
		var actualById = actual.Cases.ToDictionary(c => c.Id, StringComparer.Ordinal);
		System.Text.RegularExpressions.Regex? include = CaseRegistry.ToRegex(filter);
		var ids = expectedById.Keys.Union(actualById.Keys).Where(id => include == null || include.IsMatch(id)).OrderBy(id => id, StringComparer.Ordinal).ToList();
		var result = new CaseComparison[ids.Count];
		Parallel.For(0, ids.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) }, i =>
		{
			expectedById.TryGetValue(ids[i], out CaseResult? e);
			actualById.TryGetValue(ids[i], out CaseResult? a);
			result[i] = CompareCase(ids[i], e, a, expectedFolder, actualFolder, reportFolder);
		});
		return result.ToList();
	}

	/// <summary>
	/// Compares the values of two results.
	/// </summary>
	/// <param name="expected">The expected result.</param>
	/// <param name="actual">The actual result.</param>
	/// <returns>The value comparisons, status first.</returns>
	public static List<ValueComparison> CompareValues(CaseResult expected, CaseResult actual)
	{
		var list = new List<ValueComparison>
		{
			new("status", Status(expected), Status(actual), 0, Status(expected) == Status(actual)),
		};
		foreach (string key in expected.Values.Keys.Union(actual.Values.Keys).OrderBy(k => k, StringComparer.Ordinal))
		{
			bool hasE = expected.Values.TryGetValue(key, out object? ev);
			bool hasA = actual.Values.TryGetValue(key, out object? av);
			double tol = Math.Max(Tol(expected, key), Tol(actual, key));
			bool ok = hasE && hasA && Matches(ev!, av!, tol);
			list.Add(new ValueComparison(key, hasE ? Format(ev!) : null, hasA ? Format(av!) : null, tol, ok));
		}

		return list;
	}

	/// <summary>
	/// Returns whether two values match within a tolerance.
	/// </summary>
	/// <param name="expected">The expected value.</param>
	/// <param name="actual">The actual value.</param>
	/// <param name="tolerance">The tolerance (absolute; per channel for colors).</param>
	/// <returns>Whether they match.</returns>
	public static bool Matches(object expected, object actual, double tolerance)
	{
		if (expected is double de && actual is double da)
		{
			return Math.Abs(de - da) <= tolerance + 1e-9;
		}

		if (expected is string se && actual is string sa)
		{
			if (se == sa)
			{
				return true;
			}

			if (tolerance > 0 && se.Length == 9 && sa.Length == 9 && se[0] == '#' && sa[0] == '#'
				&& uint.TryParse(se.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint ce)
				&& uint.TryParse(sa.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint ca))
			{
				for (int shift = 0; shift < 32; shift += 8)
				{
					if (Math.Abs((int)((ce >> shift) & 0xFF) - (int)((ca >> shift) & 0xFF)) > tolerance)
					{
						return false;
					}
				}

				return true;
			}

			return false;
		}

		return Equals(expected, actual);
	}

	private static CaseComparison CompareCase(string id, CaseResult? e, CaseResult? a, string expectedFolder, string actualFolder, string reportFolder)
	{
		var c = new CaseComparison
		{
			Id = id,
			Area = (e ?? a)!.Area,
			Expected = e,
			Actual = a,
			Threshold = (a ?? e)!.Threshold,
		};
		string? expectedPng = e?.Image == null ? null : Path.Combine(expectedFolder, e.Image);
		string? actualPng = a?.Image == null ? null : Path.Combine(actualFolder, a.Image);
		c.ExpectedImage = expectedPng != null && File.Exists(expectedPng) ? Rel(reportFolder, expectedPng) : null;
		c.ActualImage = actualPng != null && File.Exists(actualPng) ? Rel(reportFolder, actualPng) : null;
		if (e == null || a == null)
		{
			c.Score = 100;
			c.Values.Add(new ValueComparison("status", e == null ? null : Status(e), a == null ? null : Status(a), 0, false));
			return c;
		}

		c.Values = CompareValues(e, a);
		if (c.ExpectedImage != null && c.ActualImage != null)
		{
			ImageComparison image = ImageComparer.Default.Compare(RgbaImage.Load(expectedPng!), RgbaImage.Load(actualPng!), createHeatMap: true);
			c.Score = Math.Round(image.Score, 4);
			c.MaxDistance = image.MaxDistance;
			if (image.DifferingPixels > 0 || image.ToleratedPixels > 0)
			{
				string diff = Path.Combine(reportFolder, "diff", id + ".png");
				image.HeatMap!.SavePng(diff);
				c.DiffImage = Rel(reportFolder, diff);
			}
		}
		else if ((c.ExpectedImage == null) != (c.ActualImage == null))
		{
			c.Score = 100;
		}

		return c;
	}

	private static string Status(CaseResult r) => r.Status == "crash" ? "crash " + r.Exception : r.Status;

	private static double Tol(CaseResult r, string key) => r.Tolerances != null && r.Tolerances.TryGetValue(key, out double t) ? t : 0;

	private static string Format(object value) => value switch
	{
		double d => d.ToString("0.#####", CultureInfo.InvariantCulture),
		bool b => b ? "true" : "false",
		_ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty,
	};

	private static string Rel(string from, string to) => Path.GetRelativePath(Path.GetFullPath(from), Path.GetFullPath(to)).Replace('\\', '/');
}
