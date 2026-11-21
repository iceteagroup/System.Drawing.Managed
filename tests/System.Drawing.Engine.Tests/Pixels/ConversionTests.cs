// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests.Pixels;

public class ConversionTests
{
	public static readonly int[] AllLayouts =
	{
		(int)PixelLayout.Format1bppIndexed, (int)PixelLayout.Format4bppIndexed, (int)PixelLayout.Format8bppIndexed,
		(int)PixelLayout.Format16bppGrayScale, (int)PixelLayout.Format16bppRgb555, (int)PixelLayout.Format16bppRgb565,
		(int)PixelLayout.Format16bppArgb1555, (int)PixelLayout.Format24bppRgb, (int)PixelLayout.Format32bppRgb,
		(int)PixelLayout.Format32bppArgb, (int)PixelLayout.Format32bppPArgb, (int)PixelLayout.Format48bppRgb,
		(int)PixelLayout.Format64bppArgb, (int)PixelLayout.Format64bppPArgb,
	};

	public static IEnumerable<object[]> Layouts() => AllLayouts.Select(l => new object[] { l });

	public static IEnumerable<object[]> LayoutPairs() =>
		from a in AllLayouts from b in AllLayouts select new object[] { a, b };

	[Theory]
	[InlineData(new byte[] { 0xFF, 0x7F }, 0xFFFFFFFFu)]
	[InlineData(new byte[] { 0x00, 0x7C }, 0xFFFF0000u)]
	[InlineData(new byte[] { 0x00, 0x40 }, 0xFF840000u)] // r = 16 → (16 << 3) | (16 >> 2) = 0x84
	[InlineData(new byte[] { 0x1F, 0x00 }, 0xFF0000FFu)]
	[InlineData(new byte[] { 0x01, 0x00 }, 0xFF000008u)] // b = 1 → 8 | 0 = 8
	[InlineData(new byte[] { 0xFF, 0xFF }, 0xFFFFFFFFu)] // the unused top bit is ignored
	public void Rgb555ReadsByBitReplication(byte[] bytes, uint expected)
	{
		Assert.Equal(expected, Read(PixelLayout.Format16bppRgb555, bytes));
	}

	[Theory]
	[InlineData(new byte[] { 0x00, 0xF8 }, 0xFFFF0000u)]
	[InlineData(new byte[] { 0xE0, 0x07 }, 0xFF00FF00u)]
	[InlineData(new byte[] { 0x00, 0x04 }, 0xFF008200u)] // g = 32 → (32 << 2) | (32 >> 4) = 130
	[InlineData(new byte[] { 0x1F, 0x00 }, 0xFF0000FFu)]
	public void Rgb565ReadsByBitReplication(byte[] bytes, uint expected)
	{
		Assert.Equal(expected, Read(PixelLayout.Format16bppRgb565, bytes));
	}

	[Theory]
	[InlineData(new byte[] { 0x1F, 0x80 }, 0xFF0000FFu)]
	[InlineData(new byte[] { 0x1F, 0x00 }, 0x000000FFu)]
	[InlineData(new byte[] { 0x00, 0xFC }, 0xFFFF0000u)]
	public void Argb1555ReadsAlphaBit(byte[] bytes, uint expected)
	{
		Assert.Equal(expected, Read(PixelLayout.Format16bppArgb1555, bytes));
	}

	[Theory]
	[InlineData(0xFFFF0000u, new byte[] { 0x00, 0x7C })]
	[InlineData(0xFF0000FFu, new byte[] { 0x1F, 0x00 })]
	[InlineData(0xFF8C8C8Cu, new byte[] { 0x31, 0x46 })] // 0x8C >> 3 = 17: 17 << 10 | 17 << 5 | 17 = 0x4631
	public void Rgb555WritesByTruncation(uint argb, byte[] expected)
	{
		Assert.Equal(expected, Write(PixelLayout.Format16bppRgb555, argb));
	}

	[Theory]
	[InlineData(0xFF00FF00u, new byte[] { 0xE0, 0x07 })]
	[InlineData(0xFF0C0C0Cu, new byte[] { 0x61, 0x08 })] // r = b = 1, g = 3: 1 << 11 | 3 << 5 | 1 = 0x0861
	public void Rgb565WritesByTruncation(uint argb, byte[] expected)
	{
		Assert.Equal(expected, Write(PixelLayout.Format16bppRgb565, argb));
	}

	[Theory]
	[InlineData(0x80FF0000u, new byte[] { 0x00, 0xFC })]
	[InlineData(0x7FFF0000u, new byte[] { 0x00, 0x7C })]
	public void Argb1555WritesAlphaBitFromHalf(uint argb, byte[] expected)
	{
		Assert.Equal(expected, Write(PixelLayout.Format16bppArgb1555, argb));
	}

	[Fact]
	public void TwentyFourAndThirtyTwoBitByteOrderIsBgr()
	{
		Assert.Equal(0xFF030201u, Read(PixelLayout.Format24bppRgb, new byte[] { 1, 2, 3 }));
		Assert.Equal(0xFF030201u, Read(PixelLayout.Format32bppRgb, new byte[] { 1, 2, 3, 0 }));
		Assert.Equal(0x04030201u, Read(PixelLayout.Format32bppArgb, new byte[] { 1, 2, 3, 4 }));
		Assert.Equal(new byte[] { 1, 2, 3 }, Write(PixelLayout.Format24bppRgb, 0x00030201));
		Assert.Equal(new byte[] { 1, 2, 3, 0x80 }, Write(PixelLayout.Format32bppRgb, 0x80030201)); // GDI+ keeps the byte
		Assert.Equal(new byte[] { 1, 2, 3, 4 }, Write(PixelLayout.Format32bppArgb, 0x04030201));
	}

	[Fact]
	public void PremultipliedRoundsToNearest()
	{
		// a = 128: r = 255·128/255 = 128, g = 128·128/255 = 64.25 → 64, b = 64·128/255 = 32.1 → 32.
		Assert.Equal(new byte[] { 0x20, 0x40, 0x80, 0x80 }, Write(PixelLayout.Format32bppPArgb, 0x80FF8040));

		// Back, truncated like GDI+ (goldens): 128·255/128 = 255, 64·255/128 = 127.5 → 127, 32·255/128 = 63.75 → 63.
		Assert.Equal(0x80FF7F3Fu, Read(PixelLayout.Format32bppPArgb, new byte[] { 0x20, 0x40, 0x80, 0x80 }));
		Assert.Equal(0u, Read(PixelLayout.Format32bppPArgb, new byte[] { 0x10, 0x20, 0x30, 0x00 }));
		Assert.Equal(new byte[] { 0, 0, 0, 0 }, Write(PixelLayout.Format32bppPArgb, 0x00FFFFFF));
	}

	[Fact]
	public void UnpremultiplyMatchesReferenceForEveryPair()
	{
		for (uint a = 0; a < 256; a++)
		{
			for (uint c = 0; c <= a; c++)
			{
				uint p = (a << 24) | (c << 16) | (c << 8) | c;
				uint u = ColorMath.Unpremultiply(p);
				Assert.Equal(ColorMath.UnpremultiplyReference(c, a), (u >> 16) & 0xFF);
			}
		}
	}

	[Fact]
	public void PremultiplyMatchesRoundedDivisionForEveryPair()
	{
		for (uint a = 0; a < 256; a++)
		{
			for (uint c = 0; c < 256; c++)
			{
				Assert.Equal((uint)Math.Round(c * a / 255.0, MidpointRounding.AwayFromZero), ColorMath.MulDiv255(c, a));
			}
		}
	}

	[Fact]
	public void VectorPremultiplyMatchesScalarForEveryPair()
	{
		uint[] all = new uint[256 * 256];
		for (uint a = 0; a < 256; a++)
		{
			for (uint c = 0; c < 256; c++)
			{
				all[(a << 8) | c] = (a << 24) | (c << 16) | ((255 - c) << 8) | (c ^ 0x5A);
			}
		}

		uint[] expected = all.Select(ColorMath.Premultiply).ToArray();
		PixelConverter.PremultiplyInPlace(all);
		Assert.Equal(expected, all);
	}

	[Fact]
	public void VectorUnpremultiplyMatchesScalarForEveryPair()
	{
		uint[] all = new uint[256 * 256];
		for (uint a = 0; a < 256; a++)
		{
			for (uint c = 0; c < 256; c++)
			{
				// Includes colour > alpha (malformed premultiplied data) and every channel position.
				all[(a << 8) | c] = (a << 24) | (c << 16) | ((c * 7 & 0xFF) << 8) | (255 - c);
			}
		}

		uint[] expected = all.Select(ColorMath.Unpremultiply).ToArray();
		uint[] actual = new uint[all.Length];
		PixelConverter.Unpremultiply(all, actual);
		Assert.Equal(expected, actual);
	}

	[Fact]
	public void PremultiplyThenUnpremultiplyDriftsAtMostOneStep()
	{
		// GDI+ rounds the premultiplication and truncates the division (goldens), so a round trip can lose one step.
		for (uint a = 1; a < 256; a++)
		{
			for (uint c = 0; c < 256; c++)
			{
				uint once = ColorMath.Unpremultiply(ColorMath.Premultiply((a << 24) | (c << 16)));
				uint twice = ColorMath.Unpremultiply(ColorMath.Premultiply(once));
				Assert.InRange((int)((once >> 16) & 0xFF) - (int)((twice >> 16) & 0xFF), 0, 1);
			}
		}
	}

	[Fact]
	public void GrayScale16ReadsAndWritesLuminance()
	{
		Assert.Equal(0xFFFFFFFFu, Read(PixelLayout.Format16bppGrayScale, new byte[] { 0xFF, 0xFF }));
		Assert.Equal(0xFF808080u, Read(PixelLayout.Format16bppGrayScale, new byte[] { 0x80, 0x80 }));

		// Red: (299·255 + 500) / 1000 = 76 → 76·257 = 19532 = 0x4C4C.
		Assert.Equal(new byte[] { 0x4C, 0x4C }, Write(PixelLayout.Format16bppGrayScale, 0xFFFF0000));
	}

	[Fact]
	public void WideFormatsAreLinearOn8192Scale()
	{
		// 128 → ((128/255 + 0.055)/1.055)^2.4 = 0.21586 → 1768.3 → 1768 = 0x06E8.
		Assert.Equal(new byte[] { 0xE8, 0x06, 0x00, 0x00, 0x00, 0x20 }, Write(PixelLayout.Format48bppRgb, 0xFFFF0080));

		// 64bpp ARGB: alpha 128 → 128·8192/255 = 4112.06 → 4112 = 0x1010.
		Assert.Equal(new byte[] { 0, 0x20, 0, 0, 0, 0, 0x10, 0x10 }, Write(PixelLayout.Format64bppArgb, 0x800000FF));

		// 64bpp PARGB: blue 8192 · 4112 / 8192 = 4112.
		Assert.Equal(new byte[] { 0x10, 0x10, 0, 0, 0, 0, 0x10, 0x10 }, Write(PixelLayout.Format64bppPArgb, 0x800000FF));

		Assert.Equal(0xFFFFFFFFu, Read(PixelLayout.Format48bppRgb, new byte[] { 0, 0x20, 0, 0x20, 0, 0x20 }));

		// Values above 8192 clamp; the samples are signed, so 0x8000 and above read as 0 (GDI+ goldens).
		Assert.Equal(0xFFFFFFFFu, Read(PixelLayout.Format48bppRgb, new byte[] { 0xFF, 0x7F, 0xFF, 0x7F, 0xFF, 0x7F }));
		Assert.Equal(0xFF000000u, Read(PixelLayout.Format48bppRgb, new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF }));
	}

	[Theory]
	// Pixels of the corpus case bitmap/lockbits-write-as-64bpp-pargb (GDI+ goldens). Words: B, G, R, A (signed).
	[InlineData(12299, 31317, -15201, 3817, 0x76007DFFu)] // G: 31317·8192/3817 = 67212 wraps to 1676 → 125
	[InlineData(14355, -32163, -13145, 5873, 0xB600FFFFu)] // G: -44862 wraps to 20674 → 255
	[InlineData(28747, -17771, 1247, 20009, 0xFF6D00FFu)] // alpha above 8192: no division
	[InlineData(-12117, 6901, 25663, -20855, 0x00FFEC00u)] // negative alpha: no division, alpha 0
	[InlineData(-1837, 16925, -29593, -10575, 0x0000FF00u)]
	[InlineData(4112, 4112, 0, 4112, 0x7F00FFFFu)] // in range: unchanged (alpha 4112·255 >> 13 = 127)
	public void Pargb64ReadsSignedWithWrappingDivision(int b, int g, int r, int a, uint expected)
	{
		byte[] bytes = new byte[8];
		int[] words = { b, g, r, a };
		for (int i = 0; i < 4; i++)
		{
			bytes[i * 2] = (byte)words[i];
			bytes[(i * 2) + 1] = (byte)(words[i] >> 8);
		}

		Assert.Equal(expected, Read(PixelLayout.Format64bppPArgb, bytes));
	}

	[Fact]
	public void SrgbToLinearRoundTripsEveryByte()
	{
		for (uint i = 0; i < 256; i++)
		{
			Assert.Equal(i, (uint)ColorMath.FromLinear(ColorMath.ToLinear(i)));
			// GDI+ truncates both alpha conversions (goldens: 237 → 7613, 200 → 6425 → 199).
			Assert.InRange((int)i - (int)ColorMath.AlphaFromWide(ColorMath.AlphaToWide(i)), 0, 1);
		}

		Assert.Equal(0, ColorMath.ToLinear(0));
		Assert.Equal(8192, ColorMath.ToLinear(255));
	}

	[Fact]
	public void IndexedReadsMostSignificantBitsFirst()
	{
		uint[] bw = { 0xFF000000, 0xFFFFFFFF };
		uint[] dest = new uint[4];
		PixelConverter.ToArgb(PixelLayout.Format1bppIndexed, new byte[] { 0b1010_0000 }, 0, bw, dest);
		Assert.Equal(new[] { 0xFFFFFFFFu, 0xFF000000u, 0xFFFFFFFFu, 0xFF000000u }, dest);

		uint[] pal = Palettes.CreateDefault(PixelLayout.Format4bppIndexed);
		uint[] two = new uint[2];
		PixelConverter.ToArgb(PixelLayout.Format4bppIndexed, new byte[] { 0x1F }, 0, pal, two);
		Assert.Equal(new[] { pal[1], pal[15] }, two);

		// Starting at an odd pixel.
		uint[] one = new uint[1];
		PixelConverter.ToArgb(PixelLayout.Format4bppIndexed, new byte[] { 0x1F, 0x90 }, 2, pal, one);
		Assert.Equal(pal[9], one[0]);
	}

	[Fact]
	public void IndexPastShortPaletteReadsOpaqueBlack()
	{
		uint[] dest = new uint[1];
		PixelConverter.ToArgb(PixelLayout.Format8bppIndexed, new byte[] { 200 }, 0, new uint[] { 0xFFFFFFFF }, dest);
		Assert.Equal(0xFF000000u, dest[0]);
	}

	[Fact]
	public void IndexedWritesNearestEntry()
	{
		PaletteMapper m = new PaletteMapper(new uint[] { 0xFF000000, 0xFFFFFFFF });
		byte[] row = new byte[1];
		PixelConverter.FromArgb(new[] { 0xFF808080u, 0xFF7F7F7Fu, 0xFFFFFFFFu }, PixelLayout.Format1bppIndexed, row, 2, m);
		Assert.Equal(0b0010_1000, row[0]);
		Assert.Throws<ArgumentNullException>(() => PixelConverter.FromArgb(new uint[1], PixelLayout.Format8bppIndexed, new byte[1], 0, null));
	}

	[Theory]
	[MemberData(nameof(Layouts))]
	public void SecondRoundTripIsLossless(int layoutValue)
	{
		PixelLayout layout = (PixelLayout)layoutValue;
		uint[] colors = RandomColors(300, 7);
		int bytes = PixelLayoutInfo.Stride(layout, colors.Length);
		PaletteMapper? mapper = PixelLayoutInfo.IsIndexed(layout) ? new PaletteMapper(Palettes.CreateDefault(layout)) : null;
		uint[] palette = mapper?.Palette.ToArray() ?? Array.Empty<uint>();

		byte[] row1 = new byte[bytes];
		PixelConverter.FromArgb(colors, layout, row1, 0, mapper);
		uint[] back = new uint[colors.Length];
		PixelConverter.ToArgb(layout, row1, 0, palette, back);
		byte[] row2 = new byte[bytes];
		PixelConverter.FromArgb(back, layout, row2, 0, mapper);
		if (layout is PixelLayout.Format32bppRgb or PixelLayout.Format32bppPArgb or PixelLayout.Format64bppArgb or PixelLayout.Format64bppPArgb)
		{
			// GDI+ truncation (goldens) can lose one step per round trip.
			uint[] again = new uint[colors.Length];
			PixelConverter.ToArgb(layout, row2, 0, palette, again);
			// low alphas quantize the premultiplied colour more coarsely.
			Assert.All(back.Zip(again), p => AssertClose(p.First, p.Second, layout == PixelLayout.Format64bppPArgb ? 1 + (int)(255 / Math.Max(1u, p.Second >> 24)) : 1));
			return;
		}

		Assert.Equal(row1, row2);
	}

	private static void AssertClose(uint expected, uint actual, int tolerance)
	{
		for (int shift = 0; shift < 32; shift += 8)
		{
			Assert.InRange((int)((expected >> shift) & 0xFF) - (int)((actual >> shift) & 0xFF), -tolerance, tolerance);
		}
	}

	[Theory]
	[InlineData((int)PixelLayout.Format32bppArgb)]
	[InlineData((int)PixelLayout.Format64bppArgb)]
	public void StraightAlphaLayoutsRoundTripExactly(int layoutValue)
	{
		PixelLayout layout = (PixelLayout)layoutValue;
		uint[] colors = RandomColors(1000, 3);
		byte[] row = new byte[PixelLayoutInfo.Stride(layout, colors.Length)];
		PixelConverter.FromArgb(colors, layout, row, 0, null);
		uint[] back = new uint[colors.Length];
		PixelConverter.ToArgb(layout, row, 0, default, back);
		if (layout == PixelLayout.Format64bppArgb)
		{
			// the alpha conversions truncate like GDI+ (goldens): within one step.
			Assert.All(colors.Zip(back), p => AssertClose(p.First, p.Second, 1));
			return;
		}

		Assert.Equal(colors, back);
	}

	[Theory]
	[InlineData((int)PixelLayout.Format24bppRgb)]
	[InlineData((int)PixelLayout.Format32bppRgb)]
	[InlineData((int)PixelLayout.Format48bppRgb)]
	[InlineData((int)PixelLayout.Format32bppPArgb)]
	[InlineData((int)PixelLayout.Format64bppPArgb)]
	public void OpaqueColoursRoundTripExactly(int layoutValue)
	{
		PixelLayout layout = (PixelLayout)layoutValue;
		uint[] colors = RandomColors(1000, 5).Select(c => c | 0xFF000000).ToArray();
		byte[] row = new byte[PixelLayoutInfo.Stride(layout, colors.Length)];
		PixelConverter.FromArgb(colors, layout, row, 0, null);
		uint[] back = new uint[colors.Length];
		PixelConverter.ToArgb(layout, row, 0, default, back);
		if (layout == PixelLayout.Format64bppArgb)
		{
			// the alpha conversions truncate like GDI+ (goldens): within one step.
			Assert.All(colors.Zip(back), p => AssertClose(p.First, p.Second, 1));
			return;
		}

		Assert.Equal(colors, back);
	}

	[Fact]
	public void PalettedColoursRoundTripExactly()
	{
		foreach (PixelLayout layout in new[] { PixelLayout.Format1bppIndexed, PixelLayout.Format4bppIndexed, PixelLayout.Format8bppIndexed })
		{
			uint[] pal = Palettes.CreateDefault(layout);
			uint[] colors = Enumerable.Range(0, 37).Select(i => pal[(i * 7) % pal.Length] | 0xFF000000).Where(c => pal.Contains(c)).ToArray();
			byte[] row = new byte[PixelLayoutInfo.Stride(layout, colors.Length)];
			PixelConverter.FromArgb(colors, layout, row, 0, new PaletteMapper(pal));
			uint[] back = new uint[colors.Length];
			PixelConverter.ToArgb(layout, row, 0, pal, back);
			Assert.Equal(colors, back);
		}
	}

	[Theory]
	[MemberData(nameof(Layouts))]
	public void ToPArgbEqualsPremultipliedToArgb(int layoutValue)
	{
		PixelLayout layout = (PixelLayout)layoutValue;
		byte[] row = RandomBytes(PixelLayoutInfo.Stride(layout, 100), 11);
		uint[] palette = PixelLayoutInfo.IsIndexed(layout) ? Palettes.CreateDefault(layout) : Array.Empty<uint>();
		uint[] straight = new uint[97];
		uint[] pre = new uint[97];
		PixelConverter.ToArgb(layout, row, 3, palette, straight);
		PixelConverter.ToPArgb(layout, row, 3, palette, pre);
		if (layout == PixelLayout.Format32bppPArgb)
		{
			// Raw premultiplied data may hold colour > alpha; ToPArgb returns it as is.
			Assert.Equal(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(row.AsSpan(12, 97 * 4)).ToArray(), pre);
			return;
		}

		Assert.Equal(straight.Select(ColorMath.Premultiply).ToArray(), pre);
	}

	[Theory]
	[MemberData(nameof(LayoutPairs))]
	public void ConvertRowMatchesTwoStepConversion(int fromValue, int toValue)
	{
		PixelLayout from = (PixelLayout)fromValue;
		PixelLayout to = (PixelLayout)toValue;
		const int N = 41;
		uint[] colors = RandomColors(N, fromValue ^ toValue);
		uint[] srcPal = PixelLayoutInfo.IsIndexed(from) ? Palettes.CreateDefault(from) : Array.Empty<uint>();
		PaletteMapper? srcMap = srcPal.Length > 0 ? new PaletteMapper(srcPal) : null;
		uint[] dstPal = PixelLayoutInfo.IsIndexed(to) ? Palettes.CreateDefault(to) : Array.Empty<uint>();
		PaletteMapper? dstMap = dstPal.Length > 0 ? new PaletteMapper(dstPal) : null;

		byte[] src = new byte[PixelLayoutInfo.Stride(from, N + 5)];
		PixelConverter.FromArgb(colors, from, src, 5, srcMap);
		byte[] dst = new byte[PixelLayoutInfo.Stride(to, N + 3)];
		PixelConverter.ConvertRow(from, src, 5, srcPal, to, dst, 3, dstMap, N);

		// Expected: through straight ARGB (or the linear 64-bit form when a wide format is involved).
		byte[] expected = new byte[dst.Length];
		if (from == to)
		{
			PixelConverter.CopyPixels(from, src, 5, expected, 3, N);
		}
		else if (PixelConverter.IsWide(from) || PixelConverter.IsWide(to))
		{
			ulong[] t = new ulong[N];
			PixelConverter.ToArgb64(from, src, 5, srcPal, t);
			PixelConverter.FromArgb64(t, to, expected, 3, dstMap);
		}
		else
		{
			uint[] t = new uint[N];
			PixelConverter.ToArgb(from, src, 5, srcPal, t);
			PixelConverter.FromArgb(t, to, expected, 3, dstMap);
		}

		Assert.Equal(expected, dst);

		// And the visible colour survives within the precision of the coarser layout for opaque colours.
		uint[] a = new uint[N];
		uint[] b = new uint[N];
		PixelConverter.ToArgb(from, src, 5, srcPal, a);
		PixelConverter.ToArgb(to, dst, 3, dstPal, b);
		if (!PixelLayoutInfo.IsIndexed(to) && to != PixelLayout.Format16bppGrayScale && from != PixelLayout.Format16bppGrayScale)
		{
			for (int i = 0; i < N; i++)
			{
				if ((a[i] >> 24) == 255)
				{
					Assert.True(Near(a[i], b[i], 8), $"{from}→{to} pixel {i}: {a[i]:X8} vs {b[i]:X8}");
				}
			}
		}
	}

	[Fact]
	public void CopyPixelsShiftsSubByteRows()
	{
		byte[] src = { 0b1100_1010, 0b0111_0000 };
		byte[] dst = new byte[2];
		PixelConverter.CopyPixels(PixelLayout.Format1bppIndexed, src, 1, dst, 0, 11);
		Assert.Equal(new byte[] { 0b1001_0100, 0b1110_0000 }, dst);

		byte[] src4 = { 0x12, 0x34, 0x56 };
		byte[] dst4 = new byte[3];
		PixelConverter.CopyPixels(PixelLayout.Format4bppIndexed, src4, 1, dst4, 1, 4);
		Assert.Equal(new byte[] { 0x02, 0x34, 0x50 }, dst4);
	}

	[Fact]
	public void RangeChecksRejectOverruns()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => PixelConverter.ToArgb(PixelLayout.Format24bppRgb, new byte[5], 0, default, new uint[2]));
		Assert.Throws<ArgumentOutOfRangeException>(() => PixelConverter.ToArgb(PixelLayout.Format1bppIndexed, new byte[1], 1, new uint[2], new uint[8]));
		Assert.Throws<ArgumentOutOfRangeException>(() => PixelConverter.ToArgb(PixelLayout.Format32bppArgb, new byte[8], -1, default, new uint[1]));
		Assert.Throws<ArgumentOutOfRangeException>(() => PixelConverter.FromArgb(new uint[3], PixelLayout.Format64bppArgb, new byte[16], 0, null));
		Assert.Throws<ArgumentOutOfRangeException>(() => PixelConverter.ToArgb(PixelLayout.Undefined, new byte[8], 0, default, new uint[1]));
		Assert.Throws<ArgumentOutOfRangeException>(() => PixelConverter.ConvertRow(PixelLayout.Format8bppIndexed, new byte[4], int.MaxValue, default, PixelLayout.Format32bppArgb, new byte[16], 0, null, 4));
	}

	[Fact]
	public void VectorPathsMatchScalarAtEveryLength()
	{
		for (int n = 0; n < 40; n++)
		{
			byte[] src = RandomBytes((n * 3) + 1, n);
			uint[] d = new uint[n];
			PixelConverter.ToArgb(PixelLayout.Format24bppRgb, src.AsSpan(0, n * 3), 0, default, d);
			for (int i = 0; i < n; i++)
			{
				Assert.Equal(0xFF000000u | ((uint)src[(i * 3) + 2] << 16) | ((uint)src[(i * 3) + 1] << 8) | src[i * 3], d[i]);
			}

			byte[] back = new byte[n * 3];
			PixelConverter.FromArgb(d, PixelLayout.Format24bppRgb, back, 0, null);
			Assert.Equal(src.AsSpan(0, n * 3).ToArray(), back);
		}
	}

	internal static uint[] RandomColors(int n, int seed)
	{
		Random r = new Random(seed);
		uint[] c = new uint[n];
		for (int i = 0; i < n; i++)
		{
			c[i] = (uint)r.NextInt64(0, 1L << 32);
			if (i % 3 == 0)
			{
				c[i] |= 0xFF000000;
			}
		}

		return c;
	}

	internal static byte[] RandomBytes(int n, int seed)
	{
		byte[] b = new byte[n];
		new Random(seed).NextBytes(b);
		return b;
	}

	internal static bool Near(uint a, uint b, int tolerance)
	{
		for (int s = 0; s < 32; s += 8)
		{
			if (Math.Abs((int)((a >> s) & 0xFF) - (int)((b >> s) & 0xFF)) > tolerance)
			{
				return false;
			}
		}

		return true;
	}

	private static uint Read(PixelLayout layout, byte[] bytes)
	{
		uint[] d = new uint[1];
		PixelConverter.ToArgb(layout, bytes, 0, default, d);
		return d[0];
	}

	private static byte[] Write(PixelLayout layout, uint argb)
	{
		byte[] row = new byte[PixelLayoutInfo.BitsPerPixel(layout) / 8];
		PixelConverter.FromArgb(new[] { argb }, layout, row, 0, null);
		return row;
	}
}
