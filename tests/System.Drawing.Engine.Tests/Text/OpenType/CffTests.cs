// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using Xunit;

namespace System.Drawing.Engine.Tests.Text.OpenType;

public class CffTests
{
	private static string Run(byte[] cff, int glyph, bool cff2 = false, int upem = 1000)
	{
		CffTable table = CffTable.Parse(cff, cff2, upem);
		var sink = new RecordingSink();
		table.Decompose(glyph, sink);
		return sink.ToString();
	}

	private static byte[] Cff(params string[] charStrings)
		=> TestCffBuilder.Build(charStrings.Select(CharString.Parse).ToArray());

	[Fact]
	public void LinesAndWidth()
	{
		byte[] cff = TestCffBuilder.Build([CharString.Parse("endchar"), CharString.Parse("50 10 20 rmoveto 100 0 0 100 -100 0 rlineto endchar")], nominalWidth: 500, defaultWidth: 400);
		Assert.Equal("M10,20 L110,20 L110,120 L10,120 Z", Run(cff, 1));
		CffTable t = CffTable.Parse(cff, false, 1000);
		Assert.Equal(550, t.Decompose(1, new RecordingSink()));
		Assert.Equal(400, t.Decompose(0, new RecordingSink()));
	}

	[Fact]
	public void AlternatingLines()
	{
		Assert.Equal("M0,0 L10,0 L10,20 L40,20 Z", Run(Cff("endchar", "0 0 rmoveto 10 20 30 hlineto endchar"), 1));
		Assert.Equal("M0,0 L0,10 L20,10 Z", Run(Cff("endchar", "0 0 rmoveto 10 20 vlineto endchar"), 1));
	}

	[Fact]
	public void CurveOperators()
	{
		Assert.Equal("M0,0 C10,0 20,10 20,20 Z", Run(Cff("endchar", "0 0 rmoveto 10 0 10 10 0 10 rrcurveto endchar"), 1));
		Assert.Equal("M0,0 C10,5 20,5 30,5 C40,5 50,5 60,5 Z", Run(Cff("endchar", "0 hmoveto 5 10 10 0 10 10 10 0 10 hhcurveto endchar"), 1));
		Assert.Equal("M0,0 C5,10 5,20 5,30 Z", Run(Cff("endchar", "0 vmoveto 5 10 0 10 10 vvcurveto endchar"), 1));

		// hvcurveto: horizontal start, then vertical; the last curve takes the extra final argument.
		Assert.Equal("M0,0 C10,0 20,10 20,20 C20,30 30,40 45,40 Z", Run(Cff("endchar", "0 0 rmoveto 10 10 10 10 10 10 10 15 hvcurveto endchar"), 1));
		Assert.Equal("M0,0 C0,10 10,20 20,20 C30,20 40,30 40,45 Z", Run(Cff("endchar", "0 0 rmoveto 10 10 10 10 10 10 10 15 vhcurveto endchar"), 1));
		Assert.Equal("M0,0 C10,0 20,10 20,20 L30,30 Z", Run(Cff("endchar", "0 0 rmoveto 10 0 10 10 0 10 10 10 rcurveline endchar"), 1));
		Assert.Equal("M0,0 L10,10 C20,10 30,20 30,30 Z", Run(Cff("endchar", "0 0 rmoveto 10 10 10 0 10 10 0 10 rlinecurve endchar"), 1));
	}

	[Fact]
	public void FlexOperators()
	{
		Assert.Equal("M0,0 C10,0 20,5 30,5 C40,5 50,0 60,0 Z", Run(Cff("endchar", "0 0 rmoveto 10 0 10 5 10 0 10 0 10 -5 10 0 50 flex endchar"), 1));
		Assert.Equal("M0,0 C10,0 20,5 30,5 C40,5 50,0 60,0 Z", Run(Cff("endchar", "0 0 rmoveto 10 10 5 10 10 10 10 hflex endchar"), 1));
		Assert.Equal("M0,0 C10,1 20,5 30,5 C40,5 50,0 60,0 Z", Run(Cff("endchar", "0 0 rmoveto 10 1 10 4 10 10 10 -5 10 hflex1 endchar"), 1));

		// flex1: |dx| > |dy| so the last argument is dx6 and dy6 returns to the start height.
		Assert.Equal("M0,0 C10,1 20,5 30,5 C40,5 50,1 60,0 Z", Run(Cff("endchar", "0 0 rmoveto 10 1 10 4 10 0 10 0 10 -4 10 flex1 endchar"), 1));
	}

	[Fact]
	public void HintsAreSkippedAndWidthIsTakenFromStems()
	{
		// Odd stem argument count: the first is the width; hintmask carries (3 stems + 7) / 8 = 1 byte.
		byte[] cff = TestCffBuilder.Build([CharString.Parse("endchar"), CharString.Parse("77 0 10 20 10 hstemhm 30 10 vstemhm hintmask 0xE0 0 0 rmoveto 5 5 rlineto endchar")], nominalWidth: 100);
		CffTable t = CffTable.Parse(cff, false, 1000);
		var sink = new RecordingSink();
		Assert.Equal(177, t.Decompose(1, sink));
		Assert.Equal("M0,0 L5,5 Z", sink.ToString());
	}

	[Fact]
	public void SubroutinesUseTheBias()
	{
		// 3 local subrs (bias 107) and 1 global subr (bias 107).
		var local = new[] { CharString.Parse("10 0 rlineto return"), CharString.Parse("0 10 rlineto return"), CharString.Parse("-107 callgsubr return") };
		var global = new[] { CharString.Parse("-5 -5 rlineto return") };
		byte[] cff = TestCffBuilder.Build([CharString.Parse("endchar"), CharString.Parse("0 0 rmoveto -107 callsubr -106 callsubr -105 callsubr endchar")], global, local);
		Assert.Equal("M0,0 L10,0 L10,10 L5,5 Z", Run(cff, 1));
	}

	[Fact]
	public void EndcharInsideSubroutineEndsTheGlyph()
	{
		var local = new[] { CharString.Parse("10 0 rlineto endchar") };
		byte[] cff = TestCffBuilder.Build([CharString.Parse("endchar"), CharString.Parse("0 0 rmoveto -107 callsubr 50 50 rlineto endchar")], localSubrs: local);
		Assert.Equal("M0,0 L10,0 Z", Run(cff, 1));
	}

	[Fact]
	public void RecursiveSubroutinesAreLimited()
	{
		var local = new[] { CharString.Parse("-107 callsubr return") };
		byte[] cff = TestCffBuilder.Build([CharString.Parse("endchar"), CharString.Parse("0 0 rmoveto -107 callsubr endchar")], localSubrs: local);
		Assert.Throws<InvalidDataException>(() => Run(cff, 1));
	}

	[Fact]
	public void StackOverflowAndUnderflowAreRejected()
	{
		string push = string.Join(' ', Enumerable.Repeat("1", 60));
		Assert.Throws<InvalidDataException>(() => Run(Cff("endchar", push + " rlineto endchar"), 1));
		Assert.Throws<InvalidDataException>(() => Run(Cff("endchar", "rmoveto endchar"), 1));
		Assert.Throws<InvalidDataException>(() => Run(Cff("endchar", "0 0 rmoveto 1 2 3 0x0D endchar"), 1));
	}

	[Fact]
	public void ArithmeticOperators()
	{
		// (3 + 4) * 2 = 14, 20 - 6 = 14, 28 / 2 = 14, dup/exch/index/roll/put/get/ifelse.
		Assert.Equal("M0,0 L14,14 Z", Run(Cff("endchar", "0 0 rmoveto 3 4 add 2 mul 20 6 sub rlineto endchar"), 1));
		Assert.Equal("M0,0 L14,-14 Z", Run(Cff("endchar", "0 0 rmoveto 28 2 div dup neg rlineto endchar"), 1));
		Assert.Equal("M0,0 L2,1 Z", Run(Cff("endchar", "0 0 rmoveto 1 2 exch rlineto endchar"), 1));
		Assert.Equal("M0,0 L7,7 Z", Run(Cff("endchar", "0 0 rmoveto 7 0 index rlineto endchar"), 1));
		Assert.Equal("M0,0 L3,1 Z", Run(Cff("endchar", "0 0 rmoveto 1 2 3 3 1 roll drop rlineto endchar"), 1));
		Assert.Equal("M0,0 L9,9 Z", Run(Cff("endchar", "0 0 rmoveto 9 5 put 5 get 5 get rlineto endchar"), 1));
		Assert.Equal("M0,0 L1,4 Z", Run(Cff("endchar", "0 0 rmoveto 1 2 3 4 ifelse 4 rlineto endchar"), 1));
		Assert.Equal("M0,0 L2,4 Z", Run(Cff("endchar", "0 0 rmoveto 1 2 4 3 ifelse 4 rlineto endchar"), 1));
		Assert.Equal("M0,0 L3,4 Z", Run(Cff("endchar", "0 0 rmoveto -3 abs 16 sqrt rlineto endchar"), 1));
		Assert.Equal("M0,0 L1,0 Z", Run(Cff("endchar", "0 0 rmoveto 5 5 eq 1 0 and rlineto endchar"), 1));
	}

	[Fact]
	public void FixedPointOperands()
	{
		Assert.Equal("M0,0 L1.5,-2.25 Z", Run(Cff("endchar", "0 0 rmoveto 1.5 -2.25 rlineto endchar"), 1));
	}

	[Fact]
	public void SeacComposesStandardEncodingGlyphs()
	{
		// Glyph SIDs: 1 = 'A' (SID 34, code 65), 2 = 'acute' (SID 125, code 194), 3 = Aacute via seac.
		byte[] cff = TestCffBuilder.Build(
			[CharString.Parse("endchar"), CharString.Parse("0 0 rmoveto 10 0 rlineto endchar"), CharString.Parse("0 0 rmoveto 0 10 rlineto endchar"), CharString.Parse("100 5 7 65 194 endchar")],
			charsetSids: [0, 34, 125, 300]);
		CffTable t = CffTable.Parse(cff, false, 1000);
		var sink = new RecordingSink();
		Assert.Equal(100, t.Decompose(3, sink));
		Assert.Equal("M0,0 L10,0 Z M5,7 L5,17 Z", sink.ToString());
		Assert.Equal(1, t.GetGlyphForCode('A'));
		Assert.Equal(2, t.GetGlyphForCode(194));
	}

	[Fact]
	public void NonDefaultUnitsPerEmScalesThroughTheFontMatrix()
	{
		// A 2048-unit font keeps the default 1/1000 FontMatrix: coordinates scale by 2.048.
		Assert.Equal("M0,0 L20.48,0 Z", Run(Cff("endchar", "0 0 rmoveto 10 0 rlineto endchar"), 1, upem: 2048));
	}

	[Fact]
	public void CidKeyedFontsSelectTheFontDictPerGlyph()
	{
		var fd0 = new[] { CharString.Parse("1 0 rlineto return") };
		var fd1 = new[] { CharString.Parse("0 1 rlineto return") };
		var glyphs = new[] { CharString.Parse("endchar"), CharString.Parse("0 0 rmoveto -107 callsubr endchar"), CharString.Parse("0 0 rmoveto -107 callsubr endchar") };

		// FDSelect format 0: glyph 0 -> FD 0, glyph 1 -> FD 0, glyph 2 -> FD 1.
		byte[] format0 = [0, 0, 0, 1];
		byte[] cff = TestCffBuilder.Build(glyphs, fdLocalSubrs: [fd0, fd1], fdSelect: format0);
		CffTable t = CffTable.Parse(cff, false, 1000);
		Assert.True(t.IsCidKeyed);
		Assert.Equal(2, t.FontDictCount);
		Assert.Equal("M0,0 L1,0 Z", Run(cff, 1));
		Assert.Equal("M0,0 L0,1 Z", Run(cff, 2));

		// FDSelect format 3: ranges [0,2) -> FD 1, [2,3) -> FD 0, sentinel 3.
		byte[] format3 = new BeWriter().U8(3).U16(2).U16(0).U8(1).U16(2).U8(0).U16(3).ToArray();
		cff = TestCffBuilder.Build(glyphs, fdLocalSubrs: [fd0, fd1], fdSelect: format3);
		Assert.Equal("M0,0 L0,1 Z", Run(cff, 1));
		Assert.Equal("M0,0 L1,0 Z", Run(cff, 2));
		Assert.Equal(1, CffTable.Parse(cff, false, 1000).GetGlyphSidOrCid(1));
	}

	[Fact]
	public void FontDictMatrixAppliesAloneWithoutATopDictMatrix()
	{
		// GNU Unifont: unitsPerEm 64, no Top DICT FontMatrix, the Font DICT's is [1/64 0 0 1/64 0 0]: glyphs are drawn at
		// unit scale (a 10-unit line is 10 units), not 1000 times smaller (WPF NT, docs/sdm-issues/cid-font-matrix.md).
		byte[] fontMatrix =
		[
			30, 0x0A, 0x01, 0x56, 0x25, 0xFF, 139, 139, 30, 0x0A, 0x01, 0x56, 0x25, 0xFF, 139, 139, 12, 7,
		];
		var glyphs = new[] { CharString.Parse("endchar"), CharString.Parse("0 0 rmoveto 10 0 rlineto endchar") };
		byte[] cff = TestCffBuilder.Build(glyphs, fdLocalSubrs: [Array.Empty<byte[]>()], fdSelect: [0, 0, 0], fdDictSuffix: fontMatrix);
		Assert.Equal("M0,0 L10,0 Z", Run(cff, 1, upem: 64));
	}

	[Fact]
	public void Cff2BlendKeepsDefaultValues()
	{
		// Two regions: blend pops n * (k + 1) + 1 = 2 * 3 + 1 operands and leaves the two defaults.
		byte[] cff2 = TestCffBuilder.BuildCff2([CharString.Parse("0 0 rmoveto"), CharString.Parse("5 6 rmoveto 10 20 1 2 3 4 2 blend rlineto")], regions: 2);
		Assert.Equal("M5,6 L15,26 Z", Run(cff2, 1, cff2: true));
	}

	[Fact]
	public void Cff2VsindexAndSubroutinesWithoutReturn()
	{
		var subrs = new[] { CharString.Parse("10 0 rlineto") };
		byte[] cff2 = TestCffBuilder.BuildCff2([CharString.Parse("0 0 rmoveto"), CharString.Parse("0 vsindex 0 0 rmoveto -107 callsubr 0 7 99 1 blend rlineto")], regions: 1, localSubrs: subrs);
		Assert.Equal("M0,0 L10,0 L10,7 Z", Run(cff2, 1, cff2: true));
		Assert.Throws<InvalidDataException>(() => Run(TestCffBuilder.BuildCff2([CharString.Parse("0 0 rmoveto endchar")]), 0, cff2: true));
		Assert.Throws<InvalidDataException>(() => Run(TestCffBuilder.BuildCff2([CharString.Parse("3 vsindex")]), 0, cff2: true));
	}

	[Fact]
	public void CffFontThroughTheFace()
	{
		TestFontBuilder b = TrueTypeTests.Basic();
		b.CffTable = TestCffBuilder.Build(Enumerable.Range(0, b.Glyphs.Count).Select(i => CharString.Parse(i == 1 ? "0 0 rmoveto 100 0 0 100 rlineto endchar" : "endchar")).ToArray());
		OpenTypeFace face = FontFile.Load(b.Build()).GetFace(0);
		Assert.Equal(OutlineFormat.Cff, face.OutlineFormat);
		Assert.Equal(new RectangleF(0, 0, 100, 100), face.GetGlyphBounds(1));
		Assert.Equal(600, face.GetAdvanceWidth(1));
		Assert.Equal("TestCFF", face.Cff.FontName);
	}

	[SkippableFact]
	public void UnifontIsCidKeyed()
	{
		OpenTypeFace? face = TestFonts.Load("unifont.otf");
		if (face is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		Assert.True(face.Cff.IsCidKeyed);
		GlyphOutline a = face.GetGlyphOutline(face.GetGlyphIndex('A'));
		Assert.False(a.IsEmpty);
		Assert.True(a.Bounds.Width > 0);
	}

	[SkippableFact]
	public void InterCubicOutlinesStayInsideTheFontBox()
	{
		OpenTypeFace? face = TestFonts.Load("Inter-Regular.otf");
		if (face is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		GlyphOutline o = face.GetGlyphOutline(face.GetGlyphIndex('o'));
		Assert.True(o.Verbs.ToArray().Count(v => v == OutlineVerb.CubicTo) >= 4);
		Assert.InRange(o.Bounds.Width / face.UnitsPerEm, 0.4, 0.7);
		Assert.InRange(o.Bounds.Height / face.UnitsPerEm, 0.45, 0.6);
	}
}
