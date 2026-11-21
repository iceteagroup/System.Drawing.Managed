// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.Shaping;
using System.Drawing.Engine.Tests.Text.OpenType;
using Xunit;
using B = System.Drawing.Engine.Tests.Shaping.LayoutTableBuilder;

namespace System.Drawing.Engine.Tests.Shaping;

/// <summary>The GPOS lookup types on a hand-built table (glyphs 90-99 are marks, 50 a ligature; bases advance 100).</summary>
public class PositioningTests
{
	private static readonly Lazy<(GposTable Table, Dictionary<string, int> Ids)> Gpos = new(() =>
	{
		var ids = new Dictionary<string, int>();
		return (Build(ids), ids);
	});

	private static GposTable Build(Dictionary<string, int> ids)
	{
		var t = new B();

		// Single format 1: glyph 1, value format xPlacement|xAdvance = (5, 7).
		ids["single1"] = t.Add(1, (l, p) =>
		{
			l.W.U16(1);
			l.Off16(p + "c", p).W.U16(0x5).I16(5).I16(7);
			B.Coverage(l, p + "c", 1);
		});

		// Single format 2: glyphs 2, 3 with xAdvance 10 and 20.
		ids["single2"] = t.Add(1, (l, p) =>
		{
			l.W.U16(2);
			l.Off16(p + "c", p).W.U16(0x4).U16(2).I16(10).I16(20);
			B.Coverage(l, p + "c", 2, 3);
		});

		// Pair format 1: (1, 2): first xAdvance -50, second xPlacement 3.
		void Pair1(LabelWriter l, string p)
		{
			l.W.U16(1);
			l.Off16(p + "c", p).W.U16(0x4).U16(0x1).U16(1);
			l.Off16(p + "set", p);
			B.Coverage(l, p + "c", 1);
			l.Label(p + "set").W.U16(1).U16(2).I16(-50).I16(3);
		}

		ids["pair1"] = t.Add(2, Pair1);
		ids["pair1IgnoreMarks"] = t.Add(2, Pair1, LayoutLookup.IgnoreMarks);

		// Pair format 2: class 1 = {1}, class 1 = {2}: first xAdvance -30 (value format 2 empty).
		ids["pair2"] = t.Add(2, (l, p) =>
		{
			l.W.U16(2);
			l.Off16(p + "c", p).W.U16(0x4).U16(0);
			l.Off16(p + "c1", p).Off16(p + "c2", p).W.U16(2).U16(2);
			l.W.I16(0).I16(0).I16(0).I16(-30);
			B.Coverage(l, p + "c", 1);
			B.ClassDef(l, p + "c1", (1, 1));
			B.ClassDef(l, p + "c2", (2, 1));
		});

		// Cursive: glyph 4 exit (500, 100); glyph 5 entry (50, 20).
		void Cursive(LabelWriter l, string p)
		{
			l.W.U16(1);
			l.Off16(p + "c", p).W.U16(2);
			l.W.U16(0);
			l.Off16(p + "x4", p);
			l.Off16(p + "e5", p).W.U16(0);
			B.Coverage(l, p + "c", 4, 5);
			B.Anchor(l, p + "x4", 500, 100);
			B.Anchor(l, p + "e5", 50, 20);
		}

		ids["cursive"] = t.Add(3, Cursive);
		ids["cursiveRtlFlag"] = t.Add(3, Cursive, LayoutLookup.RightToLeft);

		// Mark-to-base: mark 93 (class 0, anchor (10, 20)) on base 1 (anchor (300, 500)).
		ids["markBase"] = t.Add(4, (l, p) =>
		{
			l.W.U16(1);
			l.Off16(p + "mc", p).Off16(p + "bc", p).W.U16(1);
			l.Off16(p + "ma", p).Off16(p + "ba", p);
			B.Coverage(l, p + "mc", 93);
			B.Coverage(l, p + "bc", 1);
			l.Label(p + "ma").W.U16(1).U16(0);
			l.Off16(p + "man", p + "ma");
			B.Anchor(l, p + "man", 10, 20);
			l.Label(p + "ba").W.U16(1);
			l.Off16(p + "ban", p + "ba");
			B.Anchor(l, p + "ban", 300, 500);
		});

		// Mark-to-ligature: mark 93 (anchor (0, 0)) on ligature 50: component 1 anchor (100, 400), component 2 (700, 400).
		ids["markLigature"] = t.Add(5, (l, p) =>
		{
			l.W.U16(1);
			l.Off16(p + "mc", p).Off16(p + "lc", p).W.U16(1);
			l.Off16(p + "ma", p).Off16(p + "la", p);
			B.Coverage(l, p + "mc", 93);
			B.Coverage(l, p + "lc", 50);
			l.Label(p + "ma").W.U16(1).U16(0);
			l.Off16(p + "man", p + "ma");
			B.Anchor(l, p + "man", 0, 0);
			l.Label(p + "la").W.U16(1);
			l.Off16(p + "att", p + "la");
			l.Label(p + "att").W.U16(2);
			l.Off16(p + "a0", p + "att").Off16(p + "a1", p + "att");
			B.Anchor(l, p + "a0", 100, 400);
			B.Anchor(l, p + "a1", 700, 400);
		});

		// Mark-to-mark: mark 93 (anchor (0, 0)) on mark 94 (anchor (0, 600)).
		ids["markMark"] = t.Add(6, (l, p) =>
		{
			l.W.U16(1);
			l.Off16(p + "m1", p).Off16(p + "m2", p).W.U16(1);
			l.Off16(p + "m1a", p).Off16(p + "m2a", p);
			B.Coverage(l, p + "m1", 93);
			B.Coverage(l, p + "m2", 94);
			l.Label(p + "m1a").W.U16(1).U16(0);
			l.Off16(p + "m1an", p + "m1a");
			B.Anchor(l, p + "m1an", 0, 0);
			l.Label(p + "m2a").W.U16(1);
			l.Off16(p + "m2an", p + "m2a");
			B.Anchor(l, p + "m2an", 0, 600);
		});

		// Chained context positioning (format 3): input {1}, lookahead {2} -> single1 on the input.
		ids["chainPos"] = t.Add(8, (l, p) =>
		{
			l.W.U16(3).U16(0).U16(1);
			l.Off16(p + "i", p).W.U16(1);
			l.Off16(p + "a", p).W.U16(1).U16(0).U16(ids["single1"]);
			B.Coverage(l, p + "i", 1);
			B.Coverage(l, p + "a", 2);
		});

		// Context positioning (format 3): input {3} {1} -> single1 at index 1.
		ids["contextPos"] = t.Add(7, (l, p) =>
		{
			l.W.U16(3).U16(2).U16(1);
			l.Off16(p + "c0", p).Off16(p + "c1", p);
			l.W.U16(1).U16(ids["single1"]);
			B.Coverage(l, p + "c0", 3);
			B.Coverage(l, p + "c1", 1);
		});

		// Extension (type 9) to single format 2.
		ids["extension"] = t.Add(9, (l, p) =>
		{
			l.W.U16(1).U16(1);
			l.Off32(p + "x", p);
			string x = p + "x";
			l.Label(x).W.U16(2);
			l.Off16(x + "c", x).W.U16(0x4).U16(2).I16(10).I16(20);
			B.Coverage(l, x + "c", 2, 3);
		});

		return new GposTable(t.Build());
	}

	private static GlyphBuffer Pos(string lookup, params int[] glyphs) => LookupEngineTests.Apply(Gpos.Value.Table, Gpos.Value.Ids[lookup], glyphs);

	private static GlyphBuffer PosRtl(string lookup, params int[] glyphs) => LookupEngineTests.Apply(Gpos.Value.Table, Gpos.Value.Ids[lookup], true, glyphs);

	[Fact]
	public void SingleAdjustmentFormats()
	{
		GlyphBuffer b = Pos("single1", 1, 2);
		Assert.Equal((5, 107), (b.PositionAt(0).XOffset, b.PositionAt(0).XAdvance));
		Assert.Equal(100, b.PositionAt(1).XAdvance);
		b = Pos("single2", 3, 2);
		Assert.Equal((120, 110), (b.PositionAt(0).XAdvance, b.PositionAt(1).XAdvance));
		b = Pos("extension", 3, 2);
		Assert.Equal((120, 110), (b.PositionAt(0).XAdvance, b.PositionAt(1).XAdvance));
	}

	[Fact]
	public void PairAdjustmentFormatsAndFlags()
	{
		GlyphBuffer b = Pos("pair1", 1, 2);
		Assert.Equal((50, 3), (b.PositionAt(0).XAdvance, b.PositionAt(1).XOffset));
		b = Pos("pair2", 1, 2);
		Assert.Equal(70, b.PositionAt(0).XAdvance);

		// A mark between the pair blocks the plain lookup and is skipped with IgnoreMarks.
		Assert.Equal(100, Pos("pair1", 1, 93, 2).PositionAt(0).XAdvance);
		Assert.Equal(50, Pos("pair1IgnoreMarks", 1, 93, 2).PositionAt(0).XAdvance);
	}

	[Fact]
	public void CursiveAttachmentInBothDirections()
	{
		// Left to right: the advance of 4 ends at its exit anchor; 5 starts at its entry anchor (x offset -50) and is
		// raised so that its entry meets the exit: 100 - 20 = 80.
		GlyphBuffer b = Pos("cursive", 4, 5);
		Assert.Equal(500, b.PositionAt(0).XAdvance);
		Assert.Equal((50, -50), (b.PositionAt(1).XAdvance, b.PositionAt(1).XOffset));
		Assert.Equal((0, 80), (b.PositionAt(1).CursiveParent, b.PositionAt(1).CursiveDy));

		// Right to left: 4 (to the right) ends at its exit anchor on its left side; 5 advances to its entry anchor.
		b = PosRtl("cursive", 4, 5);
		Assert.Equal((-400, -500), (b.PositionAt(0).XAdvance, b.PositionAt(0).XOffset));
		Assert.Equal(50, b.PositionAt(1).XAdvance);

		// The RightToLeft lookup flag keeps the last glyph on the baseline: the first one moves.
		b = Pos("cursiveRtlFlag", 4, 5);
		Assert.Equal((1, -80), (b.PositionAt(0).CursiveParent, b.PositionAt(0).CursiveDy));
		Assert.Equal(-1, b.PositionAt(1).CursiveParent);
	}

	[Fact]
	public void MarkAttachment()
	{
		GlyphBuffer b = Pos("markBase", 1, 93);
		Assert.Equal((0, 290, 480), (b.PositionAt(1).AttachTo, b.PositionAt(1).XOffset, b.PositionAt(1).YOffset));

		// Another mark in between: the base is still the closest preceding non-mark.
		b = Pos("markBase", 1, 94, 93);
		Assert.Equal(0, b.PositionAt(2).AttachTo);

		b = Pos("markMark", 1, 94, 93);
		Assert.Equal((1, 0, 600), (b.PositionAt(2).AttachTo, b.PositionAt(2).XOffset, b.PositionAt(2).YOffset));
	}

	[Fact]
	public void MarkToLigatureUsesTheComponentOfTheMark()
	{
		var b = new GlyphBuffer();
		b.Clear(2);
		b.Add(new GlyphInfo { Glyph = 50, Mask = 1, GlyphClass = 2, LigatureId = 7, LigatureComponent = 2 });
		b.Add(new GlyphInfo { Glyph = 93, Mask = 1, GlyphClass = 3, LigatureId = 7, LigatureComponent = 1, Cluster = 1 });
		var e = new LookupEngine();
		e.Begin(b, null, 10_000);
		e.ApplyLookup(Gpos.Value.Table, Gpos.Value.Ids["markLigature"], 1);
		Assert.Equal(100, b.PositionAt(1).XOffset);

		// A mark after the ligature (not inside it) goes on the last component.
		b[1].LigatureId = 0;
		b.PositionAt(1) = new GlyphPosition { AttachTo = -1, CursiveParent = -1 };
		e.ApplyLookup(Gpos.Value.Table, Gpos.Value.Ids["markLigature"], 1);
		Assert.Equal(700, b.PositionAt(1).XOffset);
	}

	[Fact]
	public void ContextualPositioning()
	{
		Assert.Equal(107, Pos("chainPos", 1, 2).PositionAt(0).XAdvance);
		Assert.Equal(100, Pos("chainPos", 1, 3).PositionAt(0).XAdvance);
		Assert.Equal(107, Pos("contextPos", 3, 1).PositionAt(1).XAdvance);
	}
}
