// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests.Pixels;

public class OperationsTests
{
	// The 16 RotateFlipType names and their values.
	public static IEnumerable<object[]> RotateFlipNames() => new[]
	{
		new object[] { "RotateNoneFlipNone", 0, 0, false }, new object[] { "Rotate90FlipNone", 1, 1, false },
		new object[] { "Rotate180FlipNone", 2, 2, false }, new object[] { "Rotate270FlipNone", 3, 3, false },
		new object[] { "RotateNoneFlipX", 4, 0, true }, new object[] { "Rotate90FlipX", 5, 1, true },
		new object[] { "Rotate180FlipX", 6, 2, true }, new object[] { "Rotate270FlipX", 7, 3, true },
		new object[] { "RotateNoneFlipY", 6, 0, null! }, new object[] { "Rotate90FlipY", 7, 1, null! },
		new object[] { "Rotate180FlipY", 4, 2, null! }, new object[] { "Rotate270FlipY", 5, 3, null! },
		new object[] { "RotateNoneFlipXY", 2, 0, "xy" }, new object[] { "Rotate90FlipXY", 3, 1, "xy" },
		new object[] { "Rotate180FlipXY", 0, 2, "xy" }, new object[] { "Rotate270FlipXY", 1, 3, "xy" },
	};

	public static IEnumerable<object[]> RotateFlipLayouts()
	{
		foreach (object[] n in RotateFlipNames())
		{
			foreach (int l in ConversionTests.AllLayouts)
			{
				yield return new object[] { n[0], n[1], n[2], n[3], l };
			}
		}
	}

	[Theory]
	[MemberData(nameof(RotateFlipLayouts))]
	public void RotateFlipMatchesDefinition(string name, int value, int quarterTurns, object flip, int layoutValue)
	{
		_ = name;
		PixelLayout layout = (PixelLayout)layoutValue;
		PixelBuffer src = Pattern(11, 5, layout);
		PixelBuffer dst = PixelOperations.RotateFlip(src, (RotateFlipKind)value);
		uint[,] expected = ReadAll(src);

		// Definition: rotate clockwise by quarter turns, then flip X, flip Y (null) or both ("xy").
		for (int i = 0; i < quarterTurns; i++)
		{
			expected = RotateClockwise(expected);
		}

		if (flip is true || flip is "xy")
		{
			expected = FlipX(expected);
		}

		if (flip == null || flip is "xy")
		{
			expected = FlipY(expected);
		}

		Assert.Equal(expected, ReadAll(dst));
		Assert.Equal(src.Palette, dst.Palette);
	}

	// Quarter turns move the pixels in tiles of 64 x 64: sizes below, at and across the tile edges.
	[Theory]
	[MemberData(nameof(ConversionTests.Layouts), MemberType = typeof(ConversionTests))]
	public void RotateFlipOfSizesAroundATileMatchesDefinition(int layoutValue)
	{
		PixelLayout layout = (PixelLayout)layoutValue;
		foreach ((int width, int height) in new[] { (64, 64), (65, 63), (150, 70), (1, 130), (130, 1), (129, 128) })
		{
			PixelBuffer src = Pattern(width, height, layout);
			uint[,] turned = ReadAll(src);
			for (int quarterTurns = 0; quarterTurns < 4; quarterTurns++)
			{
				// Values 0-3 are the quarter turns, 4-7 the same followed by a horizontal flip.
				Assert.Equal(turned, ReadAll(PixelOperations.RotateFlip(src, (RotateFlipKind)quarterTurns)));
				Assert.Equal(FlipX(turned), ReadAll(PixelOperations.RotateFlip(src, (RotateFlipKind)(quarterTurns + 4))));
				turned = RotateClockwise(turned);
			}
		}
	}

	[Theory]
	[MemberData(nameof(ConversionTests.Layouts), MemberType = typeof(ConversionTests))]
	public void SetPixelWritesWhatTheConverterWrites(int layoutValue)
	{
		PixelLayout layout = (PixelLayout)layoutValue;
		if (PixelLayoutInfo.IsIndexed(layout))
		{
			return;
		}

		uint[] colors = { 0xFF000000, 0xFFFFFFFF, 0x00000000, 0x00FFFFFF, 0x80FF8040, 0x01FFFFFF, 0xFE010203, 0x7F7F7F7F, 0xFF123456, 0x10203040, 0xC0FFEE11 };
		PixelBuffer actual = new PixelBuffer(colors.Length, 2, layout);
		PixelBuffer expected = new PixelBuffer(colors.Length, 2, layout);
		PixelConverter.FromArgb(colors, layout, expected.Row(1), 0, null);
		for (int x = 0; x < colors.Length; x++)
		{
			PixelOperations.SetPixel(actual, x, 1, colors[x]);
		}

		Assert.Equal(expected.Row(1).ToArray(), actual.Row(1).ToArray());
		Assert.Equal(expected.Row(0).ToArray(), actual.Row(0).ToArray());
	}

	[Fact]
	public void RotateFlipSwapsDimensionsAndResolution()
	{
		PixelBuffer src = new PixelBuffer(7, 3, PixelLayout.Format24bppRgb) { DpiX = 72, DpiY = 300 };
		PixelBuffer r = PixelOperations.RotateFlip(src, RotateFlipKind.Rotate90FlipNone);
		Assert.Equal((3, 7, 300f, 72f), (r.Width, r.Height, r.DpiX, r.DpiY));
		Assert.Throws<ArgumentOutOfRangeException>(() => PixelOperations.RotateFlip(src, (RotateFlipKind)8));
	}

	[Fact]
	public void FourQuarterTurnsAreIdentity()
	{
		PixelBuffer b = Pattern(13, 4, PixelLayout.Format4bppIndexed);
		PixelBuffer r = b;
		for (int i = 0; i < 4; i++)
		{
			r = PixelOperations.RotateFlip(r, RotateFlipKind.Rotate90FlipNone);
		}

		Assert.Equal(ReadAll(b), ReadAll(r));
	}

	[Theory]
	[MemberData(nameof(ConversionTests.Layouts), MemberType = typeof(ConversionTests))]
	public void GetPixelReadsEachLayout(int layoutValue)
	{
		PixelLayout layout = (PixelLayout)layoutValue;
		PixelBuffer b = Pattern(5, 2, layout);
		uint[] row = new uint[5];
		PixelConverter.ToArgb(layout, b.Row(1), 0, b.PaletteSpan, row);
		for (int x = 0; x < 5; x++)
		{
			Assert.Equal(row[x], PixelOperations.GetPixel(b, x, 1));
		}

		Assert.Throws<ArgumentOutOfRangeException>(() => PixelOperations.GetPixel(b, 5, 0));
		Assert.Throws<ArgumentOutOfRangeException>(() => PixelOperations.GetPixel(b, 0, -1));
	}

	[Theory]
	[MemberData(nameof(ConversionTests.Layouts), MemberType = typeof(ConversionTests))]
	public void SetPixelThrowsOnIndexedOnly(int layoutValue)
	{
		PixelLayout layout = (PixelLayout)layoutValue;
		PixelBuffer b = new PixelBuffer(3, 3, layout);
		if (PixelLayoutInfo.IsIndexed(layout))
		{
			Assert.Throws<InvalidOperationException>(() => PixelOperations.SetPixel(b, 1, 1, 0xFFFFFFFF));
			return;
		}

		PixelOperations.SetPixel(b, 1, 2, 0xFFFFFFFF);
		Assert.Equal(0xFFFFFFFFu, PixelOperations.GetPixel(b, 1, 2));
		Assert.Throws<ArgumentOutOfRangeException>(() => PixelOperations.SetPixel(b, 3, 0, 0));
	}

	[Fact]
	public void SetPixelOnPremultipliedStoresPremultiplied()
	{
		PixelBuffer b = new PixelBuffer(1, 1, PixelLayout.Format32bppPArgb);
		PixelOperations.SetPixel(b, 0, 0, 0x80FF8040);
		Assert.Equal(new byte[] { 0x20, 0x40, 0x80, 0x80 }, b.Data);
		Assert.Equal(0x80FF7F3Fu, PixelOperations.GetPixel(b, 0, 0)); // truncated like GDI+
	}

	[Fact]
	public void MakeTransparentKeysRgbAndReturnsArgb()
	{
		PixelBuffer b = new PixelBuffer(3, 1, PixelLayout.Format24bppRgb);
		b.Row(0)[0] = 0x10;
		b.Row(0)[3] = 0x20;
		PixelBuffer t = PixelOperations.MakeTransparent(b, 0xFF000010);
		Assert.Equal(PixelLayout.Format32bppArgb, t.Layout);
		Assert.Equal(0u, PixelOperations.GetPixel(t, 0, 0));
		Assert.Equal(0xFF000020u, PixelOperations.GetPixel(t, 1, 0));
		Assert.Equal(0xFF000000u, PixelOperations.GetPixel(t, 2, 0));
		Assert.Equal(0xFF000010u, PixelOperations.DefaultTransparentColor(b));
	}

	[Fact]
	public void CloneCopiesRectangleAndConverts()
	{
		PixelBuffer b = Pattern(6, 4, PixelLayout.Format32bppArgb);
		PixelBuffer c = PixelOperations.Clone(b, new Rectangle(2, 1, 3, 2), PixelLayout.Format32bppPArgb);
		Assert.Equal((3, 2, PixelLayout.Format32bppPArgb), (c.Width, c.Height, c.Layout));
		for (int y = 0; y < 2; y++)
		{
			for (int x = 0; x < 3; x++)
			{
				uint expected = ColorMath.Unpremultiply(ColorMath.Premultiply(PixelOperations.GetPixel(b, x + 2, y + 1)));
				Assert.Equal(expected, PixelOperations.GetPixel(c, x, y));
			}
		}

		PixelBuffer same = PixelOperations.Clone(b, new Rectangle(0, 0, 6, 4), PixelLayout.Undefined);
		Assert.True(b.Span.SequenceEqual(same.Span));
	}

	[Fact]
	public void CloneIndexedKeepsIndicesAndPalette()
	{
		PixelBuffer b = Pattern(9, 2, PixelLayout.Format1bppIndexed);
		b.Palette = new[] { 0xFFFF0000u, 0xFF00FF00u };
		PixelBuffer c = PixelOperations.Clone(b, new Rectangle(3, 0, 5, 2), PixelLayout.Format1bppIndexed);
		Assert.Equal(b.Palette, c.Palette);
		for (int x = 0; x < 5; x++)
		{
			Assert.Equal(PixelOperations.GetPixel(b, x + 3, 1), PixelOperations.GetPixel(c, x, 1));
		}

		PixelBuffer to8 = PixelOperations.ConvertTo(b, PixelLayout.Format8bppIndexed);
		Assert.Equal(Palettes.CreateDefault(PixelLayout.Format8bppIndexed), to8.Palette);
		Assert.Equal(PixelOperations.GetPixel(b, 0, 0), PixelOperations.GetPixel(to8, 0, 0)); // pure red/green are in the cube
	}

	[Theory]
	[InlineData(-1, 0, 2, 2)]
	[InlineData(0, 0, 7, 1)]
	[InlineData(0, 0, 0, 1)]
	[InlineData(5, 3, 2, 2)]
	public void CloneRejectsBadRectangle(int x, int y, int w, int h)
	{
		PixelBuffer b = new PixelBuffer(6, 4, PixelLayout.Format32bppArgb);
		Assert.Throws<ArgumentException>(() => PixelOperations.Clone(b, new Rectangle(x, y, w, h), PixelLayout.Format24bppRgb));
	}

	[Theory]
	[MemberData(nameof(ConversionTests.Layouts), MemberType = typeof(ConversionTests))]
	public void ClearFillsEveryPixel(int layoutValue)
	{
		PixelLayout layout = (PixelLayout)layoutValue;
		PixelBuffer b = new PixelBuffer(13, 3, layout);
		PixelOperations.Clear(b, 0xFFFF0000);
		uint expected = PixelLayoutInfo.IsIndexed(layout) ? b.Palette![new PaletteMapper(b.Palette).Map(0xFFFF0000)] : PixelOperations.GetPixel(b, 0, 0);
		for (int y = 0; y < 3; y++)
		{
			for (int x = 0; x < 13; x++)
			{
				Assert.Equal(expected, PixelOperations.GetPixel(b, x, y));
			}
		}

		if (layout != PixelLayout.Format16bppGrayScale && layout != PixelLayout.Format1bppIndexed)
		{
			Assert.Equal(0xFFFF0000u, expected);
		}
	}

	internal static PixelBuffer Pattern(int w, int h, PixelLayout layout)
	{
		PixelBuffer b = new PixelBuffer(w, h, layout);
		Random r = new Random(w * h);
		r.NextBytes(b.Span);
		return b;
	}

	internal static uint[,] ReadAll(PixelBuffer b)
	{
		uint[,] a = new uint[b.Height, b.Width];
		for (int y = 0; y < b.Height; y++)
		{
			for (int x = 0; x < b.Width; x++)
			{
				a[y, x] = PixelOperations.GetPixel(b, x, y);
			}
		}

		return a;
	}

	private static uint[,] RotateClockwise(uint[,] a)
	{
		int h = a.GetLength(0);
		int w = a.GetLength(1);
		uint[,] r = new uint[w, h];
		for (int y = 0; y < h; y++)
		{
			for (int x = 0; x < w; x++)
			{
				r[x, h - 1 - y] = a[y, x];
			}
		}

		return r;
	}

	private static uint[,] FlipX(uint[,] a)
	{
		int h = a.GetLength(0);
		int w = a.GetLength(1);
		uint[,] r = new uint[h, w];
		for (int y = 0; y < h; y++)
		{
			for (int x = 0; x < w; x++)
			{
				r[y, w - 1 - x] = a[y, x];
			}
		}

		return r;
	}

	private static uint[,] FlipY(uint[,] a)
	{
		int h = a.GetLength(0);
		int w = a.GetLength(1);
		uint[,] r = new uint[h, w];
		for (int y = 0; y < h; y++)
		{
			for (int x = 0; x < w; x++)
			{
				r[h - 1 - y, x] = a[y, x];
			}
		}

		return r;
	}
}
