// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using Xunit;

namespace System.Drawing.Engine.Tests.Text.OpenType;

public class CmapTests
{
	private static CmapTable Single(int platform, int encoding, byte[] subtable, byte[]? uvs = null)
	{
		var w = new BeWriter();
		int count = uvs is null ? 1 : 2;
		w.U16(0).U16(count).U16(platform).U16(encoding).U32(4 + (8 * count));
		if (uvs is not null)
		{
			w.U16(0).U16(5).U32(4 + (8 * count) + subtable.Length);
		}

		w.Bytes(subtable);
		if (uvs is not null)
		{
			w.Bytes(uvs);
		}

		return CmapTable.Parse(w.ToArray());
	}

	[Fact]
	public void Format0()
	{
		var w = new BeWriter().U16(0).U16(262).U16(0);
		var glyphs = new byte[256];
		glyphs['A'] = 7;
		w.Bytes(glyphs);
		CmapTable cmap = Single(1, 0, w.ToArray());
		Assert.Equal(7, cmap.GetGlyph('A'));
		Assert.Equal(0, cmap.GetGlyph(0x4E00));
	}

	[Fact]
	public void MacRomanMapsUnicodeThroughTheMacEncoding()
	{
		var w = new BeWriter().U16(0).U16(262).U16(0);
		var glyphs = new byte[256];
		glyphs[0x80] = 9; // Mac Roman 0x80 = Ä
		w.Bytes(glyphs);
		CmapTable cmap = Single(1, 0, w.ToArray());
		Assert.Equal(9, cmap.GetGlyph('Ä'));
	}

	[Fact]
	public void Format2HighByteMapping()
	{
		// subHeaderKeys: byte 0x81 is a lead byte using subheader 1; all others use subheader 0 (single bytes).
		var w = new BeWriter().U16(2).U16(0).U16(0);
		for (int i = 0; i < 256; i++)
		{
			w.U16(i == 0x81 ? 8 : 0);
		}

		// Subheader 0: firstCode 0x41, entryCount 2, idDelta 0, idRangeOffset -> glyphIndexArray[0..1]
		// Subheader 1: firstCode 0x40, entryCount 1, idDelta 5, idRangeOffset -> glyphIndexArray[2]
		int sub0 = w.Length;
		w.U16(0x41).U16(2).I16(0).U16(0);
		int sub1 = w.Length;
		w.U16(0x40).U16(1).I16(5).U16(0);
		int array = w.Length;
		w.U16(3).U16(4).U16(10);
		w.PatchU16(sub0 + 6, array - (sub0 + 6));
		w.PatchU16(sub1 + 6, array + 4 - (sub1 + 6));
		byte[] table = w.ToArray();
		CmapTable cmap = Single(3, 2, table);
		CmapSubtable sub = cmap.Subtables[0];
		Assert.Equal(3, sub.Map(0x41));
		Assert.Equal(4, sub.Map(0x42));
		Assert.Equal(0, sub.Map(0x43));
		Assert.Equal(15, sub.Map(0x8140));
		Assert.Equal(0, sub.Map(0x81));
	}

	[Fact]
	public void Format4WithIdRangeOffset()
	{
		// One segment 0x30-0x32 using the glyph array, plus the terminator.
		var w = new BeWriter().U16(4).U16(0).U16(0).U16(4).U16(0).U16(0).U16(0);
		w.U16(0x32).U16(0xFFFF).U16(0);
		w.U16(0x30).U16(0xFFFF);
		w.I16(0).I16(1);
		w.U16(4).U16(0);
		w.U16(11).U16(0).U16(13);
		CmapTable cmap = Single(3, 1, w.ToArray());
		Assert.Equal(11, cmap.GetGlyph('0'));
		Assert.Equal(0, cmap.GetGlyph('1'));
		Assert.Equal(13, cmap.GetGlyph('2'));
		Assert.Equal(0, cmap.GetGlyph('3'));
		var pairs = new List<(int, int)>();
		cmap.Preferred!.Enumerate((c, g) => pairs.Add((c, g)));
		Assert.Equal([(0x30, 11), (0x32, 13)], pairs);
	}

	[Fact]
	public void Format6()
	{
		var w = new BeWriter().U16(6).U16(16).U16(0).U16(0x100).U16(3).U16(5).U16(6).U16(7);
		CmapTable cmap = Single(3, 1, w.ToArray());
		Assert.Equal(6, cmap.GetGlyph(0x101));
		Assert.Equal(0, cmap.GetGlyph(0x103));
	}

	[Fact]
	public void Format10()
	{
		var w = new BeWriter().U16(10).U16(0).U32(24).U32(0).U32(0x10000).U32(2).U16(4).U16(9);
		CmapTable cmap = Single(3, 10, w.ToArray());
		Assert.Equal(9, cmap.GetGlyph(0x10001));
		Assert.Equal(0, cmap.GetGlyph(0x10002));
	}

	[Fact]
	public void Format12And13()
	{
		var map = new List<KeyValuePair<int, int>> { new(0x41, 3), new(0x1F600, 8) };
		Assert.Equal(8, Single(3, 10, TestFontBuilder.BuildFormat12(map)).GetGlyph(0x1F600));

		var w = new BeWriter().U16(13).U16(0).U32(28).U32(0).U32(1).U32(0x4E00).U32(0x9FFF).U32(42);
		CmapTable last = Single(3, 10, w.ToArray());
		Assert.Equal(42, last.GetGlyph(0x4E00));
		Assert.Equal(42, last.GetGlyph(0x9000));
		Assert.Equal(0, last.GetGlyph(0xA000));
	}

	[Fact]
	public void Format14VariationSequences()
	{
		var map = new List<KeyValuePair<int, int>> { new(0x845B, 5), new(0x2764, 6) };
		byte[] f12 = TestFontBuilder.BuildFormat12(map);

		// Two selectors: U+FE0F (default for U+2764), U+E0100 (non-default glyph 9 for U+845B).
		var w = new BeWriter();
		w.U16(14).U32(0).U32(2);
		int rec0 = w.Length;
		w.U24(0xFE0F).U32(0).U32(0);
		int rec1 = w.Length;
		w.U24(0xE0100).U32(0).U32(0);
		int defaults = w.Length;
		w.U32(1).U24(0x2764).U8(0);
		int nonDefault = w.Length;
		w.U32(1).U24(0x845B).U16(9);
		w.PatchU32(rec0 + 3, (uint)defaults);
		w.PatchU32(rec1 + 7, (uint)nonDefault);
		CmapTable cmap = Single(3, 10, f12, w.ToArray());
		Assert.True(cmap.HasVariationSequences);
		Assert.Equal(9, cmap.GetGlyph(0x845B, 0xE0100));
		Assert.Equal(6, cmap.GetGlyph(0x2764, 0xFE0F));
		Assert.Equal(0, cmap.GetGlyph(0x845B, 0xFE0F));
		Assert.Equal(5, cmap.GetGlyph(0x845B));
	}

	[Fact]
	public void BrokenSubtableIsSkipped()
	{
		var w = new BeWriter().U16(0).U16(2);
		w.U16(3).U16(1).U32(0xFFFFFF);
		w.U16(3).U16(10).U32(20);
		w.Bytes(TestFontBuilder.BuildFormat12([new(0x41, 3)]));
		CmapTable cmap = CmapTable.Parse(w.ToArray());
		Assert.Equal(3, cmap.GetGlyph('A'));
	}

	[SkippableFact]
	public void PrefersFullUnicodeSubtable()
	{
		OpenTypeFace? face = TestFonts.Load("DejaVuSans.ttf");
		if (face is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		Assert.True(face.Cmap.Preferred!.IsUnicode);
		Assert.NotEqual(0, face.GetGlyphIndex(0x00E9));
	}
}
