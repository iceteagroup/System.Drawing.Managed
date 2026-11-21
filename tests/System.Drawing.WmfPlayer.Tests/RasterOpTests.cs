// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging.Metafiles.Wmf;
using Xunit;
using static System.Drawing.WmfPlayer.Tests.TestUtil;

namespace System.Drawing.WmfPlayer.Tests;

/// <summary>ROP2 codes and ternary raster operations. The frame is 0..100 logical units on 100 pixels.</summary>
public class RasterOpTests
{
	private static readonly Rectangle Frame = new(0, 0, 100, 100);

	private static Bitmap Draw(Action<WmfWriter> build, out WmfPlaybackReport report, Color? background = null)
	{
		WmfWriter w = new();
		build(w);
		(byte[] data, Imaging.Metafiles.WmfHeader header) = w.Build(Frame);
		Bitmap bitmap = new(100, 100);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(background ?? Color.White);
		report = Imaging.Metafiles.WmfPlayer.PlayWithReport(data, header, g, new RectangleF(0, 0, 100, 100));
		return bitmap;
	}

	/// <summary>Fills the left half with <paramref name="left"/>, then draws a rectangle over the middle with a ROP2.</summary>
	private static Bitmap Rop2(int rop2, int left, int brush)
	{
		return Draw(
			w =>
			{
				w.Select(w.CreatePen(5, 0, 0));
				w.Select(w.CreateBrush(0, left));
				w.Rectangle(0, 0, 50, 100);
				w.Select(w.CreateBrush(0, brush));
				w.SetROP2(rop2);
				w.Rectangle(25, 0, 75, 100);
			},
			out _);
	}

	[Theory]
	[InlineData(7, 0, 255, 255, 0, 0, 0)] // R2_XORPEN: red ^ white = cyan; white ^ white = black.
	[InlineData(6, 0, 255, 255, 0, 0, 0)] // R2_NOT: inverts the destination.
	[InlineData(9, 255, 0, 0, 255, 255, 255)] // R2_MASKPEN: red & white = red; white & white = white.
	[InlineData(15, 255, 255, 255, 255, 255, 255)] // R2_MERGEPEN: anything | white = white.
	[InlineData(1, 0, 0, 0, 0, 0, 0)] // R2_BLACK.
	[InlineData(16, 255, 255, 255, 255, 255, 255)] // R2_WHITE.
	[InlineData(11, 255, 0, 0, 255, 255, 255)] // R2_NOP.
	[InlineData(4, 0, 0, 0, 0, 0, 0)] // R2_NOTCOPYPEN: ~white = black.
	public void Rop2_WhiteBrushOverRedAndWhite(int rop2, int r1, int g1, int b1, int r2, int g2, int b2)
	{
		using Bitmap b = Rop2(rop2, Rgb(255, 0, 0), Rgb(255, 255, 255));
		AssertColor(b, 35, 50, r1, g1, b1, 2);
		AssertColor(b, 65, 50, r2, g2, b2, 2);
		AssertColor(b, 10, 50, 255, 0, 0, 2);
		AssertColor(b, 90, 50, 255, 255, 255, 2);
	}

	[Fact]
	public void Rop2_MaskAndMergeCombineColours()
	{
		using Bitmap mask = Rop2(9, Rgb(255, 255, 0), Rgb(0, 255, 255));
		AssertColor(mask, 35, 50, 0, 255, 0, 2);
		using Bitmap merge = Rop2(15, Rgb(255, 0, 0), Rgb(0, 0, 255));
		AssertColor(merge, 35, 50, 255, 0, 255, 2);
	}

	[Fact]
	public void Rop2_XorAppliesToPensToo()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreatePen(0x0200, 10, Rgb(255, 255, 255)));
				w.SetROP2(7);
				w.MoveTo(0, 50);
				w.LineTo(100, 50);
				w.MoveTo(50, 0);
				w.LineTo(50, 100);
			},
			out _);
		AssertColor(b, 20, 50, 0, 0, 0, 2);
		AssertColor(b, 50, 20, 0, 0, 0, 2);
		AssertColor(b, 50, 50, 255, 255, 255, 2);
	}

	/// <summary>A 4x4 DIB: <paramref name="inside"/> in the middle 2x2, <paramref name="outside"/> around it.</summary>
	private static byte[] Sprite(int inside, int outside)
		=> WmfWriter.Dib(4, 4, 24, (x, y) => x is 1 or 2 && y is 1 or 2 ? inside : outside);

	[Fact]
	public void MaskAndPaintIdiom_SrcAndThenSrcPaint()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreatePen(5, 0, 0));
				w.Select(w.CreateBrush(0, Rgb(0, 0, 255)));
				w.Rectangle(0, 0, 100, 100);
				w.StretchDib(0, 0, 100, 100, 0, 0, 4, 4, Sprite(0, 0xFFFFFF), 0x008800C6);
				w.StretchDib(0, 0, 100, 100, 0, 0, 4, 4, Sprite(Rgb(255, 0, 0), 0), 0x00EE0086);
			},
			out WmfPlaybackReport report);
		Assert.Empty(report.Warnings);
		AssertColor(b, 50, 50, 255, 0, 0, 2);
		AssertColor(b, 10, 10, 0, 0, 255, 2);
	}

	[Fact]
	public void MaskAndPaintIdiom_KeepsATransparentBackgroundTransparent()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.StretchDib(0, 0, 100, 100, 0, 0, 4, 4, Sprite(0, 0xFFFFFF), 0x008800C6);
				w.StretchDib(0, 0, 100, 100, 0, 0, 4, 4, Sprite(Rgb(255, 0, 0), 0), 0x00EE0086);
			},
			out _,
			Color.Transparent);
		Assert.Equal(255, b.GetPixel(50, 50).A);
		AssertColor(b, 50, 50, 255, 0, 0, 2);
		Assert.Equal(0, b.GetPixel(10, 10).A);
	}

	[Fact]
	public void SrcInvert_TwiceRestoresTheDestination()
	{
		byte[] sprite = Sprite(Rgb(10, 200, 30), Rgb(90, 0, 255));
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreatePen(5, 0, 0));
				w.Select(w.CreateBrush(0, Rgb(200, 100, 50)));
				w.Rectangle(0, 0, 100, 100);
				w.StretchDib(0, 0, 100, 100, 0, 0, 4, 4, sprite, 0x00660046);
				w.StretchDib(0, 0, 100, 100, 0, 0, 4, 4, sprite, 0x00660046);
			},
			out _);
		AssertColor(b, 50, 50, 200, 100, 50, 0);
		AssertColor(b, 10, 10, 200, 100, 50, 0);
	}

	[Theory]
	[InlineData(0x00330008u, 0, 255, 255)] // NOTSRCCOPY: ~red.
	[InlineData(0x00000042u, 0, 0, 0)] // BLACKNESS.
	[InlineData(0x00FF0062u, 255, 255, 255)] // WHITENESS.
	[InlineData(0x00C000CAu, 255, 0, 0)] // MERGECOPY: yellow brush & red.
	[InlineData(0x00BB0226u, 0, 255, 255)] // MERGEPAINT: ~red | green = cyan.
	[InlineData(0x00440328u, 255, 0, 0)] // SRCERASE: red & ~green(dest).
	[InlineData(0x00FB0A09u, 255, 255, 255)] // PATPAINT: yellow | ~red | dest.
	[InlineData(0x005A0049u, 255, 127, 0)] // PATINVERT: yellow ^ green(0,128,0).
	[InlineData(0x00550009u, 255, 127, 255)] // DSTINVERT.
	[InlineData(0x00F00021u, 255, 255, 0)] // PATCOPY.
	public void TernaryRops_OverGreen(uint rop, int r, int g, int b)
	{
		// Destination (0,128,0), source red, brush yellow.
		using Bitmap bitmap = Draw(
			w =>
			{
				w.Select(w.CreatePen(5, 0, 0));
				w.Select(w.CreateBrush(0, Rgb(0, 128, 0)));
				w.Rectangle(0, 0, 100, 100);
				w.Select(w.CreateBrush(0, Rgb(255, 255, 0)));
				w.StretchDib(20, 20, 60, 60, 0, 0, 4, 4, WmfWriter.Dib(4, 4, 24, (_, _) => Rgb(255, 0, 0)), rop);
			},
			out WmfPlaybackReport report);
		Assert.Empty(report.Warnings);
		AssertColor(bitmap, 50, 50, r, g, b, 2);
		AssertColor(bitmap, 10, 10, 0, 128, 0, 2);
	}

	[Fact]
	public void BlitWithoutBitmap_UsesThePattern()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.Select(w.CreateBrush(0, Rgb(255, 0, 0)));
				w.DibBitBlt(0, 0, 50, 100, 0, 0, null, 0x00F00021);
			},
			out WmfPlaybackReport report);
		Assert.Equal(1, report.Count(WmfRecordType.DibBitBlt, WmfRecordStatus.Played));
		AssertColor(b, 25, 50, 255, 0, 0, 0);
		AssertColor(b, 75, 50, 255, 255, 255, 0);
	}

	[Fact]
	public void PatBlt_DstInvert()
	{
		using Bitmap b = Draw(w => w.PatBlt(0, 0, 50, 100, 0x00550009), out _);
		AssertColor(b, 25, 50, 0, 0, 0, 0);
		AssertColor(b, 75, 50, 255, 255, 255, 0);
	}

	[Fact]
	public void RasterOps_TruthTables()
	{
		const int P = 0x0F0F0F, S = 0x00FFFF, D = 0x3333CC;
		Assert.Equal(S, WmfRasterOps.Ternary(0xCC, P, S, D));
		Assert.Equal(S & D, WmfRasterOps.Ternary(0x88, P, S, D));
		Assert.Equal((P & S) | (~P & D) & 0xFFFFFF, WmfRasterOps.Ternary(0xCA, P, S, D)); // DSPDxax-style "P ? S : D"
		Assert.Equal(~(P | S | D) & 0xFFFFFF, WmfRasterOps.Ternary(0x01, P, S, D));
		Assert.Equal(P ^ D, WmfRasterOps.Binary(7, P, D));
		Assert.Equal(~D & 0xFFFFFF, WmfRasterOps.Binary(6, P, D));
		Assert.Equal(D, WmfRasterOps.Binary(11, P, D));
		for (int code = 1; code <= 16; code++)
		{
			Assert.Equal(code is not (1 or 4 or 13 or 16), WmfRasterOps.Rop2UsesDestination(code));
		}

		Assert.False(WmfRasterOps.UsesDestination(0xCC));
		Assert.True(WmfRasterOps.UsesDestination(0x88));
		Assert.True(WmfRasterOps.UsesPattern(0xF0));
		Assert.False(WmfRasterOps.UsesSource(0xF0));
	}
}
