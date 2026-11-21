// Copyright (c) Ice Tea Group LLC.

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;

namespace DrawingCorpus;

/// <summary>
/// Writes the comparison report: <c>index.html</c> (self-contained, relative image links) and <c>summary.json</c>.
/// Adapted from the HTML report of the SVG conformance harness.
/// </summary>
internal static class Report
{
	/// <summary>
	/// Writes the report.
	/// </summary>
	/// <param name="folder">The report folder.</param>
	/// <param name="comparisons">The comparisons.</param>
	/// <param name="expectedLabel">The caption of the expected column (e.g. <c>golden</c>).</param>
	/// <param name="actualLabel">The caption of the actual column (e.g. <c>ours</c>).</param>
	/// <param name="title">The page title.</param>
	public static void Write(string folder, IReadOnlyList<CaseComparison> comparisons, string expectedLabel, string actualLabel, string title)
	{
		Directory.CreateDirectory(folder);
		File.WriteAllText(Path.Combine(folder, "index.html"), ToHtml(comparisons, expectedLabel, actualLabel, title));
		var summary = new
		{
			generatedUtc = DateTime.UtcNow,
			expected = expectedLabel,
			actual = actualLabel,
			totals = Totals(comparisons),
			cases = comparisons.Select(c => new
			{
				id = c.Id,
				verdict = c.Verdict,
				score = c.Score,
				mismatches = c.MismatchCount,
				regressed = c.Regressed,
				differing = c.Values.Where(v => !v.Ok).Select(v => new { v.Key, v.Expected, v.Actual, v.Tolerance }),
			}),
		};
		File.WriteAllText(Path.Combine(folder, "summary.json"), JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }));
	}

	/// <summary>
	/// Counts verdicts.
	/// </summary>
	/// <param name="comparisons">The comparisons.</param>
	/// <returns>The counts by verdict, plus <c>regressed</c>.</returns>
	public static SortedDictionary<string, int> Totals(IEnumerable<CaseComparison> comparisons)
	{
		var totals = new SortedDictionary<string, int>(StringComparer.Ordinal) { ["match"] = 0, ["differ"] = 0, ["missing"] = 0, ["regressed"] = 0 };
		foreach (CaseComparison c in comparisons)
		{
			totals[c.Verdict]++;
			if (c.Regressed)
			{
				totals["regressed"]++;
			}
		}

		return totals;
	}

	private static string ToHtml(IReadOnlyList<CaseComparison> comparisons, string expectedLabel, string actualLabel, string title)
	{
		var html = new StringBuilder(1 << 20);
		html.Append("<!doctype html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n<title>")
			.Append(Encode(title)).Append("</title>\n<style>\n").Append(Css).Append("</style>\n</head>\n<body>\n<header><h1>").Append(Encode(title)).Append("</h1><p class=\"meta\">")
			.Append(Encode(DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture))).Append(" &middot; ")
			.Append(comparisons.Count.ToString(CultureInfo.InvariantCulture)).Append(" cases &middot; expected = ").Append(Encode(expectedLabel))
			.Append(" &middot; actual = ").Append(Encode(actualLabel)).Append("</p><p>");
		foreach (KeyValuePair<string, int> total in Totals(comparisons))
		{
			html.Append("<span class=\"badge s-").Append(total.Key).Append("\">").Append(total.Key).Append(' ').Append(total.Value.ToString(CultureInfo.InvariantCulture)).Append("</span> ");
		}

		html.Append("</p></header>\n<section><h2>Areas</h2><table class=\"cats\"><thead><tr><th>Area</th><th>Cases</th><th>Match</th><th>Differ</th><th>Missing</th><th>Regressed</th><th>Mean score</th><th>Value mismatches</th></tr></thead><tbody>\n");
		var areas = comparisons.GroupBy(c => c.Area).OrderBy(g => g.Key, StringComparer.Ordinal).ToList();
		foreach (IGrouping<string, CaseComparison> area in areas)
		{
			html.Append("<tr><td><a href=\"#\" data-cat=\"").Append(Encode(area.Key)).Append("\">").Append(Encode(area.Key)).Append("</a></td><td>")
				.Append(area.Count()).Append("</td><td>").Append(area.Count(c => c.Verdict == "match")).Append("</td><td>")
				.Append(area.Count(c => c.Verdict == "differ")).Append("</td><td>").Append(area.Count(c => c.Verdict == "missing")).Append("</td><td>")
				.Append(area.Count(c => c.Regressed)).Append("</td><td>").Append(Number(area.Average(c => c.Score))).Append("%</td><td>")
				.Append(area.Sum(c => c.MismatchCount)).Append("</td></tr>\n");
		}

		html.Append("</tbody></table></section>\n<section class=\"filters\"><div id=\"cat-filter\"><button class=\"on\" data-cat=\"\">all</button>");
		foreach (IGrouping<string, CaseComparison> area in areas)
		{
			html.Append("<button data-cat=\"").Append(Encode(area.Key)).Append("\">").Append(Encode(area.Key)).Append(" <small>").Append(area.Count()).Append("</small></button>");
		}

		html.Append("</div><div id=\"status-filter\">");
		foreach (string verdict in new[] { "match", "differ", "missing" })
		{
			html.Append("<label><input type=\"checkbox\" value=\"").Append(verdict).Append('"').Append(verdict == "match" ? string.Empty : " checked").Append("> ").Append(verdict).Append("</label>");
		}

		html.Append("<label><input type=\"checkbox\" id=\"only-regressed\"> regressions only</label><input type=\"search\" id=\"search\" placeholder=\"filter by id\"><span id=\"shown\"></span></div></section>\n<main>\n");
		foreach (CaseComparison c in comparisons)
		{
			AppendCase(html, c, expectedLabel, actualLabel);
		}

		html.Append("</main>\n<footer>Image score = % of pixels whose largest channel difference (over white and over black) exceeds 32 after the 3x3 antialiasing tolerance. Diff: grey = equal, yellow = small or excused, red = differing, magenta = size mismatch.</footer>\n<script>\n")
			.Append(Script).Append("</script>\n</body>\n</html>\n");
		return html.ToString();
	}

	private static void AppendCase(StringBuilder html, CaseComparison c, string expectedLabel, string actualLabel)
	{
		string verdict = c.Verdict;
		html.Append("<article class=\"test\" id=\"t-").Append(Encode(c.Id)).Append("\" data-cat=\"").Append(Encode(c.Area)).Append("\" data-status=\"").Append(verdict)
			.Append("\" data-name=\"").Append(Encode(c.Id)).Append("\" data-regressed=\"").Append(c.Regressed ? "1" : "0").Append("\">\n<h3><a href=\"#t-")
			.Append(Encode(c.Id)).Append("\">").Append(Encode(c.Id)).Append("</a> <span class=\"badge s-").Append(verdict).Append("\">").Append(verdict).Append("</span>");
		if (c.Regressed)
		{
			html.Append(" <span class=\"badge s-regressed\">regressed</span>");
		}

		html.Append("</h3>\n<p class=\"scores\">score ").Append(Number(c.Score)).Append("% (threshold ").Append(Number(c.Threshold)).Append("%) &middot; max distance ")
			.Append(c.MaxDistance).Append(" &middot; value mismatches ").Append(c.MismatchCount);
		if (c.BaselineEntry is { } entry)
		{
			html.Append(" &middot; baseline &le; ").Append(Number(entry.Score)).Append("% / ").Append(entry.Mismatches);
		}

		html.Append(" &middot; ").Append(Number(c.Expected?.Ms ?? 0)).Append(" / ").Append(Number(c.Actual?.Ms ?? 0)).Append(" ms</p>\n");
		if (c.ExpectedImage != null || c.ActualImage != null)
		{
			html.Append("<div class=\"images\">");
			AppendImage(html, expectedLabel, c.ExpectedImage);
			AppendImage(html, actualLabel, c.ActualImage);
			AppendImage(html, "diff", c.DiffImage);
			html.Append("</div>\n");
		}

		if (c.Values.Count > 0)
		{
			bool allOk = c.MismatchCount == 0;
			html.Append(allOk ? "<details><summary>" : "<details open><summary>").Append(c.Values.Count).Append(" values</summary><table class=\"vals\"><thead><tr><th>key</th><th>")
				.Append(Encode(expectedLabel)).Append("</th><th>").Append(Encode(actualLabel)).Append("</th><th>tol</th></tr></thead><tbody>");
			foreach (ValueComparison v in c.Values)
			{
				html.Append(v.Ok ? "<tr>" : "<tr class=\"bad\">").Append("<td>").Append(Encode(v.Key)).Append("</td><td>").Append(Encode(v.Expected ?? "(missing)"))
					.Append("</td><td>").Append(Encode(v.Actual ?? "(missing)")).Append("</td><td>").Append(v.Tolerance > 0 ? Number(v.Tolerance) : string.Empty).Append("</td></tr>");
			}

			html.Append("</tbody></table></details>\n");
		}

		foreach (CaseResult? r in new[] { c.Expected, c.Actual })
		{
			if (r?.Message != null)
			{
				html.Append("<pre class=\"error\">").Append(Encode(r == c.Expected ? expectedLabel : actualLabel)).Append(": ").Append(Encode(r.Exception ?? string.Empty))
					.Append(' ').Append(Encode(r.Message)).Append("</pre>\n");
			}

			if (r?.Info != null)
			{
				html.Append("<p class=\"scores\">").Append(Encode(r == c.Expected ? expectedLabel : actualLabel)).Append(" info: ")
					.Append(Encode(string.Join("; ", r.Info.Select(kv => kv.Key + "=" + kv.Value)))).Append("</p>\n");
			}
		}

		html.Append("</article>\n");
	}

	private static void AppendImage(StringBuilder html, string caption, string? source)
	{
		html.Append("<figure>");
		if (source != null)
		{
			html.Append("<a href=\"").Append(Encode(source)).Append("\"><img loading=\"lazy\" alt=\"").Append(Encode(caption)).Append("\" src=\"").Append(Encode(source)).Append("\"></a>");
		}
		else
		{
			html.Append("<div class=\"placeholder\">none</div>");
		}

		html.Append("<figcaption>").Append(Encode(caption)).Append("</figcaption></figure>");
	}

	private static string Encode(string text) => WebUtility.HtmlEncode(text);

	private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

	private const string Css = """
		:root { --bg: #fff; --fg: #1d1d1f; --muted: #6e6e73; --line: #d2d2d7; --card: #f5f5f7;
			--match: #1a7f37; --differ: #bf8700; --missing: #57606a; --regressed: #cf222e; }
		@media (prefers-color-scheme: dark) { :root { --bg: #161618; --fg: #f5f5f7; --muted: #a1a1a6; --line: #3a3a3c; --card: #222224; } }
		* { box-sizing: border-box; }
		body { margin: 0; padding: 16px; background: var(--bg); color: var(--fg); font: 14px/1.4 system-ui, sans-serif; }
		h1 { margin: 0 0 4px; font-size: 22px; } h2 { font-size: 16px; } h3 { margin: 0 0 4px; font-size: 15px; }
		a { color: inherit; } .meta, .scores, figcaption, footer { color: var(--muted); }
		.badge { display: inline-block; padding: 1px 8px; border-radius: 10px; color: #fff; font-size: 12px; font-weight: 600; }
		.s-match { background: var(--match); } .s-differ { background: var(--differ); } .s-missing { background: var(--missing); } .s-regressed { background: var(--regressed); }
		table.cats, table.vals { border-collapse: collapse; } .cats th, .cats td, .vals th, .vals td { padding: 2px 10px; border-bottom: 1px solid var(--line); text-align: right; }
		.cats th:first-child, .cats td:first-child, .vals td:first-child { text-align: left; }
		.vals { font: 12px ui-monospace, monospace; } .vals tr.bad td { color: var(--regressed); font-weight: 600; }
		.filters { position: sticky; top: 0; z-index: 1; background: var(--bg); padding: 8px 0; border-bottom: 1px solid var(--line); }
		.filters button { margin: 2px; padding: 3px 10px; border: 1px solid var(--line); border-radius: 14px; background: var(--card); color: var(--fg); cursor: pointer; }
		.filters button.on { background: var(--fg); color: var(--bg); }
		#status-filter { margin-top: 6px; display: flex; flex-wrap: wrap; gap: 12px; align-items: center; }
		#search { padding: 3px 8px; border: 1px solid var(--line); border-radius: 6px; background: var(--bg); color: var(--fg); }
		.test { margin: 12px 0; padding: 12px; background: var(--card); border-radius: 8px; }
		.images { display: flex; flex-wrap: wrap; gap: 8px; }
		figure { margin: 0; } figure img { display: block; min-width: 120px; max-width: 100%; image-rendering: pixelated; border: 1px solid var(--line);
			background: repeating-conic-gradient(#ccc 0 25%, #fff 0 50%) 0 0 / 16px 16px; }
		.placeholder { width: 120px; height: 90px; display: flex; align-items: center; justify-content: center; color: var(--muted); border: 1px dashed var(--line); }
		pre.error { white-space: pre-wrap; color: var(--regressed); font-size: 12px; margin: 8px 0 0; }
		footer { margin-top: 24px; font-size: 12px; }

		""";

	private const string Script = """
		(function () {
			var cat = '';
			var tests = Array.prototype.slice.call(document.querySelectorAll('article.test'));
			var boxes = Array.prototype.slice.call(document.querySelectorAll('#status-filter input[type=checkbox][value]'));
			var regressed = document.getElementById('only-regressed');
			var search = document.getElementById('search');
			var shown = document.getElementById('shown');
			function apply() {
				var statuses = {};
				boxes.forEach(function (b) { statuses[b.value] = b.checked; });
				var text = search.value.trim().toLowerCase();
				var count = 0;
				tests.forEach(function (t) {
					var ok = (!cat || t.dataset.cat === cat) && statuses[t.dataset.status]
						&& (!regressed.checked || t.dataset.regressed === '1')
						&& (!text || t.dataset.name.indexOf(text) >= 0);
					t.style.display = ok ? '' : 'none';
					if (ok) { count++; }
				});
				shown.textContent = count + ' shown';
				document.querySelectorAll('#cat-filter button').forEach(function (b) { b.classList.toggle('on', b.dataset.cat === cat); });
			}
			document.querySelectorAll('[data-cat]').forEach(function (el) {
				if (el.tagName === 'ARTICLE') { return; }
				el.addEventListener('click', function (e) { e.preventDefault(); cat = el.dataset.cat; apply(); });
			});
			boxes.forEach(function (b) { b.addEventListener('change', apply); });
			regressed.addEventListener('change', apply);
			search.addEventListener('input', apply);
			apply();
		})();

		""";
}
