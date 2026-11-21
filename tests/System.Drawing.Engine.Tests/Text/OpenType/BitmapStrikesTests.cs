// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Layout;
using System.Drawing.Engine.Text.OpenType;
using System.Numerics;
using Xunit;

namespace System.Drawing.Engine.Tests.Text.OpenType;

/// <summary>The embedded bitmap readers (<c>EBLC</c>/<c>EBDT</c>, <c>CBLC</c>/<c>CBDT</c>, <c>sbix</c>) and color glyph drawing.</summary>
public class BitmapStrikesTests
{
	/// <summary>A 1 bpp 5 x 3 pattern, rows 10101, 01010, 11111.</summary>
	private static readonly byte[] Pattern = [255, 0, 255, 0, 255, 0, 255, 0, 255, 0, 255, 255, 255, 255, 255];

	private static TestFontBuilder Font(int glyphs)
	{
		var b = new TestFontBuilder();
		for (int i = 1; i < glyphs; i++)
		{
			b.AddGlyph(new TtGlyph { Advance = 1000 });
		}

		return b;
	}

	private static OpenTypeFace Face(TestFontBuilder b) => FontFile.Load(b.Build()).GetFace(0);

	private static OpenTypeFace WithTables(int glyphs, bool color, params TestStrike[] strikes)
	{
		TestFontBuilder b = Font(glyphs);
		var (loc, data) = TestBitmapTables.Build(color, strikes);
		b.ExtraTables[color ? "CBLC" : "EBLC"] = loc;
		b.ExtraTables[color ? "CBDT" : "EBDT"] = data;
		return Face(b);
	}

	/// <summary>Returns a 3 x 2 RGBA image: opaque red, half-transparent green, transparent; opaque white, blue, black.</summary>
	private static byte[] SamplePng()
		=> TestBitmapTables.Png(3, 2, [255, 0, 0, 255, 0, 255, 0, 128, 9, 9, 9, 0, 255, 255, 255, 255, 0, 0, 255, 255, 0, 0, 0, 255]);

	[Fact]
	public void Cbdt_Format17_DecodesThePngWithSmallMetrics()
	{
		byte[] glyph = TestBitmapTables.Format17(TestBitmapTables.Small(2, 3, -1, 7, 4), SamplePng());
		OpenTypeFace face = WithTables(3, true, new TestStrike(10, 32, [new TestIndexSubtable(1, 17, 1, 2, [glyph, null])]));
		BitmapStrikes bitmaps = Assert.IsType<BitmapStrikes>(face.Bitmaps);
		Assert.True(bitmaps.HasColor);
		Assert.False(bitmaps.HasMonochrome);
		Assert.True(face.HasColorGlyphs);
		BitmapStrike strike = Assert.Single(bitmaps.Strikes);
		Assert.Equal(BitmapStrikeSource.Cbdt, strike.Source);
		Assert.Equal(10, strike.PixelsPerEmY);
		Assert.Equal([10], bitmaps.GetSizes(true));
		Assert.True(bitmaps.Contains(1, strike));
		Assert.False(bitmaps.Contains(2, strike));
		Assert.False(bitmaps.Contains(0, strike));

		BitmapGlyph g = Assert.IsType<BitmapGlyph>(bitmaps.GetGlyph(1, 12F, true));
		Assert.True(g.IsColor);
		Assert.Equal((3, 2), (g.Width, g.Height));
		Assert.Equal((-1, 7, 4), (g.BearingX, g.BearingY, g.Advance));
		Assert.Equal(0xFFFF0000u, g.Pixels![0]);
		Assert.Equal(0x80008000u, g.Pixels[1]);
		Assert.Equal(0u, g.Pixels[2]);
		Assert.Equal(0xFFFFFFFFu, g.Pixels[3]);
		Assert.Equal(0xFF0000FFu, g.Pixels[4]);
		Assert.Equal(0xFF000000u, g.Pixels[5]);
		Assert.Null(bitmaps.GetGlyph(2, 12F, true));
		Assert.Null(bitmaps.GetGlyph(1, 12F, false));
	}

	[Fact]
	public void Cbdt_Formats18And19_TakeBigMetricsFromTheGlyphOrTheIndex()
	{
		byte[] png = SamplePng();
		byte[] g18 = TestBitmapTables.Format18(TestBitmapTables.Big(2, 3, 1, 2, 5, -1, 1, 6), png);
		byte[] g19 = TestBitmapTables.Format19(png);
		OpenTypeFace face = WithTables(4, true, new TestStrike(
			20,
			32,
			[
				new TestIndexSubtable(3, 18, 1, 1, [g18]),
				new TestIndexSubtable(2, 19, 2, 3, [g19, g19], BigMetrics: TestBitmapTables.Big(2, 3, 2, 3, 7, 0, 0, 9)),
			]));
		BitmapStrikes bitmaps = face.Bitmaps!;
		BitmapGlyph a = bitmaps.GetGlyph(1, 20F, true)!;
		Assert.Equal((1, 2, 5, -1, 1, 6), (a.BearingX, a.BearingY, a.Advance, a.VerticalBearingX, a.VerticalBearingY, a.VerticalAdvance));
		BitmapGlyph b = bitmaps.GetGlyph(3, 20F, true)!;
		Assert.Equal((3, 2), (b.Width, b.Height));
		Assert.Equal((2, 3, 7, 9), (b.BearingX, b.BearingY, b.Advance, b.VerticalAdvance));
		Assert.Equal(0xFFFF0000u, b.Pixels![0]);
	}

	[Fact]
	public void SelectStrike_PicksTheSmallestStrikeAtLeastAsLarge_ElseTheLargest()
	{
		byte[] glyph = TestBitmapTables.Format17(TestBitmapTables.Small(2, 3, 0, 2, 3), SamplePng());
		var sub = new TestIndexSubtable(1, 17, 1, 1, [glyph]);
		OpenTypeFace face = WithTables(2, true, new TestStrike(32, 32, [sub]), new TestStrike(8, 32, [sub]), new TestStrike(16, 32, [sub]));
		BitmapStrikes bitmaps = face.Bitmaps!;
		Assert.Equal([8, 16, 32], bitmaps.GetSizes(true));
		Assert.Equal(8, bitmaps.SelectStrike(1, 4F, true)!.PixelsPerEmY);
		Assert.Equal(8, bitmaps.SelectStrike(1, 8F, true)!.PixelsPerEmY);
		Assert.Equal(16, bitmaps.SelectStrike(1, 8.5F, true)!.PixelsPerEmY);
		Assert.Equal(32, bitmaps.SelectStrike(1, 20F, true)!.PixelsPerEmY);
		Assert.Equal(32, bitmaps.SelectStrike(1, 100F, true)!.PixelsPerEmY);
		Assert.Null(bitmaps.SelectStrike(0, 16F, true));
	}

	[Fact]
	public void Ebdt_Formats1And2_DecodeOneBitBitmapsToCoverage()
	{
		// Format 1: byte-aligned rows; format 2: bit-aligned rows.
		byte[] f1 = [.. TestBitmapTables.Small(3, 5, 1, 6, 7), 0xA8, 0x50, 0xF8];
		byte[] f2 = [.. TestBitmapTables.Small(3, 5, 0, 3, 6), 0xAA, 0xBE];
		OpenTypeFace face = WithTables(3, false, new TestStrike(
			12,
			1,
			[new TestIndexSubtable(1, 1, 1, 1, [f1]), new TestIndexSubtable(1, 2, 2, 2, [f2])]));
		BitmapStrikes bitmaps = face.Bitmaps!;
		Assert.True(bitmaps.HasMonochrome);
		Assert.False(bitmaps.HasColor);
		BitmapStrike strike = Assert.Single(bitmaps.Strikes);
		Assert.Equal((BitmapStrikeSource.Ebdt, 1), (strike.Source, strike.BitDepth));

		BitmapGlyph a = bitmaps.GetGlyph(1, strike)!;
		Assert.False(a.IsColor);
		Assert.Equal((5, 3, 1, 6, 7), (a.Width, a.Height, a.BearingX, a.BearingY, a.Advance));
		Assert.Equal(Pattern, a.Coverage);

		BitmapGlyph b = bitmaps.GetGlyph(2, 12F, false)!;
		Assert.Equal((0, 3, 6), (b.BearingX, b.BearingY, b.Advance));
		Assert.Equal(Pattern, b.Coverage);
		Assert.Null(bitmaps.GetGlyph(2, 12F, true));
	}

	[Fact]
	public void Ebdt_IndexFormats4And5_WithGrayscaleImageFormats()
	{
		// 8 bpp byte-aligned (format 6, big metrics) located by format 4; 8 bpp metric-less (format 5) by format 5.
		byte[] f6 = [.. TestBitmapTables.Big(2, 2, 0, 2, 3), 0, 128, 255, 64];
		byte[] f5 = [10, 20, 30, 40];
		OpenTypeFace face = WithTables(10, false, new TestStrike(
			9,
			8,
			[
				new TestIndexSubtable(4, 6, 2, 4, [f6, f6], GlyphIds: [2, 4]),
				new TestIndexSubtable(5, 5, 6, 9, [f5, f5], GlyphIds: [7, 9], BigMetrics: TestBitmapTables.Big(2, 2, 1, 1, 2)),
			]));
		BitmapStrikes bitmaps = face.Bitmaps!;
		BitmapStrike strike = bitmaps.Strikes[0];
		Assert.Equal([0, 128, 255, 64], bitmaps.GetGlyph(4, strike)!.Coverage);
		Assert.False(bitmaps.Contains(3, strike));
		Assert.Equal([10, 20, 30, 40], bitmaps.GetGlyph(9, strike)!.Coverage);
		Assert.Equal((1, 1, 2), (bitmaps.GetGlyph(7, strike)!.BearingX, bitmaps.GetGlyph(7, strike)!.BearingY, bitmaps.GetGlyph(7, strike)!.Advance));
		Assert.False(bitmaps.Contains(8, strike));
	}

	[Fact]
	public void Ebdt_TwoAndFourBitDepths_ScaleToFullCoverage()
	{
		Assert.Equal([255, 170, 85, 0], BitmapStrikes.ToCoverage([0xE4], 4, 1, 2, true));
		Assert.Equal([255, 17, 0, 136], BitmapStrikes.ToCoverage([0xF1, 0x08], 2, 2, 4, false));

		// Format 7: big metrics, bit-aligned 2 bpp rows of 3 pixels (3, 2, 1 / 0, 3, 3) = 111001 001111.
		byte[] f7 = [.. TestBitmapTables.Big(2, 3, 0, 2, 3), 0xE4, 0xF0];
		OpenTypeFace face = WithTables(2, false, new TestStrike(6, 2, [new TestIndexSubtable(1, 7, 1, 1, [f7])]));
		Assert.Equal([255, 170, 85, 0, 255, 255], face.Bitmaps!.GetGlyph(1, 6F, false)!.Coverage);
	}

	[Fact]
	public void Ebdt_CompositeFormat8_PlacesItsComponents()
	{
		// Two 1 x 1 components at (0, 0) and (2, 1) of a 3 x 2 composite.
		byte[] dot = [.. TestBitmapTables.Small(1, 1, 0, 1, 1), 0x80];
		byte[] composite = [.. TestBitmapTables.Small(2, 3, 0, 2, 4), 0, 0, 2, 0, 1, 0, 0, 0, 1, 2, 1];
		OpenTypeFace face = WithTables(3, false, new TestStrike(4, 1, [new TestIndexSubtable(1, 1, 1, 1, [dot]), new TestIndexSubtable(1, 8, 2, 2, [composite])]));
		BitmapGlyph g = face.Bitmaps!.GetGlyph(2, 4F, false)!;
		Assert.Equal((3, 2), (g.Width, g.Height));
		Assert.Equal([255, 0, 0, 0, 0, 255], g.Coverage);
	}

	[Fact]
	public void Sbix_DecodesPngGraphicsAndFollowsDupes()
	{
		TestFontBuilder b = Font(4);
		b.Glyphs[1].Advance = 500;
		b.Glyphs[2].Advance = 500;
		b.ExtraTables["sbix"] = TestBitmapTables.BuildSbix(4, [(20, [(null, 0, 0, -1), (SamplePng(), 1, -2, -1), (null, 0, 0, 1)])]);
		OpenTypeFace face = Face(b);
		BitmapStrikes bitmaps = face.Bitmaps!;
		BitmapStrike strike = Assert.Single(bitmaps.Strikes);
		Assert.Equal((BitmapStrikeSource.Sbix, 20, 72), (strike.Source, strike.PixelsPerEmY, strike.PixelsPerInch));
		BitmapGlyph g = bitmaps.GetGlyph(1, strike)!;
		Assert.Equal((3, 2), (g.Width, g.Height));

		// Origin offsets: left edge 1 px right of the origin, bottom edge 2 px below the baseline; advance 500/1000 em.
		Assert.Equal((1, 0, 10), (g.BearingX, g.BearingY, g.Advance));
		Assert.Equal(0xFFFF0000u, g.Pixels![0]);
		Assert.Equal(g.Pixels, bitmaps.GetGlyph(2, strike)!.Pixels);
		Assert.False(bitmaps.Contains(3, strike));
		Assert.Null(bitmaps.GetGlyph(0, strike));
	}

	[Fact]
	public void MalformedData_MakesGlyphsMissing()
	{
		byte[] glyph = TestBitmapTables.Format17(TestBitmapTables.Small(2, 3, 0, 2, 3), SamplePng());
		byte[] broken = glyph[..(glyph.Length - 20)];
		byte[] notPng = TestBitmapTables.Format17(TestBitmapTables.Small(2, 3, 0, 2, 3), [1, 2, 3, 4, 5, 6, 7, 8]);
		OpenTypeFace face = WithTables(3, true, new TestStrike(10, 32, [new TestIndexSubtable(1, 17, 1, 2, [broken, notPng])]));
		Assert.Null(face.Bitmaps!.GetGlyph(1, 10F, true));
		Assert.Null(face.Bitmaps!.GetGlyph(2, 10F, true));

		TestFontBuilder b = Font(2);
		b.ExtraTables["CBLC"] = [0, 3, 0, 0, 0, 0, 0, 9];
		b.ExtraTables["CBDT"] = [0, 3, 0, 0];
		Assert.Null(Face(b).Bitmaps);
		Assert.Null(Face(Font(2)).Bitmaps);
	}

	[Fact]
	public void Scaler_BoxFiltersWhenShrinking_AndAntialiasesFractionalEdges()
	{
		uint[] red = Enumerable.Repeat(0xFFFF0000u, 64).ToArray();
		uint[] half = ColorGlyphScaler.Scale(red, 8, 8, 0.5F, 0.5F, 0, 0, 256, out int left, out int top, out int width, out int height)!;
		Assert.Equal((0, 0, 4, 4), (left, top, width, height));
		Assert.All(half, p => Assert.Equal(0xFFFF0000u, p));

		uint[] shifted = ColorGlyphScaler.Scale(red, 8, 8, 0.5F, 0.5F, 0.5F, 0, 256, out left, out _, out width, out _)!;
		Assert.Equal((0, 5), (left, width));
		Assert.Equal(0x80800000u, shifted[0]);
		Assert.Equal(0xFFFF0000u, shifted[1]);
		Assert.Equal(0x80800000u, shifted[4]);

		uint[] doubled = ColorGlyphScaler.Scale(red, 8, 8, 2F, 2F, 0, 0, 256, out _, out _, out width, out _)!;
		Assert.Equal(16, width);
		Assert.All(doubled, p => Assert.Equal(0xFFFF0000u, p));
		Assert.Null(ColorGlyphScaler.Scale(red, 8, 8, 100F, 100F, 0, 0, 256, out _, out _, out _, out _));
	}

	[Fact]
	public void TextGeometry_DrawsBitmapOnlyGlyphsAsColorMasks()
	{
		OpenTypeFace face = FontFile.Load(TestBitmapTables.ColorBitmapFont("Bitmap Test", 8, 0, 0, 255)).GetFace(0);
		var layout = new TextLayout();
		layout.Run("AB", new LayoutFont(new LayoutFace(face, false, false), 16, false, false, null), new RectangleF(10, 10, 0, 0), TextLayoutFormat.Default);
		var geometry = new TextGeometry();
		geometry.BuildMaskedFill(layout, Matrix3x2.Identity, null, GlyphMaskMode.ExactArea);

		// 'A': the 8 px strike doubled to a 16 px blue square on the baseline; 'B': an outline mask.
		GlyphMask color = Assert.Single(geometry.Placements, p => p.Mask.Pixels is not null).Mask;
		Assert.InRange(color.Width, 16, 17);
		Assert.InRange(color.Height, 16, 17);
		Assert.Equal(0xFF0000FFu, color.Pixels![(8 * color.Width) + 8]);
		Assert.Single(geometry.Placements, p => p.Mask.Pixels is null);
		Assert.Empty(geometry.ColorGlyphs);

		// The outline path (rotated or skewed text) resamples the strike image instead.
		geometry.BuildFill(layout, 1F, null);
		ColorGlyph glyph = Assert.Single(geometry.ColorGlyphs);
		Assert.Equal(8, glyph.Bitmap.Width);
		Vector2 topLeft = Vector2.Transform(Vector2.Zero, glyph.ImageToWorld);
		Vector2 bottomRight = Vector2.Transform(new Vector2(8, 8), glyph.ImageToWorld);
		Assert.Equal(16F, bottomRight.X - topLeft.X, 3);
		Assert.Equal(16F, bottomRight.Y - topLeft.Y, 3);
		Assert.Equal(layout.Glyphs[0].Y + layout.LayoutToWorld.M32, bottomRight.Y, 3);
	}
}
