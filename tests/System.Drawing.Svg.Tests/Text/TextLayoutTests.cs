// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Geometry;
using System.Drawing.Svg.Styling;
using System.Drawing.Svg.Text;
using Xunit;

namespace System.Drawing.Svg.Tests.Text;

public class TextLayoutTests
{
	private const float Fs = 100f;

	// ---- Outlines and fonts --------------------------------------------------------------------

	[Fact]
	public void OutlineExistsAndMatchesFontSize()
	{
		var f = new TextFixture();
		IReadOnlyList<SvgTextRun> runs = f.Layout("H", null, ("x", "10"), ("y", "200"));

		SvgTextRun run = Assert.Single(runs);
		Assert.False(run.Glyphs.IsEmpty);
		RectangleF b = Geo.Bounds(run.Glyphs);

		// Cap height is roughly 0.6 .. 0.8 em; the glyph sits on the baseline at y = 200.
		Assert.InRange(b.Height, 0.6f * Fs, 0.8f * Fs);
		Assert.InRange(b.Bottom, 199f, 201f);
		Assert.InRange(b.Left, 10f, 10f + (0.2f * Fs));
		Assert.Null(run.Decorations);
	}

	[Fact]
	public void OutlineScalesWithFontSize()
	{
		var f = new TextFixture();
		RectangleF small = Geo.Bounds(f.Layout("Hx", TextFixture.BaseStyle(20)));
		RectangleF large = Geo.Bounds(f.Layout("Hx", TextFixture.BaseStyle(80)));
		Assert.Equal(4f, large.Width / small.Width, 2);
		Assert.Equal(4f, large.Height / small.Height, 2);
	}

	[Fact]
	public void RunCarriesSourceAndStyle()
	{
		var f = new TextFixture();
		SvgElement text = f.Text();
		TextFixture.Append(text, "ab");
		ComputedStyle red = text.Style with { Fill = new SvgPaint(SvgPaintKind.Color, Color.Red) };
		SvgElement tspan = f.Element("tspan", text, red);
		TextFixture.Append(tspan, "cd");
		TextFixture.Append(text, "ef");

		IReadOnlyList<SvgTextRun> runs = f.Layout(text);
		Assert.Equal(3, runs.Count);
		Assert.Same(text, runs[0].Source);
		Assert.Same(tspan, runs[1].Source);
		Assert.Same(red, runs[1].Style);
		Assert.Same(text, runs[2].Source);

		// Document order, left to right.
		Assert.True(Geo.Bounds(runs[0].Glyphs).Right <= Geo.Bounds(runs[1].Glyphs).Left + 1);
		Assert.True(Geo.Bounds(runs[1].Glyphs).Right <= Geo.Bounds(runs[2].Glyphs).Left + 1);
	}

	[Fact]
	public void EmptyTextYieldsNoRuns()
	{
		var f = new TextFixture();
		Assert.Empty(f.Layout(f.Text()));
		Assert.Empty(f.Layout("   \n\t  "));
		Assert.Empty(f.Layout("abc", TextFixture.BaseStyle(0)));
	}

	[Fact]
	public void UnknownFamilyFallsBackToDefault()
	{
		var f = new TextFixture();
		RectangleF expected = Geo.Bounds(f.Layout("Hello"));
		RectangleF actual = Geo.Bounds(f.Layout("Hello", TextFixture.BaseStyle() with { FontFamily = new[] { "No Such Font 123" } }));
		Assert.Equal(expected.Width, actual.Width, 1);
	}

	[Fact]
	public void GenericFamiliesResolve()
	{
		foreach (string generic in new[] { "serif", "sans-serif", "monospace", "cursive", "fantasy" })
		{
			var f = new TextFixture();
			IReadOnlyList<SvgTextRun> runs = f.Layout("Hi", TextFixture.BaseStyle() with { FontFamily = new[] { generic } });
			Assert.False(Assert.Single(runs).Glyphs.IsEmpty);
		}
	}

	[Fact]
	public void MonospaceAdvancesAreEqual()
	{
		var f = new TextFixture();
		ComputedStyle mono = TextFixture.BaseStyle() with { FontFamily = new[] { "monospace" } };
		float narrow = Geo.Bounds(f.Layout("iiiii.", mono)).Width;
		float wide = Geo.Bounds(f.Layout("WWWWW.", mono)).Width;
		Assert.InRange(Math.Abs(narrow - wide), 0, 0.5f * Fs);
	}

	[Fact]
	public void BoldIsWiderThanRegular()
	{
		var f = new TextFixture();
		float regular = Geo.Bounds(f.Layout("Hello world")).Width;
		float bold = Geo.Bounds(f.Layout("Hello world", TextFixture.BaseStyle() with { FontWeight = 700 })).Width;
		Assert.True(bold > regular);
	}

	[Fact]
	public void ItalicSlantsGlyphs()
	{
		var f = new TextFixture();
		RectangleF upright = Geo.Bounds(f.Layout("I", TextFixture.BaseStyle(), ("x", "0")));
		RectangleF italic = Geo.Bounds(f.Layout("I", TextFixture.BaseStyle() with { FontStyle = SvgFontStyle.Italic }, ("x", "0")));
		Assert.True(italic.Width > upright.Width + 5);
	}

	// ---- x / y / dx / dy / rotate ---------------------------------------------------------------

	[Fact]
	public void AbsoluteXList()
	{
		var f = new TextFixture();
		List<RectangleF> glyphs = Geo.Contours(f.Layout("III", null, ("x", "10 150 300"), ("y", "200")));
		Assert.Equal(3, glyphs.Count);
		float lsb = glyphs[0].Left - 10;
		Assert.Equal(150 + lsb, glyphs[1].Left, 1);
		Assert.Equal(300 + lsb, glyphs[2].Left, 1);
		Assert.All(glyphs, g => Assert.Equal(200, g.Bottom, 1));
	}

	[Fact]
	public void YListAndShorterXList()
	{
		var f = new TextFixture();
		List<RectangleF> glyphs = Geo.Contours(f.Layout("III", null, ("x", "10"), ("y", "100,200 300")));
		Assert.Equal(new[] { 100f, 200f, 300f }, glyphs.Select(g => (float)Math.Round(g.Bottom)).ToArray());

		// x only for the first character: the others follow at their advance.
		Assert.True(glyphs[1].Left > glyphs[0].Right);
		Assert.Equal(glyphs[2].Left - glyphs[1].Left, glyphs[1].Left - glyphs[0].Left, 1);
	}

	[Fact]
	public void RelativeDxDy()
	{
		var f = new TextFixture();
		List<RectangleF> plain = Geo.Contours(f.Layout("III", null, ("x", "0"), ("y", "200")));
		List<RectangleF> moved = Geo.Contours(f.Layout("III", null, ("x", "0"), ("y", "200"), ("dx", "5 20"), ("dy", "0 -30 10")));
		Assert.Equal(plain[0].Left + 5, moved[0].Left, 1);
		Assert.Equal(plain[1].Left + 25, moved[1].Left, 1);
		Assert.Equal(plain[2].Left + 25, moved[2].Left, 1);
		Assert.Equal(200, moved[0].Bottom, 1);
		Assert.Equal(170, moved[1].Bottom, 1);
		Assert.Equal(180, moved[2].Bottom, 1);
	}

	[Fact]
	public void PercentAndUnitLengths()
	{
		var f = new TextFixture();
		List<RectangleF> glyphs = Geo.Contours(f.Layout("II", null, ("x", "10% 1in"), ("y", "50%")));
		float lsb = glyphs[0].Left - 80;
		Assert.InRange(lsb, 0, 20);
		Assert.Equal(96 + lsb, glyphs[1].Left, 1);
		Assert.Equal(300, glyphs[0].Bottom, 1);
	}

	[Fact]
	public void RotateListLastValueRepeats()
	{
		var f = new TextFixture();
		List<RectangleF> glyphs = Geo.Contours(f.Layout("III", null, ("x", "0 200 400"), ("y", "200"), ("rotate", "0 90")));

		// "I" is tall; rotated by 90° it becomes wide.
		Assert.True(glyphs[0].Height > glyphs[0].Width);
		Assert.True(glyphs[1].Width > glyphs[1].Height);
		Assert.True(glyphs[2].Width > glyphs[2].Height);

		// Rotation is clockwise around the glyph origin: the stem now lies right of x and below the baseline.
		Assert.True(glyphs[1].Left >= 200 - 1);
		Assert.True(glyphs[1].Top >= 200 - 1);
	}

	[Fact]
	public void NestedTspanInheritsAncestorPositions()
	{
		// <text x="10 150 300 450">I<tspan>II</tspan>I</text>
		var f = new TextFixture();
		SvgElement text = f.Text(null, ("x", "10 150 300 450"), ("y", "200"));
		TextFixture.Append(text, "I");
		TextFixture.Append(f.Element("tspan", text), "II");
		TextFixture.Append(text, "I");
		List<RectangleF> glyphs = Geo.Contours(f.Layout(text));
		Assert.Equal(4, glyphs.Count);
		float lsb = glyphs[0].Left - 10;
		Assert.Equal(150 + lsb, glyphs[1].Left, 1);
		Assert.Equal(300 + lsb, glyphs[2].Left, 1);
		Assert.Equal(450 + lsb, glyphs[3].Left, 1);
	}

	[Fact]
	public void NestedTspanOverridesAndAncestorKeepsCounting()
	{
		// <text x="10 150 300">I<tspan x="600">I</tspan>I</text>: the third I still uses the third value.
		var f = new TextFixture();
		SvgElement text = f.Text(null, ("x", "10 150 300"), ("y", "200"));
		TextFixture.Append(text, "I");
		TextFixture.Append(f.Element("tspan", text, null, ("x", "600"), ("dy", "-50")), "I");
		TextFixture.Append(text, "I");
		List<RectangleF> glyphs = Geo.Contours(f.Layout(text));
		float lsb = glyphs[0].Left - 10;
		Assert.Equal(600 + lsb, glyphs[1].Left, 1);
		Assert.Equal(150, glyphs[1].Bottom, 1);
		Assert.Equal(300 + lsb, glyphs[2].Left, 1);
		Assert.Equal(150, glyphs[2].Bottom, 1);
	}

	[Fact]
	public void RotateInheritsToTspanWithoutRotate()
	{
		var f = new TextFixture();
		SvgElement text = f.Text(null, ("x", "0 200"), ("y", "200"), ("rotate", "90"));
		TextFixture.Append(text, "I");
		TextFixture.Append(f.Element("tspan", text), "I");
		SvgElement own = f.Element("tspan", text, null, ("x", "400"), ("rotate", "0"));
		TextFixture.Append(own, "I");
		List<RectangleF> glyphs = Geo.Contours(f.Layout(text));
		Assert.True(glyphs[0].Width > glyphs[0].Height);
		Assert.True(glyphs[1].Width > glyphs[1].Height);
		Assert.True(glyphs[2].Height > glyphs[2].Width);
	}

	[Fact]
	public void InvalidListIsIgnoredWithWarning()
	{
		var f = new TextFixture();
		List<RectangleF> glyphs = Geo.Contours(f.Layout("I", null, ("x", "10 abc"), ("y", "200")));
		Assert.InRange(glyphs[0].Left, 0, 20);
		Assert.Contains(f.Warnings, w => w.Kind == SvgWarningKind.InvalidValue);
	}

	// ---- Anchors and chunks ---------------------------------------------------------------------

	[Fact]
	public void EndAnchorPutsRightEdgeAtX()
	{
		var f = new TextFixture();
		ComputedStyle end = TextFixture.BaseStyle() with { TextAnchor = SvgTextAnchor.End };
		RectangleF b = Geo.Bounds(f.Layout("Hello", end, ("x", "500"), ("y", "200")));
		Assert.InRange(b.Right, 500 - (0.15f * Fs), 500.5f);
	}

	[Fact]
	public void MiddleAnchorShiftsByHalfTheAdvance()
	{
		var f = new TextFixture();
		RectangleF start = Geo.Bounds(f.Layout("Hello", null, ("x", "400")));
		RectangleF middle = Geo.Bounds(f.Layout("Hello", TextFixture.BaseStyle() with { TextAnchor = SvgTextAnchor.Middle }, ("x", "400")));
		RectangleF end = Geo.Bounds(f.Layout("Hello", TextFixture.BaseStyle() with { TextAnchor = SvgTextAnchor.End }, ("x", "400")));
		float full = start.Left - end.Left;
		Assert.True(full > 2 * Fs);
		Assert.Equal(full / 2, start.Left - middle.Left, 1);
		Assert.InRange((middle.Left + middle.Right) / 2, 400 - (0.05f * Fs), 400 + (0.05f * Fs));
	}

	[Fact]
	public void EachAbsolutePositionStartsANewChunk()
	{
		var f = new TextFixture();
		ComputedStyle end = TextFixture.BaseStyle() with { TextAnchor = SvgTextAnchor.End };
		List<RectangleF> glyphs = Geo.Contours(f.Layout("II", end, ("x", "200 500"), ("y", "200")));

		// Each "I" is its own chunk, end-anchored at its own x.
		Assert.InRange(glyphs[0].Right, 180, 200.5f);
		Assert.InRange(glyphs[1].Right, 480, 500.5f);
	}

	[Fact]
	public void AnchorOfChunkComesFromItsFirstCharacter()
	{
		var f = new TextFixture();
		SvgElement text = f.Text(null, ("x", "400"), ("y", "200"));
		SvgElement tspan = f.Element("tspan", text, TextFixture.BaseStyle() with { TextAnchor = SvgTextAnchor.End });
		TextFixture.Append(tspan, "Hi");
		RectangleF b = Geo.Bounds(f.Layout(text));
		Assert.True(b.Right <= 400.5f);
	}

	[Fact]
	public void RightToLeftRunsLeftwards()
	{
		var f = new TextFixture();
		ComputedStyle rtl = TextFixture.BaseStyle() with { Direction = SvgDirection.Rtl, LetterSpacing = 1 };

		// Two Hebrew letters (strong right-to-left): the second one is left of the first.
		List<RectangleF> glyphs = Geo.Contours(f.Layout("הה", rtl, ("x", "400"), ("y", "200")));
		Assert.True(glyphs[^1].Right < glyphs[0].Left);
		Assert.True(glyphs[0].Right <= 400.5f);
	}

	// ---- Bidi -----------------------------------------------------------------------------------

	/// <summary>Lays out a text element made of one tspan per string, and returns each tspan's glyph bounds.</summary>
	private static List<RectangleF> TspanBounds(TextFixture f, SvgElement text, params string[] parts)
	{
		var tspans = new List<SvgElement>();
		foreach (string part in parts)
		{
			SvgElement tspan = f.Element("tspan", text);
			TextFixture.Append(tspan, part);
			tspans.Add(tspan);
		}

		IReadOnlyList<SvgTextRun> runs = f.Layout(text);
		var result = new List<RectangleF>();
		foreach (SvgElement tspan in tspans)
		{
			SvgTextRun run = Assert.Single(runs, r => r.Source == tspan);
			result.Add(Geo.Bounds(run.Glyphs));
		}

		return result;
	}

	[Fact]
	public void LatinInARightToLeftParagraphKeepsItsOrder()
	{
		var f = new TextFixture();
		SvgElement text = f.Text(TextFixture.BaseStyle() with { Direction = SvgDirection.Rtl }, ("x", "400"), ("y", "200"));
		List<RectangleF> b = TspanBounds(f, text, "ab", "cd");

		// "ab" then "cd" read left to right; the whole line ends at x (text-anchor start in rtl).
		Assert.True(b[0].Right < b[1].Left);
		Assert.InRange(b[1].Right, 380f, 400.5f);
	}

	[Fact]
	public void HebrewInALeftToRightParagraphIsReversed()
	{
		var f = new TextFixture();
		SvgElement text = f.Text(TextFixture.BaseStyle(), ("x", "10"), ("y", "200"));
		List<RectangleF> b = TspanBounds(f, text, "ab ", "אב ", "גד", " cd");

		// Logical: ab [word1] [word2] cd; visual: ab [word2] [word1] cd.
		Assert.True(b[0].Right < b[2].Left);
		Assert.True(b[2].Right < b[1].Left);
		Assert.True(b[1].Right < b[3].Left);
	}

	[Fact]
	public void NumbersAfterHebrewStayLeftToRight()
	{
		var f = new TextFixture();
		SvgElement text = f.Text(TextFixture.BaseStyle(), ("x", "10"), ("y", "200"));
		List<RectangleF> b = TspanBounds(f, text, "א", "1", "2");

		// The right-to-left run [alef 1 2] is reversed as a whole, but the number keeps its order: "12" then alef.
		Assert.True(b[1].Right < b[2].Left);
		Assert.True(b[2].Right < b[0].Left);
	}

	[Fact]
	public void BidiOverrideLeftToRightKeepsLogicalOrder()
	{
		var f = new TextFixture();
		SvgElement text = f.Text(TextFixture.BaseStyle(), ("x", "10"), ("y", "200"));
		text.Specified["unicode-bidi"] = "bidi-override";
		List<RectangleF> b = TspanBounds(f, text, "אב", "גד");
		Assert.True(b[0].Right < b[1].Left);
	}

	[Fact]
	public void BidiOverrideRightToLeftReversesLatin()
	{
		var f = new TextFixture();
		SvgElement text = f.Text(TextFixture.BaseStyle() with { Direction = SvgDirection.Rtl }, ("x", "400"), ("y", "200"));
		text.Specified["unicode-bidi"] = "bidi-override";
		List<RectangleF> b = TspanBounds(f, text, "ab", "cd");
		Assert.True(b[1].Right < b[0].Left);
		Assert.InRange(b[0].Right, 380f, 400.5f);
	}

	// ---- White space ----------------------------------------------------------------------------

	[Fact]
	public void DefaultWhiteSpaceCollapsesAndTrims()
	{
		var f = new TextFixture();
		RectangleF reference = Geo.Bounds(f.Layout("a b", null, ("x", "0")));
		RectangleF messy = Geo.Bounds(f.Layout("  \n a \t\t  \n b  \n", null, ("x", "0")));
		Assert.Equal(reference.Left, messy.Left, 2);
		Assert.Equal(reference.Right, messy.Right, 2);
	}

	[Fact]
	public void DefaultWhiteSpaceRemovesNewlinesWithoutSpace()
	{
		var f = new TextFixture();
		RectangleF reference = Geo.Bounds(f.Layout("ab", null, ("x", "0")));
		RectangleF joined = Geo.Bounds(f.Layout("a\nb", null, ("x", "0")));
		Assert.Equal(reference.Right, joined.Right, 2);
	}

	[Fact]
	public void DefaultWhiteSpaceCollapsesAcrossElements()
	{
		var f = new TextFixture();
		RectangleF reference = Geo.Bounds(f.Layout("a b", null, ("x", "0")));
		SvgElement text = f.Text(null, ("x", "0"));
		TextFixture.Append(text, "a ");
		TextFixture.Append(f.Element("tspan", text), " b ");
		TextFixture.Append(text, " ");
		RectangleF split = Geo.Bounds(f.Layout(text));
		Assert.Equal(reference.Right, split.Right, 1);
	}

	[Fact]
	public void PreserveKeepsSpacesAndConvertsNewlines()
	{
		var f = new TextFixture();
		ComputedStyle preserve = TextFixture.BaseStyle() with { PreserveWhiteSpace = true };
		RectangleF one = Geo.Bounds(f.Layout("a b", preserve, ("x", "0")));
		RectangleF two = Geo.Bounds(f.Layout("a\n\tb", preserve, ("x", "0")));
		RectangleF leading = Geo.Bounds(f.Layout("  a", preserve, ("x", "0")));
		RectangleF plain = Geo.Bounds(f.Layout("a", null, ("x", "0")));
		float space = Geo.Bounds(f.Layout("a  b", preserve, ("x", "0"))).Right - one.Right;
		Assert.True(space > 10);
		Assert.Equal(one.Right + space, two.Right, 1);
		Assert.Equal(plain.Left + (2 * space), leading.Left, 1);
	}

	[Fact]
	public void PositionsAddressCharactersAfterWhiteSpaceProcessing()
	{
		var f = new TextFixture();

		// "  I  I" collapses to "I I": the x values go to I, space, I.
		List<RectangleF> glyphs = Geo.Contours(f.Layout("  I  I", null, ("x", "0 100 300"), ("y", "200")));
		float lsb = glyphs[0].Left;
		Assert.Equal(300 + lsb, glyphs[1].Left, 1);
	}

	// ---- Spacing, kerning, textLength -----------------------------------------------------------

	[Fact]
	public void LetterSpacingAddsAfterEachCharacter()
	{
		var f = new TextFixture();
		List<RectangleF> plain = Geo.Contours(f.Layout("III", null, ("x", "0")));
		List<RectangleF> spaced = Geo.Contours(f.Layout("III", TextFixture.BaseStyle() with { LetterSpacing = 10 }, ("x", "0")));
		Assert.Equal(plain[0].Left, spaced[0].Left, 1);
		Assert.Equal(plain[1].Left + 10, spaced[1].Left, 1);
		Assert.Equal(plain[2].Left + 20, spaced[2].Left, 1);
	}

	[Fact]
	public void WordSpacingAddsAfterSpaces()
	{
		var f = new TextFixture();
		RectangleF plain = Geo.Bounds(f.Layout("I I I", null, ("x", "0")));
		RectangleF spaced = Geo.Bounds(f.Layout("I I I", TextFixture.BaseStyle() with { WordSpacing = 25 }, ("x", "0")));
		Assert.Equal(plain.Right + 50, spaced.Right, 1);
	}

	[Fact]
	public void KerningIsAppliedPerGlyphAndCanBeDisabled()
	{
		var f = new TextFixture();

		// Whole-run layout by the font engine.
		RectangleF whole = Geo.Bounds(f.Layout("AV", null, ("x", "0")));

		// Per-glyph layout (dx forces it) still kerns.
		RectangleF perGlyph = Geo.Bounds(f.Layout("AV", null, ("x", "0"), ("dx", "0 0")));
		Assert.Equal(whole.Right, perGlyph.Right, 1);

		RectangleF unkerned = Geo.Bounds(f.Layout("AV", TextFixture.BaseStyle() with { Kerning = false }, ("x", "0")));
		Assert.True(unkerned.Right > whole.Right + 1, "kerning should pull A and V together");
	}

	[Fact]
	public void TextLengthSpacingStretchesGaps()
	{
		var f = new TextFixture();
		List<RectangleF> plain = Geo.Contours(f.Layout("III", null, ("x", "0"), ("y", "200")));
		List<RectangleF> glyphs = Geo.Contours(f.Layout("III", null, ("x", "0"), ("y", "200"), ("textLength", "600")));

		// Glyphs keep their size; the last one ends at 600 (minus its side bearing).
		Assert.Equal(plain[2].Width, glyphs[2].Width, 1);
		float rsb = Geo.Bounds(f.Layout("I", null, ("x", "0"))).Left; // symmetric glyph: rsb ≈ lsb
		Assert.Equal(600 - rsb, glyphs[2].Right, 0);
		Assert.Equal(glyphs[1].Left - glyphs[0].Left, glyphs[2].Left - glyphs[1].Left, 1);
	}

	[Fact]
	public void TextLengthSpacingAndGlyphsScales()
	{
		var f = new TextFixture();
		RectangleF plain = Geo.Bounds(f.Layout("HH", null, ("x", "0")));
		RectangleF scaled = Geo.Bounds(f.Layout("HH", null, ("x", "0"), ("textLength", "500"), ("lengthAdjust", "spacingAndGlyphs")));
		float factor = scaled.Width / plain.Width;
		Assert.InRange(factor, 2f, 4f);
		Assert.Equal(plain.Height, scaled.Height, 1);
	}

	[Fact]
	public void TextLengthWorksWithAnchor()
	{
		var f = new TextFixture();
		ComputedStyle end = TextFixture.BaseStyle() with { TextAnchor = SvgTextAnchor.End };
		RectangleF b = Geo.Bounds(f.Layout("III", end, ("x", "700"), ("textLength", "500")));
		Assert.InRange(b.Left, 200, 230);
		Assert.InRange(b.Right, 670, 700.5f);
	}

	// ---- textPath ---------------------------------------------------------------------------------

	[Fact]
	public void TextPathOnHorizontalLine()
	{
		var f = new TextFixture();
		f.Paths["p"] = TextFixture.Line(0, 300, 1000, 300);
		List<RectangleF> straight = Geo.Contours(f.Layout("III", null, ("x", "0"), ("y", "300")));

		SvgElement text = f.Text();
		TextFixture.Append(f.Element("textPath", text, null, ("href", "#p")), "III");
		List<RectangleF> onPath = Geo.Contours(f.Layout(text));

		Assert.Equal(3, onPath.Count);
		for (int i = 0; i < 3; i++)
		{
			Assert.Equal(straight[i].Left, onPath[i].Left, 0);
			Assert.Equal(300, onPath[i].Bottom, 0);
		}
	}

	[Fact]
	public void TextPathStartOffset()
	{
		var f = new TextFixture();
		f.Paths["p"] = TextFixture.Line(100, 300, 1100, 300);
		float lsb = Geo.Contours(f.Layout("I", null, ("x", "0")))[0].Left;

		SvgElement text = f.Text();
		TextFixture.Append(f.Element("textPath", text, null, ("xlink:href", "#p"), ("startOffset", "200")), "I");
		Assert.Equal(300 + lsb, Geo.Contours(f.Layout(text))[0].Left, 0);

		SvgElement percent = f.Text();
		TextFixture.Append(f.Element("textPath", percent, null, ("href", "#p"), ("startOffset", "50%")), "I");
		Assert.Equal(600 + lsb, Geo.Contours(f.Layout(percent))[0].Left, 0);
	}

	[Fact]
	public void TextPathAnchorMiddle()
	{
		var f = new TextFixture();
		f.Paths["p"] = TextFixture.Line(0, 300, 800, 300);
		SvgElement text = f.Text(TextFixture.BaseStyle() with { TextAnchor = SvgTextAnchor.Middle });
		TextFixture.Append(f.Element("textPath", text, null, ("href", "#p"), ("startOffset", "50%")), "HHH");
		RectangleF b = Geo.Bounds(f.Layout(text));
		Assert.Equal(400, (b.Left + b.Right) / 2, 0);
	}

	[Fact]
	public void TextPathGlyphsOffTheEndAreNotRendered()
	{
		var f = new TextFixture();
		f.Paths["p"] = TextFixture.Line(0, 300, 150, 300);

		// The advance of the "I" of the font (DejaVu Sans 29.5, Arial 27.8 at 100 px): the glyphs are the pen positions
		// apart, and one is rendered when its midpoint is on the path (0 to its length).
		List<RectangleF> pair = Geo.Contours(f.Layout("II", null, ("x", "0")));
		float advance = pair[1].Left - pair[0].Left;
		Assert.True(advance > 10F);
		int Rendered(float startOffset, int letters)
		{
			int count = 0;
			for (int i = 0; i < letters; i++)
			{
				float mid = startOffset + (i * advance) + (advance / 2F);
				if (mid >= 0F && mid <= 150F)
				{
					count++;
				}
			}

			return count;
		}

		SvgElement text = f.Text();
		TextFixture.Append(f.Element("textPath", text, null, ("href", "#p")), "IIIIIIIIII");
		List<RectangleF> glyphs = Geo.Contours(f.Layout(text));
		Assert.Equal(Rendered(0F, 10), glyphs.Count);
		Assert.InRange(glyphs.Count, 1, 9);
		Assert.All(glyphs, g => Assert.True(g.Left < 150));

		// Negative start offset: the first glyphs are before the start and are dropped too.
		SvgElement before = f.Text();
		TextFixture.Append(f.Element("textPath", before, null, ("href", "#p"), ("startOffset", "-100")), "IIIII");
		Assert.Equal(Rendered(-100F, 5), Geo.Contours(f.Layout(before)).Count);
		Assert.InRange(Rendered(-100F, 5), 1, 3);
	}

	[Fact]
	public void TextPathFollowsACircle()
	{
		var f = new TextFixture(); // R = 200 around (400, 300), starting at the leftmost point, clockwise.
		f.Paths["c"] = TextFixture.Circle(400, 300, 200);
		SvgElement text = f.Text(TextFixture.BaseStyle(40));
		TextFixture.Append(f.Element("textPath", text, null, ("href", "#c")), "IIIIIIIIIIIIIIIIIIII");
		List<RectangleF> glyphs = Geo.Contours(f.Layout(text));
		Assert.Equal(20, glyphs.Count);

		// Glyph stems stand on the circle, pointing outwards (left of the path direction): their centres are
		// about half a cap height outside the radius.
		foreach (RectangleF g in glyphs)
		{
			PointF c = Geo.Center(g);
			float distance = (float)Math.Sqrt(((c.X - 400) * (c.X - 400)) + ((c.Y - 300) * (c.Y - 300)));
			Assert.InRange(distance, 200, 200 + 40);
		}

		// They progress clockwise from the left: the first is left of the centre, later ones climb over the top.
		Assert.True(Geo.Center(glyphs[0]).X < 250);
		Assert.Contains(glyphs.Skip(5).Take(10), g => Geo.Center(g).Y < 150);

		// A glyph at the top of the circle is upright; one at the side is rotated (wide).
		RectangleF first = glyphs[0];
		Assert.True(first.Width > first.Height);
	}

	[Fact]
	public void TextPathMissingReferenceWarns()
	{
		var f = new TextFixture();
		SvgElement text = f.Text();
		TextFixture.Append(f.Element("textPath", text, null, ("href", "#missing")), "abc");
		Assert.Empty(f.Layout(text));
		Assert.Contains(f.Warnings, w => w.Kind == SvgWarningKind.BrokenReference);
	}

	[Fact]
	public void TextAfterTextPathContinuesAtItsEnd()
	{
		var f = new TextFixture();
		f.Paths["p"] = TextFixture.Line(0, 300, 1000, 300);
		SvgElement text = f.Text();
		TextFixture.Append(f.Element("textPath", text, null, ("href", "#p")), "II");
		TextFixture.Append(text, "I");
		List<RectangleF> glyphs = Geo.Contours(f.Layout(text));
		Assert.Equal(3, glyphs.Count);
		Assert.Equal(glyphs[1].Left - glyphs[0].Left, glyphs[2].Left - glyphs[1].Left, 0);
		Assert.Equal(300, glyphs[2].Bottom, 0);
	}

	// ---- Baselines and decorations -----------------------------------------------------------------

	[Fact]
	public void BaselineShiftSuperRaisesGlyphs()
	{
		var f = new TextFixture();
		SvgElement text = f.Text(null, ("x", "0"), ("y", "300"));
		TextFixture.Append(text, "I");
		SvgElement sup = f.Element("tspan", text, TextFixture.BaseStyle() with { BaselineShift = new SvgLength(40, SvgLengthUnit.Percent) });
		TextFixture.Append(sup, "I");
		SvgElement sub = f.Element("tspan", text, TextFixture.BaseStyle() with { BaselineShift = new SvgLength(-0.2f, SvgLengthUnit.Em) });
		TextFixture.Append(sub, "I");
		TextFixture.Append(text, "I");
		List<RectangleF> glyphs = Geo.Contours(f.Layout(text));
		Assert.Equal(300, glyphs[0].Bottom, 0);
		Assert.Equal(260, glyphs[1].Bottom, 0);
		Assert.Equal(320, glyphs[2].Bottom, 0);
		Assert.Equal(300, glyphs[3].Bottom, 0);
	}

	[Fact]
	public void BaselineShiftAccumulatesInNestedSpans()
	{
		var f = new TextFixture();
		SvgElement text = f.Text(null, ("x", "0"), ("y", "300"));
		ComputedStyle up = TextFixture.BaseStyle() with { BaselineShift = new SvgLength(10) };
		SvgElement outer = f.Element("tspan", text, up);
		TextFixture.Append(outer, "I");
		TextFixture.Append(f.Element("tspan", outer, up), "I");
		List<RectangleF> glyphs = Geo.Contours(f.Layout(text));
		Assert.Equal(290, glyphs[0].Bottom, 0);
		Assert.Equal(280, glyphs[1].Bottom, 0);
	}

	[Theory]
	[InlineData((int)SvgBaseline.Middle)]
	[InlineData((int)SvgBaseline.Central)]
	[InlineData((int)SvgBaseline.Hanging)]
	[InlineData((int)SvgBaseline.TextBeforeEdge)]
	[InlineData((int)SvgBaseline.Mathematical)]
	public void DominantBaselineMovesGlyphsDown(int value)
	{
		var baseline = (SvgBaseline)value;
		var f = new TextFixture();
		RectangleF alphabetic = Geo.Bounds(f.Layout("H", null, ("y", "300")));
		RectangleF moved = Geo.Bounds(f.Layout("H", TextFixture.BaseStyle() with { DominantBaseline = baseline }, ("y", "300")));
		Assert.True(moved.Bottom > alphabetic.Bottom + (0.1f * Fs), baseline.ToString());
		Assert.True(moved.Bottom < alphabetic.Bottom + Fs, baseline.ToString());
	}

	[Fact]
	public void TextBeforeEdgePutsTopAtY()
	{
		var f = new TextFixture();
		RectangleF b = Geo.Bounds(f.Layout("H", TextFixture.BaseStyle() with { DominantBaseline = SvgBaseline.TextBeforeEdge }, ("y", "300")));

		// The em box top is at y; the cap height is below the ascent.
		Assert.InRange(b.Top, 300, 300 + (0.3f * Fs));
	}

	[Theory]
	[InlineData((int)SvgBaseline.TextAfterEdge)]
	[InlineData((int)SvgBaseline.Ideographic)]
	public void AfterEdgeBaselinesMoveGlyphsUp(int value)
	{
		var baseline = (SvgBaseline)value;
		var f = new TextFixture();
		RectangleF b = Geo.Bounds(f.Layout("H", TextFixture.BaseStyle() with { AlignmentBaseline = baseline }, ("y", "300")));
		Assert.InRange(b.Bottom, 300 - (0.35f * Fs), 300 - (0.1f * Fs));
	}

	[Fact]
	public void UnderlineOverlineLineThroughPositions()
	{
		var f = new TextFixture();
		RectangleF glyphs = Geo.Bounds(f.Layout("HHH", null, ("x", "50"), ("y", "300")));

		RectangleF Decoration(SvgTextDecoration d)
		{
			SvgTextRun run = Assert.Single(f.Layout("HHH", TextFixture.BaseStyle() with { TextDecoration = d }, ("x", "50"), ("y", "300")));

			// Line-through is kept apart from underline / overline: it paints over the glyphs.
			SvgPath? path = d == SvgTextDecoration.LineThrough ? run.LineThrough : run.Decorations;
			Assert.Null(d == SvgTextDecoration.LineThrough ? run.Decorations : run.LineThrough);
			Assert.NotNull(path);
			Assert.Single(Geo.Contours(path!)); // merged into one rectangle
			return Geo.Bounds(path!);
		}

		RectangleF under = Decoration(SvgTextDecoration.Underline);
		RectangleF over = Decoration(SvgTextDecoration.Overline);
		RectangleF through = Decoration(SvgTextDecoration.LineThrough);

		// Spans the advance of the text.
		Assert.Equal(50, under.Left, 1);
		Assert.InRange(under.Right, glyphs.Right, glyphs.Right + (0.2f * Fs));

		// Thin lines at the expected heights.
		foreach (RectangleF r in new[] { under, over, through })
		{
			Assert.InRange(r.Height, 0.02f * Fs, 0.1f * Fs);
		}

		Assert.InRange(under.Top, 300, 300 + (0.2f * Fs));
		Assert.InRange(over.Bottom, 300 - (1.0f * Fs), glyphs.Top + 1);
		Assert.InRange((through.Top + through.Bottom) / 2, glyphs.Top + (0.4f * glyphs.Height), 300 - (0.15f * Fs));
	}

	[Fact]
	public void DecorationUsesTheDeclaringElementsStyle()
	{
		var f = new TextFixture();
		ComputedStyle decorated = TextFixture.BaseStyle() with { TextDecoration = SvgTextDecoration.Underline, Fill = new SvgPaint(SvgPaintKind.Color, Color.Blue) };
		SvgElement text = f.Text(decorated, ("x", "0"), ("y", "200"));
		text.Specified["text-decoration"] = "underline";
		TextFixture.Append(text, "ab");
		SvgElement tspan = f.Element("tspan", text, decorated with { Fill = new SvgPaint(SvgPaintKind.Color, Color.Red) });
		TextFixture.Append(tspan, "cd");

		IReadOnlyList<SvgTextRun> runs = f.Layout(text);
		Assert.Equal(2, runs.Count);
		Assert.Same(text.Style, runs[0].DecorationStyle);
		Assert.Same(text.Style, runs[1].DecorationStyle);
		Assert.Same(tspan.Style, runs[1].Style);
	}

	[Fact]
	public void LineThroughFromAnotherDeclarerStaysInTheSameRun()
	{
		var f = new TextFixture();
		ComputedStyle under = TextFixture.BaseStyle() with { TextDecoration = SvgTextDecoration.Underline };
		SvgElement text = f.Text(under, ("x", "0"), ("y", "200"));
		text.Specified["text-decoration"] = "underline";
		SvgElement tspan = f.Element("tspan", text, under with { TextDecoration = SvgTextDecoration.Underline | SvgTextDecoration.LineThrough });
		tspan.Specified["text-decoration"] = "line-through";
		TextFixture.Append(tspan, "ab");

		SvgTextRun run = Assert.Single(f.Layout(text));
		Assert.False(run.Glyphs.IsEmpty);
		Assert.Same(text.Style, run.DecorationStyle);
		Assert.Same(tspan.Style, run.LineThroughStyle);
		Assert.NotNull(run.Decorations);
		Assert.NotNull(run.LineThrough);
	}

	[Fact]
	public void UnderlineAndOverlineFromDifferentDeclarersBecomeSeparateRunsBeforeTheGlyphs()
	{
		var f = new TextFixture();
		ComputedStyle under = TextFixture.BaseStyle() with { TextDecoration = SvgTextDecoration.Underline };
		SvgElement text = f.Text(under, ("x", "0"), ("y", "200"));
		text.Specified["text-decoration"] = "underline";
		SvgElement tspan = f.Element("tspan", text, under with { TextDecoration = SvgTextDecoration.Underline | SvgTextDecoration.Overline });
		tspan.Specified["text-decoration"] = "overline";
		TextFixture.Append(tspan, "ab");

		IReadOnlyList<SvgTextRun> runs = f.Layout(text);
		Assert.Equal(2, runs.Count);
		Assert.True(runs[0].Glyphs.IsEmpty);
		Assert.Same(tspan.Style, runs[0].DecorationStyle);
		Assert.False(runs[1].Glyphs.IsEmpty);
		Assert.Same(text.Style, runs[1].DecorationStyle);
	}

	// ---- tref, display, visibility, vertical, limits -------------------------------------------------

	[Fact]
	public void TrefUsesReferencedText()
	{
		var f = new TextFixture();
		SvgElement defs = f.Element("defs", f.Root);
		SvgElement source = f.Element("text", defs, null, ("id", "src"));
		TextFixture.Append(source, "Hello");

		RectangleF reference = Geo.Bounds(f.Layout("Hello", null, ("x", "0")));
		SvgElement text = f.Text(null, ("x", "0"));
		SvgElement tref = f.Element("tref", text, null, ("xlink:href", "#src"));
		IReadOnlyList<SvgTextRun> runs = f.Layout(text);
		Assert.Same(tref, Assert.Single(runs).Source);
		Assert.Equal(reference.Right, Geo.Bounds(runs).Right, 1);

		SvgElement broken = f.Text();
		f.Element("tref", broken, null, ("xlink:href", "#nope"));
		Assert.Empty(f.Layout(broken));
		Assert.Contains(f.Warnings, w => w.Kind == SvgWarningKind.BrokenReference);
	}

	[Fact]
	public void TrefResolvesThroughTheContext()
	{
		// An element of another document, as the renderer resolves external references.
		var other = new TextFixture();
		SvgElement source = other.Element("text", other.Root, null, ("id", "ext"));
		TextFixture.Append(source, "Hello");

		var f = new TextFixture();
		RectangleF reference = Geo.Bounds(f.Layout("Hello", null, ("x", "0")));
		SvgElement text = f.Text(null, ("x", "0"));
		f.Element("tref", text, null, ("xlink:href", "other.svg#ext"));

		var context = new SvgTextLayoutContext(
			new SvgLengthContext(800, 600, text.Style.FontSize, 16),
			_ => null,
			TextFixture.Font,
			(kind, message, element) => { },
			href => href == "other.svg#ext" ? source : null);
		IReadOnlyList<SvgTextRun> runs = SvgTextLayout.Layout(text, context);
		Assert.Equal(reference.Right, Geo.Bounds(runs).Right, 1);
	}

	[Fact]
	public void DisplayNoneTspanIsSkippedAndHiddenTspanKeepsItsSpace()
	{
		var f = new TextFixture();
		SvgElement text = f.Text(null, ("x", "0"));
		TextFixture.Append(text, "I");
		TextFixture.Append(f.Element("tspan", text, TextFixture.BaseStyle() with { Display = SvgDisplay.None }), "WWWW");
		TextFixture.Append(f.Element("tspan", text, TextFixture.BaseStyle() with { Visibility = SvgVisibility.Hidden }), "I");
		TextFixture.Append(text, "I");
		List<RectangleF> glyphs = Geo.Contours(f.Layout(text));
		Assert.Equal(2, glyphs.Count);

		// The hidden I keeps its advance: the gap is two advances.
		List<RectangleF> plain = Geo.Contours(f.Layout("III", null, ("x", "0")));
		Assert.Equal(plain[2].Left, glyphs[1].Left, 1);
	}

	[Fact]
	public void VerticalTextStacksGlyphs()
	{
		var f = new TextFixture();
		ComputedStyle vertical = TextFixture.BaseStyle() with { WritingMode = SvgWritingMode.VerticalRl };
		List<RectangleF> latin = Geo.Contours(f.Layout("II", vertical, ("x", "300"), ("y", "100")));

		// Latin glyphs are rotated (the tall I becomes wide) and advance downwards, centred on x.
		Assert.True(latin[0].Width > latin[0].Height);
		Assert.True(latin[1].Top > latin[0].Bottom - 1);
		Assert.InRange(Geo.Center(latin[0]).X, 300 - (0.3f * Fs), 300 + (0.3f * Fs));

		// CJK glyphs stay upright and advance by one em.
		RectangleF cjk = Geo.Bounds(f.Layout("\u4E2D\u6587", vertical, ("x", "300"), ("y", "100")));
		Assert.InRange(cjk.Height, 1.5f * Fs, 2.1f * Fs);
		Assert.InRange((cjk.Left + cjk.Right) / 2, 300 - (0.2f * Fs), 300 + (0.2f * Fs));
	}

	[Theory]
	[InlineData("0", true)]
	[InlineData("0deg", true)]
	[InlineData("180", true)]
	[InlineData("90", false)]
	[InlineData("270", false)]
	[InlineData("auto", false)]
	public void GlyphOrientationVerticalTurnsGlyphs(string orientation, bool upright)
	{
		var f = new TextFixture();
		var group = f.Element("g", f.Root, TextFixture.BaseStyle() with { WritingMode = SvgWritingMode.VerticalRl });
		group.Specified["glyph-orientation-vertical"] = orientation;
		SvgElement text = f.Element("text", group, null, ("x", "300"), ("y", "100"));
		TextFixture.Append(text, "II");
		List<RectangleF> glyphs = Geo.Contours(f.Layout(text));

		// The tall I stays tall when upright; either way the glyphs advance downwards around x.
		Assert.Equal(upright, glyphs[0].Height > glyphs[0].Width);
		Assert.True(glyphs[1].Top > glyphs[0].Bottom - 1);
		Assert.InRange(Geo.Center(glyphs[0]).X, 300 - (0.3f * Fs), 300 + (0.3f * Fs));
		Assert.InRange(glyphs[0].Top, 100 - 1, 100 + (1f * Fs));
	}

	[Fact]
	public void BaselineShiftMovesVerticalGlyphsAcrossTheLine()
	{
		var f = new TextFixture();
		ComputedStyle vertical = TextFixture.BaseStyle() with { WritingMode = SvgWritingMode.VerticalRl };
		SvgElement text = f.Text(vertical, ("x", "300"), ("y", "100"));
		TextFixture.Append(text, "I");
		SvgElement tspan = f.Element("tspan", text, vertical with { BaselineShift = new SvgLength(20, SvgLengthUnit.Px) });
		TextFixture.Append(tspan, "I");

		List<RectangleF> glyphs = Geo.Contours(f.Layout(text));
		Assert.Equal(Geo.Center(glyphs[0]).X + 20, Geo.Center(glyphs[1]).X, 1);
	}

	[Fact]
	public void MaxTextLengthTruncates()
	{
		var options = new SvgLoadOptions();
		options.Limits.MaxTextLength = 3;
		var f = new TextFixture(options);
		List<RectangleF> glyphs = Geo.Contours(f.Layout("IIIIII", null, ("x", "0")));
		Assert.Equal(3, glyphs.Count);
		Assert.Contains(f.Warnings, w => w.Kind == SvgWarningKind.LimitExceeded);
	}

	[Fact]
	public void CombiningMarksStayWithTheirBase()
	{
		var f = new TextFixture();

		// "e" + combining acute: one cluster, so x values address the mark but do not move it.
		List<RectangleF> glyphs = Geo.Contours(f.Layout("e\u0301I", null, ("x", "0 300 600"), ("y", "200")));
		RectangleF last = glyphs[^1];
		Assert.InRange(last.Left, 600, 620);
		Assert.All(glyphs.Take(glyphs.Count - 1), g => Assert.True(g.Right < 200));
	}

	[Fact]
	public void SupplementaryCharactersAreOneAddressableCharacter()
	{
		var f = new TextFixture();

		// U+1D400 (mathematical bold A) is one code point (two UTF-16 units) and takes one x value.
		List<RectangleF> glyphs = Geo.Contours(f.Layout("\U0001D400I", null, ("x", "0 400"), ("y", "200")));
		Assert.InRange(glyphs[^1].Left, 400, 420);
	}

	[Fact]
	public void LongTextLaysOutQuickly()
	{
		var f = new TextFixture();
		string content = string.Concat(Enumerable.Repeat("The quick brown fox jumps over the lazy dog. ", 200));
		var watch = global::System.Diagnostics.Stopwatch.StartNew();
		IReadOnlyList<SvgTextRun> runs = f.Layout(content, TextFixture.BaseStyle() with { LetterSpacing = 1 });
		Assert.Single(runs);
		Assert.True(watch.ElapsedMilliseconds < 10_000);
	}
}
