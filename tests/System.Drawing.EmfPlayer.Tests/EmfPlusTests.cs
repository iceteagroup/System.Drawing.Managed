// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Drawing.Imaging.Metafiles.Emf;
using System.Drawing.Imaging.Metafiles.EmfPlus;
using System.Drawing.Imaging.Metafiles.Wmf;
using Xunit;
using static System.Drawing.EmfPlayer.Tests.TestUtil;

namespace System.Drawing.EmfPlayer.Tests;

/// <summary>EMF+ records ([MS-EMFPLUS]) played onto bitmaps, checked by pixels, per record group.</summary>
public class EmfPlusTests
{
	private static readonly byte[] RedPen = EmfPlusWriter.Pen(6, EmfPlusWriter.SolidBrush(Color.Red));

	[Fact]
	public void FillRects_ColorAndBrushObject()
	{
		using Bitmap b = RenderPlus(
			p =>
			{
				p.FillRects(Color.Red, new RectangleF(0, 0, 50, 50));
				p.Object(1, 1, EmfPlusWriter.SolidBrush(Color.Blue));
				p.FillRects(0, 1, new RectangleF(50, 0, 50, 50));
				p.FillRectsCompressed(Color.Lime, new Rectangle(0, 50, 50, 50));
			},
			out EmfPlaybackReport report);
		Assert.Null(report.StopReason);
		AssertColor(b, 25, 25, 255, 0, 0);
		AssertColor(b, 75, 25, 0, 0, 255);
		AssertColor(b, 25, 75, 0, 255, 0);
		AssertColor(b, 75, 75, 255, 255, 255);
		Assert.Equal(3, report.Count(EmfPlusRecordKind.FillRects, WmfRecordStatus.Played));
	}

	[Fact]
	public void Shapes_EllipsePiePolygonCurve()
	{
		using Bitmap b = RenderPlus(
			p =>
			{
				p.FillEllipse(Color.Red, new RectangleF(0, 0, 50, 50));
				p.FillPie(Color.Blue, 0, 90, new RectangleF(50, 0, 50, 50));
				p.FillPolygon(Color.Lime, new PointF(0, 50), new PointF(50, 50), new PointF(0, 100));
				p.FillClosedCurve(Color.Magenta, 0.5f, new PointF(60, 60), new PointF(95, 60), new PointF(95, 95), new PointF(60, 95));
			},
			out _);
		AssertColor(b, 25, 25, 255, 0, 0);
		AssertColor(b, 2, 2, 255, 255, 255);
		AssertColor(b, 85, 35, 0, 0, 255);
		AssertColor(b, 65, 15, 255, 255, 255);
		AssertColor(b, 10, 60, 0, 255, 0);
		AssertColor(b, 40, 90, 255, 255, 255);
		AssertColor(b, 78, 78, 255, 0, 255);
	}

	[Fact]
	public void PenObjects_DrawLinesRectsArcsAndBeziers()
	{
		using Bitmap b = RenderPlus(
			p =>
			{
				p.Object(0, 2, RedPen);
				p.DrawLines(0, false, new PointF(10, 10), new PointF(90, 10));
				p.DrawRects(0, new RectangleF(20, 30, 60, 30));
				p.DrawBeziers(0, new PointF(10, 90), new PointF(30, 70), new PointF(70, 70), new PointF(90, 90));
			},
			out _);
		AssertColor(b, 50, 10, 255, 0, 0);
		AssertColor(b, 20, 45, 255, 0, 0);
		AssertColor(b, 50, 45, 255, 255, 255);
		Assert.True(Count(b, new Rectangle(0, 65, 100, 35), c => c.R > 200 && c.G < 80) > 50);
	}

	[Fact]
	public void PenObject_DashAndUnits()
	{
		// A 2 mm pen at 100 dpi is about 7.9 pixels wide; a dashed line has gaps.
		byte[] pen = EmfPlusWriter.Pen(2, EmfPlusWriter.SolidBrush(Color.Blue), unit: 6, flags: 0x20, optional: new[] { 1 });
		using Bitmap b = RenderPlus(
			p =>
			{
				p.Object(0, 2, pen);
				p.DrawLines(0, false, new PointF(0, 50), new PointF(100, 50));
			},
			out _);
		Assert.True(b.GetPixel(10, 47).B > 200 && b.GetPixel(10, 47).R < 80);
		Assert.True(Count(b, new Rectangle(0, 50, 100, 1), IsWhite) > 10);
	}

	[Fact]
	public void CustomArrowCap_IsDrawnAtTheEnd()
	{
		// EmfPlusCustomLineCap (arrow): Version, Type 1, Width 4, Height 4, MiddleInset 0, FillState 1, caps, join,
		// miter, WidthScale 1, hot spots.
		byte[] cap = EmfWriter.Fields(EmfPlusWriter.Version, 1, EmfWriter.F(4), EmfWriter.F(4), 0, 1, 0, 0, 0, EmfWriter.F(10), EmfWriter.F(1), 0, 0, 0, 0);
		byte[] pen = EmfPlusWriter.Pen(3, EmfPlusWriter.SolidBrush(Color.Red), flags: 0x1000, optional: EmfWriter.Fields(cap.Length).Concat(cap).Chunk(4).Select(c => BitConverter.ToInt32(c)).ToArray());
		using Bitmap b = RenderPlus(
			p =>
			{
				p.Object(0, 2, pen);
				p.DrawLines(0, false, new PointF(10, 50), new PointF(80, 50));
			},
			out EmfPlaybackReport report);
		Assert.Null(report.StopReason);
		AssertColor(b, 70, 53, 255, 0, 0);
		AssertColor(b, 30, 54, 255, 255, 255);
	}

	[Fact]
	public void Brushes_HatchLinearAndPathGradient()
	{
		using Bitmap b = RenderPlus(
			p =>
			{
				p.Object(0, 1, EmfPlusWriter.HatchBrush(4, Color.Black, Color.Yellow));
				p.FillRects(0, 0, new RectangleF(0, 0, 50, 50));
				p.Object(1, 1, EmfPlusWriter.LinearGradientBrush(new RectangleF(50, 0, 50, 50), Color.Black, Color.White));
				p.FillRects(0, 1, new RectangleF(50, 0, 50, 50));
				PointF[] square = { new(0, 50), new(100, 50), new(100, 100), new(0, 100) };
				p.Object(2, 1, EmfPlusWriter.PathGradientBrush(square, Color.Red, new PointF(50, 75), new[] { Color.Blue }));
				p.FillRects(0, 2, new RectangleF(0, 50, 100, 50));
			},
			out _);
		Assert.True(Count(b, new Rectangle(0, 0, 50, 50), c => c.R > 200 && c.G > 200 && c.B < 80) > 500);
		Assert.True(Count(b, new Rectangle(0, 0, 50, 50), c => c.R < 60 && c.G < 60) > 100);
		Assert.True(b.GetPixel(52, 25).R < 60);
		Assert.True(b.GetPixel(97, 25).R > 200);
		AssertColor(b, 50, 75, 255, 0, 0, 60);
		Assert.True(b.GetPixel(1, 51).B > 150);
	}

	[Fact]
	public void TextureBrush_TilesTheImage()
	{
		byte[] image = EmfPlusWriter.Bitmap(2, 2, (x, y) => (x + y) % 2 == 0 ? Color.Red : Color.Blue);
		using Bitmap b = RenderPlus(
			p =>
			{
				p.Object(0, 1, EmfPlusWriter.TextureBrush(image));
				p.FillRects(0, 0, new RectangleF(0, 0, 100, 100));
			},
			out _);
		AssertColor(b, 0, 0, 255, 0, 0);
		AssertColor(b, 1, 0, 0, 0, 255);
		AssertColor(b, 51, 50, 0, 0, 255);
	}

	[Fact]
	public void PathAndRegionObjects()
	{
		PointF[] triangle = { new(0, 0), new(100, 0), new(0, 100) };
		byte[] path = EmfPlusWriter.Path(triangle, new byte[] { 0, 1, 0x81 });
		byte[] region = EmfPlusWriter.Region(3, EmfWriter.Fields(4), EmfPlusWriter.RectRegionNode(new RectangleF(50, 50, 50, 50)), EmfPlusWriter.RectRegionNode(new RectangleF(75, 75, 25, 25)));
		using Bitmap b = RenderPlus(
			p =>
			{
				p.Object(0, 3, path);
				p.FillPath(0, Color.Red);
				p.Object(1, 4, region);
				p.FillRegion(1, Color.Blue);
			},
			out EmfPlaybackReport report);
		Assert.Null(report.StopReason);
		AssertColor(b, 20, 20, 255, 0, 0);
		AssertColor(b, 60, 60, 0, 0, 255);
		AssertColor(b, 90, 90, 255, 255, 255);
	}

	[Fact]
	public void WorldTransforms_SetMultiplyTranslateScaleRotate()
	{
		using Bitmap b = RenderPlus(
			p =>
			{
				p.TranslateWorldTransform(50, 0);
				p.FillRects(Color.Red, new RectangleF(0, 0, 20, 20));
				p.ScaleWorldTransform(2, 2);
				p.FillRects(Color.Blue, new RectangleF(0, 20, 10, 10)); // (50..70, 40..60)
				p.ResetWorldTransform();
				p.TranslateWorldTransform(20, 80);
				p.RotateWorldTransform(90);
				p.FillRects(Color.Lime, new RectangleF(0, 0, 10, 10)); // (10..20, 80..90)
				p.SetWorldTransform(1, 0, 0, 1, 0, 0);
			},
			out _);
		AssertColor(b, 60, 10, 255, 0, 0);
		AssertColor(b, 60, 50, 0, 0, 255);
		AssertColor(b, 15, 85, 0, 255, 0);
		AssertColor(b, 25, 85, 255, 255, 255);
	}

	[Fact]
	public void PageTransform_Millimeters()
	{
		// 100 dpi: 12.7 mm = 50 pixels.
		using Bitmap b = RenderPlus(
			p =>
			{
				p.SetPageTransform(6, 1);
				p.FillRects(Color.Red, new RectangleF(0, 0, 12.7f, 12.7f));
			},
			out _);
		AssertColor(b, 45, 45, 255, 0, 0);
		AssertColor(b, 55, 55, 255, 255, 255);
	}

	[Fact]
	public void Clip_RectPathRegionResetAndOffset()
	{
		byte[] path = EmfPlusWriter.Path(new PointF[] { new(0, 0), new(50, 0), new(0, 50) }, new byte[] { 0, 1, 0x81 });
		using Bitmap b = RenderPlus(
			p =>
			{
				p.SetClipRect(0, new RectangleF(0, 0, 50, 50));
				p.FillRects(Color.Red, new RectangleF(0, 0, 100, 100));
				p.SetClipRect(0, new RectangleF(0, 0, 50, 50));
				p.OffsetClip(50, 50);
				p.FillRects(Color.Blue, new RectangleF(0, 0, 100, 100));
				p.ResetClip();
				p.Object(0, 3, path);
				p.SetClipPath(0, 0);
				p.SetClipRect(4, new RectangleF(0, 0, 10, 10)); // exclude
				p.FillRects(Color.Lime, new RectangleF(0, 0, 100, 100));
			},
			out _);
		AssertColor(b, 30, 30, 255, 0, 0);
		AssertColor(b, 15, 15, 0, 255, 0);
		AssertColor(b, 5, 5, 255, 0, 0);
		AssertColor(b, 75, 75, 0, 0, 255);
		AssertColor(b, 75, 25, 255, 255, 255);
	}

	[Fact]
	public void SaveRestore_AndContainers()
	{
		using Bitmap b = RenderPlus(
			p =>
			{
				p.Save(1);
				p.TranslateWorldTransform(50, 50);
				p.SetClipRect(0, new RectangleF(0, 0, 10, 10));
				p.Restore(1);
				p.FillRects(Color.Red, new RectangleF(0, 0, 20, 20));

				// A container mapping (0, 0, 10, 10) onto (50, 0, 50, 50).
				p.BeginContainer(new RectangleF(50, 0, 50, 50), new RectangleF(0, 0, 10, 10), 2, 2);
				p.FillRects(Color.Blue, new RectangleF(0, 0, 5, 5));
				p.TranslateWorldTransform(5, 5);
				p.FillRects(Color.Lime, new RectangleF(0, 0, 5, 5));
				p.EndContainer(2);
				p.FillRects(Color.Magenta, new RectangleF(0, 80, 10, 10));
			},
			out _);
		AssertColor(b, 10, 10, 255, 0, 0);
		AssertColor(b, 60, 10, 0, 0, 255);
		AssertColor(b, 90, 40, 0, 255, 0);
		AssertColor(b, 5, 85, 255, 0, 255);
	}

	[Fact]
	public void ContinuedObject_IsAssembled()
	{
		byte[] image = EmfPlusWriter.Bitmap(40, 40, (x, y) => Color.Blue);
		using Bitmap b = RenderPlus(
			p =>
			{
				p.ObjectContinued(3, 5, image, 1000);
				p.DrawImage(3, new RectangleF(0, 0, 40, 40), new RectangleF(10, 10, 80, 80));
			},
			out EmfPlaybackReport report);
		Assert.Null(report.StopReason);
		AssertColor(b, 50, 50, 0, 0, 255);
		AssertColor(b, 5, 5, 255, 255, 255);
	}

	[Fact]
	public void DrawImage_PointsAndCompressedPng()
	{
		using Bitmap source = new(4, 4);
		using (Graphics g = Graphics.FromImage(source))
		{
			g.Clear(Color.Lime);
		}

		using MemoryStream png = new();
		source.Save(png, ImageFormat.Png);
		using Bitmap b = RenderPlus(
			p =>
			{
				p.Object(0, 5, EmfPlusWriter.CompressedImage(png.ToArray(), 4, 4));
				p.DrawImagePoints(0, new RectangleF(0, 0, 4, 4), new PointF(0, 0), new PointF(50, 0), new PointF(0, 50));
			},
			out EmfPlaybackReport report);
		Assert.Null(report.StopReason);
		AssertColor(b, 25, 25, 0, 255, 0);
		AssertColor(b, 75, 75, 255, 255, 255);
	}

	[Fact]
	public void NestedMetafile_IsPlayedAndDepthIsLimited()
	{
		EmfWriter inner = new();
		inner.Select(inner.CreatePen(5, 0, 0));
		inner.Select(inner.CreateBrush(0, EmfWriter.Rgb(255, 0, 0)));
		inner.Rectangle(0, 0, 100, 100);
		byte[] innerEmf = inner.Build(100, 100);
		using Bitmap b = RenderPlus(
			p =>
			{
				p.Object(0, 5, EmfPlusWriter.MetafileImage(3, innerEmf));
				p.DrawImage(0, new RectangleF(0, 0, 100, 100), new RectangleF(25, 25, 50, 50));
			},
			out EmfPlaybackReport report);
		Assert.Null(report.StopReason);
		AssertColor(b, 50, 50, 255, 0, 0);
		AssertColor(b, 10, 10, 255, 255, 255);

		// A metafile that contains itself (through nesting) stops at the depth limit.
		byte[] current = innerEmf;
		for (int i = 0; i < 8; i++)
		{
			byte[] nested = current;
			current = PlusFile(p =>
			{
				p.Object(0, 5, EmfPlusWriter.MetafileImage(3, nested));
				p.DrawImage(0, new RectangleF(0, 0, 100, 100), new RectangleF(0, 0, 100, 100));
			});
		}

		using Bitmap deep = Render(current, 100, 100, out EmfPlaybackReport deepReport);
		Assert.Null(deepReport.StopReason);
		AssertColor(deep, 50, 50, 255, 255, 255);
	}

	[Fact]
	public void DrawString_WithFontAndFormat()
	{
		using Bitmap b = RenderPlus(
			p =>
			{
				p.Object(0, 6, EmfPlusWriter.Font(30, "Arial"));
				p.Object(1, 7, EmfPlusWriter.StringFormat(2, 0));
				p.DrawString(0, Color.Red, 1, new RectangleF(0, 0, 100, 50), "AB");
			},
			out EmfPlaybackReport report);
		Assert.Null(report.StopReason);
		Rectangle ink = InkBounds(b);
		Assert.True(ink.Width > 10 && ink.Left > 40, ink.ToString());
		Assert.True(Count(b, new Rectangle(0, 0, 100, 50), c => c.R > 200 && c.G < 80) > 30);
	}

	[Fact]
	public void DrawDriverString_CmapLookup()
	{
		using Bitmap b = RenderPlus(
			p =>
			{
				p.Object(0, 6, EmfPlusWriter.Font(30, "Arial"));
				p.DrawDriverString(0, Color.Blue, 1, "HI", new[] { new PointF(10, 40), new PointF(50, 40) });
			},
			out _);
		Assert.True(Count(b, new Rectangle(5, 10, 30, 32), c => c.B > 200 && c.R < 80) > 20);
		Assert.True(Count(b, new Rectangle(45, 10, 30, 32), c => c.B > 200 && c.R < 80) > 10);
	}

	[Fact]
	public void Clear_FillsTheDestination()
	{
		using Bitmap b = RenderPlus(p => p.Clear(Color.Yellow), out _);
		AssertColor(b, 50, 50, 255, 255, 0);
	}

	[Fact]
	public void DualFile_EmfPlusTakesPrecedence()
	{
		// The EMF fallback draws blue over everything; it is skipped in favour of the EMF+ red.
		byte[] data = PlusFile(
			p => p.FillRects(Color.Red, new RectangleF(0, 0, 50, 50)),
			emf: w =>
			{
				w.Select(w.CreateBrush(0, EmfWriter.Rgb(0, 0, 255)));
				w.Rectangle(0, 0, 100, 100);
			});
		using Bitmap b = Render(data, 100, 100, out EmfPlaybackReport report);
		AssertColor(b, 25, 25, 255, 0, 0);
		AssertColor(b, 75, 75, 255, 255, 255);
		Assert.Equal(1, report.Count(EmfRecordType.Rectangle, WmfRecordStatus.Ignored));
	}

	[Fact]
	public void GetDC_PlaysTheFollowingEmfRecords()
	{
		EmfWriter w = new();
		EmfPlusWriter p = new();
		p.Header(true);
		w.EmfPlus(p.Build());
		p.GetDC();
		w.EmfPlus(p.Build());
		w.Select(w.CreatePen(5, 0, 0));
		w.Select(w.CreateBrush(0, EmfWriter.Rgb(0, 0, 255)));
		w.Rectangle(0, 0, 50, 50);
		p.FillRects(Color.Red, new RectangleF(50, 50, 50, 50));
		w.EmfPlus(p.Build());
		w.Rectangle(50, 0, 100, 50); // after an EMF+ record: skipped
		p.EndOfFile();
		w.EmfPlus(p.Build());
		byte[] data = w.Build(100, 100);
		using Bitmap b = Render(data, 100, 100, out _);
		AssertColor(b, 25, 25, 0, 0, 255);
		AssertColor(b, 75, 75, 255, 0, 0);
		AssertColor(b, 75, 25, 255, 255, 255);
	}

	[Fact]
	public void Metafile_ReportsEmfPlusHeader()
	{
		byte[] data = PlusFile(p => p.FillRects(Color.Red, new RectangleF(0, 0, 10, 10)), size: 200);
		using Metafile metafile = (Metafile)Image.FromStream(new MemoryStream(data));
		MetafileHeader header = metafile.GetMetafileHeader();
		Assert.Equal(MetafileType.EmfPlusDual, header.Type);
		Assert.True(header.IsEmfPlusDual());
		Assert.True(header.IsDisplay());
		Assert.Equal(100, header.LogicalDpiX);
		Assert.Equal(28, header.EmfPlusHeaderSize);
		Assert.Equal(new Rectangle(0, 0, 200, 200), header.Bounds);
		Assert.Equal(100, header.DpiX, 1);
		Assert.Equal(ImageFormat.Emf, metafile.RawFormat);
		Assert.Equal(200, metafile.Width);

		byte[] only = PlusFile(p => { }, dual: false);
		Assert.Equal(MetafileType.EmfPlusOnly, Metafile.GetMetafileHeader(new MemoryStream(only)).Type);
	}
}
