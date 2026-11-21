// Copyright (c) Ice Tea Group LLC.

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace System.Drawing.Svg.Tests.Infrastructure;

/// <summary>
/// The per-run summary written to <c>summary.json</c> and rendered as the HTML report.
/// </summary>
internal sealed class W3CRunSummary
{
	/// <summary>
	/// Gets or sets when the run finished (UTC).
	/// </summary>
	public DateTime GeneratedUtc { get; set; } = DateTime.UtcNow;

	/// <summary>
	/// Gets or sets the wall-clock duration of the run, in seconds.
	/// </summary>
	public double DurationSeconds { get; set; }

	/// <summary>
	/// Gets or sets the suite folder.
	/// </summary>
	public string SuiteRoot { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets the text-free score under which a test passes.
	/// </summary>
	public double PassThreshold { get; set; }

	/// <summary>
	/// Gets or sets the per-test timeout, in seconds.
	/// </summary>
	public double TimeoutSeconds { get; set; }

	/// <summary>
	/// Gets or sets the number of tests per status.
	/// </summary>
	public SortedDictionary<string, int> Totals { get; set; } = new(StringComparer.Ordinal);

	/// <summary>
	/// Gets or sets the totals per category.
	/// </summary>
	public SortedDictionary<string, W3CCategoryTotals> Categories { get; set; } = new(StringComparer.Ordinal);

	/// <summary>
	/// Gets or sets the number of baseline tests that regressed.
	/// </summary>
	public int Regressions { get; set; }

	/// <summary>
	/// Gets or sets the excluded tests and why.
	/// </summary>
	public List<W3CExcludedTest> Excluded { get; set; } = new();

	/// <summary>
	/// Gets or sets the results, sorted by name.
	/// </summary>
	public List<W3CTestResult> Results { get; set; } = new();

	/// <summary>
	/// Builds a summary from results and computes the totals.
	/// </summary>
	/// <param name="suite">The suite.</param>
	/// <param name="results">The results.</param>
	/// <param name="duration">The run duration.</param>
	/// <param name="runner">The runner settings.</param>
	/// <returns>The summary.</returns>
	public static W3CRunSummary Create(W3CSuite suite, IEnumerable<W3CTestResult> results, TimeSpan duration, W3CTestRunner runner)
	{
		var summary = new W3CRunSummary
		{
			SuiteRoot = suite.Root,
			DurationSeconds = Math.Round(duration.TotalSeconds, 2),
			PassThreshold = runner.PassThreshold,
			TimeoutSeconds = runner.Timeout.TotalSeconds,
			Results = results.OrderBy(r => r.Name, StringComparer.Ordinal).ToList(),
		};

		foreach (W3CStatus status in Enum.GetValues(typeof(W3CStatus)))
		{
			summary.Totals[status.ToString().ToLowerInvariant()] = 0;
		}

		foreach (W3CTestResult result in summary.Results)
		{
			summary.Totals[result.Status.ToString().ToLowerInvariant()]++;
			if (!summary.Categories.TryGetValue(result.Category, out W3CCategoryTotals? totals))
			{
				totals = new W3CCategoryTotals();
				summary.Categories[result.Category] = totals;
			}

			totals.Add(result);
			if (result.Regressed)
			{
				summary.Regressions++;
			}
		}

		foreach (W3CTestCase test in suite.GetAllTests())
		{
			if (test.ExclusionReason != null)
			{
				summary.Excluded.Add(new W3CExcludedTest { Name = test.Name, Reason = test.ExclusionReason });
			}
		}

		return summary;
	}
}

/// <summary>
/// Totals of one category.
/// </summary>
internal sealed class W3CCategoryTotals
{
	private double scoreSum;

	/// <summary>
	/// Gets or sets the number of tests.
	/// </summary>
	public int Total { get; set; }

	/// <summary>
	/// Gets or sets the number of passing tests.
	/// </summary>
	public int Pass { get; set; }

	/// <summary>
	/// Gets or sets the number of failing tests.
	/// </summary>
	public int Fail { get; set; }

	/// <summary>
	/// Gets or sets the number of crashes.
	/// </summary>
	public int Crash { get; set; }

	/// <summary>
	/// Gets or sets the number of timeouts.
	/// </summary>
	public int Timeout { get; set; }

	/// <summary>
	/// Gets or sets the number of harness errors.
	/// </summary>
	public int Error { get; set; }

	/// <summary>
	/// Gets or sets the mean score of the rendered tests, or <c>null</c>.
	/// </summary>
	public double? MeanScore { get; set; }

	/// <summary>
	/// Counts one result.
	/// </summary>
	/// <param name="result">The result.</param>
	public void Add(W3CTestResult result)
	{
		this.Total++;
		switch (result.Status)
		{
			case W3CStatus.Pass:
				this.Pass++;
				break;
			case W3CStatus.Fail:
				this.Fail++;
				break;
			case W3CStatus.Crash:
				this.Crash++;
				break;
			case W3CStatus.Timeout:
				this.Timeout++;
				break;
			default:
				this.Error++;
				break;
		}

		if (result.Score != null)
		{
			this.scoreSum += result.Score.Value;
			int rendered = this.Pass + this.Fail;
			this.MeanScore = rendered > 0 ? Math.Round(this.scoreSum / rendered, 3) : null;
		}
	}
}

/// <summary>
/// An excluded test.
/// </summary>
internal sealed class W3CExcludedTest
{
	/// <summary>
	/// Gets or sets the test name.
	/// </summary>
	public string Name { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets the reason.
	/// </summary>
	public string Reason { get; set; } = string.Empty;
}

/// <summary>
/// Writes <c>summary.json</c> and the self-contained HTML report (<c>index.html</c>, relative image links, no external scripts).
/// </summary>
internal static class W3CReport
{
	private static readonly JsonSerializerOptions JsonOptions = new()
	{
		WriteIndented = true,
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
		Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
	};

	/// <summary>
	/// Writes <c>summary.json</c> and <c>index.html</c> into a folder.
	/// </summary>
	/// <param name="summary">The run summary.</param>
	/// <param name="outputDirectory">The folder.</param>
	public static void Write(W3CRunSummary summary, string outputDirectory)
	{
		Directory.CreateDirectory(outputDirectory);
		File.WriteAllText(Path.Combine(outputDirectory, "summary.json"), ToJson(summary));
		File.WriteAllText(Path.Combine(outputDirectory, "index.html"), ToHtml(summary));
	}

	/// <summary>
	/// Serializes the summary.
	/// </summary>
	/// <param name="summary">The summary.</param>
	/// <returns>The JSON text.</returns>
	public static string ToJson(W3CRunSummary summary) => JsonSerializer.Serialize(summary, JsonOptions);

	/// <summary>
	/// Builds the HTML report.
	/// </summary>
	/// <param name="summary">The summary.</param>
	/// <returns>The HTML text.</returns>
	public static string ToHtml(W3CRunSummary summary)
	{
		var html = new StringBuilder(1 << 20);
		html.Append("<!doctype html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\">\n");
		html.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n");
		html.Append("<title>W3C SVG conformance</title>\n<style>\n").Append(Css).Append("</style>\n</head>\n<body>\n");

		html.Append("<header><h1>W3C SVG 1.1 SE conformance</h1><p class=\"meta\">")
			.Append(Encode(summary.GeneratedUtc.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture)))
			.Append(" &middot; ").Append(summary.Results.Count.ToString(CultureInfo.InvariantCulture)).Append(" tests in ")
			.Append(summary.DurationSeconds.ToString("0.0", CultureInfo.InvariantCulture)).Append(" s &middot; ")
			.Append(summary.Excluded.Count.ToString(CultureInfo.InvariantCulture)).Append(" excluded &middot; pass = text-free score &le; ")
			.Append(Number(summary.PassThreshold)).Append("% &middot; timeout ")
			.Append(Number(summary.TimeoutSeconds)).Append(" s &middot; baseline regressions: ")
			.Append(summary.Regressions.ToString(CultureInfo.InvariantCulture)).Append("</p>\n<p class=\"totals\">");
		foreach (KeyValuePair<string, int> total in summary.Totals)
		{
			html.Append("<span class=\"badge s-").Append(total.Key).Append("\">").Append(total.Key).Append(' ')
				.Append(total.Value.ToString(CultureInfo.InvariantCulture)).Append("</span> ");
		}

		html.Append("</p></header>\n");

		// Totals per category.
		html.Append("<section><h2>Categories</h2><table class=\"cats\"><thead><tr><th>Category</th><th>Total</th><th>Pass</th><th>Fail</th><th>Crash</th><th>Timeout</th><th>Error</th><th>Mean score</th></tr></thead><tbody>\n");
		foreach (KeyValuePair<string, W3CCategoryTotals> category in summary.Categories)
		{
			W3CCategoryTotals t = category.Value;
			html.Append("<tr><td><a href=\"#\" data-cat=\"").Append(Encode(category.Key)).Append("\">").Append(Encode(category.Key)).Append("</a></td><td>")
				.Append(t.Total.ToString(CultureInfo.InvariantCulture)).Append("</td><td>")
				.Append(t.Pass.ToString(CultureInfo.InvariantCulture)).Append("</td><td>")
				.Append(t.Fail.ToString(CultureInfo.InvariantCulture)).Append("</td><td>")
				.Append(t.Crash.ToString(CultureInfo.InvariantCulture)).Append("</td><td>")
				.Append(t.Timeout.ToString(CultureInfo.InvariantCulture)).Append("</td><td>")
				.Append(t.Error.ToString(CultureInfo.InvariantCulture)).Append("</td><td>")
				.Append(t.MeanScore == null ? "&ndash;" : Number(t.MeanScore.Value) + "%").Append("</td></tr>\n");
		}

		html.Append("</tbody></table></section>\n");

		// Filters.
		html.Append("<section class=\"filters\"><div id=\"cat-filter\"><button class=\"on\" data-cat=\"\">all</button>");
		foreach (KeyValuePair<string, W3CCategoryTotals> category in summary.Categories)
		{
			html.Append("<button data-cat=\"").Append(Encode(category.Key)).Append("\">").Append(Encode(category.Key))
				.Append(" <small>").Append(category.Value.Total.ToString(CultureInfo.InvariantCulture)).Append("</small></button>");
		}

		html.Append("</div><div id=\"status-filter\">");
		foreach (W3CStatus status in Enum.GetValues(typeof(W3CStatus)))
		{
			string name = status.ToString().ToLowerInvariant();
			html.Append("<label><input type=\"checkbox\" checked value=\"").Append(name).Append("\"> ").Append(name).Append("</label>");
		}

		html.Append("<label><input type=\"checkbox\" id=\"only-regressed\"> regressions only</label>")
			.Append("<input type=\"search\" id=\"search\" placeholder=\"filter by name\"><span id=\"shown\"></span></div></section>\n");

		// Tests.
		html.Append("<main id=\"tests\">\n");
		foreach (W3CTestResult result in summary.Results)
		{
			AppendTest(html, result);
		}

		html.Append("</main>\n");

		if (summary.Excluded.Count > 0)
		{
			html.Append("<section><details><summary>Excluded tests (").Append(summary.Excluded.Count.ToString(CultureInfo.InvariantCulture))
				.Append(")</summary><table class=\"cats\"><tbody>\n");
			foreach (W3CExcludedTest excluded in summary.Excluded)
			{
				html.Append("<tr><td>").Append(Encode(excluded.Name)).Append("</td><td>").Append(Encode(excluded.Reason)).Append("</td></tr>\n");
			}

			html.Append("</tbody></table></details></section>\n");
		}

		html.Append("<footer>The W3C SVG 1.1 test suite and its reference images are &copy; W3C (MIT, ERCIM, Keio, Beihang). They are downloaded for testing and never committed.</footer>\n");
		html.Append("<script>\n").Append(Script).Append("</script>\n</body>\n</html>\n");
		return html.ToString();
	}

	private static void AppendTest(StringBuilder html, W3CTestResult result)
	{
		string status = result.Status.ToString().ToLowerInvariant();
		html.Append("<article class=\"test\" id=\"t-").Append(Encode(result.Name)).Append("\" data-cat=\"").Append(Encode(result.Category))
			.Append("\" data-status=\"").Append(status).Append("\" data-name=\"").Append(Encode(result.Name))
			.Append("\" data-regressed=\"").Append(result.Regressed ? "1" : "0").Append("\">\n<h3><a href=\"#t-").Append(Encode(result.Name)).Append("\">")
			.Append(Encode(result.Name)).Append("</a> <span class=\"badge s-").Append(status).Append("\">").Append(status).Append("</span>");
		if (result.Regressed)
		{
			html.Append(" <span class=\"badge s-regressed\">regressed</span>");
		}

		html.Append("</h3>\n<p class=\"scores\">score ")
			.Append(result.Score == null ? "&ndash;" : Number(result.Score.Value) + "%")
			.Append(" &middot; text-free ").Append(result.TextFreeScore == null ? "&ndash;" : Number(result.TextFreeScore.Value) + "%")
			.Append(" &middot; baseline ").Append(result.BaselineMax == null ? "&ndash;" : "&le; " + Number(result.BaselineMax.Value) + "%")
			.Append(" &middot; ").Append(result.DurationMs.ToString(CultureInfo.InvariantCulture)).Append(" ms</p>\n<div class=\"images\">");
		AppendImage(html, "reference", result.ReferenceImage, "no reference");
		AppendImage(html, "ours", result.ActualImage, result.Status.ToString().ToLowerInvariant());
		AppendImage(html, "diff", result.DiffImage, "no diff");
		html.Append("</div>\n");
		if (result.Error != null)
		{
			html.Append("<pre class=\"error\">").Append(Encode(result.Error)).Append("</pre>\n");
		}

		if (result.Warnings.Count > 0)
		{
			html.Append("<details><summary>").Append(result.Warnings.Count.ToString(CultureInfo.InvariantCulture))
				.Append(result.Warnings.Count == 1 ? " warning" : " warnings").Append("</summary><ul>");
			foreach (string warning in result.Warnings)
			{
				html.Append("<li>").Append(Encode(warning)).Append("</li>");
			}

			html.Append("</ul></details>\n");
		}

		html.Append("</article>\n");
	}

	private static void AppendImage(StringBuilder html, string caption, string? source, string placeholder)
	{
		html.Append("<figure>");
		if (source != null)
		{
			html.Append("<a href=\"").Append(Encode(source)).Append("\"><img loading=\"lazy\" width=\"480\" height=\"360\" alt=\"")
				.Append(caption).Append("\" src=\"").Append(Encode(source)).Append("\"></a>");
		}
		else
		{
			html.Append("<div class=\"placeholder\">").Append(Encode(placeholder)).Append("</div>");
		}

		html.Append("<figcaption>").Append(caption).Append("</figcaption></figure>");
	}

	private static string Encode(string text) => WebUtility.HtmlEncode(text);

	private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

	private const string Css = """
		:root { --bg: #fff; --fg: #1d1d1f; --muted: #6e6e73; --line: #d2d2d7; --card: #f5f5f7;
			--pass: #1a7f37; --fail: #bf8700; --crash: #cf222e; --timeout: #8250df; --error: #57606a; }
		@media (prefers-color-scheme: dark) { :root { --bg: #161618; --fg: #f5f5f7; --muted: #a1a1a6; --line: #3a3a3c; --card: #222224; } }
		* { box-sizing: border-box; }
		body { margin: 0; padding: 16px; background: var(--bg); color: var(--fg); font: 14px/1.4 system-ui, sans-serif; }
		h1 { margin: 0 0 4px; font-size: 22px; } h2 { font-size: 16px; } h3 { margin: 0 0 4px; font-size: 15px; }
		a { color: inherit; } .meta, .scores, figcaption, footer { color: var(--muted); }
		.badge { display: inline-block; padding: 1px 8px; border-radius: 10px; color: #fff; font-size: 12px; font-weight: 600; }
		.s-pass { background: var(--pass); } .s-fail { background: var(--fail); } .s-crash { background: var(--crash); }
		.s-timeout { background: var(--timeout); } .s-error { background: var(--error); } .s-regressed { background: #000; outline: 2px solid var(--crash); }
		table.cats { border-collapse: collapse; } .cats th, .cats td { padding: 3px 10px; border-bottom: 1px solid var(--line); text-align: right; }
		.cats th:first-child, .cats td:first-child { text-align: left; }
		.filters { position: sticky; top: 0; z-index: 1; background: var(--bg); padding: 8px 0; border-bottom: 1px solid var(--line); }
		.filters button { margin: 2px; padding: 3px 10px; border: 1px solid var(--line); border-radius: 14px; background: var(--card); color: var(--fg); cursor: pointer; }
		.filters button.on { background: var(--fg); color: var(--bg); }
		#status-filter { margin-top: 6px; display: flex; flex-wrap: wrap; gap: 12px; align-items: center; }
		#search { padding: 3px 8px; border: 1px solid var(--line); border-radius: 6px; background: var(--bg); color: var(--fg); }
		.test { margin: 16px 0; padding: 12px; background: var(--card); border-radius: 8px; }
		.images { display: flex; flex-wrap: wrap; gap: 8px; }
		figure { margin: 0; flex: 1 1 240px; max-width: 480px; }
		figure img, .placeholder { display: block; width: 100%; height: auto; aspect-ratio: 4 / 3; border: 1px solid var(--line); background: #fff; }
		.placeholder { display: flex; align-items: center; justify-content: center; color: var(--muted); background: repeating-linear-gradient(45deg, var(--card), var(--card) 8px, var(--bg) 8px, var(--bg) 16px); }
		pre.error { white-space: pre-wrap; color: var(--crash); font-size: 12px; margin: 8px 0 0; }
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
