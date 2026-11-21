// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging.Metafiles.Emf;
using System.Drawing.Imaging.Metafiles.Wmf;
using Xunit;
using static System.Drawing.EmfPlayer.Tests.TestUtil;

namespace System.Drawing.EmfPlayer.Tests;

/// <summary>EMF records ([MS-EMF]) played onto bitmaps, checked by pixels, per record group.</summary>
public class EmfTests
{
	private static readonly int Red = Rgb(255, 0, 0), Green = Rgb(0, 255, 0), Blue = Rgb(0, 0, 255), Black = 0;

	private static EmfWriter Solid(int fill, int penStyle = 5)
	{
		EmfWriter w = new();
		w.Select(w.CreatePen(penStyle, 0, 0));
		w.Select(w.CreateBrush(0, fill));
		return w;
	}

	[Fact]
	public void Rectangle_FillsWithTheBrush()
	{
		EmfWriter w = Solid(Red);
		w.Rectangle(10, 10, 50, 50);
		using Bitmap b = Render(w, 100, out EmfPlaybackReport report);
		Assert.Null(report.StopReason);
		AssertColor(b, 30, 30, 255, 0, 0);
		AssertColor(b, 70, 70, 255, 255, 255);
		Assert.Equal(1, report.Count(EmfRecordType.Rectangle, WmfRecordStatus.Played));
	}

	[Fact]
	public void Ellipse_AndRoundRect()
	{
		EmfWriter w = Solid(Blue);
		w.Ellipse(0, 0, 50, 50);
		w.RoundRect(50, 50, 100, 100, 20, 20);
		using Bitmap b = Render(w, 100, out _);
		AssertColor(b, 25, 25, 0, 0, 255);
		AssertColor(b, 2, 2, 255, 255, 255);
		AssertColor(b, 75, 75, 0, 0, 255);
		AssertColor(b, 51, 51, 255, 255, 255);
	}

	[Fact]
	public void Polygon16_And32_AndPolyPolygonWithHole()
	{
		EmfWriter w = Solid(Green);
		w.Poly16(86, (0, 0), (40, 0), (40, 40), (0, 40));
		w.Poly(3, (60, 0), (100, 0), (100, 40), (60, 40));
		w.SetPolyFillMode(1);
		w.PolyPolygon16(new[] { (0, 50), (100, 50), (100, 100), (0, 100) }, new[] { (40, 60), (60, 60), (60, 90), (40, 90) });
		using Bitmap b = Render(w, 100, out _);
		AssertColor(b, 20, 20, 0, 255, 0);
		AssertColor(b, 80, 20, 0, 255, 0);
		AssertColor(b, 20, 75, 0, 255, 0);
		AssertColor(b, 50, 75, 255, 255, 255);
	}

	[Fact]
	public void Lines_PolylineTo_AndBeziers_UseThePen()
	{
		EmfWriter w = new();
		w.Select(w.CreatePen(0, 3, Red));
		w.Line(10, 10, 90, 10);
		w.MoveTo(10, 30);
		w.Poly16(89, (50, 30), (90, 30));
		w.Poly(2, (10, 60), (40, 40), (60, 80), (90, 60));
		using Bitmap b = Render(w, 100, out _);
		AssertColor(b, 50, 10, 255, 0, 0);
		AssertColor(b, 70, 30, 255, 0, 0);
		Assert.True(Count(b, new Rectangle(10, 40, 80, 40), c => c.R > 200 && c.G < 80) > 50);
	}

	[Fact]
	public void Pie_Chord_Arc_FollowTheArcDirection()
	{
		// Counterclockwise from (100, 50) to (50, 0): the upper right quarter.
		EmfWriter w = Solid(Red);
		w.Arc(47, 0, 0, 100, 100, 100, 50, 50, 0);
		using Bitmap b = Render(w, 100, out _);
		AssertColor(b, 70, 30, 255, 0, 0);
		AssertColor(b, 30, 70, 255, 255, 255);

		EmfWriter cw = Solid(Red);
		cw.SetArcDirection(2);
		cw.Arc(47, 0, 0, 100, 100, 100, 50, 50, 0);
		using Bitmap b2 = Render(cw, 100, out _);
		AssertColor(b2, 70, 30, 255, 255, 255);
		AssertColor(b2, 30, 70, 255, 0, 0);
	}

	[Fact]
	public void WorldTransform_SetAndModify()
	{
		EmfWriter w = Solid(Red);
		w.SetWorldTransform(1, 0, 0, 1, 50, 0);
		w.Rectangle(0, 0, 20, 20);
		w.ModifyWorldTransform(2, 0, 0, 2, 0, 0, 2);
		w.Rectangle(0, 20, 10, 30);
		w.ModifyWorldTransform(0, 0, 0, 0, 0, 0, 1);
		w.Rectangle(0, 80, 10, 90);
		using Bitmap b = Render(w, 100, out _);
		AssertColor(b, 60, 10, 255, 0, 0);
		AssertColor(b, 10, 10, 255, 255, 255);
		AssertColor(b, 60, 50, 255, 0, 0); // (0..10, 20..30) * 2 + 50: (50..70, 40..60)
		AssertColor(b, 5, 85, 255, 0, 0);
	}

	[Fact]
	public void MapMode_AnisotropicWindowViewport()
	{
		EmfWriter w = Solid(Blue);
		w.SetMapMode(8);
		w.SetWindowOrg(0, 0);
		w.SetWindowExt(1000, 1000);
		w.SetViewportExt(100, 100);
		w.Rectangle(500, 500, 1000, 1000);
		using Bitmap b = Render(w, 100, out _);
		AssertColor(b, 75, 75, 0, 0, 255);
		AssertColor(b, 25, 25, 255, 255, 255);
	}

	[Fact]
	public void MapMode_LoMetricIsYUp()
	{
		// 100 dpi: 0.1 mm units, 254 per inch: 254 units = 100 pixels, y up from the viewport origin.
		EmfWriter w = Solid(Red);
		w.SetMapMode(2);
		w.SetViewportOrg(0, 100);
		w.Rectangle(0, 0, 127, 127);
		using Bitmap b = Render(w, 100, out _);
		AssertColor(b, 25, 75, 255, 0, 0);
		AssertColor(b, 25, 25, 255, 255, 255);
	}

	[Fact]
	public void MapMode_TextIgnoresExtents()
	{
		EmfWriter w = Solid(Red);
		w.SetWindowExt(1000, 1000);
		w.SetViewportExt(10, 10);
		w.Rectangle(0, 0, 50, 50);
		using Bitmap b = Render(w, 100, out _);
		AssertColor(b, 40, 40, 255, 0, 0);
	}

	[Fact]
	public void Paths_FillStrokeAndClip()
	{
		EmfWriter w = new();
		w.Select(w.CreateBrush(0, Red));
		w.Select(w.CreatePen(0, 1, Black));
		w.BeginPath();
		w.MoveTo(0, 0);
		w.LineTo(50, 0);
		w.LineTo(50, 50);
		w.CloseFigure();
		w.EndPath();
		w.FillPath();

		// A clip path: only the left half of the next rectangle is drawn.
		w.BeginPath();
		w.Rectangle(0, 50, 30, 100);
		w.EndPath();
		w.SelectClipPath(5);
		w.Select(w.CreateBrush(0, Blue));
		w.Select(w.CreatePen(5, 0, 0));
		w.Rectangle(0, 50, 100, 100);
		using Bitmap b = Render(w, 100, out EmfPlaybackReport report);
		Assert.Null(report.StopReason);
		AssertColor(b, 40, 10, 255, 0, 0);
		AssertColor(b, 10, 40, 255, 255, 255);
		AssertColor(b, 15, 75, 0, 0, 255);
		AssertColor(b, 60, 75, 255, 255, 255);
	}

	[Fact]
	public void Paths_AbortAndWidenPath()
	{
		EmfWriter w = new();
		w.Select(w.CreateBrush(0, Red));
		w.BeginPath();
		w.Rectangle(0, 0, 100, 100);
		w.Rec(68); // AbortPath
		w.FillPath();
		w.Select(w.ExtCreatePen(0x10000, 10, Green));
		w.BeginPath();
		w.Line(10, 50, 90, 50);
		w.EndPath();
		w.WidenPath();
		w.Select(w.CreateBrush(0, Blue));
		w.FillPath();
		using Bitmap b = Render(w, 100, out _);
		AssertColor(b, 50, 20, 255, 255, 255);
		AssertColor(b, 50, 52, 0, 0, 255);
		AssertColor(b, 50, 60, 255, 255, 255);
	}

	[Fact]
	public void Text_InPath_FillsGlyphOutlines()
	{
		EmfWriter w = new();
		w.Select(w.CreateFont(-60, "Arial", 700));
		w.Select(w.CreateBrush(0, Red));
		w.SetBkMode(1);
		w.BeginPath();
		w.ExtTextOutW(5, 10, "H");
		w.EndPath();
		w.FillPath();
		using Bitmap b = Render(w, 100, out _);
		Assert.True(Count(b, new Rectangle(0, 0, 100, 100), c => c.R > 200 && c.G < 80) > 100);
	}

	[Fact]
	public void ExtCreatePen_GeometricWidthCapsAndUserStyle()
	{
		EmfWriter w = new();
		w.Select(w.ExtCreatePen(0x10000 | 0x200, 10, Red)); // flat caps
		w.Line(20, 20, 80, 20);
		w.Select(w.ExtCreatePen(0x10000 | 7 | 0x200, 4, Blue, userStyle: new[] { 10, 10 }));
		w.Line(0, 60, 100, 60);
		using Bitmap b = Render(w, 100, out _);
		AssertColor(b, 50, 16, 255, 0, 0);
		AssertColor(b, 50, 24, 255, 0, 0);
		AssertColor(b, 15, 20, 255, 255, 255); // flat cap: nothing before the start
		AssertColor(b, 5, 60, 0, 0, 255);
		AssertColor(b, 15, 60, 255, 255, 255);
		AssertColor(b, 25, 60, 0, 0, 255);
	}

	[Fact]
	public void Brushes_HatchStockAndDibPattern()
	{
		EmfWriter w = new();
		w.Select(w.CreatePen(5, 0, 0));
		w.SetBkMode(2);
		w.SetBkColor(Rgb(255, 255, 0));
		w.Select(w.CreateBrush(2, Blue, 0)); // HS_HORIZONTAL
		w.Rectangle(0, 0, 50, 50);
		w.SelectStock(4); // BLACK_BRUSH
		w.Rectangle(50, 0, 100, 50);
		byte[] dib = EmfWriter.Dib32(2, 2, (x, y) => (x + y) % 2 == 0 ? 0x00FF0000 : 0x0000FF00);
		w.Select(w.CreateDibPatternBrush(dib, 40));
		w.Rectangle(0, 50, 100, 100);
		using Bitmap b = Render(w, 100, out _);
		Assert.True(Count(b, new Rectangle(0, 0, 50, 50), c => c.B > 200 && c.R < 80) > 100);
		Assert.True(Count(b, new Rectangle(0, 0, 50, 50), c => c.R > 200 && c.G > 200 && c.B < 80) > 1000);
		AssertColor(b, 75, 25, 0, 0, 0);
		Assert.True(Count(b, new Rectangle(0, 50, 100, 50), c => c.R > 200 && c.G < 80) > 1000);
		Assert.True(Count(b, new Rectangle(0, 50, 100, 50), c => c.G > 200 && c.R < 80) > 1000);
	}

	[Fact]
	public void Text_ExtTextOutW_DrawsWithTheTextColorAndOpaqueRect()
	{
		EmfWriter w = new();
		w.Select(w.CreateFont(-40, "Arial"));
		w.SetTextColor(Red);
		w.SetBkColor(Blue);
		w.ExtTextOutW(5, 5, "WW", options: 2, rect: new Rectangle(0, 60, 100, 100));
		using Bitmap b = Render(w, 100, out EmfPlaybackReport report);
		Assert.Equal(1, report.Count(EmfRecordType.ExtTextOutW, WmfRecordStatus.Played));
		Assert.True(Count(b, new Rectangle(0, 0, 100, 55), c => c.R > 200 && c.G < 80 && c.B < 80) > 50);
		AssertColor(b, 50, 80, 0, 0, 255);
	}

	[Fact]
	public void Text_AlignmentRightBaseline()
	{
		EmfWriter w = new();
		w.Select(w.CreateFont(-30, "Arial"));
		w.SetBkMode(1);
		w.SetTextAlign(0x02 | 0x18); // TA_RIGHT | TA_BASELINE
		w.ExtTextOutW(90, 50, "MM");
		using Bitmap b = Render(w, 100, out _);
		Rectangle ink = InkBounds(b);
		Assert.True(ink.Right <= 92 && ink.Right >= 80, ink.ToString());
		Assert.True(ink.Bottom <= 52 && ink.Bottom >= 45, ink.ToString());
	}

	[Fact]
	public void Text_DxSpacing()
	{
		EmfWriter w = new();
		w.Select(w.CreateFont(-20, "Arial"));
		w.SetBkMode(1);
		w.ExtTextOutW(0, 0, "II", dx: new[] { 80, 10 });
		using Bitmap b = Render(w, 100, out _);
		Assert.True(Count(b, new Rectangle(75, 0, 20, 30), c => !IsWhite(c)) > 5);
		Assert.Equal(0, Count(b, new Rectangle(30, 0, 30, 30), c => !IsWhite(c)));
	}

	[Fact]
	public void Text_ExtTextOutA_UsesTheCharset()
	{
		EmfWriter w = new();
		w.Select(w.CreateFont(-30, "Arial", charSet: 204));
		w.SetBkMode(1);
		w.ExtTextOutA(5, 5, new byte[] { 0xC6 }); // Cyrillic Zhe in cp1251
		using Bitmap b = Render(w, 100, out EmfPlaybackReport report);
		Assert.Null(report.StopReason);
		Assert.True(Count(b, new Rectangle(0, 0, 100, 100), c => !IsWhite(c)) > 20);
	}

	[Fact]
	public void StretchDIBits_DrawsAndStretches()
	{
		byte[] dib = EmfWriter.Dib32(2, 2, (x, y) => y == 0 ? 0xFF0000 : 0x0000FF);
		EmfWriter w = new();
		w.StretchDIBits(0, 0, 100, 100, dib);
		using Bitmap b = Render(w, 100, out _);
		AssertColor(b, 50, 25, 255, 0, 0);
		AssertColor(b, 50, 75, 0, 0, 255);
	}

	[Fact]
	public void BitBlt_PatternAndSourceRops()
	{
		byte[] dib = EmfWriter.Dib32(50, 50, (x, y) => 0x00FF00);
		EmfWriter w = new();
		w.Select(w.CreateBrush(0, Red));
		w.BitBlt(0, 0, 50, 50, null, 0x00F00021); // PATCOPY
		w.BitBlt(50, 0, 50, 50, dib, 0x00CC0020); // SRCCOPY
		w.BitBlt(0, 0, 100, 50, null, 0x00550009); // DSTINVERT
		w.BitBlt(0, 50, 50, 50, null, 0x00000042); // BLACKNESS
		using Bitmap b = Render(w, 100, out _);
		AssertColor(b, 25, 25, 0, 255, 255);
		AssertColor(b, 75, 25, 255, 0, 255);
		AssertColor(b, 25, 75, 0, 0, 0);
		AssertColor(b, 75, 75, 255, 255, 255);
	}

	[Fact]
	public void AlphaBlend_ConstantAndPerPixelAlpha()
	{
		EmfWriter w = new();
		byte[] opaque = EmfWriter.Dib32(1, 1, (x, y) => unchecked((int)0xFF0000FF));
		w.AlphaBlend(0, 0, 50, 50, opaque, 128, false);
		byte[] premultiplied = EmfWriter.Dib32(1, 1, (x, y) => unchecked((int)0x80800000)); // 50% red, premultiplied
		w.AlphaBlend(50, 0, 50, 50, premultiplied, 255, true);
		using Bitmap b = Render(w, 100, out _);
		AssertColor(b, 25, 25, 127, 127, 255, 20);
		AssertColor(b, 75, 25, 255, 127, 127, 20);
	}

	[Fact]
	public void TransparentBlt_SkipsTheKeyColor()
	{
		byte[] dib = EmfWriter.Dib32(2, 1, (x, y) => x == 0 ? 0x00FF00 : 0xFF00FF);
		EmfWriter w = new();
		w.TransparentBlt(0, 0, 100, 100, dib, Rgb(255, 0, 255));
		using Bitmap b = Render(w, 100, out _);
		AssertColor(b, 25, 50, 0, 255, 0);
		AssertColor(b, 75, 50, 255, 255, 255);
	}

	[Fact]
	public void GradientFill_RectAndTriangle()
	{
		EmfWriter w = new();
		w.GradientFillRect(true, (0, 0, Color.Black), (100, 50, Color.FromArgb(255, 0, 0)));
		w.GradientFillTriangle((0, 50, Color.Red), (100, 50, Color.Lime), (0, 100, Color.Blue));
		using Bitmap b = Render(w, 100, out _);
		Assert.True(b.GetPixel(10, 25).R < 60);
		Assert.True(b.GetPixel(90, 25).R > 200);
		AssertColor(b, 2, 52, 255, 0, 0, 50);
		AssertColor(b, 95, 51, 0, 255, 0, 60);
		AssertColor(b, 2, 96, 0, 0, 255, 60);
		AssertColor(b, 90, 90, 255, 255, 255);
	}

	[Fact]
	public void Clip_IntersectExcludeAndExtSelectClipRgn()
	{
		EmfWriter w = Solid(Red);
		w.IntersectClipRect(0, 0, 50, 100);
		w.ExcludeClipRect(0, 0, 50, 20);
		w.Rectangle(0, 0, 100, 100);
		w.ExtSelectClipRgn(5, new Rectangle(60, 60, 40, 40));
		w.Select(w.CreateBrush(0, Blue));
		w.Rectangle(0, 0, 100, 100);
		w.ExtSelectClipRgn(5);
		using Bitmap b = Render(w, 100, out _);
		AssertColor(b, 25, 50, 255, 0, 0);
		AssertColor(b, 25, 10, 255, 255, 255);
		AssertColor(b, 75, 30, 255, 255, 255);
		AssertColor(b, 80, 80, 0, 0, 255);
	}

	[Fact]
	public void SaveDC_RestoresClipTransformAndObjects()
	{
		EmfWriter w = Solid(Red);
		w.SaveDC();
		w.IntersectClipRect(0, 0, 10, 10);
		w.SetWorldTransform(1, 0, 0, 1, 50, 50);
		w.Select(w.CreateBrush(0, Blue));
		w.RestoreDC(-1);
		w.Rectangle(0, 0, 40, 40);
		using Bitmap b = Render(w, 100, out _);
		AssertColor(b, 30, 30, 255, 0, 0);
	}

	[Fact]
	public void Regions_FillPaintFrameInvert()
	{
		EmfWriter w = new();
		int red = w.CreateBrush(0, Red);
		w.FillRgn(red, new Rectangle(0, 0, 50, 50));
		w.Select(w.CreateBrush(0, Blue));
		w.PaintRgn(new Rectangle(50, 0, 50, 50));
		w.FrameRgn(red, 5, 5, new Rectangle(0, 50, 50, 50));
		w.InvertRgn(new Rectangle(50, 50, 50, 50));
		using Bitmap b = Render(w, 100, out _);
		AssertColor(b, 25, 25, 255, 0, 0);
		AssertColor(b, 75, 25, 0, 0, 255);
		AssertColor(b, 2, 75, 255, 0, 0);
		AssertColor(b, 25, 75, 255, 255, 255);
		AssertColor(b, 75, 75, 0, 0, 0);
	}

	[Fact]
	public void Rop2_XorPen()
	{
		EmfWriter w = Solid(Rgb(255, 255, 0));
		w.Rectangle(0, 0, 100, 100);
		w.SetRop2(7); // R2_XORPEN
		w.Select(w.CreateBrush(0, Rgb(255, 0, 0)));
		w.Rectangle(0, 0, 50, 50);
		using Bitmap b = Render(w, 100, out _);
		AssertColor(b, 25, 25, 0, 255, 0);
		AssertColor(b, 75, 75, 255, 255, 0);
	}

	[Fact]
	public void StockObjects_NullPenAndWhitePen()
	{
		EmfWriter w = new();
		w.SelectStock(8); // NULL_PEN
		w.SelectStock(4); // BLACK_BRUSH
		w.Rectangle(10, 10, 90, 90);
		using Bitmap b = Render(w, 100, out _);
		AssertColor(b, 50, 50, 0, 0, 0);
	}

	[Fact]
	public void SetPixelV_DrawsOnePixel()
	{
		EmfWriter w = new();
		w.SetPixel(10, 10, Red);
		using Bitmap b = Render(w, 100, out _);
		AssertColor(b, 10, 10, 255, 0, 0);
		AssertColor(b, 12, 12, 255, 255, 255);
	}

	[Fact]
	public void Destination_MapsTheFrame()
	{
		EmfWriter w = Solid(Red);
		w.Rectangle(0, 0, 100, 100);
		byte[] data = w.Build(100, 100);
		using Bitmap b = Render(data, 200, 200, out _, destination: new RectangleF(50, 50, 100, 100));
		AssertColor(b, 100, 100, 255, 0, 0);
		AssertColor(b, 25, 25, 255, 255, 255);
		AssertColor(b, 175, 175, 255, 255, 255);
	}

	[Fact]
	public void AngleArc_DrawsALineThenTheArc()
	{
		EmfWriter w = new();
		w.Select(w.CreatePen(0, 3, Red));
		w.MoveTo(0, 50);
		w.Rec(41, 50, 50, 30, EmfWriter.F(180), EmfWriter.F(-180)); // from (20, 50), clockwise (negative sweep) over the top
		using Bitmap b = Render(w, 100, out EmfPlaybackReport report);
		Assert.Null(report.StopReason);
		AssertColor(b, 10, 50, 255, 0, 0);
		Assert.True(Count(b, new Rectangle(0, 0, 100, 45), c => c.R > 200 && c.G < 80) > 20);
		Assert.Equal(0, Count(b, new Rectangle(0, 60, 100, 40), c => c.R > 200 && c.G < 80));
	}

	[Fact]
	public void PolyDraw_MovesLinesAndBeziers()
	{
		EmfWriter w = new();
		w.Select(w.CreatePen(0, 3, Blue));
		List<int> f = new() { 0, 0, 0, 0, 4, 10, 10, 90, 10, 10, 90, 90, 90 };
		byte[] types = { 6, 2, 6, 2 };
		w.Raw(56, EmfWriter.Concat(EmfWriter.Fields(f.ToArray()), types));
		using Bitmap b = Render(w, 100, out EmfPlaybackReport report);
		Assert.Null(report.StopReason);
		AssertColor(b, 50, 10, 0, 0, 255);
		AssertColor(b, 50, 90, 0, 0, 255);
		AssertColor(b, 50, 50, 255, 255, 255);
	}

	[Fact]
	public void SetMetaRgn_KeepsTheClipAndResetsTheClipRegion()
	{
		EmfWriter w = Solid(Red);
		w.IntersectClipRect(0, 0, 50, 100);
		w.Rec(28); // SetMetaRgn
		w.ExtSelectClipRgn(5); // reset the clip region: the meta region still clips
		w.Rectangle(0, 0, 100, 100);
		using Bitmap b = Render(w, 100, out _);
		AssertColor(b, 25, 50, 255, 0, 0);
		AssertColor(b, 75, 50, 255, 255, 255);
	}
}
