// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Unicode;
using System.Globalization;
using System.Text;
using Xunit;

namespace System.Drawing.Engine.Tests.Text.Unicode;

/// <summary>Tests of the Unicode API surface (properties, bidi, line breaking, segmentation, script runs).</summary>
public class UnicodeApiTests
{
	[Fact]
	public void PropertiesOfCommonCharacters()
	{
		Assert.Equal(UnicodeCategory.UppercaseLetter, UnicodeProperties.GetGeneralCategory('A'));
		Assert.Equal(EastAsianWidth.Narrow, UnicodeProperties.GetEastAsianWidth('A'));
		Assert.Equal(BidiClass.L, UnicodeProperties.GetBidiClass('A'));
		Assert.Equal(LineBreakClass.AL, UnicodeProperties.GetLineBreakClass('A'));
		Assert.Equal(UnicodeScript.Latin, UnicodeProperties.GetScript('A'));
		Assert.Equal(WordBreakProperty.ALetter, UnicodeProperties.GetWordBreak('A'));
		Assert.Equal(GraphemeClusterBreak.Other, UnicodeProperties.GetGraphemeClusterBreak('A'));

		Assert.Equal(BidiClass.AN, UnicodeProperties.GetBidiClass(0x0661));
		Assert.Equal(BidiClass.AL, UnicodeProperties.GetBidiClass(0x0627));
		Assert.Equal(BidiClass.R, UnicodeProperties.GetBidiClass(0x05D0));
		Assert.Equal(BidiClass.WS, UnicodeProperties.GetBidiClass(' '));
		Assert.Equal(BidiClass.B, UnicodeProperties.GetBidiClass('\n'));
		Assert.Equal(BidiClass.S, UnicodeProperties.GetBidiClass('\t'));
		Assert.Equal(BidiClass.RLI, UnicodeProperties.GetBidiClass(0x2067));

		// Defaults of unassigned code points come from the @missing lines.
		Assert.Equal(BidiClass.R, UnicodeProperties.GetBidiClass(0x05FF));
		Assert.Equal(BidiClass.AL, UnicodeProperties.GetBidiClass(0x07BF));
		Assert.Equal(UnicodeCategory.OtherNotAssigned, UnicodeProperties.GetGeneralCategory(0xFFFF));
		Assert.Equal(UnicodeScript.Unknown, UnicodeProperties.GetScript(0xFFFF));

		Assert.Equal(UnicodeCategory.Surrogate, UnicodeProperties.GetGeneralCategory(0xD800));
		Assert.Equal(LineBreakClass.SG, UnicodeProperties.GetLineBreakClass(0xDC00));
		Assert.Equal(UnicodeCategory.PrivateUse, UnicodeProperties.GetGeneralCategory(0x10FFFD));

		// Out of range values do not throw.
		Assert.Equal(UnicodeCategory.OtherNotAssigned, UnicodeProperties.GetGeneralCategory(-1));
		Assert.Equal(UnicodeCategory.OtherNotAssigned, UnicodeProperties.GetGeneralCategory(0x110000));
	}

	[Fact]
	public void EastAsianAndEmojiProperties()
	{
		Assert.Equal(EastAsianWidth.Wide, UnicodeProperties.GetEastAsianWidth(0x3042));
		Assert.Equal(EastAsianWidth.Fullwidth, UnicodeProperties.GetEastAsianWidth(0xFF21));
		Assert.Equal(EastAsianWidth.Halfwidth, UnicodeProperties.GetEastAsianWidth(0xFF71));
		Assert.Equal(EastAsianWidth.Ambiguous, UnicodeProperties.GetEastAsianWidth(0x00A1));
		Assert.Equal(EastAsianWidth.Wide, UnicodeProperties.GetEastAsianWidth(0x4E00));
		Assert.True(UnicodeProperties.IsExtendedPictographic(0x1F600));
		Assert.False(UnicodeProperties.IsExtendedPictographic('A'));
		Assert.Equal(GraphemeClusterBreak.RegionalIndicator, UnicodeProperties.GetGraphemeClusterBreak(0x1F1EB));
		Assert.Equal(IndicConjunctBreak.Linker, UnicodeProperties.GetIndicConjunctBreak(0x094D));
		Assert.Equal(IndicConjunctBreak.Consonant, UnicodeProperties.GetIndicConjunctBreak(0x0915));
		Assert.Equal(LineBreakClass.ID, UnicodeProperties.GetLineBreakClass(0x4E00));
		Assert.Equal(LineBreakClass.SA, UnicodeProperties.GetLineBreakClass(0x0E01));
		Assert.Equal(LineBreakClass.HH, UnicodeProperties.GetLineBreakClass(0x00AD));
	}

	[Fact]
	public void BracketsAndMirroring()
	{
		Assert.Equal(BidiPairedBracketType.Open, UnicodeProperties.GetBidiPairedBracketType('('));
		Assert.Equal(BidiPairedBracketType.Close, UnicodeProperties.GetBidiPairedBracketType(']'));
		Assert.Equal(BidiPairedBracketType.None, UnicodeProperties.GetBidiPairedBracketType('<'));
		Assert.Equal(')', UnicodeProperties.GetBidiPairedBracket('('));
		Assert.Equal('{', UnicodeProperties.GetBidiPairedBracket('}'));
		Assert.Equal('A', UnicodeProperties.GetBidiPairedBracket('A'));
		Assert.Equal('>', UnicodeProperties.GetBidiMirroringGlyph('<'));
		Assert.Equal(0x232A, UnicodeProperties.GetBidiMirroringGlyph(0x2329));
		Assert.True(UnicodeProperties.IsBidiMirrored('('));
		Assert.False(UnicodeProperties.IsBidiMirrored('A'));
		Assert.False(UnicodeProperties.TryGetBidiMirroringGlyph('A', out int same));
		Assert.Equal('A', same);

		// U+2211 N-ARY SUMMATION is mirrored but has no mirroring glyph.
		Assert.True(UnicodeProperties.IsBidiMirrored(0x2211));
		Assert.False(UnicodeProperties.TryGetBidiMirroringGlyph(0x2211, out _));
	}

	[Fact]
	public void ScriptsAndExtensions()
	{
		Assert.Equal(new[] { UnicodeScript.Hiragana, UnicodeScript.Katakana }, UnicodeProperties.GetScriptExtensions(0x30FC).ToArray());
		Assert.Equal(new[] { UnicodeScript.Latin }, UnicodeProperties.GetScriptExtensions('a').ToArray());
		Assert.Equal(new[] { UnicodeScript.Common }, UnicodeProperties.GetScriptExtensions(' ').ToArray());
		Assert.Equal(UnicodeScript.Common, UnicodeProperties.GetScript(0x30FC));
		Assert.True(UnicodeProperties.HasScriptExtension(0x060C, UnicodeScript.Arabic));
		Assert.False(UnicodeProperties.HasScriptExtension(0x060C, UnicodeScript.Latin));
		Assert.Equal("Latn", UnicodeProperties.GetScriptCode(UnicodeScript.Latin));
		Assert.Equal("Zyyy", UnicodeProperties.GetScriptCode(UnicodeScript.Common));
		Assert.Equal(UnicodeScript.Arabic, UnicodeProperties.GetScriptFromCode("arab"));
		Assert.Equal(UnicodeScript.Unknown, UnicodeProperties.GetScriptFromCode("Xxxx"));
		Assert.Equal(UnicodeScript.Han, UnicodeProperties.GetScript(0x20000));
	}

	[Fact]
	public void GeneralCategoryAgreesWithTheRuntimeForStableCharacters()
	{
		// The runtime's tables are older; only Latin-1, Greek, Cyrillic, Hebrew, Arabic and CJK basics are compared.
		foreach ((int first, int last) in new[] { (0x20, 0x24F), (0x370, 0x52F), (0x590, 0x6FF), (0x3000, 0x30FF), (0x4E00, 0x9FA5) })
		{
			for (int cp = first; cp <= last; cp++)
			{
				UnicodeCategory runtime = CharUnicodeInfo.GetUnicodeCategory(cp);
				if (runtime != UnicodeCategory.OtherNotAssigned)
				{
					Assert.True(runtime == UnicodeProperties.GetGeneralCategory(cp), $"U+{cp:X4}");
				}
			}
		}
	}

	[Fact]
	public void BidiMixedLineOrder()
	{
		string text = "abc \u05D0\u05D1\u05D2";
		BidiText bidi = BidiText.Create(text, BidiParagraphDirection.LeftToRight);
		Assert.Equal(new byte[] { 0, 0, 0, 0, 1, 1, 1 }, bidi.Levels.ToArray());
		int[] map = new int[text.Length];
		bidi.GetVisualOrder(0, text.Length, map);
		Assert.Equal(new[] { 0, 1, 2, 3, 6, 5, 4 }, map);
		Assert.True(bidi.HasRightToLeft);
	}

	[Fact]
	public void BidiRightToLeftParagraph()
	{
		// GDI+ StringFormatFlags.DirectionRightToLeft: the paragraph is RTL even for Latin text.
		string text = "ab cd";
		BidiText bidi = BidiText.Create(text, BidiParagraphDirection.RightToLeft);
		Assert.Equal(1, bidi.Paragraphs[0].Level);
		Assert.Equal(new byte[] { 2, 2, 2, 2, 2 }, bidi.Levels.ToArray());
		int[] map = new int[text.Length];
		bidi.GetVisualOrder(0, text.Length, map);
		Assert.Equal(new[] { 0, 1, 2, 3, 4 }, map);

		// Two words with a Hebrew word between them: the runs are ordered right to left.
		text = "ab \u05D0 cd";
		bidi = BidiText.Create(text, BidiParagraphDirection.RightToLeft);
		map = new int[text.Length];
		bidi.GetVisualOrder(0, text.Length, map);
		Assert.Equal(new[] { 5, 6, 4, 3, 2, 0, 1 }, map);
	}

	[Fact]
	public void BidiAutoDirectionAndParagraphs()
	{
		BidiText bidi = BidiText.Create("abc\n\u05D0\u05D1", BidiParagraphDirection.Auto);
		Assert.Equal(2, bidi.Paragraphs.Length);
		Assert.Equal(new BidiParagraph(0, 4, 0), bidi.Paragraphs[0]);
		Assert.Equal(new BidiParagraph(4, 2, 1), bidi.Paragraphs[1]);
		Assert.Equal(1, bidi.GetParagraph(5).Level);
	}

	[Fact]
	public void BidiTrailingWhitespaceGoesToParagraphLevel()
	{
		string text = "\u05D0 \u05D1  ";
		BidiText bidi = BidiText.Create(text, BidiParagraphDirection.LeftToRight);
		byte[] levels = new byte[text.Length];
		bidi.GetLineLevels(0, text.Length, levels);
		Assert.Equal(new byte[] { 1, 1, 1, 0, 0 }, levels);
	}

	[Fact]
	public void BidiMirroringAndSurrogates()
	{
		string text = "\u05D0(\u05D1)";
		BidiText bidi = BidiText.Create(text, BidiParagraphDirection.Auto);
		Assert.True(bidi.IsMirrored(1));
		Assert.Equal(')', bidi.GetDisplayCodePoint(1));
		Assert.Equal('(', bidi.GetDisplayCodePoint(3));
		Assert.False(bidi.IsMirrored(0));

		// Phoenician letters are right-to-left supplementary characters: pairs stay in logical order.
		text = "\U00010900\U00010901";
		bidi = BidiText.Create(text, BidiParagraphDirection.LeftToRight);
		int[] map = new int[4];
		bidi.GetVisualOrder(0, 4, map);
		Assert.Equal(new[] { 2, 3, 0, 1 }, map);
	}

	[Fact]
	public void BidiExplicitEmbeddingsAndIsolates()
	{
		// RLO forces Latin letters to be displayed right to left; the controls are removed by X9.
		string text = "\u202Eabc\u202C";
		BidiText bidi = BidiText.Create(text, BidiParagraphDirection.LeftToRight);
		Assert.True(bidi.IsRemoved(0));
		int[] map = new int[text.Length];
		bidi.GetVisualOrder(0, text.Length, map);
		Assert.Equal(new[] { 3, 2, 1 }, map.Where(i => !bidi.IsRemoved(i)).ToArray());

		// Deep nesting beyond max_depth does not throw.
		var sb = new StringBuilder();
		for (int i = 0; i < 300; i++)
		{
			sb.Append(i % 2 == 0 ? '\u2067' : '\u202B');
		}

		sb.Append("abc");
		bidi = BidiText.Create(sb.ToString(), BidiParagraphDirection.Auto);
		Assert.True(bidi.Levels.ToArray().Max() <= BidiResolver.MaxDepth + 1);
	}

	[Fact]
	public void LineBreakOpportunities()
	{
		LineBreakKind[] b = Breaks("Hello world");
		Assert.Equal(LineBreakKind.None, b[0]);
		Assert.Equal(LineBreakKind.Allowed, b[6]);
		Assert.Equal(LineBreakKind.Mandatory, b[11]);
		Assert.Equal(1, b.Count(k => k == LineBreakKind.Allowed));

		b = Breaks("a\r\nb");
		Assert.Equal(LineBreakKind.None, b[2]);
		Assert.Equal(LineBreakKind.Mandatory, b[3]);

		b = Breaks("\U0001F600\U0001F600");
		Assert.Equal(LineBreakKind.None, b[1]);
		Assert.Equal(LineBreakKind.Allowed, b[2]);
		Assert.Equal(LineBreakKind.None, b[3]);

		// Ideographs break between each other; numbers with prefixes do not break.
		b = Breaks("\u4E00\u4E8C\u4E09");
		Assert.Equal(LineBreakKind.Allowed, b[1]);
		Assert.Equal(LineBreakKind.Allowed, b[2]);
		b = Breaks("$(12.35)");
		Assert.DoesNotContain(LineBreakKind.Allowed, b);

		Assert.Equal(new[] { LineBreakKind.None }, Breaks(string.Empty));
	}

	[Fact]
	public void LineBreakTailoringHook()
	{
		var breaks = new LineBreakKind[12];
		LineBreaker.GetBreakOpportunities("Hello\nworld", breaks, new NoBreaks());
		Assert.DoesNotContain(LineBreakKind.Allowed, breaks);
		Assert.Equal(LineBreakKind.Mandatory, breaks[6]);

		// Tailoring Hangul to AL (space-based Korean line breaking, UAX #14 section 8.1).
		breaks = new LineBreakKind[3];
		LineBreaker.GetBreakOpportunities("\uAC00\uAC01", breaks, new KoreanAsAlphabetic());
		Assert.Equal(LineBreakKind.None, breaks[1]);
		LineBreaker.GetBreakOpportunities("\uAC00\uAC01", breaks);
		Assert.Equal(LineBreakKind.Allowed, breaks[1]);
	}

	[Fact]
	public void GraphemeClusters()
	{
		string text = "e\u0301\U0001F1EB\U0001F1F7\U0001F468\u200D\U0001F469\u200D\U0001F467x";
		var clusters = new List<string>();
		foreach ((int start, int length) in TextSegmenter.EnumerateGraphemeClusters(text))
		{
			clusters.Add(text.Substring(start, length));
		}

		Assert.Equal(new[] { "e\u0301", "\U0001F1EB\U0001F1F7", "\U0001F468\u200D\U0001F469\u200D\U0001F467", "x" }, clusters);

		// Devanagari conjunct (GB9c): KA + VIRAMA + SSA is one cluster.
		Assert.Equal(3, TextSegmenter.NextGraphemeClusterBoundary("\u0915\u094D\u0937", 0));
		Assert.Equal(2, TextSegmenter.NextGraphemeClusterBoundary("\r\n\r\n", 0));
	}

	[Fact]
	public void WordSegments()
	{
		string text = "The quick (\u201Cbrown\u201D) fox can\u2019t jump 32.3 feet, right?";
		var words = new List<string>();
		foreach ((int start, int length) in TextSegmenter.EnumerateWords(text))
		{
			words.Add(text.Substring(start, length));
		}

		Assert.Contains("can\u2019t", words);
		Assert.Contains("32.3", words);
		Assert.Contains("brown", words);
		Assert.Equal(text, string.Concat(words));
	}

	[Fact]
	public void ScriptRunsResolveCommonCharacters()
	{
		Assert.Equal(new[] { new ScriptRun(0, 6, UnicodeScript.Latin), new ScriptRun(6, 3, UnicodeScript.Cyrillic) }, ScriptRuns.Get("Hello \u043C\u0438\u0440"));

		// Leading digits and spaces take the first specific script.
		Assert.Equal(new[] { new ScriptRun(0, 7, UnicodeScript.Latin) }, ScriptRuns.Get("123 abc"));

		// Matching parentheses stay with the enclosing text.
		ScriptRun[] runs = ScriptRuns.Get("gamma (\u03B3) is");
		Assert.Equal(new[] { new ScriptRun(0, 7, UnicodeScript.Latin), new ScriptRun(7, 1, UnicodeScript.Greek), new ScriptRun(8, 4, UnicodeScript.Latin) }, runs);

		// U+30FC continues Katakana (Script_Extensions), combining marks never start a run.
		Assert.Equal(new[] { new ScriptRun(0, 2, UnicodeScript.Katakana) }, ScriptRuns.Get("\u30AB\u30FC"));
		Assert.Equal(new[] { new ScriptRun(0, 3, UnicodeScript.Latin) }, ScriptRuns.Get("a\u0301b"));
		Assert.Equal(new[] { new ScriptRun(0, 2, UnicodeScript.Common) }, ScriptRuns.Get("1 "));
		Assert.Empty(ScriptRuns.Get(string.Empty));

		runs = ScriptRuns.Get("\u6F22\u5B57\u3068\u30AB\u30BF");
		Assert.Equal(new[] { UnicodeScript.Han, UnicodeScript.Hiragana, UnicodeScript.Katakana }, runs.Select(r => r.Script).ToArray());
	}

	[Fact]
	public void RandomTextNeverThrowsAndKeepsInvariants()
	{
		// Mutation/robustness test: random UTF-16 including lone surrogates, controls, bidi controls and brackets.
		var random = new Random(20261114);
		string alphabet = "a1 .,-(){}[]\"'\u00A0\u05D0\u0627\u0661\u06F1\u0301\u200D\u200B\u202A\u202B\u202C\u202D\u202E\u2066\u2067\u2068\u2069\r\n\t\u2028\u3042\u4E00\u0915\u094D\u0E01\uD83D\uDE00\uD800\uDC00\U0001F1EB";
		for (int iteration = 0; iteration < 3000; iteration++)
		{
			int length = random.Next(0, 64);
			var sb = new StringBuilder(length);
			for (int i = 0; i < length; i++)
			{
				sb.Append(random.Next(8) == 0 ? (char)random.Next(0x10000) : alphabet[random.Next(alphabet.Length)]);
			}

			string text = sb.ToString();
			var direction = (BidiParagraphDirection)random.Next(3);
			BidiText bidi = BidiText.Create(text, direction);
			int[] map = new int[text.Length];
			foreach (BidiParagraph p in bidi.Paragraphs)
			{
				bidi.GetVisualOrder(p.Start, p.Length, map);
				Assert.Equal(Enumerable.Range(p.Start, p.Length), map.Take(p.Length).OrderBy(i => i));
			}

			var breaks = new LineBreakKind[text.Length + 1];
			LineBreaker.GetBreakOpportunities(text, breaks);
			for (int i = 1; i < text.Length; i++)
			{
				if (char.IsLowSurrogate(text[i]) && char.IsHighSurrogate(text[i - 1]))
				{
					Assert.Equal(LineBreakKind.None, breaks[i]);
				}
			}

			var boundaries = new bool[text.Length + 1];
			TextSegmenter.GetGraphemeClusterBoundaries(text, boundaries);
			TextSegmenter.GetWordBoundaries(text, boundaries);
			ScriptRun[] runs = ScriptRuns.Get(text);
			Assert.Equal(text.Length, runs.Sum(r => r.Length));
		}
	}

	private static LineBreakKind[] Breaks(string text)
	{
		var breaks = new LineBreakKind[text.Length + 1];
		LineBreaker.GetBreakOpportunities(text, breaks);
		return breaks;
	}

	private sealed class NoBreaks : LineBreakTailoring
	{
		public override LineBreakKind AdjustBreak(LineBreakClass before, LineBreakClass after, LineBreakKind kind) => LineBreakKind.None;
	}

	private sealed class KoreanAsAlphabetic : LineBreakTailoring
	{
		public override LineBreakClass ResolveClass(int codePoint, LineBreakClass lineBreakClass)
		{
			return lineBreakClass is LineBreakClass.H2 or LineBreakClass.H3 or LineBreakClass.JL or LineBreakClass.JV or LineBreakClass.JT ? LineBreakClass.AL : lineBreakClass;
		}
	}
}
