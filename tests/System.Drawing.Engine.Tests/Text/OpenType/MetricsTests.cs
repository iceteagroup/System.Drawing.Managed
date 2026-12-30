// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using System.Numerics;
using Xunit;

namespace System.Drawing.Engine.Tests.Text.OpenType;

public class MetricsTests
{
	private static GdiFontMetrics Metrics(TestFontBuilder b) => FontFile.Load(b.Build()).GetFace(0).Metrics;

	[Fact]
	public void CellMetricsUseWindowsAscentAndDescent()
	{
		GdiFontMetrics m = Metrics(TrueTypeTests.Basic());
		Assert.Equal(1000, m.EmHeight);
		Assert.Equal(900, m.CellAscent);
		Assert.Equal(250, m.CellDescent);

		// hhea height 1000 + lineGap 90 is less than the win height 1150: no external leading.
		Assert.Equal(0, m.ExternalLeading);
		Assert.Equal(1150, m.LineSpacing);
	}

	[Fact]
	public void UseTypoMetricsSelectsTheTypoMetrics()
	{
		// GDI+ 10.0.26100 (corpus text/complex-*): with fsSelection bit 7 the typo metrics replace the win metrics.
		TestFontBuilder b = TrueTypeTests.Basic();
		b.FsSelection = 0x40 | 0x80;
		GdiFontMetrics m = Metrics(b);
		Assert.Equal(b.Ascender, m.CellAscent);
		Assert.Equal(-b.Descender, m.CellDescent);
		Assert.Equal(b.LineGap, m.ExternalLeading);
		Assert.Equal(b.Ascender - b.Descender + b.LineGap, m.LineSpacing);

		// Zero typo metrics: the flag is ignored.
		b.Ascender = 0;
		b.Descender = 0;
		Assert.Equal(900, Metrics(b).CellAscent);
	}

	[Fact]
	public void ExternalLeadingFollowsTheGdiFormula()
	{
		TestFontBuilder b = TrueTypeTests.Basic();
		b.WinAscent = 800;
		b.WinDescent = 200;
		GdiFontMetrics m = Metrics(b);
		Assert.Equal(90, m.ExternalLeading);
		Assert.Equal(1090, m.LineSpacing);

		b.WinAscent = 850;
		Assert.Equal(40, Metrics(b).ExternalLeading);
	}

	[Fact]
	public void WithoutOs2TheHorizontalHeaderIsUsed()
	{
		TestFontBuilder b = TrueTypeTests.Basic();
		b.IncludeOs2 = false;
		GdiFontMetrics m = Metrics(b);
		Assert.Equal(800, m.CellAscent);
		Assert.Equal(200, m.CellDescent);
		Assert.Equal(1090, m.LineSpacing);
	}

	[Fact]
	public void UnderlineAndStrikeout()
	{
		GdiFontMetrics m = Metrics(TrueTypeTests.Basic());
		Assert.Equal(-100, m.UnderlinePosition);
		Assert.Equal(50, m.UnderlineThickness);
		Assert.Equal(300, m.StrikeoutPosition);
		Assert.Equal(40, m.StrikeoutThickness);
		Assert.Equal(500, m.XHeight);
		Assert.Equal(700, m.CapHeight);
	}

	[Fact]
	public void FontHeightSemantics()
	{
		GdiFontMetrics m = Metrics(TrueTypeTests.Basic());

		// 12 pt at 96 dpi = 16 px; line spacing 1150/1000 em.
		Assert.Equal(18.4F, m.GetHeight(12, FontSizeUnit.Point, 96), 3);
		Assert.Equal(19, m.GetHeightRounded(12, FontSizeUnit.Point, 96));
		Assert.Equal(18.4F, m.GetHeight(16, FontSizeUnit.Pixel, 300), 3);
		Assert.Equal(13.8F, m.GetLineSpacing(12), 3);
		Assert.Equal(25.4F * 96 / 25.4F, GdiFontMetrics.SizeInPixels(25.4F, FontSizeUnit.Millimeter, 96), 3);
		Assert.Equal(96F, GdiFontMetrics.SizeInPixels(300, FontSizeUnit.Document, 96), 3);
		Assert.Equal(192F, GdiFontMetrics.SizeInPixels(2, FontSizeUnit.Inch, 96), 3);
		Assert.Throws<ArgumentException>(() => GdiFontMetrics.SizeInPixels(1, FontSizeUnit.Display, 96));
	}

	[SkippableFact]
	public void ArialMetricCompatibleFontMatchesTheDocumentedGdiPlusNumbers()
	{
		// Microsoft's "Obtaining Font Metrics" sample: Arial em height 2048, ascent 1854, descent 434, line spacing
		// 2355; at 16 px: ascent 14.484, descent 3.391, line spacing 18.398. Liberation Sans is metric-compatible.
		OpenTypeFace? face = TestFonts.Load("LiberationSans-Regular.ttf");
		if (face is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		GdiFontMetrics m = face.Metrics;
		Assert.Equal(2048, m.EmHeight);
		Assert.Equal(1854, m.CellAscent);
		Assert.Equal(434, m.CellDescent);
		Assert.Equal(2355, m.LineSpacing);
		Assert.Equal(14.484F, m.CellAscent * 16F / m.EmHeight, 3);
		Assert.Equal(3.391F, m.CellDescent * 16F / m.EmHeight, 3);
		Assert.Equal(18.398F, m.GetHeight(16, FontSizeUnit.Pixel, 96), 3);
	}

	[Fact]
	public void SyntheticStyleParameters()
	{
		Matrix3x2 italic = SyntheticStyle.GetItalicTransform(100);
		Vector2 top = Vector2.Transform(new Vector2(0, 90), italic);
		Vector2 baseline = Vector2.Transform(new Vector2(0, 100), italic);
		Assert.Equal(SyntheticStyle.ItalicShear * 10, top.X, 4);
		Assert.Equal(0, baseline.X, 4);
		Assert.Equal(0.5F, SyntheticStyle.GetBoldOffset(24), 4);
		Assert.Equal(1F, SyntheticStyle.GetBoldAdvance(24), 4);
	}

	[Fact]
	public void VerticalMetricsFallBackToTheCell()
	{
		OpenTypeFace face = FontFile.Load(TrueTypeTests.Basic().Build()).GetFace(0);
		Assert.Null(face.Vhea);
		Assert.Equal(1150, face.GetAdvanceHeight(1));
		Assert.Equal(0, face.GetTopSideBearing(1));

		TestFontBuilder b = TrueTypeTests.Basic();
		b.ExtraTables["vhea"] = new BeWriter().U32(0x00011000).I16(500).I16(-500).I16(0).U16(1000).I16(0).I16(0).I16(0).I16(0).I16(1).I16(0)
			.I16(0).I16(0).I16(0).I16(0).I16(0).U16(2).ToArray();
		b.ExtraTables["vmtx"] = new BeWriter().U16(1000).I16(50).U16(900).I16(60).I16(70).ToArray();
		face = FontFile.Load(b.Build()).GetFace(0);
		Assert.Equal(1000, face.GetAdvanceHeight(0));
		Assert.Equal(900, face.GetAdvanceHeight(5));
		Assert.Equal(60, face.GetTopSideBearing(1));
		Assert.Equal(70, face.GetTopSideBearing(2));
	}

	[Fact]
	public void GaspAndFvarAreParsed()
	{
		TestFontBuilder b = TrueTypeTests.Basic();
		b.ExtraTables["gasp"] = new BeWriter().U16(1).U16(2).U16(8).U16(2).U16(0xFFFF).U16(15).ToArray();
		var fvar = new BeWriter().U16(1).U16(0).U16(16).U16(2).U16(1).U16(20).U16(1).U16(8);
		fvar.Tag("wght").U32(100 << 16).U32(400 << 16).U32(900 << 16).U16(0).U16(256);
		fvar.U16(257).U16(0).U32(700 << 16);
		b.ExtraTables["fvar"] = fvar.ToArray();
		OpenTypeFace face = FontFile.Load(b.Build()).GetFace(0);
		Assert.Equal(2, face.Gasp!.GetBehavior(8));
		Assert.Equal(15, face.Gasp.GetBehavior(9));
		Assert.True(face.IsVariable);
		VariationAxis axis = face.Fvar!.Axes.Single();
		Assert.Equal("wght", Tags.ToString(axis.Tag));
		Assert.Equal(400, axis.Default);
		Assert.Equal(700, face.Fvar.Instances.Single().Coordinates[0]);
	}
}
