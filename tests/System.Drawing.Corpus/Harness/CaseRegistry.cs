// Copyright (c) Ice Tea Group LLC.

using System.Reflection;
using System.Text.RegularExpressions;

namespace DrawingCorpus;

/// <summary>
/// Collects the cases of every class in the <c>DrawingCorpus.Cases</c> namespace that has a
/// <c>static void Register(CaseList list)</c> method.
/// </summary>
internal static class CaseRegistry
{
	/// <summary>
	/// The corpus version: bump it when existing cases change what they draw or record, so goldens produced by an
	/// older corpus are recognised as stale (see docs/rewrite/HARNESS.md).
	/// </summary>
	public const int Version = 1;

	/// <summary>
	/// Returns all cases, sorted by id.
	/// </summary>
	/// <returns>The cases.</returns>
	/// <exception cref="InvalidOperationException">Two cases share an id, or an id is malformed.</exception>
	public static List<CaseDef> All()
	{
		var list = new CaseList();
		foreach (Type type in typeof(CaseRegistry).Assembly.GetTypes().Where(t => t.Namespace == "DrawingCorpus.Cases").OrderBy(t => t.Name, StringComparer.Ordinal))
		{
			MethodInfo? register = type.GetMethod("Register", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, new[] { typeof(CaseList) });
			register?.Invoke(null, new object[] { list });
		}

		var seen = new HashSet<string>(StringComparer.Ordinal);
		foreach (CaseDef def in list)
		{
			if (!Regex.IsMatch(def.Id, "^[a-z0-9]+(/[a-z0-9][a-z0-9._-]*)+$"))
			{
				throw new InvalidOperationException("Malformed case id: " + def.Id);
			}

			if (!seen.Add(def.Id))
			{
				throw new InvalidOperationException("Duplicate case id: " + def.Id);
			}
		}

		return list.OrderBy(d => d.Id, StringComparer.Ordinal).ToList();
	}

	/// <summary>
	/// Filters cases by comma-separated patterns (<c>*</c> wildcard; a pattern without one matches as a prefix).
	/// </summary>
	/// <param name="cases">The cases.</param>
	/// <param name="include">The patterns to keep, or <c>null</c> for all.</param>
	/// <param name="exclude">The patterns to drop, or <c>null</c>.</param>
	/// <returns>The filtered cases.</returns>
	public static List<CaseDef> Filter(IEnumerable<CaseDef> cases, string? include, string? exclude)
	{
		Regex? inc = ToRegex(include);
		Regex? exc = ToRegex(exclude);
		return cases.Where(c => (inc == null || inc.IsMatch(c.Id)) && (exc == null || !exc.IsMatch(c.Id))).ToList();
	}

	/// <summary>
	/// Builds the regex of a pattern list.
	/// </summary>
	/// <param name="patterns">Comma-separated patterns.</param>
	/// <returns>The regex, or <c>null</c> for no patterns.</returns>
	public static Regex? ToRegex(string? patterns)
	{
		if (string.IsNullOrWhiteSpace(patterns))
		{
			return null;
		}

		IEnumerable<string> parts = patterns.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Select(p => "^" + Regex.Escape(p).Replace("\\*", ".*", StringComparison.Ordinal) + (p.Contains('*', StringComparison.Ordinal) ? "$" : string.Empty));
		return new Regex(string.Join("|", parts), RegexOptions.CultureInvariant);
	}
}
