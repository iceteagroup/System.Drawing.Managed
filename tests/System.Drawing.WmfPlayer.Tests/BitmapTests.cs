// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Drawing.Imaging.Metafiles.Wmf;
using Xunit;
using static System.Drawing.WmfPlayer.Tests.TestUtil;

namespace System.Drawing.WmfPlayer.Tests;

/// <summary>Bitmap records and DIB variants. The frame is 0..100 logical units on 100 pixels.</summary>
public class BitmapTests
{
	private static readonly Rectangle Frame = new(0, 0, 100, 100);
	private static readonly int Red = Rgb(255, 0, 0), Green = Rgb(0, 255, 0), Blue = Rgb(0, 0, 255), Yellow = Rgb(255, 255, 0);

	private static Bitmap Draw(Action<WmfWriter> build, out WmfPlaybackReport report)
	{
		WmfWriter w = new();
		build(w);
		return Render(w, Frame, 100, 100, out report);
	}

	/// <summary>The colours of the four quadrants: red, green / blue, yellow.</summary>
	private static int Quadrant(int x, int y, int size) => (x < size / 2, y < size / 2) switch
	{
		(true, true) => Red,
		(false, true) => Green,
		(true, false) => Blue,
		_ => Yellow,
	};

	private static void AssertQuadrants(Bitmap b, int tolerance = 10)
	{
		AssertColor(b, 25, 25, 255, 0, 0, tolerance);
		AssertColor(b, 75, 25, 0, 255, 0, tolerance);
		AssertColor(b, 25, 75, 0, 0, 255, tolerance);
		AssertColor(b, 75, 75, 255, 255, 0, tolerance);
	}

	public static IEnumerable<object[]> Dibs()
	{
		int[] palette = { Red, Green, Blue, Yellow };
		int Index(int x, int y) => Array.IndexOf(palette, Quadrant(x, y, 4));
		yield return new object[] { "24bpp", WmfWriter.Dib(4, 4, 24, (x, y) => Quadrant(x, y, 4)) };
		yield return new object[] { "32bpp", WmfWriter.Dib(4, 4, 32, (x, y) => Quadrant(x, y, 4)) };
		yield return new object[] { "top-down", WmfWriter.Dib(4, 4, 24, (x, y) => Quadrant(x, y, 4), topDown: true) };
		yield return new object[] { "8bpp", WmfWriter.Dib(4, 4, 8, Index, palette) };
		yield return new object[] { "4bpp", WmfWriter.Dib(4, 4, 4, Index, palette) };
		yield return new object[] { "1bpp", WmfWriter.Dib(4, 4, 1, (x, y) => Quadrant(x, y, 4) == Red ? 0 : 1, new[] { Red, Blue }) };
		yield return new object[] { "core", WmfWriter.CoreDib(4, 4, 8, Index, palette) };
		yield return new object[] { "565", WmfWriter.Dib565(4, 4, (x, y) => Quadrant(x, y, 4)) };

		// RLE8, bottom-up rows: "2 x blue, 2 x yellow" twice, then "2 x red, 2 x green" twice.
		byte[] rle8 = { 2, 2, 2, 3, 0, 0, 2, 2, 2, 3, 0, 0, 2, 0, 2, 1, 0, 0, 0, 4, 0, 0, 1, 1, 0, 1 };
		yield return new object[] { "rle8", WmfWriter.Rle8Dib(4, 4, palette, rle8) };
		byte[] rle4 = { 2, 0x22, 2, 0x33, 0, 0, 2, 0x22, 2, 0x33, 0, 0, 2, 0x00, 2, 0x11, 0, 0, 2, 0x00, 2, 0x11, 0, 1 };
		yield return new object[] { "rle4", WmfWriter.Rle4Dib(4, 4, palette, rle4) };
	}

	[Theory]
	[MemberData(nameof(Dibs))]
	public void StretchDib_DecodesTheDibVariants(string name, byte[] dib)
	{
		using Bitmap b = Draw(w => w.StretchDib(0, 0, 100, 100, 0, 0, 4, 4, dib), out WmfPlaybackReport report);
		Assert.True(report.Count(WmfRecordType.StretchDib, WmfRecordStatus.Played) == 1, name + ": " + string.Join("; ", report.Warnings));
		if (name == "1bpp")
		{
			AssertColor(b, 25, 25, 255, 0, 0, 10);
			AssertColor(b, 75, 75, 0, 0, 255, 10);
			return;
		}

		AssertQuadrants(b);
	}

	[Fact]
	public void StretchDib_PngBits()
	{
		using Bitmap source = new(4, 4);
		for (int y = 0; y < 4; y++)
		{
			for (int x = 0; x < 4; x++)
			{
				int c = Quadrant(x, y, 4);
				source.SetPixel(x, y, Color.FromArgb(c & 0xFF, (c >> 8) & 0xFF, (c >> 16) & 0xFF));
			}
		}

		using MemoryStream png = new();
		source.Save(png, ImageFormat.Png);
		using Bitmap b = Draw(w => w.StretchDib(0, 0, 100, 100, 0, 0, 4, 4, WmfWriter.PngDib(4, 4, png.ToArray())), out _);
		AssertQuadrants(b);
	}

	[Fact]
	public void StretchDib_PaletteColoursIndexTheSelectedPalette()
	{
		// DIB_PAL_COLORS: the colour table holds 16-bit indexes into the logical palette.
		byte[] dib = WmfWriter.Dib(4, 4, 8, (x, y) => x < 2 ? 0 : 1, new[] { 0x00010000, 0 });
		using Bitmap b = Draw(
			w =>
			{
				w.SelectPalette(w.CreatePalette(Red, Green));
				w.StretchDib(0, 0, 100, 100, 0, 0, 4, 4, dib, colorUsage: 1);
			},
			out _);
		AssertColor(b, 25, 50, 0, 255, 0, 10);
		AssertColor(b, 75, 50, 255, 0, 0, 10);
	}

	[Fact]
	public void StretchDib_SourceRectangleOfABottomUpDibStartsAtTheBottom()
	{
		byte[] dib = WmfWriter.Dib(4, 4, 24, (x, y) => Quadrant(x, y, 4));
		using Bitmap b = Draw(w => w.StretchDib(0, 0, 100, 100, 0, 0, 2, 2, dib), out _);
		AssertColor(b, 50, 50, 0, 0, 255, 10);
	}

	[Fact]
	public void DibStretchBlt_SourceRectangleStartsAtTheTop()
	{
		byte[] dib = WmfWriter.Dib(4, 4, 24, (x, y) => Quadrant(x, y, 4));
		using Bitmap b = Draw(w => w.DibStretchBlt(0, 0, 100, 100, 2, 0, 2, 2, dib), out _);
		AssertColor(b, 50, 50, 0, 255, 0, 10);
	}

	[Fact]
	public void DibBitBlt_CopiesOneToOne()
	{
		byte[] dib = WmfWriter.Dib(100, 100, 24, (x, y) => Quadrant(x, y, 100));
		using Bitmap b = Draw(w => w.DibBitBlt(0, 0, 100, 100, 0, 0, dib), out _);
		AssertQuadrants(b, 0);
	}

	[Fact]
	public void BitBlt_MonochromeBitmapTakesTheTextAndBackgroundColours()
	{
		byte[] bitmap = WmfWriter.Bitmap16(4, 4, 1, (x, y) => x < 2 ? 0 : 1);
		using Bitmap b = Draw(
			w =>
			{
				w.SetTextColor(Red);
				w.SetBkColor(Blue);
				w.StretchBlt(0, 0, 100, 100, 0, 0, 4, 4, bitmap);
			},
			out WmfPlaybackReport report);
		Assert.Equal(1, report.Count(WmfRecordType.StretchBlt, WmfRecordStatus.Played));
		AssertColor(b, 25, 50, 255, 0, 0, 10);
		AssertColor(b, 75, 50, 0, 0, 255, 10);
	}

	[Fact]
	public void BitBlt_ColourBitmap16()
	{
		byte[] bitmap = WmfWriter.Bitmap16(100, 100, 24, (x, y) => Quadrant(x, y, 100));
		using Bitmap b = Draw(w => w.BitBlt(0, 0, 100, 100, 0, 0, bitmap), out _);
		AssertQuadrants(b, 0);
	}

	[Fact]
	public void SetDibToDev_CopiesTheDib()
	{
		byte[] dib = WmfWriter.Dib(4, 4, 24, (x, y) => Quadrant(x, y, 4));
		using Bitmap b = Draw(
			w =>
			{
				w.SetWindowExt(4, 4);
				w.SetDibToDev(0, 0, 4, 4, 0, 0, 0, 4, dib);
			},
			out WmfPlaybackReport report);
		Assert.Equal(1, report.Count(WmfRecordType.SetDibToDev, WmfRecordStatus.Played));
		AssertQuadrants(b);
	}

	[Fact]
	public void NegativeDestinationWidth_Mirrors()
	{
		byte[] dib = WmfWriter.Dib(4, 4, 24, (x, y) => Quadrant(x, y, 4));
		using Bitmap b = Draw(w => w.StretchDib(100, 0, -100, 100, 0, 0, 4, 4, dib), out _);
		AssertColor(b, 25, 25, 0, 255, 0, 10);
		AssertColor(b, 75, 25, 255, 0, 0, 10);
	}

	[Theory]
	[InlineData(3, false)]
	[InlineData(4, true)]
	public void StretchBltMode_HalftoneSmooths(int mode, bool smooth)
	{
		byte[] dib = WmfWriter.Dib(2, 1, 24, (x, y) => x == 0 ? Rgb(0, 0, 0) : Rgb(255, 255, 255));
		using Bitmap b = Draw(
			w =>
			{
				w.SetStretchBltMode(mode);
				w.StretchDib(0, 0, 100, 100, 0, 0, 2, 1, dib);
			},
			out _);
		int grey = Count(b, new Rectangle(0, 50, 100, 1), c => c.R is > 30 and < 225);
		Assert.Equal(smooth, grey > 10);
		AssertColor(b, 2, 50, 0, 0, 0, 10);
		AssertColor(b, 97, 50, 255, 255, 255, 10);
	}

	[Fact]
	public void MalformedDib_IsSkipped()
	{
		using Bitmap b = Draw(
			w =>
			{
				w.StretchDib(0, 0, 100, 100, 0, 0, 4, 4, new byte[] { 40, 0, 0, 0, 1, 2, 3 });
				w.StretchDib(0, 0, 100, 100, 0, 0, 4, 4, BitConverter.GetBytes(40).Concat(BitConverter.GetBytes(100000)).Concat(BitConverter.GetBytes(100000)).Concat(new byte[28]).ToArray());
				w.Select(w.CreateBrush(0, Red));
				w.Rectangle(40, 40, 60, 60);
			},
			out WmfPlaybackReport report);
		Assert.Equal(2, report.Count(WmfRecordType.StretchDib, WmfRecordStatus.Ignored));
		AssertColor(b, 50, 50, 255, 0, 0);
	}
}
