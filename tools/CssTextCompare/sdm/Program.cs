// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

// Measures ../cases.json with System.Drawing.Managed and writes the results in the format of measure-browser.js.
// Usage: dotnet run -- <gdi|typographic|css> <cases.json> <fonts dir> <out.json>
//        dotnet run -- breaks <probe.json> <fonts dir> <out.json> (the break opportunities of the probe strings)
//        dotnet run -- metrics <probe.json> <fonts dir> <out.json> (line-height: normal and baseline of the probe fonts)
// For css: CSS_PLATFORM=windows|linux (default windows), CSS_BROWSER=chromium|firefox (default chromium).
string mode = args.Length > 0 ? args[0] : "gdi";
string casesPath = args.Length > 1 ? args[1] : "../cases.json";
string fontDir = args.Length > 2 ? args[2] : "../fonts";
string outPath = args.Length > 3 ? args[3] : $"sdm-{mode}.json";

JsonNode root = JsonNode.Parse(File.ReadAllText(mode is "widths" or "breaks" or "metrics" ? "../cases.json" : casesPath))!;
using var fonts = new PrivateFontCollection();
foreach (string file in Directory.GetFiles(fontDir, "*.ttf").OrderBy(f => f, StringComparer.Ordinal))
{
	fonts.AddFontFile(file);
}

var familyNames = new Dictionary<string, string>();
foreach (KeyValuePair<string, JsonNode?> f in root["families"]!.AsObject())
{
	familyNames[f.Key] = f.Value!["name"]!.GetValue<string>();
}

if (mode == "widths")
{
	// Exact (unrounded) single-line widths of the probes of <cases path>: [{family, size, text}].
	var probes = JsonNode.Parse(File.ReadAllText(casesPath))!.AsArray();
	foreach (JsonNode? p in probes)
	{
		FontFamily family = fonts.Families.First(f => f.Name == familyNames[p!["family"]!.GetValue<string>()]);
		using var probeFont = new Font(family, p["size"]!.GetValue<float>(), FontStyle.Regular, GraphicsUnit.Pixel);
		CssTextMetrics m = CssTextMeasurer.Measure(p["text"]!.GetValue<string>(), probeFont, 0, new CssTextOptions { WhiteSpace = CssWhiteSpace.Pre, Platform = CssTextPlatform.Linux });
		p["w"] = m.Lines[0].Width;
	}

	File.WriteAllText(outPath, probes.ToJsonString());
	return;
}

if (mode == "metrics")
{
	// line-height: normal of the metric probes of a probe-browser.js result (<cases path>): [{family, style, size, h, base}].
	var probes = JsonNode.Parse(File.ReadAllText(casesPath))!["metrics"]!.AsArray();
	var metricResults = new JsonArray();
	foreach (JsonNode? p in probes)
	{
		string key = p!["family"]!.GetValue<string>();
		if (!familyNames.TryGetValue(key, out string? name))
		{
			continue;
		}

		string st = p["style"]!.GetValue<string>();
		FontStyle style = (st.Contains('b') ? FontStyle.Bold : 0) | (st.Contains('i') ? FontStyle.Italic : 0);
		using var probeFont = new Font(fonts.Families.First(f => f.Name == name), p["size"]!.GetValue<float>(), style, GraphicsUnit.Pixel);
		CssTextMetrics m = CssTextMeasurer.Measure("xH", probeFont, 0, new CssTextOptions
		{
			WhiteSpace = CssWhiteSpace.Pre,
			Platform = Environment.GetEnvironmentVariable("CSS_PLATFORM") == "linux" ? CssTextPlatform.Linux : CssTextPlatform.Windows,
			Browser = Firefox() ? CssBrowser.Firefox : CssBrowser.Chromium,
		});
		metricResults.Add(new JsonObject { ["family"] = key, ["style"] = st, ["size"] = p["size"]!.GetValue<double>(), ["h"] = m.Height, ["base"] = m.Lines[0].Baseline });
	}

	File.WriteAllText(outPath, metricResults.ToJsonString());
	return;
}

if (mode == "breaks")
{
	// The break opportunities of the strings of a probe-browser.js result (<cases path>): the lines in a width of 0.
	var probes = JsonNode.Parse(File.ReadAllText(casesPath))!["breaks"]!.AsArray();
	var breakResults = new JsonArray();
	foreach (JsonNode? p in probes)
	{
		FontFamily family = fonts.Families.First(f => f.Name == familyNames[p!["family"]!.GetValue<string>()]);
		using var probeFont = new Font(family, 16, FontStyle.Regular, GraphicsUnit.Pixel);
		string text = p["text"]!.GetValue<string>();
		CssTextMetrics m = CssTextMeasurer.Measure(text, probeFont, 0.01F, new CssTextOptions { Browser = Firefox() ? CssBrowser.Firefox : CssBrowser.Chromium });
		var starts = new JsonArray();
		foreach (CssTextLine line in m.Lines.Skip(1))
		{
			int start = line.Start;
			while (start < text.Length && char.IsWhiteSpace(text[start]))
			{
				start++;
			}

			starts.Add(start);
		}

		breakResults.Add(new JsonObject { ["family"] = p["family"]!.GetValue<string>(), ["text"] = text, ["starts"] = starts });
	}

	File.WriteAllText(outPath, breakResults.ToJsonString());
	return;
}

using var bitmap = new Bitmap(1, 1);
using Graphics g = Graphics.FromImage(bitmap);
g.PageUnit = GraphicsUnit.Pixel;
var results = new JsonArray();
var fontCache = new Dictionary<(string, FontStyle, float), Font>();
foreach (JsonNode? node in root["cases"]!.AsArray())
{
	var c = node!.AsObject();
	string text = c["text"]!.GetValue<string>();
	float size = c["size"]!.GetValue<float>();
	float? width = c["width"] is JsonValue w ? w.GetValue<float>() : null;
	FontStyle style = (c["bold"]!.GetValue<bool>() ? FontStyle.Bold : 0) | (c["italic"]!.GetValue<bool>() ? FontStyle.Italic : 0);
	string familyName = familyNames[c["family"]!.GetValue<string>()];
	if (!fontCache.TryGetValue((familyName, style, size), out Font? font))
	{
		FontFamily family = fonts.Families.First(f => f.Name == familyName);
		font = new Font(family, size, style, GraphicsUnit.Pixel);
		fontCache[(familyName, style, size)] = font;
	}

	JsonObject result = mode switch
	{
		"css" => MeasureCss(c, text, font, width),
		_ => MeasureGdi(g, text, font, width, mode == "typographic"),
	};
	result["id"] = c["id"]!.GetValue<string>();
	results.Add(result);
}

string engine = "sdm-" + mode + (mode == "css" ? "-" + (Firefox() ? "firefox-" : string.Empty) + (Environment.GetEnvironmentVariable("CSS_PLATFORM") ?? "windows") : string.Empty);
var output = new JsonObject { ["engine"] = engine, ["results"] = results };
File.WriteAllText(outPath, output.ToJsonString());
Console.WriteLine($"{engine}: {results.Count} cases -> {outPath}");

static JsonObject MeasureGdi(Graphics g, string text, Font font, float? width, bool typographic)
{
	using StringFormat format = typographic ? new StringFormat(StringFormat.GenericTypographic) : new StringFormat();
	SizeF size = g.MeasureString(text, font, new SizeF(width ?? 0, 0), format);

	// Lines: the character ranges grouped by their top.
	var chars = new List<(int Index, int Units, RectangleF Bounds)>();
	var layout = new RectangleF(0, 0, width ?? 0, 0);
	var ranges = new List<CharacterRange>();
	for (int i = 0; i < text.Length; i++)
	{
		int units = char.IsHighSurrogate(text[i]) && i + 1 < text.Length ? 2 : 1;
		ranges.Add(new CharacterRange(i, units));
		i += units - 1;
	}

	for (int k = 0; k < ranges.Count; k += 32)
	{
		CharacterRange[] batch = ranges.Skip(k).Take(32).ToArray();
		format.SetMeasurableCharacterRanges(batch);
		Region[] regions = g.MeasureCharacterRanges(text, font, layout, format);
		for (int j = 0; j < regions.Length; j++)
		{
			RectangleF b = regions[j].GetBounds(g);
			regions[j].Dispose();
			if (b.Width > 0 || b.Height > 0)
			{
				chars.Add((batch[j].First, batch[j].Length, b));
			}
		}
	}

	return Result(size.Width, size.Height, Lines(text, chars));
}

static JsonObject MeasureCss(JsonObject c, string text, Font font, float? width)
{
	var options = new CssTextOptions
	{
		WhiteSpace = c["whiteSpace"]!.GetValue<string>() switch
		{
			"nowrap" => CssWhiteSpace.NoWrap,
			"pre" => CssWhiteSpace.Pre,
			"pre-wrap" => CssWhiteSpace.PreWrap,
			"pre-line" => CssWhiteSpace.PreLine,
			_ => CssWhiteSpace.Normal,
		},
		OverflowWrap = c["overflowWrap"]!.GetValue<string>() switch
		{
			"break-word" => CssOverflowWrap.BreakWord,
			"anywhere" => CssOverflowWrap.Anywhere,
			_ => CssOverflowWrap.Normal,
		},
		LineHeight = CssLineHeight.Parse(c["lineHeight"]!.ToString()),
		Platform = Environment.GetEnvironmentVariable("CSS_PLATFORM") == "linux" ? CssTextPlatform.Linux : CssTextPlatform.Windows,
		Browser = Firefox() ? CssBrowser.Firefox : CssBrowser.Chromium,
	};
	CssTextMetrics m = CssTextMeasurer.Measure(text, font, width ?? 0, options);
	var lines = new JsonArray();
	float widest = 0;
	foreach (CssTextLine line in m.Lines)
	{
		widest = MathF.Max(widest, line.Width);
		lines.Add(new JsonObject
		{
			["s"] = line.Start,
			["e"] = line.Start + line.Length,
			["x"] = 0,
			["w"] = Round(line.Width),
			["t"] = Round(line.Top),
		});
	}

	JsonObject result = Result(m.Width, m.Height, lines);
	result["tw"] = Round(width is null ? m.Width : widest);
	return result;
}

// CSS_BROWSER=firefox measures the Firefox layout (default Chromium).
static bool Firefox() => Environment.GetEnvironmentVariable("CSS_BROWSER") == "firefox";

static JsonArray Lines(string text, List<(int Index, int Units, RectangleF Bounds)> chars)
{
	var lines = new JsonArray();
	int k = 0;
	while (k < chars.Count)
	{
		float top = chars[k].Bounds.Top;
		int start = k;
		while (k < chars.Count && MathF.Abs(chars[k].Bounds.Top - top) < 1)
		{
			k++;
		}

		var line = chars.GetRange(start, k - start);
		float left = line.Min(ch => ch.Bounds.Left);
		var ink = line.Where(ch => !char.IsWhiteSpace(text[ch.Index]) && ch.Bounds.Width > 0).ToList();
		float right = ink.Count > 0 ? ink.Max(ch => ch.Bounds.Right) : left;
		lines.Add(new JsonObject
		{
			["s"] = line[0].Index,
			["e"] = line[^1].Index + line[^1].Units,
			["x"] = Round(left),
			["w"] = Round(right - left),
			["wa"] = Round(line.Max(ch => ch.Bounds.Right) - left),
			["t"] = Round(top),
		});
	}

	return lines;
}

static JsonObject Result(float width, float height, JsonArray lines)
	=> new() { ["w"] = Round(width), ["h"] = Round(height), ["lines"] = lines };

static double Round(float v) => Math.Round(v * 64.0) / 64.0;
