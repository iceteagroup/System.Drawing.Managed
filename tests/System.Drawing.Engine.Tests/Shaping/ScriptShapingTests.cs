// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Tests.Text.OpenType;
using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.Shaping;
using System.Drawing.Engine.Text.Unicode;
using Xunit;

namespace System.Drawing.Engine.Tests.Shaping;

/// <summary>
/// Shaping of representative words with installed fonts (DejaVu Sans, FreeSerif, Loma; a test returns without
/// checking when its font is not installed). Each expectation is derived by hand from the shaping rules of the
/// specification and the font's own tables (glyph names from its <c>post</c> table, lookups from its GSUB/GPOS as
/// dumped through the engine's table API); the derivation is stated next to each case.
/// </summary>
public class ScriptShapingTests
{
	private const string DejaVuSans = "DejaVuSans.ttf";
	private const string FreeSerif = "FreeSerif.ttf";

	internal static (string[] Names, int[] Clusters, ShapedGlyph[] Glyphs)? Shape(string font, string text, bool rtl = false, string? tag = null)
	{
		OpenTypeFace? face = TestFonts.Load(font);
		if (face is null)
		{
			return null;
		}

		UnicodeScript script = UnicodeScript.Common;
		foreach (ScriptRun r in ScriptRuns.Get(text))
		{
			if (r.Script is not (UnicodeScript.Common or UnicodeScript.Inherited))
			{
				script = r.Script;
			}
		}

		if (script == UnicodeScript.Common)
		{
			script = UnicodeProperties.GetScript(char.ConvertToUtf32(text, 0));
		}

		TextShaper shaper = TextShaper.Rent();
		try
		{
			shaper.Shape(face, text.AsMemory(), 0, text.Length, [], script, TextShaper.GetShaperKind(script, true), rtl, false, tag is null ? null : [Tags.Make(tag)]);
			ShapedGlyph[] glyphs = shaper.Glyphs.ToArray();
			return (glyphs.Select(g => face.GetGlyphName(g.Glyph) ?? g.Glyph.ToString()).ToArray(), glyphs.Select(g => g.Cluster).ToArray(), glyphs);
		}
		finally
		{
			TextShaper.Return(shaper);
		}
	}

	private static void AssertNames(string font, string text, string[] expected, bool rtl = false, string? tag = null)
	{
		var result = Shape(font, text, rtl, tag);
		if (result is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		Assert.Equal(expected, result.Value.Names);
	}

	[SkippableFact]
	public void ArabicJoiningFormsAndLamAlef()
	{
		// DejaVu Sans names its Arabic forms after the Presentation Forms-B code points.
		// seen (D) + lam (D) + alef (R) + meem (D): seen initial (FEB3); lam joins seen and alef: medial; lam + alef is
		// the rlig ligature, final form FEFC; alef does not join to the left, so meem is isolated (its nominal 0645).
		AssertNames(DejaVuSans, "\u0633\u0644\u0627\u0645", ["uniFEB3", "uniFEFC", "uni0645"], rtl: true);

		// beh (D) yeh (D) teh (D): initial FE91, medial FEF4, final FE96.
		AssertNames(DejaVuSans, "\u0628\u064A\u062A", ["uniFE91", "uniFEF4", "uniFE96"], rtl: true);

		// Lam + alef alone: the isolated ligature FEFB.
		AssertNames(DejaVuSans, "\u0644\u0627", ["uniFEFB"], rtl: true);

		// ZWNJ (U) between beh and teh: both isolated (nominal glyphs); ZWJ (C): beh initial, teh final.
		var zwnj = Shape(DejaVuSans, "\u0628\u200C\u062A", true);
		if (zwnj is not null)
		{
			Assert.Equal(["uni0628", "uni062A"], zwnj.Value.Names.Where((_, i) => !zwnj.Value.Glyphs[i].Hidden));
		}

		var zwj = Shape(DejaVuSans, "\u0628\u200D\u0628", true);
		if (zwj is not null)
		{
			Assert.Equal(["uniFE91", "uniFE90"], zwj.Value.Names.Where((_, i) => !zwj.Value.Glyphs[i].Hidden));
		}
	}

	[SkippableFact]
	public void ArabicMarksAttachAndKeepTheirClusters()
	{
		// meem damma hah fatha: meem initial FEE3, hah (last letter) final FEA2; the marks are transparent. DejaVu's GPOS mark lookups attach each mark to the
		// preceding letter (the mark's origin moves to the letter's anchor: its pen position is the letter's).
		var r = Shape(DejaVuSans, "\u0645\u064F\u062D\u064E", true);
		if (r is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		Assert.Equal(["uniFEE3", "uni064F", "uniFEA2", "uni064E"], r.Value.Names);
		Assert.Equal([0, 1, 2, 3], r.Value.Clusters);
		ShapedGlyph[] g = r.Value.Glyphs;
		Assert.Equal(g[0].PenX, g[1].PenX);
		Assert.Equal(g[2].PenX, g[3].PenX);
		Assert.Equal(0, g[1].Advance);

		// Right to left: the first letter is at the right end of the run.
		Assert.True(g[0].X > g[2].X);
	}

	[SkippableFact]
	public void HebrewPointsAttachToTheirLetters()
	{
		// FreeSerif: shin qamats shin-dot lamed: the points have no advance and the pen position of shin.
		var r = Shape(FreeSerif, "\u05E9\u05B8\u05C1\u05DC", true);
		if (r is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		Assert.Equal(["shinhebrew", "qamatshebrew", "shindothebrew", "lamedhebrew"], r.Value.Names);
		Assert.Equal(r.Value.Glyphs[0].PenX, r.Value.Glyphs[1].PenX);
		Assert.Equal(r.Value.Glyphs[0].PenX, r.Value.Glyphs[2].PenX);
	}

	[Fact]
	public void HebrewPresentationFormComposition()
	{
		// Canonical compositions of UnicodeData.txt.
		Assert.Equal(0xFB2A, HebrewShaper.Compose(0x05E9, 0x05C1));
		Assert.Equal(0xFB31, HebrewShaper.Compose(0x05D1, 0x05BC));
		Assert.Equal(0, HebrewShaper.Compose(0x05D7, 0x05BC));
		Assert.Equal(0xFB4B, HebrewShaper.Compose(0x05D5, 0x05B9));
	}

	[Theory]
	[InlineData("\u0915\u093F", "isigndeva kadeva", null)] // ka + i matra (Left): the matra moves before the consonant.
	[InlineData("\u0915\u093F", "isigndeva kadeva", "deva")] // the same with the original script tag.
	[InlineData("\u0930\u094D\u0915", "kadeva dev_ra.rphf", null)] // Ra + halant + ka: rphf forms the reph, which moves after the base.
	[InlineData("\u0930\u094D\u0915", "kadeva dev_ra.rphf", "deva")]
	[InlineData("\u0915\u094D\u0937", "dev_k_ssa.akhn", null)] // ka halant ssa: akhn (dev2 lookup 75: kadeva virama ssadeva).
	[InlineData("\u0938\u094D\u0925\u093F", "isigndeva dev_s.half thadeva", null)] // half form of sa; the i matra stays before it.
	[InlineData("\u092A\u094D\u0930", "dev_pa.rkrf", null)] // pa halant ra: rkrf.
	[InlineData("\u0915\u094D\u200D\u0937", "dev_k.half ZWJ ssadeva", null)] // ZWJ: half form instead of the akhn ligature.
	[InlineData("\u0930\u094D\u0915\u0940", "kadeva dev_ra.rphf iisigndeva", null)] // Devanagari reph goes before post-base matras.
	[InlineData("\u094D", "circledotted virama", null)] // a halant without a base: broken cluster, dotted circle.
	public void Devanagari(string text, string expected, string? tag) => AssertNames(FreeSerif, text, expected.Split(' '), tag: tag);

	[Theory]
	[InlineData("\u0995\u09CB", "bn_initekaar ka_bng aakaar_bng")] // o = e + aa (split); e is pre-base, word-initial: init.
	[InlineData("\u09B0\u09CD\u0995\u09C7", "bn_initekaar ka_bng bn_repha")] // reph after the base (Bengali: after sub-joined).
	[InlineData("\u0A15\u0A3F", "imatra_gur ka_gur")] // Gurmukhi i matra before the consonant.
	[InlineData("\u0B95\u0BCA", "e_Taml kaTaml aa_Taml")] // Tamil o = e + aa, e before the consonant.
	[InlineData("\u0D15\u0D4D\u0D30", "mal_kra")] // Malayalam pre-base-reordering ra (pref), then the pres ligature with ka.
	[InlineData("\u0D15\u0D46", "e_mal ka_mal")] // Malayalam e matra before the consonant.
	[InlineData("\u0DC1\u0DCF", "sha_sinh aa_mk_sinh")] // Sinhala aa matra after the consonant.
	[InlineData("\u0D9A\u0DDD", "e_mk_sinh ka_sinh aa_mk_sinh al_sinh")] // Sinhala oo = e + aa + al-lakuna (three parts).
	[InlineData("\u0C95\u0CA8\u0CCD\u0CA8", "ka_kan na_kan kan_na.blw")] // Kannada na halant na: below-base form.
	public void OtherIndicScripts(string text, string expected) => AssertNames(FreeSerif, text, expected.Split(' '));

	[SkippableFact]
	public void IndicSyllablesBecomeClusters()
	{
		// hi + ndii: two syllables, clusters 0 and 2 (the reordered i matra keeps the cluster of its syllable).
		var r = Shape(FreeSerif, "\u0939\u093F\u0928\u094D\u0926\u0940");
		if (r is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		Assert.Equal(["isigndeva", "hadeva", "dev_n.half", "dadeva", "iisigndeva"], r.Value.Names);
		Assert.Equal([0, 0, 2, 2, 2], r.Value.Clusters);
	}

	[SkippableFact]
	public void UniversalShapingEngine()
	{
		// Buginese ka + i (VBlw): one cluster, the vowel with no advance.
		var r = Shape(FreeSerif, "\u1A00\u1A17");
		if (r is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		Assert.Equal(["buginese_ka", "buginese_vowel_i"], r.Value.Names);
		Assert.Equal([0, 0], r.Value.Clusters);
		Assert.Equal(0, r.Value.Glyphs[1].Advance);
	}

	[SkippableFact]
	public void ThaiDefaultShaping()
	{
		// Loma's ccmp decomposes sara am (0E33) into nikhahit + sara aa and moves the nikhahit before the tone mark.
		AssertNames("Loma.otf", "\u0E19\u0E49\u0E33", ["uni0E19", "uni0E4D", "uni0E49", "uni0E32"]);
	}

	[Fact]
	public void ScriptsMapToShapers()
	{
		Assert.Equal(ShaperKind.Arabic, ScriptShaping.GetShaper(UnicodeScript.Arabic));
		Assert.Equal(ShaperKind.Arabic, ScriptShaping.GetShaper(UnicodeScript.Syriac));
		Assert.Equal(ShaperKind.Arabic, ScriptShaping.GetShaper(UnicodeScript.Nko));
		Assert.Equal(ShaperKind.Hebrew, ScriptShaping.GetShaper(UnicodeScript.Hebrew));
		Assert.Equal(ShaperKind.Indic, ScriptShaping.GetShaper(UnicodeScript.Devanagari));
		Assert.Equal(ShaperKind.Indic, ScriptShaping.GetShaper(UnicodeScript.Sinhala));
		Assert.Equal(ShaperKind.Universal, ScriptShaping.GetShaper(UnicodeScript.Khmer));
		Assert.Equal(ShaperKind.Universal, ScriptShaping.GetShaper(UnicodeScript.Balinese));
		Assert.Equal(ShaperKind.Default, ScriptShaping.GetShaper(UnicodeScript.Thai));
		Assert.Equal(ShaperKind.None, ScriptShaping.GetShaper(UnicodeScript.Latin));
		Assert.Equal(ShaperKind.None, ScriptShaping.GetShaper(UnicodeScript.Han));
		Assert.Equal(["dev2", "deva"], ScriptShaping.GetScriptTags(UnicodeScript.Devanagari).Select(Tags.ToString));
		Assert.Equal(["lao "], ScriptShaping.GetScriptTags(UnicodeScript.Lao).Select(Tags.ToString));
	}

	[Fact]
	public void ShapingPropertiesFromTheUcd()
	{
		Assert.Equal(JoiningType.DualJoining, ShapingProperties.GetJoiningType(0x0628));
		Assert.Equal(JoiningType.RightJoining, ShapingProperties.GetJoiningType(0x0627));
		Assert.Equal(JoiningType.JoinCausing, ShapingProperties.GetJoiningType(0x0640));
		Assert.Equal(JoiningType.NonJoining, ShapingProperties.GetJoiningType(0x200C));
		Assert.Equal(JoiningType.Transparent, ShapingProperties.GetJoiningType(0x064E));
		Assert.Equal(JoiningType.NonJoining, ShapingProperties.GetJoiningType('a'));
		Assert.Equal(IndicSyllabicCategory.Consonant, ShapingProperties.GetSyllabicCategory(0x0915));
		Assert.Equal(IndicSyllabicCategory.Virama, ShapingProperties.GetSyllabicCategory(0x094D));
		Assert.Equal(IndicPositionalCategory.Left, ShapingProperties.GetPositionalCategory(0x093F));
		Assert.Equal(IndicPositionalCategory.Right, ShapingProperties.GetPositionalCategory(0x0940));
	}

	[SkippableFact]
	public void MonospacedMarksWithAFullAdvanceDoNotCancelTheirBase()
	{
		// DejaVu Sans Mono gives acutecomb (U+0301) the full advance of the font (1233, like "e") and cancels it in its
		// "mark" feature with a GPOS single adjustment of -1233. The mark advance is zeroed again after GPOS (HarfBuzz:
		// zero width marks by GDEF, late), so "e" + U+0301 advances 1233 like "e" (it advanced 0 when the adjustment was
		// applied to an advance zeroed before GPOS).
		var result = Shape("DejaVuSansMono.ttf", "e\u0301e");
		if (result is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		Assert.Equal(["e", "acutecomb", "e"], result.Value.Names);
		Assert.Equal([1233, 0, 1233], result.Value.Glyphs.Select(g => g.Advance).ToArray());
		Assert.Equal(1233, result.Value.Glyphs[2].PenX);
	}

	[SkippableFact]
	public void MalayalamBelowBaseFormsAreProbedWithoutContext()
	{
		// Wisej QA #3106, point 7 (Malayalam 13 % too wide). FreeSans forms the below-base ka (mal_ka.blwf) in a chaining
		// rule that needs a consonant before virama + ka, and a rule that matches without it does not substitute. HarfBuzz
		// probes the forms of Malayalam (and of the version 1 Indic tags) by the input of the rules only: ka has a below
		// form, so sa is the base and "sa virama ka" is sa with ka below it. Probed with context, ka was the base, drawn in
		// full after a visible virama.
		var result = Shape("FreeSans.ttf", "\u0D38\u0D4D\u0D15");
		if (result is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		Assert.Equal(["sa_mal", "mal_ka.blwf"], result.Value.Names);
	}

	[SkippableFact]
	public void IndicMarksKeepTheAdvanceTheFontGivesThem()
	{
		// HarfBuzz's Indic shaper does not zero the advances of marks: FreeSerif's Kannada vowel sign e advances 40 units.
		// It advanced 0, and the Kannada catalog text of Wisej QA #3106 measured 2.16 px narrower than in Chromium.
		var result = Shape(FreeSerif, "\u0CB2\u0CC6");
		if (result is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		Assert.Equal(["kan_la.ardha", "esign_kan"], result.Value.Names);
		Assert.Equal(40, result.Value.Glyphs[1].Advance);
	}
}
