// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging.Metafiles.Wmf;
using Xunit;
using static System.Drawing.WmfPlayer.Tests.TestUtil;

namespace System.Drawing.WmfPlayer.Tests;

/// <summary>Lines, shapes and pens. The frame is 0..100 logical units on 100 pixels unless stated.</summary>
public class ShapeTests
{
	private static readonly Rectangle Frame = new(0, 0, 100, 100);

	private static Bitmap Draw(Action<WmfWriter> build, out WmfPlaybackReport report, Rectangle? frame = null, int size = 100)
	{
		WmfWriter w = new();
		build(w);
		return Render(w, frame ?? Frame, size, size, out report);
	}

	private static void Solid(WmfWriter w, int brushColor, int penStyle = 5, int penWidth = 0, int penColor = 0)
	{
		w.Select(w.CreatePen(penStyle, penWidth, penColor));
		w.Select(w.CreateBrush(0, brushColor));
	}

	[Fact]
	public void Rectangle_FillsWithBrushAndOutlinesWithPen()
	{
		using Bitmap b = Draw(
			w =>
			{
				Solid(w, Rgb(255, 0, 0), 0, 100, Rgb(0, 0, 255));
				w.Rectangle(100, 100, 900, 900);
			},
			out WmfPlaybackReport report,
			new Rectangle(0, 0, 1000, 1000));
		Assert.Null(report.StopReason);
		AssertColor(b, 50, 50, 255, 0, 0);
		AssertColor(b, 10, 50, 0, 0, 255);
		AssertColor(b, 3, 3, 255, 255, 255);
	}

	[Fact]
	public void DefaultObjects_AreBlackPenAndWhiteBrush()
	{
		using Bitmap b = Draw(w => w.Rectangle(10, 10, 90, 90), out _);
		Assert.Equal(0, Count(b, new Rectangle(20, 20, 60, 60), c => !IsWhite(c)));
		Assert.True(Count(b, new Rectangle(0, 45, 20, 10), c => c.R < 100) > 0);
	}

	[Fact]
	public void Ellipse_FillsInsideOnly()
	{
		using Bitmap b = Draw(
			w =>
			{
				Solid(w, Rgb(0, 128, 0));
				w.Ellipse(0, 0, 100, 100);
			},
			out _);
		AssertColor(b, 50, 50, 0, 128, 0);
		AssertColor(b, 5, 5, 255, 255, 255);
	}

	[Fact]
	public void Pie_RunsCounterclockwiseFromStartToEnd()
	{
		// From the east radial to the north radial, counterclockwise: the top-right quadrant.
		using Bitmap b = Draw(
			w =>
			{
				Solid(w, Rgb(0, 0, 255));
				w.Pie(0, 0, 100, 100, 100, 50, 50, 0);
			},
			out _);
		AssertColor(b, 70, 30, 0, 0, 255);
		AssertColor(b, 30, 30, 255, 255, 255);
		AssertColor(b, 30, 70, 255, 255, 255);
		AssertColor(b, 70, 70, 255, 255, 255);
	}

	[Fact]
	public void Pie_StaysCounterclockwiseOnTheDeviceWithAYUpWindow()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.SetMapMode(8);
				w.SetWindowOrg(0, 100);
				w.SetWindowExt(100, -100);
				Solid(w, Rgb(0, 0, 255));
				w.Pie(0, 0, 100, 100, 100, 50, 50, 100); // east to north (y up)
			},
			out _);
		AssertColor(b, 70, 30, 0, 0, 255);
		AssertColor(b, 70, 70, 255, 255, 255);
		AssertColor(b, 30, 30, 255, 255, 255);
	}

	[Fact]
	public void Chord_FillsTheSegment_ArcDoesNotFill()
	{
		using Bitmap chord = Draw(
			w =>
			{
				Solid(w, Rgb(255, 0, 0));
				w.Chord(0, 0, 100, 100, 100, 50, 0, 50);
			},
			out _);
		AssertColor(chord, 50, 25, 255, 0, 0);
		AssertColor(chord, 50, 75, 255, 255, 255);

		using Bitmap arc = Draw(
			w =>
			{
				Solid(w, Rgb(255, 0, 0), 0, 4, Rgb(0, 0, 0));
				w.Arc(0, 0, 100, 100, 100, 50, 0, 50);
			},
			out _);
		AssertColor(arc, 50, 25, 255, 255, 255);
		AssertColor(arc, 50, 1, 0, 0, 0, 80);
		AssertColor(arc, 50, 97, 255, 255, 255);
	}

	[Fact]
	public void Arc_CoincidentRadialsDrawTheWholeEllipse()
	{
		using Bitmap b = Draw(
			w =>
			{
				Solid(w, Rgb(255, 0, 0), 0, 4, Rgb(0, 0, 0));
				w.Arc(0, 0, 100, 100, 100, 50, 100, 50);
			},
			out _);
		AssertColor(b, 50, 1, 0, 0, 0, 80);
		AssertColor(b, 50, 98, 0, 0, 0, 80);
	}

	[Theory]
	[InlineData(1, false)]
	[InlineData(2, true)]
	public void Polygon_FollowsThePolyFillMode(int mode, bool centerFilled)
	{
		using Bitmap b = Draw(
			w =>
			{
				Solid(w, Rgb(0, 0, 0));
				w.SetPolyFillMode(mode);
				w.Polygon((20, 95), (50, 5), (80, 95), (5, 38), (95, 38));
			},
			out _);
		Assert.Equal(centerFilled, !IsWhite(b.GetPixel(50, 55)));
		AssertColor(b, 50, 15, 0, 0, 0);
	}

	[Fact]
	public void PolyPolygon_LeavesAHole()
	{
		using Bitmap b = Draw(
			w =>
			{
				Solid(w, Rgb(0, 160, 0));
				w.PolyPolygon(new[] { (10, 10), (90, 10), (90, 90), (10, 90) }, new[] { (40, 40), (60, 40), (60, 60), (40, 60) });
			},
			out _);
		AssertColor(b, 20, 20, 0, 160, 0);
		AssertColor(b, 50, 50, 255, 255, 255);
	}

	[Fact]
	public void RoundRect_RoundsTheCorners()
	{
		using Bitmap b = Draw(
			w =>
			{
				Solid(w, Rgb(0, 0, 0));
				w.RoundRect(10, 10, 90, 90, 40, 40);
			},
			out _);
		AssertColor(b, 12, 12, 255, 255, 255);
		AssertColor(b, 50, 12, 0, 0, 0);
		AssertColor(b, 50, 50, 0, 0, 0);
	}

	[Fact]
	public void Polyline_IsNotFilled_LineToMovesThePosition()
	{
		using Bitmap b = Draw(
			w =>
			{
				Solid(w, Rgb(255, 0, 0), 0, 4, Rgb(0, 0, 0));
				w.Polyline((10, 10), (90, 10), (90, 90), (10, 90));
				w.MoveTo(10, 50);
				w.LineTo(50, 50);
				w.LineTo(50, 80);
			},
			out _);
		AssertColor(b, 70, 50, 255, 255, 255);
		AssertColor(b, 30, 50, 0, 0, 0, 80);
		AssertColor(b, 50, 70, 0, 0, 0, 80);
		AssertColor(b, 90, 50, 0, 0, 0, 80);
	}

	[Fact]
	public void NullPen_DrawsNoOutline()
	{
		using Bitmap b = Draw(
			w =>
			{
				Solid(w, Rgb(255, 0, 0));
				w.Rectangle(10, 10, 90, 90);
			},
			out _);
		AssertColor(b, 11, 50, 255, 0, 0);
	}

	[Fact]
	public void ZeroWidthPen_IsOneDevicePixel()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreatePen(0, 0, Rgb(0, 0, 0)));
				w.MoveTo(0, 5000);
				w.LineTo(10000, 5000);
			},
			out _,
			new Rectangle(0, 0, 10000, 10000));
		int dark = Count(b, new Rectangle(50, 40, 1, 20), c => c.R < 128);
		Assert.InRange(dark, 1, 2);
	}

	[Fact]
	public void WidePen_ScalesWithTheMapping()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreatePen(0x0200, 100, Rgb(0, 0, 0)));
				w.MoveTo(0, 500);
				w.LineTo(1000, 500);
			},
			out _,
			new Rectangle(0, 0, 1000, 1000));
		int dark = Count(b, new Rectangle(50, 30, 1, 40), c => c.R < 128);
		Assert.InRange(dark, 9, 11);
	}

	[Fact]
	public void DashedPen_OpaqueModeFillsTheGapsWithTheBackgroundColour()
	{
		static Bitmap Line(int bkMode) => Draw(
			w =>
			{
				w.SetBkMode(bkMode);
				w.SetBkColor(Rgb(255, 0, 0));
				w.Select(w.CreatePen(1, 0, Rgb(0, 0, 0)));
				w.MoveTo(0, 50);
				w.LineTo(100, 50);
			},
			out _);

		using Bitmap opaque = Line(2);
		Rectangle row = new(0, 50, 100, 1);
		Assert.True(Count(opaque, row, c => c.R < 100 && c.G < 100) > 20);
		Assert.True(Count(opaque, row, c => c.R > 200 && c.G < 100) > 10);
		Assert.Equal(0, Count(opaque, new Rectangle(2, 50, 96, 1), IsWhite));

		using Bitmap transparent = Line(1);
		Assert.True(Count(transparent, row, IsWhite) > 10);
		Assert.Equal(0, Count(transparent, row, c => c.R > 200 && c.G < 100));
	}

	[Fact]
	public void DashedPen_WiderThanOnePixelIsSolid()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.SetBkMode(1);
				w.Select(w.CreatePen(1, 6, Rgb(0, 0, 0)));
				w.MoveTo(0, 50);
				w.LineTo(100, 50);
			},
			out _);
		Assert.Equal(0, Count(b, new Rectangle(5, 50, 90, 1), IsWhite));
	}

	[Theory]
	[InlineData(6, true)]
	[InlineData(0, false)]
	public void InsideFramePen_StaysInsideTheBoundingBox(int style, bool inside)
	{
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreatePen(style, 20, Rgb(0, 0, 255)));
				w.Select(w.CreateBrush(1, 0));
				w.Rectangle(20, 20, 80, 80);
			},
			out _);
		Assert.Equal(inside, IsWhite(b.GetPixel(15, 50)));
		AssertColor(b, 25, 50, 0, 0, 255);
	}

	[Theory]
	[InlineData(0x0200, true)]
	[InlineData(0x0100, false)]
	public void PenEndCaps_FollowTheStyleFlags(int cap, bool flat)
	{
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreatePen(cap, 10, Rgb(0, 0, 0)));
				w.MoveTo(20, 50);
				w.LineTo(80, 50);
			},
			out _);
		Assert.Equal(flat, IsWhite(b.GetPixel(17, 50)));
	}

	[Fact]
	public void SetPixel_SetsOneDevicePixel()
	{
		using Bitmap b = Draw(w => w.SetPixel(5000, 5000, Rgb(255, 0, 0)), out _, new Rectangle(0, 0, 10000, 10000));
		AssertColor(b, 50, 50, 255, 0, 0, 10);
		Assert.Equal(1, Count(b, new Rectangle(40, 40, 20, 20), c => !IsWhite(c)));
	}

	[Fact]
	public void SetPixel_FillsALogicalUnitWhenEnlarged()
	{
		using Bitmap b = Draw(w => w.SetPixel(5, 5, Rgb(255, 0, 0)), out _, new Rectangle(0, 0, 10, 10));
		AssertColor(b, 52, 52, 255, 0, 0, 10);
		AssertColor(b, 58, 58, 255, 0, 0, 10);
		AssertColor(b, 45, 45, 255, 255, 255, 10);
	}
}
