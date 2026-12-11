// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Concurrency;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using Xunit;

namespace System.Drawing.Svg.Tests.Api;

/// <summary>
/// Strings that once broke the text engine (variation selectors with no base, lone Repha, Arabic letters whose mark
/// anchor is NULL, characters that need font fallback) go through DrawString, MeasureString and
/// GraphicsPath.AddString without throwing or hanging.
/// </summary>
public class TextRobustnessTests
{
	/// <summary>The longest any of these strings may take through all three APIs (generous: a hang is far longer).</summary>
	private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

	[Theory]
	[InlineData("️")] // VARIATION SELECTOR-16
	[InlineData("︀")] // VARIATION SELECTOR-1
	[InlineData("\U000E0100")] // VARIATION SELECTOR-17
	public void LoneVariationSelectorIsAnEmptyLine(string text)
	{
		using Font font = new(FontFamily.GenericSansSerif, 16);
		using Bitmap bitmap = new(80, 40);
		using Graphics g = Graphics.FromImage(bitmap);
		SizeF size = g.MeasureString(text, font);
		SizeF typographic = g.MeasureString(text, font, 100, StringFormat.GenericTypographic);
		SizeF letter = g.MeasureString("a", font);

		// An empty line: one line high, no advance; the default format adds only its padding (1/6 em on each side). Like
		// the other invisible characters (a zero width space here), GDI+ measures it as a line of the line spacing, taller
		// than the ascent + descent of a simple line ("a"): Wisej QA #3106, GDI+'s heights of joiners, BOM and ZWSP. A
		// family without external leading (Microsoft Sans Serif, the default sans-serif family on Windows) has the same
		// line spacing as ascent + descent, so both lines are as high.
		Assert.Equal(0, typographic.Width);
		Assert.Equal(g.MeasureString("\u200B", font).Height, size.Height);
		FontFamily sans = font.FontFamily;
		if (sans.GetLineSpacing(FontStyle.Regular) > sans.GetCellAscent(FontStyle.Regular) + sans.GetCellDescent(FontStyle.Regular))
		{
			Assert.True(size.Height > letter.Height);
		}
		else
		{
			Assert.Equal(letter.Height, size.Height, 3);
		}

		Assert.Equal(font.SizeInPoints * g.DpiX / 72 / 3, size.Width, 3);
		g.DrawString(text, font, Brushes.Black, 2, 2);

		using GraphicsPath path = new();
		path.AddString(text, font.FontFamily, (int)FontStyle.Regular, 16, new PointF(2, 2), StringFormat.GenericDefault);
		Assert.Equal(0, path.PointCount);
	}

	[Theory]
	[InlineData("ൎ")] // MALAYALAM LETTER DOT REPH
	[InlineData("ೱ")] // KANNADA SIGN JIHVAMULIYA
	[InlineData("ೲ")] // KANNADA SIGN UPADHMANIYA
	[InlineData("ൎൎ")]
	[InlineData(" ೱೲ ")]
	public void LoneRephaDoesNotThrow(string text)
	{
		// What GDI+ draws (a dotted circle or not) is unknown: only robustness is checked.
		// A font with the Indic scripts (FreeSerif, Nirmala UI) and one without (DejaVu Sans, Segoe UI).
		foreach (string family in new[] { TestFamilies.Indic, TestFamilies.WideSans })
		{
			RunAll(text, family, FontStyle.Regular);
		}

		RunAll(text, FontFamily.GenericSansSerif.Name, FontStyle.Regular);
	}

	[Theory]
	[InlineData("ۿ")]
	[InlineData("ݓ")]
	[InlineData("ࢢ")]
	[InlineData("ࢤ")]
	[InlineData("ࢷ")]
	[InlineData("ۿَ")] // with FATHA
	[InlineData("ݓِّ")] // with KASRA and SHADDA
	[InlineData("ࢢٰ")] // with superscript ALEF
	[InlineData("ࢤَّ")]
	[InlineData("ࢷِ")]
	[InlineData("بۿَݓِࢢّࢤࢷٰب")] // joined, in a word
	public void ArabicLettersWithNullMarkAnchorsDoNotThrow(string text)
	{
		// Noto Sans Arabic (the corpus font) and FreeSerif cover all five letters; a missing one is skipped.
		string? noto = CorpusFont("NotoSansArabic-Regular.ttf");
		if (noto is not null)
		{
			using PrivateFontCollection collection = new();
			collection.AddFontFile(noto);
			RunAll(text, collection.Families[0], FontStyle.Regular);
		}

		if (IsInstalled("FreeSerif"))
		{
			RunAll(text, "FreeSerif", FontStyle.Regular);
			RunAll(text, "FreeSerif", FontStyle.Bold);
		}
	}

	[Theory]
	[InlineData("ꤪ")] // KAYAH LI VOWEL UE (not in FreeMono: font fallback)
	[InlineData("ꤪꤪꤪ")]
	[InlineData("aꤪb")]
	[InlineData("ँ")] // lone Indic signs (no base consonant)
	[InlineData("़्")]
	[InlineData("ঁ্")]
	[InlineData("ਂ੍")]
	[InlineData("ଁ்ఀ್")]
	[InlineData("ഀ്්ั")]
	[InlineData("ꤪँ्്")]
	public void FallbackOfLoneSignsFinishesQuickly(string text)
	{
		// FreeMono Bold once exhausted memory on U+A92A; any monospaced font without these characters falls back.
		string family = IsInstalled("FreeMono") ? "FreeMono" : FontFamily.GenericMonospace.Name;
		RunAll(text, family, FontStyle.Bold);
		RunAll(text, family, FontStyle.Regular);
	}

	/// <summary>DrawString, MeasureString and AddString of <paramref name="text"/>, bounded by <see cref="Limit"/>.</summary>
	private static void RunAll(string text, string family, FontStyle style)
	{
		using FontFamily f = new(family);
		RunAll(text, f, style);
	}

	private static void RunAll(string text, FontFamily family, FontStyle style)
	{
		Stopwatch watch = Stopwatch.StartNew();
		Task task = Task.Run(() =>
		{
			using Font font = new(family, 20, style, GraphicsUnit.Pixel);
			using Bitmap bitmap = new(200, 60);
			using Graphics g = Graphics.FromImage(bitmap);
			foreach (TextRenderingHint hint in new[] { TextRenderingHint.AntiAlias, TextRenderingHint.SingleBitPerPixelGridFit })
			{
				g.TextRenderingHint = hint;
				SizeF size = g.MeasureString(text, font);
				Assert.True(float.IsFinite(size.Width) && float.IsFinite(size.Height));
				g.DrawString(text, font, Brushes.Black, 4, 4);
				g.DrawString(text, font, Brushes.Black, new RectangleF(0, 0, 60, 60), StringFormat.GenericTypographic);
			}

			using GraphicsPath path = new();
			path.AddString(text, family, (int)style, 20, new PointF(4, 4), StringFormat.GenericDefault);
			Assert.True(path.PointCount >= 0);
		});

		Assert.True(task.Wait(Limit), $"'{Escape(text)}' in {family.Name} {style} did not finish in {Limit.TotalSeconds} s");
		task.GetAwaiter().GetResult();
		Assert.True(watch.Elapsed < Limit);
	}

	private static bool IsInstalled(string family)
		=> Array.Exists(FontFamily.Families, f => string.Equals(f.Name, family, StringComparison.OrdinalIgnoreCase));

	/// <summary>Finds a font of the corpus (tests/System.Drawing.Corpus/Cases/Fonts) above the test binaries, or null.</summary>
	private static string? CorpusFont(string name)
	{
		for (string? dir = AppContext.BaseDirectory; dir is not null; dir = Path.GetDirectoryName(dir))
		{
			string candidate = Path.Combine(dir, "tests", "System.Drawing.Corpus", "Cases", "Fonts", name);
			if (File.Exists(candidate))
			{
				return candidate;
			}
		}

		return null;
	}

	private static string Escape(string text)
		=> string.Concat(text.Select(c => c < 0x80 ? c.ToString() : $"\\u{(int)c:X4}"));
}
