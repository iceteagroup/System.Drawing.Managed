// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Concurrency;
using System.Drawing.Engine.Text.Layout;
using System.Drawing.Text;
using System.Text.Json;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// The CSS text properties beyond white space and line height (<see cref="CssTextOptions"/>: letter and word spacing,
/// word-break, hyphens, font-feature-settings, font-variation-settings, text-align: justify) against Chromium:
/// tools/CssTextCompare/features (the cases, made by make_cases.py, and the fonts) and
/// golden/features-chromium-linux.json (measure-features.js, Chromium on Linux without font hinting).
/// </summary>
/// <remarks>
/// Each visible character is compared: the line it is on and its left edge. A soft hyphen is left out (Chromium reports
/// the rectangle of one that ends a line on the next line).
/// </remarks>
public class CssTextFeatureTests
{
	private static readonly Lazy<Harness> Data = new(() => new Harness());

	private readonly ITestOutputHelper output;

	public CssTextFeatureTests(ITestOutputHelper output) => this.output = output;

	public static TheoryData<string> Kinds() => new() { "letter-spacing", "word-spacing", "spacing", "word-break", "hyphens", "features", "variations", "justify" };

	[Theory]
	[MemberData(nameof(Kinds))]
	public void MatchesChromium(string kind)
	{
		Harness h = Data.Value;
		int cases = 0, exact = 0;
		var failures = new List<string>();
		foreach ((Case c, JsonElement golden) in h.Golden.Where(g => g.Case.Kind == kind))
		{
			cases++;
			string? failure = Compare(h, c, golden);
			if (failure is null)
			{
				exact++;
			}
			else
			{
				failures.Add(failure);
			}
		}

		this.output.WriteLine($"{kind}: {exact}/{cases} cases match");
		foreach (string f in failures)
		{
			this.output.WriteLine(f);
		}

		Assert.True(cases > 0);
		Assert.Empty(failures);
	}

	[Fact]
	public void DefaultsChangeNothing()
	{
		// The new properties at their defaults lay text out as before they existed (no options at all).
		Harness h = Data.Value;
		var defaults = new CssTextOptions
		{
			LetterSpacing = 0,
			WordSpacing = 0,
			WordBreak = CssWordBreak.Normal,
			Hyphens = null,
			TextAlign = CssTextAlign.Auto,
			TextJustify = CssTextJustify.Auto,
			TextDecorationSkipInk = CssTextDecorationSkipInk.None,
			FontFeatureSettings = null,
			FontVariationSettings = null,
			FontPalette = null,
			Platform = CssTextPlatform.Linux,
		};
		var invalid = new CssTextOptions { FontFeatureSettings = "smcp", FontVariationSettings = "wdth 120", Platform = CssTextPlatform.Linux };
		var normal = new CssTextOptions { FontFeatureSettings = "normal", FontVariationSettings = "normal", Platform = CssTextPlatform.Linux };
		foreach ((Case c, _) in h.Golden)
		{
			using Font font = new(h.Family(c.Family), c.Size, FontStyle.Underline, GraphicsUnit.Pixel);
			string expected = Positions(c, font, new CssTextOptions { Platform = CssTextPlatform.Linux });
			Assert.Equal(expected, Positions(c, font, defaults));
			Assert.Equal(expected, Positions(c, font, invalid));
			Assert.Equal(expected, Positions(c, font, normal));
		}
	}

	[Fact]
	public void OptionsAreCopied()
	{
		var palette = CssFontPalette.FromPalette(1, new Dictionary<int, Color> { [0] = Color.Cyan });
		var options = new CssTextOptions
		{
			LetterSpacing = 1.5F,
			WordSpacing = -2,
			WordBreak = CssWordBreak.KeepAll,
			Hyphens = CssHyphens.Manual,
			TextAlign = CssTextAlign.Justify,
			TextJustify = CssTextJustify.InterCharacter,
			TextDecorationSkipInk = CssTextDecorationSkipInk.Auto,
			FontFeatureSettings = "\"tnum\"",
			FontVariationSettings = "\"wdth\" 120",
			FontPalette = palette,
		};
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		g.CssTextOptions = options;
		CssTextOptions copy = g.CssTextOptions!;
		Assert.NotSame(options, copy);
		Assert.Equal((1.5F, -2F, CssWordBreak.KeepAll, CssHyphens.Manual, CssTextAlign.Justify, CssTextJustify.InterCharacter, CssTextDecorationSkipInk.Auto, "\"tnum\"", "\"wdth\" 120"), (copy.LetterSpacing, copy.WordSpacing, copy.WordBreak, copy.Hyphens, copy.TextAlign, copy.TextJustify, copy.TextDecorationSkipInk, copy.FontFeatureSettings, copy.FontVariationSettings));
		Assert.Same(palette, copy.FontPalette);
		Assert.Equal(1, palette.BasePalette);
		Assert.Equal(Color.Cyan, palette.OverrideColors[0]);
		Assert.Throws<ArgumentOutOfRangeException>(() => CssFontPalette.FromPalette(-1));
	}

	[Fact]
	public void VariationsAreDrawn()
	{
		// "Cmp Var" at wdth 130 draws its letters 1.3 times as wide (the varied face draws, not only measures).
		Harness h = Data.Value;
		using Font font = new(h.Family("var"), 40, GraphicsUnit.Pixel);
		int Ink(string? settings)
		{
			using Bitmap bitmap = new(200, 60);
			using Graphics g = Graphics.FromImage(bitmap);
			g.Clear(Color.White);
			g.TextLayoutMode = TextLayoutMode.Css;
			g.CssTextOptions = new CssTextOptions { FontVariationSettings = settings, Platform = CssTextPlatform.Linux };
			g.DrawString("HHH", font, Brushes.Black, 0, 0, StringFormat.GenericTypographic);
			int left = int.MaxValue, right = -1;
			for (int x = 0; x < 200; x++)
			{
				for (int y = 0; y < 60; y++)
				{
					if (bitmap.GetPixel(x, y).R < 128)
					{
						left = Math.Min(left, x);
						right = Math.Max(right, x);
					}
				}
			}

			return right - left + 1;
		}

		int normal = Ink(null), wide = Ink("\"wdth\" 130"), clamped = Ink("\"wdth\" 500");
		Assert.InRange(wide / (double)normal, 1.25, 1.35);
		Assert.Equal(wide, clamped);
	}

	[Fact]
	public void PalettesMatchChromium()
	{
		// tools/CssTextCompare/features/render/palettes.html: five palettes (rows) on three color glyphs (columns).
		Harness h = Data.Value;
		CssFontPalette[] palettes = [CssFontPalette.Normal, CssFontPalette.Light, CssFontPalette.Dark, CssFontPalette.FromPalette(2), CssFontPalette.FromPalette(1, new Dictionary<int, Color> { [0] = Color.FromArgb(0, 255, 255) })];
		(string Family, string Text)[] cells = [("palette", "\uE000"), ("palette", "\uE001"), ("palette0", "\uE000")];
		using Bitmap actual = new(288, 480);
		using (Graphics g = Graphics.FromImage(actual))
		{
			g.Clear(Color.White);
			g.TextLayoutMode = TextLayoutMode.Css;
			for (int r = 0; r < palettes.Length; r++)
			{
				g.CssTextOptions = new CssTextOptions { FontPalette = palettes[r], Platform = CssTextPlatform.Linux };
				for (int c = 0; c < cells.Length; c++)
				{
					using Font font = new(h.Family(cells[c].Family), 64, GraphicsUnit.Pixel);
					g.DrawString(cells[c].Text, font, Brushes.Black, (c * 96) + 16, (r * 96) + 16, StringFormat.GenericTypographic);
				}
			}
		}

		using Bitmap expected = new(Harness.FeatureFile("render", "palettes-chromium.png"));
		for (int r = 0; r < palettes.Length; r++)
		{
			for (int c = 0; c < cells.Length; c++)
			{
				double difference = BestCellDifference(expected, actual, c * 96, r * 96, 96);
				this.output.WriteLine($"palette {r} glyph {c}: {difference:0.00}");
				Assert.True(difference < 1.0, $"palette {r}, glyph {c}: mean difference {difference:0.00} per channel");
			}
		}

		// The GDI layout draws with the palette too (the dark palette: Chromium's third row, at the same place).
		using Bitmap gdi = new(288, 480);
		using (Graphics g = Graphics.FromImage(gdi))
		{
			g.Clear(Color.White);
			g.TextLayoutMode = TextLayoutMode.Gdi;
			g.CssTextOptions = new CssTextOptions { FontPalette = palettes[2] };
			using Font font = new(h.Family("palette"), 64, GraphicsUnit.Pixel);
			g.DrawString("\uE000", font, Brushes.Black, 16, (2 * 96) + 16, StringFormat.GenericTypographic);
		}

		Assert.True(BestCellDifference(expected, gdi, 0, 2 * 96, 96) < 1.0, "the GDI layout draws the dark palette");
	}

	[Fact]
	public void FontSettingsApplyToTheGdiLayout()
	{
		Harness h = Data.Value;

		// Variations: Cmp Var at wdth 130 is drawn 1.3 times as wide.
		using Font var = new(h.Family("var"), 40, GraphicsUnit.Pixel);
		int normal = InkWidth(var, "HHH", null, TextLayoutMode.Gdi), wide = InkWidth(var, "HHH", new CssTextOptions { FontVariationSettings = "\"wdth\" 130" }, TextLayoutMode.Gdi);
		Assert.InRange(wide / (double)normal, 1.25, 1.35);
		Assert.InRange(InkWidth(var, "HHH", new CssTextOptions { FontVariationSettings = "\"wdth\" 130" }, TextLayoutMode.Css), wide - 1, wide + 1);

		// Features: tabular figures make Caladea's "1111" as wide as "0000"; without them the ones are narrower.
		using Font caladea = new(h.Family("caladea"), 40, GraphicsUnit.Pixel);
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TextLayoutMode = TextLayoutMode.Gdi;
		float Width(string text, string? features)
		{
			g.CssTextOptions = features is null ? null : new CssTextOptions { FontFeatureSettings = features };
			return g.MeasureString(text, caladea, PointF.Empty, StringFormat.GenericTypographic).Width;
		}

		Assert.NotEqual(Width("1111", null), Width("0000", null), 0.01F);
		Assert.Equal(Width("0000", "\"tnum\" 1"), Width("1111", "\"tnum\" 1"), 0.01F);
		Assert.Equal(Width("1111", null), Width("1111", "\"tnum\" 0"), 0.01F);

		// Skip-ink: the GDI underline has gaps at the descenders, as the CSS one.
		using Font sans = new(h.Family("sans"), 48, FontStyle.Underline, GraphicsUnit.Pixel);
		Assert.True(UnderlineGaps(sans, TextLayoutMode.Gdi, CssTextDecorationSkipInk.Auto) >= 4);
		Assert.Equal(0, UnderlineGaps(sans, TextLayoutMode.Gdi, CssTextDecorationSkipInk.None));
		Assert.Equal(UnderlineGaps(sans, TextLayoutMode.Css, CssTextDecorationSkipInk.Auto), UnderlineGaps(sans, TextLayoutMode.Gdi, CssTextDecorationSkipInk.Auto));
	}

	[Fact]
	public void LayoutPropertiesDoNotApplyToTheGdiLayout()
	{
		// Spacing, word-break, hyphens and justification are CSS layout properties: the GDI layout is unchanged.
		Harness h = Data.Value;
		using Font font = new(h.Family("sans"), 16, FontStyle.Underline, GraphicsUnit.Pixel);
		const string Text = "Hyphen\u00ADation and justification of a paragraph that wraps over lines.";
		var layoutOnly = new CssTextOptions { LetterSpacing = 3, WordSpacing = 5, WordBreak = CssWordBreak.BreakAll, Hyphens = CssHyphens.Manual, TextAlign = CssTextAlign.Justify };
		foreach (CssTextOptions? options in new[] { layoutOnly, new CssTextOptions(), null })
		{
			using Bitmap a = Draw(null), b = Draw(options);
			for (int y = 0; y < a.Height; y++)
			{
				for (int x = 0; x < a.Width; x++)
				{
					Assert.Equal(a.GetPixel(x, y), b.GetPixel(x, y));
				}
			}
		}

		Bitmap Draw(CssTextOptions? options)
		{
			var bitmap = new Bitmap(160, 120);
			using Graphics g = Graphics.FromImage(bitmap);
			g.Clear(Color.White);
			g.TextLayoutMode = TextLayoutMode.Gdi;
			g.CssTextOptions = options;
			g.DrawString(Text, font, Brushes.Black, new RectangleF(0, 0, 150, 120));
			return bitmap;
		}
	}

	/// <summary>The width of the ink of <paramref name="text"/> drawn in a layout mode.</summary>
	private static int InkWidth(Font font, string text, CssTextOptions? options, TextLayoutMode mode)
	{
		using Bitmap bitmap = new(240, 60);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.White);
		g.TextLayoutMode = mode;
		g.CssTextOptions = options;
		g.DrawString(text, font, Brushes.Black, 0, 0, StringFormat.GenericTypographic);
		int left = int.MaxValue, right = -1;
		for (int x = 0; x < bitmap.Width; x++)
		{
			for (int y = 0; y < bitmap.Height; y++)
			{
				if (bitmap.GetPixel(x, y).R < 128)
				{
					left = Math.Min(left, x);
					right = Math.Max(right, x);
				}
			}
		}

		return right - left + 1;
	}

	/// <summary>The number of gaps in the underline of "gjpqy Typography" drawn in a layout mode.</summary>
	private static int UnderlineGaps(Font font, TextLayoutMode mode, CssTextDecorationSkipInk skipInk)
	{
		using Bitmap bitmap = new(480, 80);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.White);
		g.TextLayoutMode = mode;
		g.CssTextOptions = new CssTextOptions { TextDecorationSkipInk = skipInk, WhiteSpace = CssWhiteSpace.Pre };
		g.DrawString("gjpqy Typography", font, Brushes.Black, 0, 0, StringFormat.GenericTypographic);

		// The underline row: the row with the most ink in the lower part; gaps: runs of white inside the text extent.
		int row = Enumerable.Range(40, 40).OrderByDescending(y => Enumerable.Range(0, 480).Count(x => bitmap.GetPixel(x, y).R < 128)).First();
		bool[] ink = Enumerable.Range(0, 480).Select(x => bitmap.GetPixel(x, row).R < 128).ToArray();
		int first = Array.IndexOf(ink, true), last = Array.LastIndexOf(ink, true), gaps = 0;
		for (int x = first + 1; x <= last; x++)
		{
			gaps += !ink[x] && ink[x - 1] ? 1 : 0;
		}

		return gaps;
	}

	[Fact]
	public void SkipInkMatchesChromium()
	{
		// tools/CssTextCompare/features/render/skip-ink.html: underlined "gjpqy Typography", Cmp Sans then Cmp Serif, with
		// skip-ink auto (rows at 10 and 90) and none (170, 250).
		Harness h = Data.Value;
		using Bitmap actual = new(500, 330);
		using (Graphics g = Graphics.FromImage(actual))
		{
			g.Clear(Color.White);
			g.TextLayoutMode = TextLayoutMode.Css;
			foreach ((string family, int top, CssTextDecorationSkipInk ink) in new[] { ("sans", 10, CssTextDecorationSkipInk.Auto), ("serif", 90, CssTextDecorationSkipInk.Auto), ("sans", 170, CssTextDecorationSkipInk.None), ("serif", 250, CssTextDecorationSkipInk.None) })
			{
				g.CssTextOptions = new CssTextOptions { TextDecorationSkipInk = ink, Platform = CssTextPlatform.Linux, WhiteSpace = CssWhiteSpace.Pre, LineHeight = CssLineHeight.Parse("1") };
				using Font font = new(h.Family(family), 48, FontStyle.Underline, GraphicsUnit.Pixel);
				g.DrawString("gjpqy Typography", font, Brushes.Black, 10, top, StringFormat.GenericTypographic);
			}
		}

		using Bitmap expected = new(Harness.FeatureFile("render", "skip-ink-chromium.png"));

		// The underline row: the darkest long row of the skip-ink none text, in each image.
		static int UnderlineRow(Bitmap b, int top)
			=> Enumerable.Range(top + 40, 35).OrderByDescending(y => Enumerable.Range(10, 470).Count(x => b.GetPixel(x, y).R < 128)).First();

		static bool[] Coverage(Bitmap b, int y) => Enumerable.Range(0, 490).Select(x => b.GetPixel(x, y).R < 128).ToArray();

		foreach ((int top, int noneTop, double minimum) in new[] { (10, 170, 0.85), (90, 250, 0.95) })
		{
			bool[] chromium = Coverage(expected, UnderlineRow(expected, noneTop) - (noneTop - top));
			bool[] sdm = Coverage(actual, UnderlineRow(actual, noneTop) - (noneTop - top));
			int both = chromium.Zip(sdm).Count(p => p.First && p.Second), either = chromium.Zip(sdm).Count(p => p.First || p.Second);
			double overlap = both / (double)either;
			this.output.WriteLine($"row {top}: coverage overlap {overlap:0.000}");
			Assert.True(overlap >= minimum, $"row {top}: the underline row covers {overlap:P1} of Chromium's");

			// Without skip-ink the underline is whole.
			Assert.True(Coverage(actual, UnderlineRow(actual, noneTop)).Skip(12).Take(330).All(v => v));
		}
	}

	/// <summary>The mean difference per channel of two cells, at the offset (up to 12 px down, 3 across) that fits best.</summary>
	private static double BestCellDifference(Bitmap expected, Bitmap actual, int x0, int y0, int size)
	{
		double best = double.MaxValue;
		for (int dy = -12; dy <= 12; dy++)
		{
			for (int dx = -3; dx <= 3; dx++)
			{
				if (y0 + dy < 0 || x0 + dx < 0 || y0 + dy + size > actual.Height || x0 + dx + size > actual.Width)
				{
					continue;
				}

				long sum = 0;
				for (int y = 0; y < size; y += 2)
				{
					for (int x = 0; x < size; x += 2)
					{
						Color a = expected.GetPixel(x0 + x, y0 + y), b = actual.GetPixel(x0 + dx + x, y0 + dy + y);
						sum += Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
					}
				}

				best = Math.Min(best, sum / (3.0 * (size / 2) * (size / 2)));
			}
		}

		return best;
	}

	/// <summary>The layout of a case as text: each line's start and the left edge of each character.</summary>
	private static string Positions(Case c, Font font, CssTextOptions options)
	{
		TextLayout layout = TextLayout.Rent();
		try
		{
			using var format = new StringFormat(StringFormat.GenericTypographic);
			options.WhiteSpace = c.Width is null ? CssWhiteSpace.Pre : CssWhiteSpace.Normal;
			TextLayoutFormat f = TextLayoutBridge.ToLayoutFormat(format, TextLayoutMode.Css, 1F, options);
			layout.Run(c.Text, TextLayoutBridge.CreateLayoutFont(font, c.Size), new RectangleF(0, 0, c.Width ?? 0, 0), f);
			var rects = new List<RectangleF>();
			var text = new System.Text.StringBuilder();
			for (int k = 0; k < layout.LineCount; k++)
			{
				text.Append('|').Append(layout.GetLineInfo(k).SourceStart);
			}

			for (int i = 0; i < c.Text.Length; i++)
			{
				rects.Clear();
				layout.GetRangeBounds(i, 1, rects);
				text.Append(';').Append(rects.Count == 0 ? "-" : rects[0].Left.ToString("R", Globalization.CultureInfo.InvariantCulture));
			}

			return text.ToString();
		}
		finally
		{
			TextLayout.Return(layout);
		}
	}

	/// <summary>Lays a case out with SDM and compares each character with Chromium; returns null when all match.</summary>
	private static string? Compare(Harness h, Case c, JsonElement golden)
	{
		using Font font = new(h.Family(c.Family), c.Size, FontStyle.Regular, GraphicsUnit.Pixel);
		CssTextOptions options = c.Options();
		TextLayout layout = TextLayout.Rent();
		var rects = new List<RectangleF>();
		try
		{
			using var format = new StringFormat(StringFormat.GenericTypographic);
			format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
			TextLayoutFormat f = TextLayoutBridge.ToLayoutFormat(format, TextLayoutMode.Css, 1F, options);
			layout.Run(c.Text, TextLayoutBridge.CreateLayoutFont(font, c.Size), new RectangleF(0, 0, c.Width ?? 0, 0), f);

			// Chromium's line tops, to line indexes.
			var goldenTops = golden.GetProperty("lines").EnumerateArray().Select(l => l[3].GetSingle()).ToList();
			var sdmTops = new List<float>();
			var problems = new List<string>();
			foreach (JsonElement ch in golden.GetProperty("chars").EnumerateArray())
			{
				int i = ch[0].GetInt32();
				char cc = c.Text[i];
				if (char.IsWhiteSpace(cc) || cc == '\u00AD' || (i > 0 && c.Text[i - 1] == '\u00AD'))
				{
					continue;
				}

				float left = ch[1].GetSingle();
				rects.Clear();
				layout.GetRangeBounds(i, char.IsHighSurrogate(cc) ? 2 : 1, rects);
				if (rects.Count == 0)
				{
					problems.Add($"#{i} '{cc}' not laid out");
					continue;
				}

				RectangleF r = rects[0];
				if (!sdmTops.Exists(t => MathF.Abs(t - r.Top) < 1))
				{
					sdmTops.Add(r.Top);
				}

				int sdmLine = sdmTops.FindIndex(t => MathF.Abs(t - r.Top) < 1);
				int goldenLine = goldenTops.FindIndex(t => MathF.Abs(t - FindTop(golden, i, goldenTops)) < 0.01F);
				if (sdmLine != goldenLine || MathF.Abs(r.Left - left) > 0.5F)
				{
					problems.Add($"#{i} '{cc}' line {sdmLine}/{goldenLine} x {r.Left:0.##}/{left:0.##}");
				}
			}

			return problems.Count == 0 ? null : $"{c.Id} ({c.Style}): {problems.Count} chars differ: {string.Join("; ", problems.Take(4))}";
		}
		finally
		{
			TextLayout.Return(layout);
		}
	}

	/// <summary>The top of the line of character <paramref name="index"/> in Chromium's results.</summary>
	private static float FindTop(JsonElement golden, int index, List<float> tops)
	{
		JsonElement[] lines = golden.GetProperty("lines").EnumerateArray().ToArray();
		float top = tops[0];
		foreach (JsonElement l in lines)
		{
			if (l[0].GetInt32() <= index)
			{
				top = l[3].GetSingle();
			}
		}

		return top;
	}

	private sealed record Case(string Id, string Kind, string Family, float Size, string Text, float? Width, Dictionary<string, string> CssStyle)
	{
		public string Style => string.Join("; ", this.CssStyle.Select(s => s.Key + ": " + s.Value));

		public CssTextOptions Options()
		{
			var o = new CssTextOptions
			{
				WhiteSpace = this.Width is null ? CssWhiteSpace.Pre : CssWhiteSpace.Normal,
				Platform = CssTextPlatform.Linux,
				Browser = CssBrowser.Chromium,
			};
			foreach ((string key, string value) in this.CssStyle)
			{
				switch (key)
				{
					case "letter-spacing":
						o.LetterSpacing = Length(value);
						break;
					case "word-spacing":
						o.WordSpacing = Length(value);
						break;
					case "word-break":
						o.WordBreak = value == "break-all" ? CssWordBreak.BreakAll : value == "keep-all" ? CssWordBreak.KeepAll : CssWordBreak.Normal;
						break;
					case "hyphens":
						o.Hyphens = value == "none" ? CssHyphens.None : CssHyphens.Manual;
						break;
					case "text-align":
						o.TextAlign = value == "justify" ? CssTextAlign.Justify : CssTextAlign.Auto;
						break;
					case "text-justify":
						o.TextJustify = value switch { "inter-word" => CssTextJustify.InterWord, "inter-character" => CssTextJustify.InterCharacter, "none" => CssTextJustify.None, _ => CssTextJustify.Auto };
						break;
					case "font-feature-settings":
						o.FontFeatureSettings = value;
						break;
					case "font-variation-settings":
						o.FontVariationSettings = value;
						break;
				}
			}

			return o;

			float Length(string v) => v.EndsWith("em", StringComparison.Ordinal)
				? float.Parse(v[..^2], Globalization.CultureInfo.InvariantCulture) * this.Size
				: float.Parse(v[..^2], Globalization.CultureInfo.InvariantCulture);
		}
	}

	private sealed class Harness
	{
		private readonly PrivateFontCollection fonts = new();
		private readonly Dictionary<string, string> names = [];

		public Harness()
		{
			string dir = Path.GetDirectoryName(TestFontFiles.FindRepositoryFile(Path.Combine("tools", "CssTextCompare", "cases.json")))!;
			using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "features", "cases.json")));
			foreach (JsonProperty f in doc.RootElement.GetProperty("families").EnumerateObject())
			{
				string file = f.Value.GetProperty("file").GetString()!;
				string path = File.Exists(Path.Combine(dir, "fonts", file)) ? Path.Combine(dir, "fonts", file) : Path.Combine(dir, "features", "fonts", file);
				this.fonts.AddFontFile(path);
				this.names[f.Name] = f.Value.GetProperty("name").GetString()!;
			}

			// The fonts of the rendered features (palettes), besides those of the cases.
			foreach ((string key, string name, string file) in new[] { ("palette", "Cmp Palette", "palette-r.ttf"), ("palette0", "Cmp Palette V0", "palette0-r.ttf") })
			{
				this.fonts.AddFontFile(Path.Combine(dir, "features", "fonts", file));
				this.names[key] = name;
			}

			var cases = new Dictionary<string, Case>();
			foreach (JsonElement c in doc.RootElement.GetProperty("cases").EnumerateArray())
			{
				var style = c.GetProperty("style").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!);
				cases[c.GetProperty("id").GetString()!] = new Case(
					c.GetProperty("id").GetString()!,
					c.GetProperty("kind").GetString()!,
					c.GetProperty("family").GetString()!,
					c.GetProperty("size").GetSingle(),
					c.GetProperty("text").GetString()!,
					c.GetProperty("width").ValueKind == JsonValueKind.Null ? null : c.GetProperty("width").GetSingle(),
					style);
			}

			using JsonDocument golden = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "golden", "features-chromium-linux.json")));
			foreach (JsonElement r in golden.RootElement.GetProperty("results").EnumerateArray())
			{
				this.Golden.Add((cases[r.GetProperty("id").GetString()!], r.Clone()));
			}
		}

		public List<(Case Case, JsonElement Golden)> Golden { get; } = [];

		public FontFamily Family(string key) => this.fonts.Families.First(f => f.Name == this.names[key]);

		/// <summary>Returns the path of a file of tools/CssTextCompare/features.</summary>
		public static string FeatureFile(params string[] parts)
			=> Path.Combine([Path.GetDirectoryName(TestFontFiles.FindRepositoryFile(Path.Combine("tools", "CssTextCompare", "cases.json")))!, "features", .. parts]);
	}
}
