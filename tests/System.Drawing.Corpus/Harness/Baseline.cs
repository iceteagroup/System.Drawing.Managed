// Copyright (c) Ice Tea Group LLC.

using System.Globalization;
using System.Text;

namespace DrawingCorpus;

/// <summary>
/// The committed per-case limits a comparison must not exceed: maximum image score and maximum number of
/// mismatching values (the W3C baseline pattern of the SVG harness, extended with numbers).
/// </summary>
/// <remarks>
/// File format: one <c>id score mismatches</c> line per case (invariant culture); blank lines and <c>#</c> lines are
/// ignored. A listed case regresses when it scores above its maximum or has more mismatches; unlisted cases are
/// reported as new and never fail.
/// </remarks>
internal sealed class Baseline
{
	/// <summary>
	/// The margin added to a measured score when it is written.
	/// </summary>
	public const double DefaultMargin = 0.05;

	private const double Epsilon = 1e-9;

	private static readonly string[] Header =
	{
		"# System.Drawing corpus baseline (docs/rewrite/HARNESS.md).",
		"# Each line: <case id> <maximum image score in % of differing pixels> <maximum number of mismatching values>.",
		"# A listed case fails when it exceeds either maximum. Update with --update-baseline: adds new cases and only tightens.",
	};

	private readonly SortedDictionary<string, (double Score, int Mismatches)> entries = new(StringComparer.Ordinal);

	/// <summary>
	/// Gets the entries.
	/// </summary>
	public IReadOnlyDictionary<string, (double Score, int Mismatches)> Entries => this.entries;

	/// <summary>
	/// Loads a baseline file; a missing file gives an empty baseline.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <returns>The baseline.</returns>
	public static Baseline Load(string path)
	{
		var baseline = new Baseline();
		if (!File.Exists(path))
		{
			return baseline;
		}

		foreach (string raw in File.ReadAllLines(path))
		{
			string line = raw.Trim();
			if (line.Length == 0 || line[0] == '#')
			{
				continue;
			}

			string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
			if (parts.Length >= 3
				&& double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double score)
				&& int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int mismatches))
			{
				baseline.entries[parts[0]] = (score, mismatches);
			}
		}

		return baseline;
	}

	/// <summary>
	/// Returns whether a comparison exceeds its entry.
	/// </summary>
	/// <param name="comparison">The comparison.</param>
	/// <param name="entry">The entry.</param>
	/// <returns><c>true</c> for a regression.</returns>
	public static bool IsRegression(CaseComparison comparison, (double Score, int Mismatches) entry)
		=> comparison.Score > entry.Score + Epsilon || comparison.MismatchCount > entry.Mismatches;

	/// <summary>
	/// Gets the entry of a case.
	/// </summary>
	/// <param name="id">The case id.</param>
	/// <param name="entry">The entry.</param>
	/// <returns>Whether the case is listed.</returns>
	public bool TryGet(string id, out (double Score, int Mismatches) entry) => this.entries.TryGetValue(id, out entry);

	/// <summary>
	/// Adds unlisted cases and tightens improved ones; never loosens an entry.
	/// </summary>
	/// <param name="comparisons">The comparisons.</param>
	/// <returns>The number of added and tightened entries.</returns>
	public (int Added, int Tightened) Update(IEnumerable<CaseComparison> comparisons)
	{
		int added = 0, tightened = 0;
		foreach (CaseComparison c in comparisons)
		{
			double score = Math.Min(100, Math.Ceiling(((c.Score + DefaultMargin) * 100) - 1e-6) / 100);
			if (this.entries.TryGetValue(c.Id, out (double Score, int Mismatches) current))
			{
				var next = (Math.Min(current.Score, score), Math.Min(current.Mismatches, c.MismatchCount));
				if (next != current)
				{
					this.entries[c.Id] = next;
					tightened++;
				}
			}
			else
			{
				this.entries[c.Id] = (score, c.MismatchCount);
				added++;
			}
		}

		return (added, tightened);
	}

	/// <summary>
	/// Writes the baseline file.
	/// </summary>
	/// <param name="path">The file.</param>
	public void Save(string path)
	{
		var text = new StringBuilder();
		foreach (string line in Header)
		{
			text.Append(line).Append('\n');
		}

		foreach (KeyValuePair<string, (double Score, int Mismatches)> e in this.entries)
		{
			text.Append(e.Key).Append(' ').Append(e.Value.Score.ToString("0.00", CultureInfo.InvariantCulture))
				.Append(' ').Append(e.Value.Mismatches.ToString(CultureInfo.InvariantCulture)).Append('\n');
		}

		File.WriteAllText(path, text.ToString());
	}
}
