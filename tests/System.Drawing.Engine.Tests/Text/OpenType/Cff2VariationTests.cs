// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using Xunit;

namespace System.Drawing.Engine.Tests.Text.OpenType;

/// <summary>
/// CFF2 variable fonts: the blend deltas of the charstrings weighted by the region scalars of the instance, the advances
/// from HVAR, and the named instances listed as faces (OpenType CFF2 "blend", Font Variations, HVAR).
/// </summary>
public class Cff2VariationTests
{
	private static readonly Lazy<byte[]> Font = new(() => Build("Cff2 Var"));

	[Fact]
	public void TheDefaultInstanceKeepsTheDefaultValues()
	{
		FontFile file = FontFile.Load(Font.Value);
		OpenTypeFace regular = file.GetFace(0);
		Assert.Equal(OutlineFormat.Cff2, regular.OutlineFormat);
		Assert.Null(regular.Variation);
		AssertBounds(100, 0, 400, 700, regular.GetGlyphOutline(1).Bounds);
		Assert.Equal(600, regular.GetAdvanceWidth(1));
	}

	[Theory]
	[InlineData(900F, 1F)]
	[InlineData(650F, 0.5F)]
	[InlineData(400F, 0F)]
	public void AnInstanceBlendsTheOutlinesAndVariesTheAdvances(float wght, float scalar)
	{
		// Glyph 1: 100 0 rmoveto, then (0, 700) + scalar (300, 100), then 300 0 (default) + scalar (0, 0).
		OpenTypeFace face = FontFile.Load(Font.Value).GetFace(0, [wght]);
		AssertBounds(100, 0, 100 + MathF.Max(300F, 300F * scalar + 300F), 700 + (100 * scalar), face.GetGlyphOutline(1).Bounds);

		// HVAR: +60 at the bold peak.
		Assert.Equal((int)MathF.Round(600 + (60 * scalar)), face.GetAdvanceWidth(1));
	}

	[Fact]
	public void BelowTheDefaultTheRegionIsOutside()
	{
		// The only region is 0 to 1: a light instance (normalized -0.5) gets no delta.
		OpenTypeFace light = FontFile.Load(Font.Value).GetFace(0, [250F]);
		AssertBounds(100, 0, 400, 700, light.GetGlyphOutline(1).Bounds);
		Assert.Equal(600, light.GetAdvanceWidth(1));
	}

	[Fact]
	public void NamedInstancesAreFaces()
	{
		IReadOnlyList<FontFaceInfo> faces = FontInfoReader.ReadMemory(Font.Value);
		Assert.Equal(["Cff2 Var/Regular/400", "Cff2 Var/Bold/700"], faces.Select(f => $"{f.FamilyName}/{f.SubfamilyName}/{f.Weight}"));
		Assert.Equal([700F], faces[1].Coordinates!);

		// The bold face renders at its coordinates: normalized 0.6 (700 between 400 and 900).
		OpenTypeFace bold = FontFile.Load(Font.Value).GetFace(0, faces[1].Coordinates);
		Assert.Equal(180F, bold.GetGlyphOutline(1).Bounds.Width - 300F, 0.5F);
	}

	[Fact]
	public void AMalformedVariationStoreKeepsTheDefaultInstance()
	{
		byte[] font = Build("Cff2 Broken", brokenStore: true);
		OpenTypeFace face = FontFile.Load(font).GetFace(0, [900F]);
		AssertBounds(100, 0, 400, 700, face.GetGlyphOutline(1).Bounds);
	}

	private static void AssertBounds(float left, float top, float right, float bottom, RectangleF bounds)
	{
		Assert.Equal(left, bounds.Left, 0.01F);
		Assert.Equal(top, bounds.Top, 0.01F);
		Assert.Equal(right, bounds.Right, 0.01F);
		Assert.Equal(bottom, bounds.Bottom, 0.01F);
	}

	/// <summary>
	/// A CFF2 font with a wght axis (100, default 400, 900), the named instances Regular (400) and Bold (700), one region
	/// (0 to 1, peak 1) and HVAR (+60 for glyph 1 at the peak).
	/// </summary>
	private static byte[] Build(string family, bool brokenStore = false)
	{
		var b = new TestFontBuilder { FamilyName = family, UnitsPerEm = 1000 };
		b.Glyphs.Add(new TtGlyph { Advance = 600 });
		b.CharMap['A'] = 1;
		b.Cff2 = true;
		byte[] cff2 = TestCffBuilder.BuildCff2(
			[CharString.Parse("0 0 rmoveto"), CharString.Parse("100 0 rmoveto 0 700 300 100 2 blend rlineto 300 0 0 0 2 blend rlineto 0 -700 rlineto")],
			regions: 1);
		if (brokenStore)
		{
			// The region list offset of the ItemVariationStore points past the table.
			int at = FindVariationStore(cff2);
			cff2[at + 2] = 0x7F;
		}

		b.CffTable = cff2;
		b.ExtraNames[256] = "Weight";
		b.ExtraNames[257] = "Regular";
		b.ExtraNames[258] = "Bold";
		var fvar = new BeWriter().U16(1).U16(0).U16(16).U16(2).U16(1).U16(20).U16(2).U16(8);
		fvar.Tag("wght").U32(100 << 16).U32(400 << 16).U32(900 << 16).U16(0).U16(256);
		fvar.U16(257).U16(0).U32(400 << 16);
		fvar.U16(258).U16(0).U32(700 << 16);
		b.ExtraTables["fvar"] = fvar.ToArray();

		// HVAR: an ItemVariationStore with one region and one byte delta per glyph, the implicit glyph mapping.
		int glyphs = b.Glyphs.Count;
		var hvar = new BeWriter().U16(1).U16(0).U32(20).U32(0).U32(0).U32(0);
		int ivs = hvar.Length;
		hvar.U16(1).U32(12).U16(1).U32(0);
		hvar.U16(1).U16(1).I16(0).I16(16384).I16(16384);
		hvar.PatchU32(ivs + 8, (uint)(hvar.Length - ivs));
		hvar.U16(glyphs).U16(0).U16(1).U16(0);
		for (int g = 0; g < glyphs; g++)
		{
			hvar.U8(g == 1 ? (byte)60 : (byte)0);
		}

		b.ExtraTables["HVAR"] = hvar.ToArray();
		return b.Build();
	}

	private static int FindVariationStore(byte[] cff2)
	{
		// BuildCff2 writes the store right after the header, the Top DICT and the empty global subroutine INDEX, as a
		// u16 length followed by the ItemVariationStore (format 1).
		int topLength = (cff2[3] << 8) | cff2[4];
		return 5 + topLength + 4 + 2;
	}
}
