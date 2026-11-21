// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging.Metafiles;
using System.Drawing.Imaging.Metafiles.Wmf;
using Xunit;
using static System.Drawing.WmfPlayer.Tests.TestUtil;

namespace System.Drawing.WmfPlayer.Tests;

/// <summary>Mapping modes, window/viewport, destination and world transform, clipping and regions.</summary>
public class MappingAndClipTests
{
	private static readonly Rectangle Frame = new(0, 0, 100, 100);

	private static Bitmap Draw(Action<WmfWriter> build, out WmfPlaybackReport report, Rectangle? frame = null, int inch = 1440, Action<Graphics>? setup = null, RectangleF? destination = null)
	{
		WmfWriter w = new();
		w.Select(w.CreatePen(5, 0, 0));
		w.Select(w.CreateBrush(0, Rgb(255, 0, 0)));
		build(w);
		return Render(w, frame ?? Frame, 100, 100, out report, inch, setup, destination);
	}

	[Fact]
	public void MetricMapMode_FlipsTheYAxisAndUsesFixedUnits()
	{
		// MM_LOMETRIC (0.1 mm) with 254 header units per inch: one logical unit per frame unit, y up.
		using Bitmap b = Draw(
			w =>
			{
				w.SetMapMode(2);
				w.Rectangle(20, -20, 40, -40);
			},
			out _,
			inch: 254);
		AssertColor(b, 30, 30, 255, 0, 0);
		AssertColor(b, 30, 70, 255, 255, 255);
	}

	[Fact]
	public void TextMapMode_WithoutExtentIsOneToOne()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.SetMapMode(1);
				w.Rectangle(0, 0, 50, 50);
			},
			out _);
		AssertColor(b, 25, 25, 255, 0, 0);
		AssertColor(b, 75, 75, 255, 255, 255);
	}

	[Fact]
	public void AnisotropicWindow_MapsOntoTheFrame()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.SetMapMode(8);
				w.SetWindowExt(200, 400);
				w.Rectangle(100, 200, 200, 400);
			},
			out _);
		AssertColor(b, 75, 75, 255, 0, 0);
		AssertColor(b, 25, 75, 255, 255, 255);
		AssertColor(b, 75, 25, 255, 255, 255);
	}

	[Fact]
	public void IsotropicWindow_KeepsTheAspectRatio()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.SetMapMode(7);
				w.SetWindowExt(100, 200);
				w.SetViewportExt(100, 100);
				w.Rectangle(0, 0, 100, 100);
			},
			out _);
		AssertColor(b, 25, 25, 255, 0, 0);
		AssertColor(b, 75, 25, 255, 255, 255);
		AssertColor(b, 25, 75, 255, 255, 255);
	}

	[Fact]
	public void ViewportOriginAndWindowOrigin_Offset()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.SetViewportOrg(50, 0);
				w.OffsetWindowOrg(0, -50);
				w.Rectangle(0, 0, 20, 20);
			},
			out _);
		AssertColor(b, 60, 60, 255, 0, 0);
		AssertColor(b, 10, 10, 255, 255, 255);
	}

	[Fact]
	public void ScaleWindowExt_ShrinksTheDrawing()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.ScaleWindowExt(2, 1, 2, 1);
				w.Rectangle(0, 0, 100, 100);
			},
			out _);
		AssertColor(b, 25, 25, 255, 0, 0);
		AssertColor(b, 75, 75, 255, 255, 255);
	}

	[Fact]
	public void Destination_ScalesAndClipsTheFrame()
	{
		using Bitmap b = Draw(w => w.Rectangle(-50, -50, 150, 150), out _, destination: new RectangleF(25, 25, 50, 50));
		AssertColor(b, 50, 50, 255, 0, 0);
		AssertColor(b, 26, 26, 255, 0, 0);
		AssertColor(b, 20, 20, 255, 255, 255);
		AssertColor(b, 80, 80, 255, 255, 255);
	}

	[Fact]
	public void WorldTransform_AppliesAfterTheFrameMapping()
	{
		using Bitmap b = Draw(
			w => w.Rectangle(0, 0, 50, 50),
			out _,
			setup: g =>
			{
				g.TranslateTransform(100, 0);
				g.RotateTransform(90);
			});

		// (x, y) -> (100 - y, x): the top-left quadrant lands in the top-right one.
		AssertColor(b, 75, 25, 255, 0, 0);
		AssertColor(b, 25, 25, 255, 255, 255);
	}

	[Fact]
	public void Play_RestoresTheGraphicsState()
	{
		WmfWriter w = new();
		w.IntersectClipRect(0, 0, 10, 10);
		w.SetWindowExt(1000, 1000);
		w.SaveDC();
		w.RawRecord(new byte[] { 0xFF, 0xFF, 0, 0, 0x1B, 0x04 });
		(byte[] data, WmfHeader header) = w.Build(Frame);
		using Bitmap bitmap = new(100, 100);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TranslateTransform(3, 4);
		g.SetClip(new Rectangle(0, 0, 60, 60));
		g.SmoothingMode = SmoothingMode.HighQuality;
		WmfPlaybackReport report = Imaging.Metafiles.WmfPlayer.PlayWithReport(data, header, g, new RectangleF(0, 0, 100, 100));
		Assert.NotNull(report.StopReason);
		using Matrix m = g.Transform;
		Assert.Equal(new[] { 1f, 0, 0, 1, 3, 4 }, m.Elements);
		Assert.Equal(new RectangleF(0, 0, 60, 60), g.ClipBounds);
		Assert.Equal(SmoothingMode.HighQuality, g.SmoothingMode);
	}

	[Fact]
	public void Play_ThrowsOnlyForNullArguments()
	{
		(byte[] data, WmfHeader header) = new WmfWriter().Build(Frame);
		using Bitmap bitmap = new(10, 10);
		using Graphics g = Graphics.FromImage(bitmap);
		Assert.Throws<ArgumentNullException>(() => Imaging.Metafiles.WmfPlayer.Play(data, null!, g, new RectangleF(0, 0, 10, 10)));
		Assert.Throws<ArgumentNullException>(() => Imaging.Metafiles.WmfPlayer.Play(data, header, null!, new RectangleF(0, 0, 10, 10)));
		Imaging.Metafiles.WmfPlayer.Play(data, header, g, RectangleF.Empty);
		Imaging.Metafiles.WmfPlayer.Play(data, header, g, new RectangleF(float.NaN, 0, 10, 10));
		Imaging.Metafiles.WmfPlayer.Play(ReadOnlySpan<byte>.Empty, header, g, new RectangleF(0, 0, 10, 10));
	}

	[Fact]
	public void IntersectAndExcludeClipRect()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.IntersectClipRect(10, 10, 90, 90);
				w.ExcludeClipRect(40, 40, 60, 60);
				w.Rectangle(0, 0, 100, 100);
			},
			out _);
		AssertColor(b, 20, 20, 255, 0, 0);
		AssertColor(b, 5, 5, 255, 255, 255);
		AssertColor(b, 50, 50, 255, 255, 255);
	}

	[Fact]
	public void ExcludeClipRect_WithoutAClipExcludesFromEverything()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.ExcludeClipRect(0, 0, 50, 100);
				w.Rectangle(0, 0, 100, 100);
			},
			out _);
		AssertColor(b, 25, 50, 255, 255, 255);
		AssertColor(b, 75, 50, 255, 0, 0);
	}

	[Fact]
	public void OffsetClipRgn_MovesTheClip()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.IntersectClipRect(0, 0, 50, 50);
				w.OffsetClipRgn(50, 50);
				w.Rectangle(0, 0, 100, 100);
			},
			out _);
		AssertColor(b, 75, 75, 255, 0, 0);
		AssertColor(b, 25, 25, 255, 255, 255);
	}

	[Fact]
	public void ClipRect_IsInLogicalUnits()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.SetWindowExt(1000, 1000);
				w.IntersectClipRect(0, 0, 500, 1000);
				w.Rectangle(0, 0, 1000, 1000);
			},
			out _);
		AssertColor(b, 25, 50, 255, 0, 0);
		AssertColor(b, 75, 50, 255, 255, 255);
	}

	[Fact]
	public void SelectClipRegion_ClipsAndANonRegionResets()
	{
		using Bitmap b = Draw(
			w =>
			{
				int region = w.CreateRegion(new Rectangle(0, 0, 50, 50), new Rectangle(50, 50, 50, 50));
				w.SelectClipRegion(region);
				w.Rectangle(0, 0, 100, 100);
				w.Select(w.CreateBrush(0, Rgb(0, 0, 255)));
				w.Rectangle(0, 90, 10, 100);
				w.SelectClipRegion(0);
				w.Rectangle(90, 0, 100, 10);
			},
			out _);
		AssertColor(b, 25, 25, 255, 0, 0);
		AssertColor(b, 75, 75, 255, 0, 0);
		AssertColor(b, 75, 25, 255, 255, 255);
		AssertColor(b, 5, 95, 255, 255, 255);
		AssertColor(b, 95, 5, 0, 0, 255);
	}

	[Fact]
	public void FillPaintFrameAndInvertRegion()
	{
		using Bitmap b = Draw(
			w =>
			{
				int fill = w.CreateRegion(new Rectangle(0, 0, 40, 40));
				int frame = w.CreateRegion(new Rectangle(50, 0, 40, 40));
				int paint = w.CreateRegion(new Rectangle(0, 50, 40, 40));
				int invert = w.CreateRegion(new Rectangle(50, 50, 40, 40));
				int blue = w.CreateBrush(0, Rgb(0, 0, 255));
				w.FillRegion(fill, blue);
				w.FrameRegion(frame, blue, 4, 4);
				w.PaintRegion(paint);
				w.InvertRegion(invert);
			},
			out WmfPlaybackReport report);
		Assert.Null(report.StopReason);
		AssertColor(b, 20, 20, 0, 0, 255);
		AssertColor(b, 51, 20, 0, 0, 255);
		AssertColor(b, 70, 20, 255, 255, 255);
		AssertColor(b, 20, 70, 255, 0, 0);
		AssertColor(b, 70, 70, 0, 0, 0);
		AssertColor(b, 95, 95, 255, 255, 255);
	}

	[Fact]
	public void FloodFill_FillsTheConnectedArea()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreatePen(0, 4, Rgb(0, 0, 0)));
				w.Select(w.CreateBrush(1, 0));
				w.Rectangle(20, 20, 80, 80);
				w.Select(w.CreateBrush(0, Rgb(0, 200, 0)));
				w.FloodFill(50, 50, Rgb(0, 0, 0));
				w.Select(w.CreateBrush(0, Rgb(0, 0, 255)));
				w.ExtFloodFill(5, 5, Rgb(255, 255, 255), 1);
			},
			out WmfPlaybackReport report);
		Assert.Null(report.StopReason);
		AssertColor(b, 50, 50, 0, 200, 0);
		AssertColor(b, 5, 5, 0, 0, 255);
		AssertColor(b, 95, 50, 0, 0, 255);
	}

	[Fact]
	public void NonPlaceable_FrameIsInferredFromTheWindow()
	{
		WmfWriter w = new();
		w.SetWindowOrg(100, 100);
		w.SetWindowExt(200, 200);
		w.Select(w.CreatePen(5, 0, 0));
		w.Select(w.CreateBrush(0, Rgb(255, 0, 0)));
		w.Rectangle(100, 100, 200, 200);
		(byte[] data, WmfHeader header) = w.Build(null);
		Assert.Equal(new Rectangle(100, 100, 200, 200), Imaging.Metafiles.WmfPlayer.InferBounds(data, header.RecordsOffset));
		using Bitmap b = Render(data, header, 100, 100, out _);
		AssertColor(b, 25, 25, 255, 0, 0);
		AssertColor(b, 75, 75, 255, 255, 255);
	}

	[Fact]
	public void InferBounds_UsesTheDrawnExtentWithoutAWindow()
	{
		WmfWriter w = new();
		w.Rectangle(10, 20, 110, 220);
		w.Polygon((0, 50), (300, 60), (40, 70));
		(byte[] data, WmfHeader header) = w.Build(null);
		Assert.Equal(Rectangle.FromLTRB(0, 20, 300, 220), Imaging.Metafiles.WmfPlayer.InferBounds(data, header.RecordsOffset));
		(byte[] empty, WmfHeader emptyHeader) = new WmfWriter().Build(null);
		Assert.Equal(new Rectangle(0, 0, 1000, 1000), Imaging.Metafiles.WmfPlayer.InferBounds(empty, emptyHeader.RecordsOffset));
	}
}
