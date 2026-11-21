// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.Shaping;
using System.Drawing.Engine.Tests.Text.OpenType;
using Xunit;
using B = System.Drawing.Engine.Tests.Shaping.LayoutTableBuilder;

namespace System.Drawing.Engine.Tests.Shaping;

/// <summary>
/// Every GSUB and GPOS lookup type and the lookup flags, on hand-built tables (the expected results follow from the
/// subtable definitions of the OpenType specification; each test states the subtable it builds).
/// </summary>
public class LookupEngineTests
{
	// Glyphs 90-99 are marks, 50 and 60 ligatures, the rest bases.
	private static readonly GdefTable Gdef = new(B.Gdef(
		[.. Enumerable.Range(90, 10).Select(g => (g, 3)), (50, 2), (60, 2)],
		[(90, 1), (91, 2)],
		[[90], [91, 92]]));

	internal static GlyphBuffer Apply(LayoutTable table, int lookup, params int[] glyphs) => Apply(table, lookup, false, glyphs);

	internal static GlyphBuffer Apply(LayoutTable table, int lookup, bool rightToLeft, params int[] glyphs)
	{
		var b = new GlyphBuffer();
		b.Clear(glyphs.Length);
		b.RightToLeft = rightToLeft;
		for (int i = 0; i < glyphs.Length; i++)
		{
			b.Add(new GlyphInfo { Glyph = glyphs[i], Cluster = i, Mask = 1, GlyphClass = (byte)Gdef.GetGlyphClass(glyphs[i]) });
		}

		for (int i = 0; i < glyphs.Length; i++)
		{
			b.PositionAt(i).XAdvance = Gdef.GetGlyphClass(glyphs[i]) == 3 ? 0 : 100;
		}

		var e = new LookupEngine();
		e.Begin(b, Gdef, 100_000);
		e.ApplyLookup(table, lookup, 1);
		e.End();
		return b;
	}

	internal static int[] Glyphs(GlyphBuffer b) => Enumerable.Range(0, b.Count).Select(i => b[i].Glyph).ToArray();

	private static void Single1(LabelWriter l, string p, int glyph, int delta)
	{
		l.W.U16(1);
		l.Off16(p + "c", p).W.I16(delta);
		B.Coverage(l, p + "c", glyph);
	}

	private static void Single2(LabelWriter l, string p, int from, int to)
	{
		l.W.U16(2);
		l.Off16(p + "c", p).W.U16(1).U16(to);
		B.Coverage(l, p + "c", from);
	}

	private static GsubTable BuildGsub(Dictionary<string, int> ids)
	{
		var t = new B();

		// Single format 1: glyph 1 -> 1 + 10.
		ids["single1"] = t.Add(1, (l, p) => Single1(l, p, 1, 10));

		// Single format 2: glyph 2 -> 20.
		ids["single2"] = t.Add(1, (l, p) => Single2(l, p, 2, 20));

		// Multiple: glyph 3 -> 30 31 32; glyph 4 -> nothing (deleted).
		ids["multiple"] = t.Add(2, (l, p) =>
		{
			l.W.U16(1);
			l.Off16(p + "c", p).W.U16(2);
			l.Off16(p + "s0", p).Off16(p + "s1", p);
			B.Coverage(l, p + "c", 3, 4);
			l.Label(p + "s0").W.U16(3).U16(30).U16(31).U16(32);
			l.Label(p + "s1").W.U16(0);
		});

		// Alternate: glyph 5 -> {41, 42}: the first alternate.
		ids["alternate"] = t.Add(3, (l, p) =>
		{
			l.W.U16(1);
			l.Off16(p + "c", p).W.U16(1);
			l.Off16(p + "a", p);
			B.Coverage(l, p + "c", 5);
			l.Label(p + "a").W.U16(2).U16(41).U16(42);
		});

		// Ligature with IgnoreMarks: 6 7 8 -> 50, 6 7 -> 60.
		ids["ligature"] = t.Add(
			4,
			(l, p) =>
			{
				l.W.U16(1);
				l.Off16(p + "c", p).W.U16(1);
				l.Off16(p + "set", p);
				B.Coverage(l, p + "c", 6);
				l.Label(p + "set").W.U16(2);
				l.Off16(p + "l0", p + "set").Off16(p + "l1", p + "set");
				l.Label(p + "l0").W.U16(50).U16(3).U16(7).U16(8);
				l.Label(p + "l1").W.U16(60).U16(2).U16(7);
			},
			LayoutLookup.IgnoreMarks);

		// Nested targets.
		ids["n8to80"] = t.Add(1, (l, p) => Single2(l, p, 8, 80));
		ids["n7to70"] = t.Add(1, (l, p) => Single2(l, p, 7, 70));
		ids["n12to120"] = t.Add(1, (l, p) => Single2(l, p, 12, 120));
		ids["n17to170"] = t.Add(1, (l, p) => Single2(l, p, 17, 170));

		// Context format 1: input 7 8 -> at index 1 lookup n8to80.
		ids["context1"] = t.Add(5, (l, p) =>
		{
			l.W.U16(1);
			l.Off16(p + "c", p).W.U16(1);
			l.Off16(p + "rs", p);
			B.Coverage(l, p + "c", 7);
			l.Label(p + "rs").W.U16(1);
			l.Off16(p + "r", p + "rs");
			l.Label(p + "r").W.U16(2).U16(1).U16(8).U16(1).U16(ids["n8to80"]);
		});

		// Context format 2: classes {7}=1, {8}=2; class sequence 1 2 -> at index 0 lookup n7to70.
		ids["context2"] = t.Add(5, (l, p) =>
		{
			l.W.U16(2);
			l.Off16(p + "c", p).Off16(p + "cd", p).W.U16(3).U16(0);
			l.Off16(p + "rs", p).W.U16(0);
			B.Coverage(l, p + "c", 7);
			B.ClassDef(l, p + "cd", (7, 1), (8, 2));
			l.Label(p + "rs").W.U16(1);
			l.Off16(p + "r", p + "rs");
			l.Label(p + "r").W.U16(2).U16(1).U16(2).U16(0).U16(ids["n7to70"]);
		});

		// Context format 3: coverages {7} {8} -> at index 1 lookup n8to80.
		ids["context3"] = t.Add(5, (l, p) =>
		{
			l.W.U16(3).U16(2).U16(1);
			l.Off16(p + "c0", p).Off16(p + "c1", p);
			l.W.U16(1).U16(ids["n8to80"]);
			B.Coverage(l, p + "c0", 7);
			B.Coverage(l, p + "c1", 8);
		});

		// Chained context format 3: backtrack {11}, input {12}, lookahead {13} -> lookup n12to120.
		ids["chain3"] = t.Add(6, (l, p) =>
		{
			l.W.U16(3).U16(1);
			l.Off16(p + "b", p).W.U16(1);
			l.Off16(p + "i", p).W.U16(1);
			l.Off16(p + "a", p).W.U16(1).U16(0).U16(ids["n12to120"]);
			B.Coverage(l, p + "b", 11);
			B.Coverage(l, p + "i", 12);
			B.Coverage(l, p + "a", 13);
		});

		// Chained context format 1: backtrack 16, input 17, lookahead 18 -> lookup n17to170.
		ids["chain1"] = t.Add(6, (l, p) =>
		{
			l.W.U16(1);
			l.Off16(p + "c", p).W.U16(1);
			l.Off16(p + "rs", p);
			B.Coverage(l, p + "c", 17);
			l.Label(p + "rs").W.U16(1);
			l.Off16(p + "r", p + "rs");
			l.Label(p + "r").W.U16(1).U16(16).U16(1).U16(1).U16(18).U16(1).U16(0).U16(ids["n17to170"]);
		});

		// Chained context format 2: backtrack class {16}=1, input class {17}=1, lookahead class {18}=1 -> n17to170.
		ids["chain2"] = t.Add(6, (l, p) =>
		{
			l.W.U16(2);
			l.Off16(p + "c", p).Off16(p + "bc", p).Off16(p + "ic", p).Off16(p + "ac", p).W.U16(2).U16(0);
			l.Off16(p + "rs", p);
			B.Coverage(l, p + "c", 17);
			B.ClassDef(l, p + "bc", (16, 1));
			B.ClassDef(l, p + "ic", (17, 1));
			B.ClassDef(l, p + "ac", (18, 1));
			l.Label(p + "rs").W.U16(1);
			l.Off16(p + "r", p + "rs");
			l.Label(p + "r").W.U16(1).U16(1).U16(1).U16(1).U16(1).U16(1).U16(0).U16(ids["n17to170"]);
		});

		// Reverse chaining single: input {14}, lookahead {15} -> 140.
		ids["reverse"] = t.Add(8, (l, p) =>
		{
			l.W.U16(1);
			l.Off16(p + "c", p).W.U16(0).U16(1);
			l.Off16(p + "a", p).W.U16(1).U16(140);
			B.Coverage(l, p + "c", 14);
			B.Coverage(l, p + "a", 15);
		});

		// Extension (type 7) to single format 2: 19 -> 190.
		ids["extension"] = t.Add(7, (l, p) =>
		{
			l.W.U16(1).U16(1);
			l.Off32(p + "x", p);
			l.Label(p + "x");
			Single2(l, p + "x", 19, 190);
		});

		// A context that applies itself at its own position (unbounded recursion in a naive engine).
		ids["selfRecursive"] = t.Next;
		ids["selfRecursive"] = t.Add(5, (l, p) =>
		{
			l.W.U16(3).U16(1).U16(1);
			l.Off16(p + "c0", p);
			l.W.U16(0).U16(ids["selfRecursive"]);
			B.Coverage(l, p + "c0", 21);
		});

		// Multiple substitution 22 -> 22 22 inside a context that re-applies it (exponential growth in a naive engine).
		ids["grow"] = t.Add(2, (l, p) =>
		{
			l.W.U16(1);
			l.Off16(p + "c", p).W.U16(1);
			l.Off16(p + "s0", p);
			B.Coverage(l, p + "c", 22);
			l.Label(p + "s0").W.U16(2).U16(22).U16(22);
		});

		ids["growContext"] = t.Next;
		ids["growContext"] = t.Add(5, (l, p) =>
		{
			l.W.U16(3).U16(1).U16(3);
			l.Off16(p + "c0", p);
			l.W.U16(0).U16(ids["grow"]).U16(0).U16(ids["growContext"]).U16(0).U16(ids["growContext"]);
			B.Coverage(l, p + "c0", 22);
		});

		// Ligature 6 7 -> 60 with mark filtering set 1 ({91, 92}).
		ids["ligatureMarkSet"] = t.Add(
			4,
			(l, p) =>
			{
				l.W.U16(1);
				l.Off16(p + "c", p).W.U16(1);
				l.Off16(p + "set", p);
				B.Coverage(l, p + "c", 6);
				l.Label(p + "set").W.U16(1);
				l.Off16(p + "l0", p + "set");
				l.Label(p + "l0").W.U16(60).U16(2).U16(7);
			},
			0,
			1);

		// Ligature with mark attachment type 2 (flags 0x0200): marks of other attachment classes are skipped.
		ids["ligatureAttachType"] = t.Add(
			4,
			(l, p) =>
			{
				l.W.U16(1);
				l.Off16(p + "c", p).W.U16(1);
				l.Off16(p + "set", p);
				B.Coverage(l, p + "c", 6);
				l.Label(p + "set").W.U16(1);
				l.Off16(p + "l0", p + "set");
				l.Label(p + "l0").W.U16(60).U16(2).U16(7);
			},
			0x0200);

		return new GsubTable(t.Build());
	}

	private static readonly Lazy<(GsubTable Table, Dictionary<string, int> Ids)> Gsub = new(() =>
	{
		var ids = new Dictionary<string, int>();
		return (BuildGsub(ids), ids);
	});

	private static GlyphBuffer Sub(string lookup, params int[] glyphs) => Apply(Gsub.Value.Table, Gsub.Value.Ids[lookup], glyphs);

	[Theory]
	[InlineData(true, new[] { 50, 70, 70 })]
	[InlineData(false, new[] { 6, 70, 7, 70, 8 })]
	public void ZeroWidthJoinersAreSkippedByTheDefaultShaper(bool autoZwj, int[] expected)
	{
		// Ligature 6 7 8 -> 50, which does not list the joiners: HarfBuzz's automatic ZWJ skips them for the default
		// shaper (an emoji font may leave them out: the family emoji is one glyph in Chromium, Wisej QA #3111), the Indic,
		// Arabic and Universal shapers keep them as breaks. The skipped joiners stay, hidden, after the ligature.
		var b = new GlyphBuffer();
		int[] glyphs = [6, 70, 7, 70, 8];
		b.Clear(glyphs.Length);
		for (int i = 0; i < glyphs.Length; i++)
		{
			bool zwj = glyphs[i] == 70;
			b.Add(new GlyphInfo
			{
				Glyph = glyphs[i], CodePoint = zwj ? 0x200D : 'a', Cluster = i, Mask = 1,
				GlyphClass = (byte)Gdef.GetGlyphClass(glyphs[i]), Flags = zwj ? GlyphFlags.Hidden : GlyphFlags.None,
			});
		}

		var e = new LookupEngine();
		e.Begin(b, Gdef, 100_000);
		e.AutoZwj = autoZwj;
		e.ApplyLookup(Gsub.Value.Table, Gsub.Value.Ids["ligature"], 1);
		e.End();
		Assert.Equal(expected, Glyphs(b));
	}

	[Fact]
	public void ASubstitutedGlyphIsNoLongerHidden()
	{
		// Segoe UI Emoji ligates a zero width joiner and the person after it into a glyph that is drawn: the ligature must
		// not keep the joiner's hidden flag (HarfBuzz: a substituted glyph is not a default ignorable any more).
		var b = new GlyphBuffer();
		b.Clear(2);
		b.Add(new GlyphInfo { Glyph = 6, CodePoint = 0x200D, Cluster = 0, Mask = 1, GlyphClass = (byte)Gdef.GetGlyphClass(6), Flags = GlyphFlags.Hidden });
		b.Add(new GlyphInfo { Glyph = 7, CodePoint = 'a', Cluster = 1, Mask = 1, GlyphClass = (byte)Gdef.GetGlyphClass(7) });
		var e = new LookupEngine();
		e.Begin(b, Gdef, 100_000);
		e.ApplyLookup(Gsub.Value.Table, Gsub.Value.Ids["ligature"], 1);
		e.End();
		Assert.Equal([60], Glyphs(b));
		Assert.Equal(GlyphFlags.None, b[0].Flags & GlyphFlags.Hidden);
	}

	[Fact]
	public void SingleSubstitutionFormats()
	{
		Assert.Equal([11, 2, 11], Glyphs(Sub("single1", 1, 2, 1)));
		Assert.Equal([1, 20, 3], Glyphs(Sub("single2", 1, 2, 3)));
	}

	[Fact]
	public void MultipleSubstitutionInsertsAndDeletes()
	{
		GlyphBuffer b = Sub("multiple", 1, 3, 4, 2);
		Assert.Equal([1, 30, 31, 32, 2], Glyphs(b));

		// The inserted glyphs keep the cluster of the substituted glyph; the deleted glyph leaves its cluster to its neighbours.
		Assert.Equal([0, 1, 1, 1, 3], Enumerable.Range(0, b.Count).Select(i => b[i].Cluster));
	}

	[Fact]
	public void AlternateSubstitutionUsesTheFirstAlternate() => Assert.Equal([41], Glyphs(Sub("alternate", 5)));

	[Fact]
	public void LigatureSkipsMarksAndRecordsTheirComponent()
	{
		Assert.Equal([50], Glyphs(Sub("ligature", 6, 7, 8)));
		Assert.Equal([60, 9], Glyphs(Sub("ligature", 6, 7, 9)));

		// IgnoreMarks: the marks between the components stay after the ligature, on the component they follow.
		GlyphBuffer b = Sub("ligature", 6, 93, 7, 94, 8);
		Assert.Equal([50, 93, 94], Glyphs(b));
		Assert.Equal(1, b[1].LigatureComponent);
		Assert.Equal(2, b[2].LigatureComponent);
		Assert.Equal(b[0].LigatureId, b[1].LigatureId);
		Assert.Equal(3, b[0].LigatureComponent);
		Assert.Equal(GdefTable.ClassLigature, b[0].GlyphClass);

		// All glyphs of the ligature's range get the first cluster.
		Assert.All(Enumerable.Range(0, b.Count), i => Assert.Equal(0, b[i].Cluster));
	}

	[Fact]
	public void ContextFormats()
	{
		Assert.Equal([7, 80], Glyphs(Sub("context1", 7, 8)));
		Assert.Equal([7, 7], Glyphs(Sub("context1", 7, 7)));
		Assert.Equal([70, 8], Glyphs(Sub("context2", 7, 8)));
		Assert.Equal([7, 80, 7, 9], Glyphs(Sub("context3", 7, 8, 7, 9)));

		// Marks are not skipped by these lookups (flags 0): a mark between the inputs breaks the context.
		Assert.Equal([7, 93, 8], Glyphs(Sub("context3", 7, 93, 8)));
	}

	[Fact]
	public void ChainedContextFormats()
	{
		Assert.Equal([11, 120, 13], Glyphs(Sub("chain3", 11, 12, 13)));
		Assert.Equal([10, 12, 13], Glyphs(Sub("chain3", 10, 12, 13)));
		Assert.Equal([11, 12, 14], Glyphs(Sub("chain3", 11, 12, 14)));
		Assert.Equal([16, 170, 18], Glyphs(Sub("chain1", 16, 17, 18)));
		Assert.Equal([17, 18], Glyphs(Sub("chain1", 17, 18)));
		Assert.Equal([16, 170, 18], Glyphs(Sub("chain2", 16, 17, 18)));
		Assert.Equal([16, 17, 17], Glyphs(Sub("chain2", 16, 17, 17)));
	}

	[Fact]
	public void ReverseChainingRunsFromTheEnd()
	{
		// From the end: the second 14 is followed by 15 and becomes 140; the first is then followed by 140.
		Assert.Equal([14, 140, 15], Glyphs(Sub("reverse", 14, 14, 15)));
	}

	[Fact]
	public void ExtensionResolvesToTheExtendedType() => Assert.Equal([190], Glyphs(Sub("extension", 19)));

	[Fact]
	public void RecursionAndGrowthAreBounded()
	{
		Assert.Equal([21], Glyphs(Sub("selfRecursive", 21)));
		GlyphBuffer b = Sub("growContext", 22, 22);

		// The buffer is limited to 4 x 2 + 64 glyphs.
		Assert.InRange(b.Count, 2, (2 * ShapingLimits.GrowthFactor) + ShapingLimits.GrowthMargin);
	}

	[Fact]
	public void MarkFilteringSetAndAttachmentType()
	{
		// Set 1 = {91, 92}: the lookup ignores the marks not in the set (93) and sees those in it (91 blocks).
		Assert.Equal([6, 91, 7], Glyphs(Sub("ligatureMarkSet", 6, 91, 7)));
		Assert.Equal([60, 93], Glyphs(Sub("ligatureMarkSet", 6, 93, 7)));

		// Attachment type 2: marks of another attachment class are skipped (90 is class 1); 91 (class 2) is matched.
		Assert.Equal([60, 90], Glyphs(Sub("ligatureAttachType", 6, 90, 7)));
		Assert.Equal([6, 91, 7], Glyphs(Sub("ligatureAttachType", 6, 91, 7)));
	}
}
