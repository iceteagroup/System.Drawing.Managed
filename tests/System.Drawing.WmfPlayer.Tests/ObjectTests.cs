// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging.Metafiles.Wmf;
using Xunit;
using static System.Drawing.WmfPlayer.Tests.TestUtil;

namespace System.Drawing.WmfPlayer.Tests;

/// <summary>The object table, brushes, palettes and the device context state.</summary>
public class ObjectTests
{
	private static readonly Rectangle Frame = new(0, 0, 100, 100);

	private static Bitmap Draw(Action<WmfWriter> build, out WmfPlaybackReport report, Rectangle? frame = null, int size = 100)
	{
		WmfWriter w = new();
		build(w);
		return Render(w, frame ?? Frame, size, size, out report);
	}

	[Fact]
	public void ObjectTable_ReusesTheLowestFreeSlot()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreatePen(5, 0, 0));
				int red = w.CreateBrush(0, Rgb(255, 0, 0));
				int blue = w.CreateBrush(0, Rgb(0, 0, 255));
				w.Delete(red);
				int green = w.CreateBrush(0, Rgb(0, 255, 0));
				Assert.Equal(red, green);
				w.Select(green);
				w.Rectangle(0, 0, 50, 100);
				w.Select(blue);
				w.Rectangle(50, 0, 100, 100);
			},
			out _);
		AssertColor(b, 25, 50, 0, 255, 0);
		AssertColor(b, 75, 50, 0, 0, 255);
	}

	[Fact]
	public void ObjectTable_UndecodableObjectsKeepTheirSlot()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreatePen(5, 0, 0));
				w.DibCreatePatternBrush(new byte[] { 1, 2, 3, 4, 5, 6 });
				int red = w.CreateBrush(0, Rgb(255, 0, 0));
				Assert.Equal(2, red);
				w.Select(red);
				w.Rectangle(0, 0, 100, 100);
			},
			out WmfPlaybackReport report);
		AssertColor(b, 50, 50, 255, 0, 0);
		Assert.Equal(1, report.Count(WmfRecordType.DibCreatePatternBrush, WmfRecordStatus.Ignored));
		Assert.Null(report.StopReason);
	}

	[Fact]
	public void DeletedSelectedObject_StaysInUseUntilReplaced()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreatePen(5, 0, 0));
				int red = w.CreateBrush(0, Rgb(255, 0, 0));
				w.Select(red);
				w.Delete(red);
				w.Rectangle(0, 0, 100, 100);
			},
			out _);
		AssertColor(b, 50, 50, 255, 0, 0);
	}

	[Fact]
	public void SelectingAMissingObject_IsIgnored()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreatePen(5, 0, 0));
				w.Select(w.CreateBrush(0, Rgb(255, 0, 0)));
				w.Select(77);
				w.Rectangle(0, 0, 100, 100);
			},
			out WmfPlaybackReport report);
		AssertColor(b, 50, 50, 255, 0, 0);
		Assert.Equal(1, report.Count(WmfRecordType.SelectObject, WmfRecordStatus.Ignored));
	}

	[Theory]
	[InlineData(-1, 0, 0, 255)]
	[InlineData(-2, 255, 0, 0)]
	[InlineData(1, 255, 0, 0)]
	[InlineData(2, 0, 0, 255)]
	public void RestoreDC_RelativeAndAbsolute(int n, int r, int g, int b)
	{
		using Bitmap bitmap = Draw(
			w =>
			{
				w.Select(w.CreatePen(5, 0, 0));
				int red = w.CreateBrush(0, Rgb(255, 0, 0));
				int blue = w.CreateBrush(0, Rgb(0, 0, 255));
				int green = w.CreateBrush(0, Rgb(0, 255, 0));
				w.Select(red);
				w.SaveDC();
				w.Select(blue);
				w.SaveDC();
				w.Select(green);
				w.RestoreDC(n);
				w.Rectangle(0, 0, 100, 100);
			},
			out _);
		AssertColor(bitmap, 50, 50, r, g, b);
	}

	[Fact]
	public void RestoreDC_RestoresTheClipAndTheMapping()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreatePen(5, 0, 0));
				w.Select(w.CreateBrush(0, Rgb(255, 0, 0)));
				w.SaveDC();
				w.IntersectClipRect(0, 0, 10, 10);
				w.SetWindowExt(1000, 1000);
				w.RestoreDC(-1);
				w.Rectangle(0, 0, 100, 100);
			},
			out _);
		AssertColor(b, 90, 90, 255, 0, 0);
	}

	[Fact]
	public void RestoreDC_InvalidIsIgnored()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreatePen(5, 0, 0));
				w.Select(w.CreateBrush(0, Rgb(255, 0, 0)));
				w.RestoreDC(-3);
				w.RestoreDC(5);
				w.Rectangle(0, 0, 100, 100);
			},
			out WmfPlaybackReport report);
		AssertColor(b, 50, 50, 255, 0, 0);
		Assert.Equal(2, report.Count(WmfRecordType.RestoreDC, WmfRecordStatus.Ignored));
	}

	[Theory]
	[InlineData(1, false)]
	[InlineData(2, true)]
	public void HatchBrush_BackgroundFollowsTheBackgroundMode(int bkMode, bool opaque)
	{
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreatePen(5, 0, 0));
				w.SetBkMode(bkMode);
				w.SetBkColor(Rgb(255, 255, 0));
				w.Select(w.CreateBrush(2, Rgb(0, 0, 255), 4));
				w.Rectangle(0, 0, 100, 100);
			},
			out _);
		Rectangle inside = new(10, 10, 80, 80);
		Assert.True(Count(b, inside, c => c.B > 200 && c.R < 80) > 200);
		Assert.Equal(opaque, Count(b, inside, IsWhite) == 0);
		Assert.Equal(opaque, Count(b, inside, c => c.R > 200 && c.G > 200 && c.B < 80) > 200);
	}

	[Fact]
	public void NullBrush_LeavesTheInterior()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreateBrush(1, Rgb(255, 0, 0)));
				w.Rectangle(10, 10, 90, 90);
			},
			out _);
		AssertColor(b, 50, 50, 255, 255, 255);
	}

	[Fact]
	public void DibPatternBrush_TilesInDevicePixels()
	{
		byte[] dib = WmfWriter.Dib(8, 8, 24, (x, y) => (x < 4) == (y < 4) ? Rgb(255, 0, 0) : Rgb(0, 0, 255));
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreatePen(5, 0, 0));
				w.Select(w.DibCreatePatternBrush(dib));
				w.Rectangle(0, 0, 1000, 1000);
			},
			out WmfPlaybackReport report,
			new Rectangle(0, 0, 1000, 1000));
		Assert.Null(report.StopReason);
		AssertColor(b, 1, 1, 255, 0, 0);
		AssertColor(b, 5, 1, 0, 0, 255);
		AssertColor(b, 9, 1, 255, 0, 0);
		AssertColor(b, 5, 5, 255, 0, 0);
		AssertColor(b, 41, 45, 0, 0, 255);
	}

	[Fact]
	public void MonochromePatternBrush_UsesTheTextAndBackgroundColours()
	{
		byte[] rows = { 0xFF, 0, 0xFF, 0, 0xFF, 0, 0xFF, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreatePen(5, 0, 0));
				w.SetTextColor(Rgb(255, 0, 0));
				w.SetBkColor(Rgb(0, 0, 255));
				w.Select(w.CreatePatternBrush(8, 8, rows, 2));
				w.Rectangle(0, 0, 100, 100);
			},
			out WmfPlaybackReport report);
		Assert.Null(report.StopReason);
		AssertColor(b, 2, 1, 0, 0, 255);
		AssertColor(b, 2, 6, 255, 0, 0);
		AssertColor(b, 2, 9, 0, 0, 255);
	}

	[Fact]
	public void PaletteIndexColours_UseTheSelectedPalette()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreatePen(5, 0, 0));
				int palette = w.CreatePalette(Rgb(255, 0, 0), Rgb(0, 200, 0));
				w.SelectPalette(palette);
				w.Select(w.CreateBrush(0, 0x01000001));
				w.Rectangle(0, 0, 100, 100);
			},
			out _);
		AssertColor(b, 50, 50, 0, 200, 0);
	}
}
