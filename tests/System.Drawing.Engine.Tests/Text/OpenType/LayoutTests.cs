// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using Xunit;

namespace System.Drawing.Engine.Tests.Text.OpenType;

public class LayoutTests
{
	/// <summary>Script list (DFLT, default LangSys with features 0..n-1) and feature list.</summary>
	private static void ScriptsAndFeatures(LabelWriter l, (string Tag, int[] Lookups)[] features)
	{
		l.Label("scripts").W.U16(1).Tag("DFLT");
		l.Off16("script", "scripts");
		l.Label("script").Off16("langsys", "script").W.U16(0);
		l.Label("langsys").W.U16(0).U16(0xFFFF).U16(features.Length);
		for (int i = 0; i < features.Length; i++)
		{
			l.W.U16(i);
		}

		l.Label("features").W.U16(features.Length);
		for (int i = 0; i < features.Length; i++)
		{
			l.W.Tag(features[i].Tag);
			l.Off16("feature" + i, "features");
		}

		for (int i = 0; i < features.Length; i++)
		{
			l.Label("feature" + i).W.U16(0).U16(features[i].Lookups.Length);
			foreach (int k in features[i].Lookups)
			{
				l.W.U16(k);
			}
		}
	}

	private static void Header(LabelWriter l)
	{
		l.Label("top").W.U16(1).U16(0);
		l.Off16("scripts", "top").Off16("features", "top").Off16("lookups", "top");
	}

	private static void Lookups(LabelWriter l, params int[] types)
	{
		l.Label("lookups").W.U16(types.Length);
		for (int i = 0; i < types.Length; i++)
		{
			l.Off16("lookup" + i, "lookups");
		}

		for (int i = 0; i < types.Length; i++)
		{
			l.Label("lookup" + i).W.U16(types[i]).U16(0).U16(1);
			l.Off16("sub" + i, "lookup" + i);
		}
	}

	internal static byte[] BuildGpos()
	{
		var l = new LabelWriter();
		Header(l);
		ScriptsAndFeatures(l, [("kern", [0, 1])]);
		Lookups(l, 2, 9);

		// Lookup 0: PairPos format 1, pair (1, 2): first glyph xAdvance -80.
		l.Label("sub0").W.U16(1);
		l.Off16("cov0", "sub0").W.U16(4).U16(0).U16(1);
		l.Off16("set0", "sub0");
		l.Label("cov0").W.U16(1).U16(1).U16(1);
		l.Label("set0").W.U16(1).U16(2).I16(-80);

		// Lookup 1: extension to PairPos format 2: class 1 (glyph 3) x class 1 (glyph 4): xAdvance -50, second xPlacement 10.
		l.Label("sub1").W.U16(1).U16(2);
		l.Off32("pp2", "sub1");
		l.Label("pp2").W.U16(2);
		l.Off16("cov1", "pp2").W.U16(4).U16(1);
		l.Off16("cd1", "pp2").Off16("cd2", "pp2").W.U16(2).U16(2);
		l.W.I16(0).I16(0).I16(0).I16(0).I16(0).I16(0).I16(-50).I16(10);
		l.Label("cov1").W.U16(2).U16(1).U16(3).U16(3).U16(0);
		l.Label("cd1").W.U16(1).U16(3).U16(1).U16(1);
		l.Label("cd2").W.U16(2).U16(1).U16(4).U16(4).U16(1);
		return l.ToArray();
	}

	internal static byte[] BuildGsub()
	{
		var l = new LabelWriter();
		Header(l);
		ScriptsAndFeatures(l, [("liga", [2, 3]), ("smcp", [0, 1])]);
		Lookups(l, 1, 1, 4, 7);

		// Lookup 0: single format 1, glyph 1 -> 1 + 10.
		l.Label("sub0").W.U16(1);
		l.Off16("cov0", "sub0").W.I16(10);
		l.Label("cov0").W.U16(1).U16(1).U16(1);

		// Lookup 1: single format 2, glyph 2 -> 20, glyph 5 -> 21.
		l.Label("sub1").W.U16(2);
		l.Off16("cov1", "sub1").W.U16(2).U16(20).U16(21);
		l.Label("cov1").W.U16(1).U16(2).U16(2).U16(5);

		// Lookup 2: ligatures for first glyph 1: (1,2,3) -> 30, (1,2) -> 31.
		l.Label("sub2").W.U16(1);
		l.Off16("cov2", "sub2").W.U16(1);
		l.Off16("ligset", "sub2");
		l.Label("cov2").W.U16(1).U16(1).U16(1);
		l.Label("ligset").W.U16(2);
		l.Off16("lig0", "ligset").Off16("lig1", "ligset");
		l.Label("lig0").W.U16(30).U16(3).U16(2).U16(3);
		l.Label("lig1").W.U16(31).U16(2).U16(2);

		// Lookup 3: extension to a ligature subtable: (4, 4) -> 40.
		l.Label("sub3").W.U16(1).U16(4);
		l.Off32("lig4", "sub3");
		l.Label("lig4").W.U16(1);
		l.Off16("cov4", "lig4").W.U16(1);
		l.Off16("ligset4", "lig4");
		l.Label("cov4").W.U16(1).U16(1).U16(4);
		l.Label("ligset4").W.U16(1);
		l.Off16("lig40", "ligset4");
		l.Label("lig40").W.U16(40).U16(2).U16(4);
		return l.ToArray();
	}

	[Fact]
	public void GposPairFormat1AndClassPairsThroughExtension()
	{
		var gpos = new GposTable(BuildGpos());
		Assert.True(gpos.HasKerning);
		Assert.Equal(-80, gpos.GetPairAdjustment(1, 2).First.XAdvance);
		Assert.Equal(0, gpos.GetPairAdjustment(2, 1).First.XAdvance);
		PairAdjustment classPair = gpos.GetPairAdjustment(3, 4);
		Assert.Equal(-50, classPair.First.XAdvance);
		Assert.Equal(10, classPair.Second.XPlacement);
		Assert.True(gpos.GetPairAdjustment(3, 5).First.IsZero);
		Assert.Equal(9, gpos.GetLookup(1).Type == 2 ? 9 : 0);
	}

	[Fact]
	public void FaceUsesGposKerningBeforeKernTable()
	{
		TestFontBuilder b = TrueTypeTests.Basic();
		b.ExtraTables["GPOS"] = BuildGpos();
		b.ExtraTables["kern"] = BuildWindowsKern((1, 2, -10));
		OpenTypeFace face = FontFile.Load(b.Build()).GetFace(0);
		Assert.Equal(-80, face.GetKerning(1, 2));
		Assert.Equal(-40, face.GetKerning(3, 4));
	}

	[Fact]
	public void GsubSingleAndLigatureLookups()
	{
		var gsub = new GsubTable(BuildGsub());
		Assert.Equal([2, 3], gsub.GetFeatureLookups(Tags.LigaFeature));
		Assert.Equal([0, 1], gsub.GetFeatureLookups(Tags.Make("smcp")));
		Assert.Empty(gsub.GetFeatureLookups(Tags.Make("dlig")));
		Assert.Equal(7, gsub.GetLookup(3).Type == 4 ? 7 : 0);

		Assert.True(gsub.TrySubstituteSingle(0, 1, out int g));
		Assert.Equal(11, g);
		Assert.False(gsub.TrySubstituteSingle(0, 2, out _));
		Assert.True(gsub.TrySubstituteSingle(1, 5, out g));
		Assert.Equal(21, g);

		Assert.True(gsub.TryLigature(2, [1, 2, 3, 9], out int lig, out int consumed));
		Assert.Equal((30, 3), (lig, consumed));
		Assert.True(gsub.TryLigature(2, [1, 2, 5], out lig, out consumed));
		Assert.Equal((31, 2), (lig, consumed));
		Assert.False(gsub.TryLigature(2, [1, 5], out _, out _));
		Assert.True(gsub.TryLigature(3, [4, 4], out lig, out _));
		Assert.Equal(40, lig);
		Assert.Equal(["DFLT"], gsub.GetScriptTags().Select(Tags.ToString));
	}

	internal static byte[] BuildWindowsKern(params (int Left, int Right, int Value)[] pairs)
	{
		var w = new BeWriter().U16(0).U16(1);
		w.U16(0).U16(14 + (6 * pairs.Length)).U16(0x0001);
		w.U16(pairs.Length).U16(0).U16(0).U16(0);
		foreach ((int l, int r, int v) in pairs.OrderBy(p => (p.Left << 16) | p.Right))
		{
			w.U16(l).U16(r).I16(v);
		}

		return w.ToArray();
	}

	[Fact]
	public void WindowsKernTable()
	{
		KernTable kern = KernTable.Parse(BuildWindowsKern((1, 2, -10), (3, 4, 25), (1, 9, 7)));
		Assert.Equal(-10, kern.GetKerning(1, 2));
		Assert.Equal(25, kern.GetKerning(3, 4));
		Assert.Equal(7, kern.GetKerning(1, 9));
		Assert.Equal(0, kern.GetKerning(2, 1));
	}

	[Fact]
	public void WindowsKernTableWithOverflowingLengthAndUnsortedPairs()
	{
		var w = new BeWriter().U16(0).U16(1);
		w.U16(0).U16(6).U16(0x0001); // wrong (overflowed) length
		w.U16(2).U16(0).U16(0).U16(0);
		w.U16(5).U16(6).I16(-3).U16(1).U16(2).I16(-4);
		KernTable kern = KernTable.Parse(w.ToArray());
		Assert.Equal(-3, kern.GetKerning(5, 6));
		Assert.Equal(-4, kern.GetKerning(1, 2));
	}

	[Fact]
	public void AppleKernTableSkipsVerticalSubtables()
	{
		var w = new BeWriter().U32(0x00010000).U32(2);
		w.U32(8 + 8 + 6).U16(0x8000).U16(0).U16(1).U16(0).U16(0).U16(0).U16(1).U16(2).I16(99);
		w.U32(8 + 8 + 6).U16(0x0000).U16(0).U16(1).U16(0).U16(0).U16(0).U16(1).U16(2).I16(-12);
		KernTable kern = KernTable.Parse(w.ToArray());
		Assert.Equal(-12, kern.GetKerning(1, 2));
		Assert.Equal(1, kern.SubtableCount);
	}

	[Fact]
	public void RealFontsKern()
	{
		OpenTypeFace? dejavu = TestFonts.Load("DejaVuSans.ttf");
		if (dejavu is not null)
		{
			Assert.True(dejavu.GetKerning(dejavu.GetGlyphIndex('A'), dejavu.GetGlyphIndex('V')) < 0);
		}

		OpenTypeFace? liberation = TestFonts.Load("LiberationSans-Regular.ttf");
		if (liberation is not null)
		{
			Assert.True(liberation.GetKerning(liberation.GetGlyphIndex('A'), liberation.GetGlyphIndex('V')) < 0);
		}

		OpenTypeFace? inter = TestFonts.Load("Inter-Regular.otf");
		if (inter is not null)
		{
			Assert.True(inter.Gpos!.HasKerning);
			Assert.True(inter.GetKerning(inter.GetGlyphIndex('T'), inter.GetGlyphIndex('o')) < 0);
		}
	}

	[SkippableFact]
	public void RealFontLigature()
	{
		OpenTypeFace? face = TestFonts.Load("DejaVuSerif.ttf");
		if (face is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		int f = face.GetGlyphIndex('f'), i = face.GetGlyphIndex('i');
		bool found = false;
		foreach (int lookup in face.Gsub!.GetFeatureLookups(Tags.LigaFeature))
		{
			found |= face.Gsub.TryLigature(lookup, [f, i], out int lig, out int consumed) && consumed == 2 && lig != f;
		}

		Assert.True(found);
	}
}
