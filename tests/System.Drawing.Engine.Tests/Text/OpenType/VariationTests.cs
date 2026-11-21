// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.OpenType.Hinting;
using Xunit;

namespace System.Drawing.Engine.Tests.Text.OpenType;

/// <summary>
/// TrueType variable fonts on a hand-built font: a wght axis (100, default 400, 900), four named instances and gvar
/// deltas. Glyph 1 is the rectangle (100, 0)-(400, 700) advancing 500; glyph 2 is glyph 1 as a component.
/// </summary>
public class VariationTests
{
	private static readonly Lazy<byte[]> Font = new(() => TestVariableFont.Build("Var Test"));

	private static readonly Lazy<byte[]> HintedFont = new(() => TestVariableFont.Build("Var Hinted", hinted: true));

	[Fact]
	public void NamedInstancesAreFamiliesAsGdiNamesThem()
	{
		IReadOnlyList<FontFaceInfo> faces = FontInfoReader.ReadMemory(Font.Value);
		Assert.Equal(
			["Var Test Light/Regular/300", "Var Test/Regular/400", "Var Test SemiBold/Regular/600", "Var Test/Bold/700", "Var Test Condensed/Italic/400"],
			faces.Select(f => $"{f.FamilyName}/{f.SubfamilyName}/{f.Weight}"));
		Assert.Null(faces[1].Coordinates);
		Assert.Equal([700F], faces[3].Coordinates!);
		Assert.True(faces[3].IsBold);
		Assert.True(faces[4].IsItalic);
	}

	[Fact]
	public void AnInstanceVariesOutlinesAndAdvances()
	{
		FontFile file = FontFile.Load(Font.Value);

		// The default instance is the font as stored.
		OpenTypeFace regular = file.GetFace(0);
		Assert.Equal(500, regular.GetAdvanceWidth(1));
		Assert.Equal(RectangleF.FromLTRB(100, 0, 400, 700), regular.GetGlyphOutline(1).Bounds);

		// wght 700 = +0.6 (9830/16384 in 2.14 fixed point): the deltas of the +1 tuple times that. It lists points 0 and 2
		// only (dx 0 and 100): point 3 (x 400) takes 100 and point 1 (x 100) 0 by interpolation, so the right side moves
		// about 60; the right phantom point (5) moves as much, the advance with it.
		OpenTypeFace bold = file.GetFace(0, [700F]);
		float t = 9830F / 16384F;
		Assert.Equal(560, bold.GetAdvanceWidth(1));
		AssertBounds(100, 0, 400 + (100 * t), 700, bold.GetGlyphOutline(1).Bounds);

		// The composite moves its component by its own delta (50 at +1) on top of the component's variation.
		AssertBounds(100 + (50 * t), 0, 400 + (150 * t), 700, bold.GetGlyphOutline(2).Bounds);

		// wght 300 = -1/3 (2.14 fixed point): the -1 tuple lists every point (right side and right phantom -50).
		OpenTypeFace light = file.GetFace(0, [300F]);
		float scalar = 5461F / 16384F;
		Assert.Equal(400 - (50 * scalar), light.GetGlyphOutline(1).Bounds.Right, 3);
		Assert.Equal((int)MathF.Round(500 - (50 * scalar)), light.GetAdvanceWidth(1));

		// Instances are cached by their coordinates; values beyond the axis are clamped to it.
		Assert.Same(bold, file.GetFace(0, [700F]));
		AssertBounds(100, 0, 500, 700, file.GetFace(0, [2000F]).GetGlyphOutline(1).Bounds);
	}

	/// <summary>
	/// Instances are hinted from their varied points (gvar, phantom points included): glyph 1 rounds the x of points 0 and
	/// 2 to the grid, so at 20 pixels per em its right side is the rounded varied x and its advance the rounded varied
	/// phantom point.
	/// </summary>
	[Theory]
	[InlineData(400F, 2F, 8F, 10)] // The default instance: x 100 and 400, advance 500.
	[InlineData(900F, 2F, 10F, 12)] // +1: x 500, advance 600.
	[InlineData(100F, 2F, 7F, 9)] // -1: x 350 (7.0 px), advance 450.
	[InlineData(700F, 2F, 9F, 11)] // +0.6: x 460 (9.2 px), advance 560 (11.2 px).
	public void InstancesAreHintedFromTheirVariedPoints(float wght, float left, float right, int advance)
	{
		OpenTypeFace face = FontFile.Load(HintedFont.Value).GetFace(0, [wght]);
		Assert.NotNull(face.Hinting);
		GlyphOutline hinted = HintingFace.GetGridFittedOutline(face, 1, 20, HintingMode.Monochrome);
		AssertBounds(left, -14, right, 0, hinted.Bounds);
		Assert.Equal(advance, hinted.HintedAdvance);
	}

	/// <summary>
	/// A composite of an instance: its component offset moves by the gvar delta (50 at wght 900) before hinting; the
	/// component's own program then rounds its varied points.
	/// </summary>
	[Fact]
	public void InstanceCompositesAreHintedWithVariedOffsets()
	{
		OpenTypeFace bold = FontFile.Load(HintedFont.Value).GetFace(0, [900F]);

		// The component's points 0 and 2 round to 2 and 10 px; the offset 50 adds 1 px. The composite's own phantom
		// points do not vary: it keeps the advance 500.
		GlyphOutline hinted = HintingFace.GetGridFittedOutline(bold, 2, 20, HintingMode.Monochrome);
		AssertBounds(3, -14, 11, 0, hinted.Bounds);
		Assert.Equal(10, hinted.HintedAdvance);
	}

	/// <summary>
	/// cvar moves an instance's control values before the control value program: only the listed values (no inferred
	/// deltas), and glyph programs see them (glyph 3 moves point 2 to control value 0).
	/// </summary>
	[Theory]
	[InlineData(400F, 384, 64)] // 300 and 50 at 1.28 (26.6 per unit at 20 ppem).
	[InlineData(900F, 640, 64)] // 500; value 1 is not listed by the +1 tuple.
	[InlineData(100F, 333, 51)] // 260 (332.8) and 40 (51.2).
	[InlineData(700F, 538, 64)] // 300 + 200 * 9830 / 16384 (537.6).
	public void CvarDeltasReachTheControlValues(float wght, int cvt0, int cvt1)
	{
		OpenTypeFace face = FontFile.Load(HintedFont.Value).GetFace(0, [wght]);
		HintedSize size = face.Hinting!.GetSize(20, HintingMode.Monochrome);
		Assert.True(size.Usable);
		Assert.Equal([cvt0, cvt1], size.Cvt);
		GlyphOutline hinted = HintingFace.GetGridFittedOutline(face, 3, 20, HintingMode.Monochrome);
		Assert.Equal(cvt0 / 64F, hinted.Bounds.Right, 3);
	}

	/// <summary><c>GETINFO</c> reports font variations (selector 8, bit 10) for a variable font, its default instance too.</summary>
	[Theory]
	[InlineData(400F)]
	[InlineData(700F)]
	public void GetInfoReportsVariations(float wght)
	{
		OpenTypeFace face = FontFile.Load(HintedFont.Value).GetFace(0, [wght]);
		Assert.Equal(1 << 10, face.Hinting!.GetSize(12, HintingMode.Monochrome).Storage[0]);
		Assert.Equal(1 << 10, face.Hinting!.GetSize(12, HintingMode.Subpixel).Storage[0]);
	}

	private static void AssertBounds(float left, float top, float right, float bottom, RectangleF actual)
	{
		Assert.Equal(left, actual.Left, 3);
		Assert.Equal(top, actual.Top, 3);
		Assert.Equal(right, actual.Right, 3);
		Assert.Equal(bottom, actual.Bottom, 3);
	}

	[Fact]
	public void InstancesAreNamedInTheStatOrderingAndCutAsGdiNamesThem()
	{
		// GDI+ lists "Segoe UI Variable Display Light" (optical size first, the STAT ordering) and cuts names to 31
		// characters ("Segoe UI Variable Display Semib"); Bold stays a style of "Segoe UI Variable Display".
		IReadOnlyList<FontFaceInfo> faces = FontInfoReader.ReadMemory(TestVariableFont.BuildOptical("Segoe UI Variable"));
		Assert.Equal(
			["Segoe UI Variable Display Light/Regular", "Segoe UI Variable Display/Regular", "Segoe UI Variable Display Semib/Regular",
				"Segoe UI Variable Display/Bold", "Segoe UI Variable Text/Regular", "Segoe UI Variable Text Light/Regular"],
			faces.Select(f => $"{f.FamilyName}/{f.SubfamilyName}"));

		// The full name still finds the family.
		Assert.Contains("Segoe UI Variable Display Semibold", faces[2].FamilyNames);

		// An italic file that names its style through a STAT axis it does not vary (Sitka's italic file): the same
		// families, italic.
		IReadOnlyList<FontFaceInfo> italic = FontInfoReader.ReadMemory(TestVariableFont.BuildOptical("Segoe UI Variable", italic: true));
		Assert.Equal(faces.Select(f => f.FamilyName), italic.Select(f => f.FamilyName));
		Assert.All(italic, f => Assert.True(f.IsItalic));
		Assert.Equal(["Italic", "Italic", "Italic", "Bold Italic", "Italic", "Italic"], italic.Select(f => f.SubfamilyName));
		Assert.All(faces, f => Assert.False(f.IsItalic));
	}

	[Fact]
	public void StaticFamilyNamesAreCutAsGdiCutsThem()
	{
		var b = new TestFontBuilder { FamilyName = "Open Sans SemiCondensed SemiCondensed ExtraBold" };
		FontFaceInfo face = FontInfoReader.ReadMemory(b.Build()).Single();
		Assert.Equal("Open Sans SemiCondensed SemiCon", face.FamilyName);
		Assert.Contains("Open Sans SemiCondensed SemiCondensed ExtraBold", face.FamilyNames);
	}
}
