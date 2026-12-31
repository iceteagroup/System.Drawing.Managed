// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Tests.Text.OpenType;
using System.Drawing.Engine.Text.Layout;
using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.Unicode;
using Xunit;

namespace System.Drawing.Engine.Tests.Layout;

/// <summary>
/// The CSS layout composes a letter and its combining marks when the font has the composite, as HarfBuzz does, so marks
/// the font lacks do not come from a fallback font (Wisej QA #3110: Courier New has ä and ố but not every mark).
/// </summary>
public class MarkCompositionTests
{
	private const string Text = "é ä ñ ố q̣̇";

	[Theory]
	[InlineData('e', 0x0301, 0x00E9)]
	[InlineData('a', 0x0308, 0x00E4)]
	[InlineData(0x00F4, 0x0301, 0x1ED1)]
	[InlineData('q', 0x0307, 0)]
	[InlineData(0x0F42, 0x0FB7, 0)]
	public void CanonicalCompositions(int first, int second, int expected)
	{
		// U+0F43 is a composition exclusion.
		Assert.Equal(expected, UnicodeComposition.Compose(first, second));
	}

	[SkippableFact]
	public void MarksTheFontLacksAreComposedInsteadOfFallingBack()
	{
		OpenTypeFace? mono = TestFonts.Load("NotoMono-Regular.ttf");
		OpenTypeFace? other = TestFonts.Load("DejaVuSans.ttf");
		if (mono is null || other is null || mono.GetGlyphIndex(0x0308) != 0 || mono.GetGlyphIndex(0x00E4) == 0)
		{
			throw new SkipException("No installed font lacks the character.");
		}

		var face = new LayoutFace(mono, false, false);
		var format = new TextLayoutFormat { Css = new CssLayoutOptions { FontScaling = CssFontScaling.Exact } };
		var layout = new TextLayout();
		layout.Run(Text, new LayoutFont(face, 12F, false, false, new Fallback(new LayoutFace(other, false, false))), RectangleF.Empty, format);

		// é ä ñ ố from the font itself (before, U+0302 and U+0308 came from the fallback font). The font lacks U+0307,
		// which q does not compose with: the whole cluster, q and U+0323 included, is drawn with the fallback font, as
		// Blink falls back a grapheme cluster at a time (Verdana in Chromium: q and its marks from Times New Roman).
		PlacedGlyph[] fallback = layout.Glyphs.ToArray().Where(g => g.FaceIndex != 0).ToArray();
		Assert.Equal(
			new[] { other.GetGlyphIndex('q'), other.GetGlyphIndex(0x0323), other.GetGlyphIndex(0x0307) }.Order(),
			fallback.Select(g => g.Glyph).Order());
		Assert.Contains(layout.Glyphs.ToArray(), g => g.FaceIndex == 0 && g.Glyph == mono.GetGlyphIndex(0x1ED1));
		float cell = mono.GetAdvanceWidth(mono.GetGlyphIndex('e')) * 12F / mono.UnitsPerEm;
		float q = other.GetAdvanceWidth(other.GetGlyphIndex('q')) * 12F / other.UnitsPerEm;
		Assert.Equal((8 * cell) + q, layout.Size.Width, 0.01F);
	}

	[SkippableFact]
	public void LettersTheFontLacksAreDecomposedInsteadOfFallingBack()
	{
		// Noto Mono has no U+01F5 (g with acute) but g and U+0301: HarfBuzz draws the letter with them. Georgia in
		// Chromium: one of the Vietnamese letters it lacks is built this way, the others come from Times New Roman.
		OpenTypeFace? mono = TestFonts.Load("NotoMono-Regular.ttf");
		OpenTypeFace? other = TestFonts.Load("DejaVuSans.ttf");
		if (mono is null || other is null || mono.GetGlyphIndex(0x01F5) != 0 || mono.GetGlyphIndex(0x0301) == 0)
		{
			throw new SkipException("No installed font lacks the character.");
		}

		Assert.True(UnicodeComposition.TryDecompose(0x01F5, out int first, out int second));
		Assert.Equal(('g', 0x0301), (first, second));
		var format = new TextLayoutFormat { Css = new CssLayoutOptions { FontScaling = CssFontScaling.Exact } };
		var layout = new TextLayout();
		layout.Run("a\u01F5b", new LayoutFont(new LayoutFace(mono, false, false), 12F, false, false, new Fallback(new LayoutFace(other, false, false))), RectangleF.Empty, format);
		PlacedGlyph[] glyphs = layout.Glyphs.ToArray();
		Assert.All(glyphs, g => Assert.Equal(0, g.FaceIndex));
		Assert.Equal(
			new[] { mono.GetGlyphIndex('a'), mono.GetGlyphIndex('g'), mono.GetGlyphIndex(0x0301), mono.GetGlyphIndex('b') }.Order(),
			glyphs.Select(g => g.Glyph).Order());
		Assert.Equal(3 * mono.GetAdvanceWidth(mono.GetGlyphIndex('a')) * 12F / mono.UnitsPerEm, layout.Size.Width, 0.01F);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void MarksOfAFontWithoutGposHaveNoAdvance(bool css)
	{
		// A monospaced font without GPOS whose GDEF classes its combining mark as a base glyph: HarfBuzz positions the
		// marks itself and zeroes them by Unicode category (Courier New: q + U+0307 + U+0323 is one cell in Chromium).
		var b = new TestFontBuilder { FamilyName = "Mono Marks", UnitsPerEm = 1000 };
		TtPoint[] box = [new(100, 0), new(100, 700), new(500, 700), new(500, 0)];
		b.Glyphs.Add(new TtGlyph { Advance = 600, Contours = { box } });
		b.Glyphs.Add(new TtGlyph { Advance = 600, Contours = { box } });
		b.CharMap['q'] = 1;
		b.CharMap[0x0307] = 2;
		b.ExtraTables["GDEF"] = new BeWriter().U16(1).U16(0).U16(12).U16(0).U16(0).U16(0).U16(1).U16(1).U16(2).U16(1).U16(1).ToArray();
		OpenTypeFace face = FontFile.Load(b.Build()).GetFace(0);
		var format = css ? new TextLayoutFormat { Css = new CssLayoutOptions { FontScaling = CssFontScaling.Exact } } : TextLayoutFormat.Typographic;
		var layout = new TextLayout();
		layout.Run("q\u0307q", new LayoutFont(new LayoutFace(face, false, false), 10F, false, false, null), RectangleF.Empty, format);
		Assert.Equal(12F, layout.Size.Width, 0.01F);
	}

	private sealed class Fallback(LayoutFace face) : IFallbackFontSource
	{
		public IReadOnlyList<LayoutFace> GetFallbackChain(ReadOnlySpan<char> text, LayoutFace primary, bool chromiumWindows = false) => [face];

		public IReadOnlyList<LayoutFace> GetEmojiFaces(LayoutFace primary) => [];
	}
}
