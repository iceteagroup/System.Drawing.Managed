// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Tests.Text.OpenType;
using System.Drawing.Engine.Text.Layout;
using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.OpenType.Hinting;
using Xunit;

namespace System.Drawing.Engine.Tests.Shaping;

/// <summary>Shaped clusters in the text layout: glyph placement, hit testing (character ranges) and line breaking.</summary>
public class ShapedLayoutTests
{
	private const float Em = 20F;

	private static TextLayout? Run(string font, string text, RectangleF rect, TextLayoutFormat format)
	{
		OpenTypeFace? face = TestFonts.Load(font);
		if (face is null)
		{
			return null;
		}

		var layout = new TextLayout();
		layout.Run(text, new LayoutFont(new LayoutFace(face, false, false), Em, false, false, null), rect, format);
		return layout;
	}

	private static RectangleF Range(TextLayout layout, int first, int count)
	{
		var rects = new List<RectangleF>();
		layout.GetRangeBounds(first, count, rects);
		Assert.Single(rects);
		return rects[0];
	}

	[SkippableFact]
	public void DevanagariClusterIsPlacedAndSplitForHitTesting()
	{
		// "hindii": clusters [hi] and [ndii]; five glyphs, the i matra first (left of ha).
		TextLayout? layout = Run("FreeSerif.ttf", "\u0939\u093F\u0928\u094D\u0926\u0940", RectangleF.Empty, TextLayoutFormat.Typographic);
		if (layout is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		Assert.Equal(5, layout.Glyphs.Length);
		Assert.True(layout.Glyphs[0].X < layout.Glyphs[1].X);

		// The first cluster (2 code units) is split in two equal halves; together they make the cluster's extent.
		RectangleF cluster = Range(layout, 0, 2);
		RectangleF ha = Range(layout, 0, 1);
		RectangleF i = Range(layout, 1, 1);
		Assert.Equal(cluster.Width / 2, ha.Width, 0.01F);
		Assert.Equal(ha.Right, i.Left, 0.01F);
		Assert.Equal(cluster.Left, ha.Left, 0.01F);

		// The second cluster: 4 code units over the advances of n-half, da and ii.
		RectangleF second = Range(layout, 2, 4);
		Assert.Equal(cluster.Right, second.Left, 0.01F);
		Assert.Equal(layout.Size.Width, second.Right, 0.01F);
	}

	[SkippableFact]
	public void ArabicLigatureSplitsRightToLeft()
	{
		// lam + alef: one ligature glyph; lam (first in logical order) gets the right half.
		TextLayout? layout = Run("DejaVuSans.ttf", "\u0644\u0627", RectangleF.Empty, TextLayoutFormat.Typographic);
		if (layout is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		Assert.Equal(1, layout.Glyphs.Length);
		RectangleF lam = Range(layout, 0, 1);
		RectangleF alef = Range(layout, 1, 1);
		Assert.True(lam.Left > alef.Left);
		Assert.Equal(alef.Right, lam.Left, 0.01F);
	}

	[SkippableFact]
	public void ArabicWordIsJoinedAndRightToLeft()
	{
		// beh yeh teh: initial, medial, final forms; the first letter at the right.
		OpenTypeFace? face = TestFonts.Load("DejaVuSans.ttf");
		TextLayout? layout = Run("DejaVuSans.ttf", "\u0628\u064A\u062A", RectangleF.Empty, TextLayoutFormat.Typographic);
		if (layout is null || face is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		Assert.Equal(3, layout.Glyphs.Length);
		string[] names = layout.Glyphs.ToArray().OrderBy(g => g.X).Select(g => face.GetGlyphName(g.Glyph) ?? string.Empty).ToArray();
		Assert.Equal(["uniFE96", "uniFEF4", "uniFE91"], names);
	}

	[SkippableFact]
	public void MarksOnLatinUseTheDefaultShaperAndPlainLatinIsUnchanged()
	{
		TextLayout? plain = Run("DejaVuSans.ttf", "office", RectangleF.Empty, TextLayoutFormat.Typographic);
		if (plain is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		// No optional ligatures (GDI+ applies none): six glyphs.
		Assert.Equal(6, plain.Glyphs.Length);

		// e + combining acute: the mark is positioned by DejaVu's GPOS (mark feature): not at the pen position after
		// the e (where an unshaped zero-width mark is drawn), and the cluster advances by the e only.
		OpenTypeFace face = TestFonts.Load("DejaVuSans.ttf")!;
		float e = face.GetAdvanceWidth(face.GetGlyphIndex('e')) * Em / face.UnitsPerEm;
		TextLayout? marked = Run("DejaVuSans.ttf", "e\u0301", RectangleF.Empty, TextLayoutFormat.Typographic);
		Assert.NotNull(marked);
		Assert.Equal(2, marked.Glyphs.Length);
		Assert.Equal(e, marked.Size.Width, 0.01F);
		Assert.True(Math.Abs(marked.Glyphs[0].X + e - marked.Glyphs[1].X) > 0.5F);
	}

	[SkippableFact]
	public void GridFittedClustersUseHintedWholePixelAdvances()
	{
		// FreeSerif is a hinted TrueType face: with grid fitting (1 px per unit, monochrome hinting) every glyph of a
		// shaped cluster advances by whole pixels, so every glyph origin of a left-to-right line is on a whole pixel
		// unless GPOS offsets it (the i matra, ha, n-half and da here are spacing glyphs without offsets).
		OpenTypeFace? face = TestFonts.Load("FreeSerif.ttf");
		if (face is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		var layout = new TextLayout { GridFitScale = 1F, GridFit = GridFitMode.Monochrome };
		var font = new LayoutFont(new LayoutFace(face, false, false), Em, false, false, null);
		layout.Run("\u0939\u093F\u0928\u094D\u0926\u0940", font, RectangleF.Empty, TextLayoutFormat.Default);
		Assert.Equal(5, layout.Glyphs.Length);
		float origin = layout.Glyphs[0].X;
		for (int k = 1; k < 4; k++)
		{
			float d = layout.Glyphs[k].X - origin;
			Assert.Equal(MathF.Round(d), d, 0.001F);
		}
	}

	[SkippableFact]
	public void LineBreaksNeverSplitAShapedCluster()
	{
		// A long Devanagari word without break opportunities in a narrow rectangle: every line starts at a cluster.
		string word = string.Concat(Enumerable.Repeat("\u0915\u094D\u0937\u093F", 12));
		TextLayout? layout = Run("FreeSerif.ttf", word, new RectangleF(0, 0, 60, 1000), TextLayoutFormat.Default);
		if (layout is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		Assert.True(layout.LinesFilled > 1);
		var rects = new List<RectangleF>();
		for (int c = 0; c < word.Length; c += 4)
		{
			rects.Clear();
			layout.GetRangeBounds(c, 4, rects);
			Assert.Single(rects);
		}
	}

	[SkippableFact]
	public void RandomComplexTextNeverThrows()
	{
		OpenTypeFace? face = TestFonts.Load("FreeSerif.ttf");
		if (face is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		var random = new Random(42);
		string alphabet = "\u0915\u0930\u094D\u093F\u0940\u0902\u093C\u200C\u200D \u0627\u0644\u0628\u064E\u0651\u05D0\u05B8\u0995\u09CB\u0BCA\u0D30\u0D4D\u0DDD\u1A00\u1A17\u25CC\u0301a\n";
		var layout = new TextLayout();
		var font = new LayoutFont(new LayoutFace(face, false, false), Em, false, false, null);
		for (int n = 0; n < 1000; n++)
		{
			int length = random.Next(1, 30);
			char[] text = new char[length];
			for (int k = 0; k < length; k++)
			{
				text[k] = alphabet[random.Next(alphabet.Length)];
			}

			var format = new TextLayoutFormat { IsTypographic = random.Next(2) == 0 };
			if (random.Next(3) == 0)
			{
				format.Flags |= TextLayoutFlags.DirectionRightToLeft;
			}

			layout.Run(new string(text), font, new RectangleF(0, 0, random.Next(2) == 0 ? 0 : random.Next(10, 200), 0), format);
			var rects = new List<RectangleF>();
			layout.GetRangeBounds(0, length, rects);
		}
	}
}
