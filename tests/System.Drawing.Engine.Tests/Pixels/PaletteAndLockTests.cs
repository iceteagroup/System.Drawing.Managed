// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Runtime.InteropServices;
using Xunit;

namespace System.Drawing.Engine.Tests.Pixels;

public class PaletteTests
{
	[Fact]
	public void DefaultPalettesHaveGdiPlusSizesAndEntries()
	{
		uint[] p1 = Palettes.CreateDefault(PixelLayout.Format1bppIndexed, out PaletteFlagsKind f1);
		Assert.Equal(new[] { 0xFF000000u, 0xFFFFFFFFu }, p1);
		Assert.Equal(PaletteFlagsKind.GrayScale, f1);

		uint[] p4 = Palettes.CreateDefault(PixelLayout.Format4bppIndexed, out _);
		Assert.Equal(16, p4.Length);
		Assert.Equal(0xFF000000u, p4[0]);
		Assert.Equal(0xFF800000u, p4[1]);
		Assert.Equal(0xFF808080u, p4[7]);
		Assert.Equal(0xFFC0C0C0u, p4[8]);
		Assert.Equal(0xFFFFFFFFu, p4[15]);
		Assert.Equal(16, p4.Distinct().Count());

		uint[] p8 = Palettes.CreateDefault(PixelLayout.Format8bppIndexed, out PaletteFlagsKind f8);
		Assert.Equal(256, p8.Length);
		Assert.Equal(PaletteFlagsKind.Halftone, f8);
		Assert.Equal(p4, p8.Take(16));
		Assert.All(p8.Skip(16).Take(24), c => Assert.Equal(0u, c));
		Assert.Equal(0xFF000000u, p8[40]);
		Assert.Equal(0xFF000033u, p8[41]);
		Assert.Equal(0xFF003300u, p8[46]);
		Assert.Equal(0xFF330000u, p8[76]);
		Assert.Equal(0xFFFFFFFFu, p8[255]);
		Assert.Equal(216, p8.Skip(40).Distinct().Count());
	}

	[Fact]
	public void NewIndexedBuffersGetTheDefaultPalette()
	{
		PixelBuffer b = new PixelBuffer(3, 3, PixelLayout.Format8bppIndexed);
		Assert.Equal(Palettes.CreateDefault(PixelLayout.Format8bppIndexed), b.Palette);
		Assert.Equal(PaletteFlagsKind.Halftone, b.PaletteFlags);
		Assert.Equal(0xFF000000u, PixelOperations.GetPixel(b, 1, 1));
	}

	[Fact]
	public void MapperFindsNearestWithLowestIndexOnTies()
	{
		PaletteMapper m = new PaletteMapper(Palettes.CreateDefault(PixelLayout.Format8bppIndexed));
		Assert.Equal(7, m.Map(0xFF7F7F7F));
		Assert.Equal(0, m.Map(0xFF000000));
		Assert.Equal(15, m.Map(0xFFFFFFFF));
		Assert.Equal(16, m.Map(0x00000000));
		Assert.Equal(40 + (36 * 5) + 6 + 0, m.Map(0xFFF0330A)); // r 0xFF (5), g 0x33 (1), b 0x00 (0)
		Assert.Equal(7, m.Map(0xFF7F7F7F)); // cached
	}

	[Fact]
	public void MapperMatchesBruteForce()
	{
		Random r = new Random(17);
		for (int round = 0; round < 20; round++)
		{
			uint[] pal = new uint[r.Next(1, 257)];
			for (int i = 0; i < pal.Length; i++)
			{
				pal[i] = (uint)r.NextInt64(0, 1L << 32);
				if (round % 2 == 0)
				{
					pal[i] = (pal[i] & 0xFF0F0F0F) | 0xFF000000; // many equal distances
				}
				else if (round % 3 == 0)
				{
					pal[i] |= 0xFF000000;
				}
			}

			PaletteMapper m = new PaletteMapper(pal);
			for (int k = 0; k < 500; k++)
			{
				uint c = (uint)r.NextInt64(0, 1L << 32);
				if (k % 2 == 0)
				{
					c |= 0xFF000000; // the opaque (cell grid) path
				}

				int best = 0;
				long bestD = long.MaxValue;
				for (int i = 0; i < pal.Length; i++)
				{
					long d = 0;
					for (int s = 0; s < 32; s += 8)
					{
						long t = (int)((pal[i] >> s) & 0xFF) - (int)((c >> s) & 0xFF);
						d += t * t;
					}

					if (d < bestD)
					{
						bestD = d;
						best = i;
					}
				}

				Assert.Equal(best, m.Map(c));
			}
		}
	}

	[Fact]
	public void DescribeFlagsReportsAlphaAndGrey()
	{
		Assert.Equal(PaletteFlagsKind.GrayScale, Palettes.DescribeFlags(new[] { 0xFF000000u, 0xFF808080u }));
		Assert.Equal(PaletteFlagsKind.HasAlpha, Palettes.DescribeFlags(new[] { 0x80FF0000u }));
		Assert.Throws<ArgumentException>(() => new PaletteMapper(ReadOnlySpan<uint>.Empty));
	}
}

public class LockBitsTests
{
	[Fact]
	public void MatchingLayoutIsZeroCopy()
	{
		PixelBuffer b = new PixelBuffer(4, 3, PixelLayout.Format32bppArgb);
		using (PixelLock l = PixelLock.Lock(b, new Rectangle(1, 1, 2, 2), LockModeKind.ReadOnly, PixelLayout.Format32bppArgb))
		{
			Assert.True(l.IsDirect);
			Assert.Equal(b.Stride, l.Stride);
			Assert.True(b.IsLocked);
			MemoryMarshal.Cast<byte, uint>(l.Row(1))[1] = 0x11223344;
		}

		Assert.False(b.IsLocked);
		Assert.Equal(0x11223344u, PixelOperations.GetPixel(b, 2, 2));
	}

	[Fact]
	public void DifferentLayoutCopiesAndConverts()
	{
		PixelBuffer b = new PixelBuffer(3, 2, PixelLayout.Format32bppArgb);
		PixelOperations.SetPixel(b, 1, 0, 0x80FF0000);
		PixelLock l = PixelLock.Lock(b, new Rectangle(0, 0, 3, 2), LockModeKind.ReadOnly, PixelLayout.Format32bppPArgb);
		Assert.False(l.IsDirect);
		Assert.Equal(12, l.Stride);
		Assert.Equal(0x80800000u, MemoryMarshal.Cast<byte, uint>(l.Row(0))[1]);
		MemoryMarshal.Cast<byte, uint>(l.Row(0))[0] = 0xFFFFFFFF;
		l.Unlock();
		Assert.Equal(0u, PixelOperations.GetPixel(b, 0, 0)); // ReadOnly: not written back
	}

	[Fact]
	public void WriteOnlyWritesBackConverted()
	{
		PixelBuffer b = new PixelBuffer(3, 2, PixelLayout.Format32bppArgb);
		PixelLock l = PixelLock.Lock(b, new Rectangle(1, 0, 2, 2), LockModeKind.WriteOnly, PixelLayout.Format24bppRgb);
		Assert.Equal(8, l.Stride);
		Assert.All(l.Row(0).ToArray(), v => Assert.Equal(0, v));
		l.Row(1)[3] = 0x10;
		l.Row(1)[4] = 0x20;
		l.Row(1)[5] = 0x30;
		l.Unlock();
		Assert.Equal(0xFF302010u, PixelOperations.GetPixel(b, 2, 1));
		Assert.Equal(0xFF000000u, PixelOperations.GetPixel(b, 1, 0)); // written back as opaque black
		Assert.Equal(0u, PixelOperations.GetPixel(b, 0, 0)); // outside the rectangle
	}

	[Fact]
	public void ReadWriteOnIndexedThroughArgbMapsToPalette()
	{
		PixelBuffer b = new PixelBuffer(2, 1, PixelLayout.Format4bppIndexed);
		using (PixelLock l = PixelLock.Lock(b, new Rectangle(0, 0, 2, 1), LockModeKind.ReadWrite, PixelLayout.Format32bppArgb))
		{
			Span<uint> px = MemoryMarshal.Cast<byte, uint>(l.Row(0));
			Assert.Equal(0xFF000000u, px[0]);
			px[1] = 0xFFFE0101;
		}

		Assert.Equal(0x09, b.Data[0]); // nearest is red (index 9)
	}

	[Fact]
	public void SubByteRectangleOffByteBoundaryIsCopied()
	{
		PixelBuffer b = new PixelBuffer(16, 1, PixelLayout.Format1bppIndexed);
		b.Data[0] = 0b0001_1110;
		using (PixelLock l = PixelLock.Lock(b, new Rectangle(3, 0, 5, 1), LockModeKind.ReadWrite, PixelLayout.Format1bppIndexed))
		{
			Assert.False(l.IsDirect);
			Assert.Equal(0b1111_0000, l.Row(0)[0]);
			l.Row(0)[0] = 0b0000_1000;
		}

		Assert.Equal(0b0000_0001, b.Data[0]);

		using (PixelLock l = PixelLock.Lock(b, new Rectangle(8, 0, 8, 1), LockModeKind.ReadOnly, PixelLayout.Format1bppIndexed))
		{
			Assert.True(l.IsDirect);
		}
	}

	[Fact]
	public unsafe void UserInputBufferWithNegativeStride()
	{
		PixelBuffer b = new PixelBuffer(2, 2, PixelLayout.Format32bppArgb);
		PixelOperations.SetPixel(b, 0, 0, 0xFF010203);
		PixelOperations.SetPixel(b, 1, 1, 0xFF040506);
		uint[] user = new uint[4];
		fixed (uint* p = user)
		{
			// Bottom-up: row 0 at the end of the buffer.
			IntPtr scan0 = (IntPtr)(p + 2);
			using (PixelLock l = PixelLock.Lock(b, new Rectangle(0, 0, 2, 2), LockModeKind.ReadWrite | LockModeKind.UserInputBuffer, PixelLayout.Format32bppArgb, scan0, -8, 16))
			{
				Assert.False(l.IsDirect);
				Assert.Equal(-8, l.Stride);
				Assert.Equal(new[] { 0u, 0xFF040506u, 0xFF010203u, 0u }, user);
				user[0] = 0xFF0A0B0C;
			}
		}

		Assert.Equal(0xFF0A0B0Cu, PixelOperations.GetPixel(b, 0, 1));
	}

	[Theory]
	[InlineData(-1, 0, 2, 2)]
	[InlineData(0, 0, 0, 2)]
	[InlineData(0, 0, 2, -1)]
	[InlineData(3, 0, 2, 2)]
	[InlineData(0, 2, 4, 2)]
	[InlineData(int.MaxValue, 0, 2, 2)]
	[InlineData(1, 1, int.MaxValue, 1)]
	public void InvalidRectangleThrowsArgumentException(int x, int y, int w, int h)
	{
		PixelBuffer b = new PixelBuffer(4, 3, PixelLayout.Format32bppArgb);
		Assert.Throws<ArgumentException>(() => PixelLock.Lock(b, new Rectangle(x, y, w, h), LockModeKind.ReadOnly, PixelLayout.Format32bppArgb));
		Assert.False(b.IsLocked);
	}

	[Theory]
	[InlineData(0, (int)PixelLayout.Format32bppArgb)]
	[InlineData(4, (int)PixelLayout.Format32bppArgb)]
	[InlineData(8 | 1, (int)PixelLayout.Format32bppArgb)]
	[InlineData(1, 0)]
	[InlineData(1, 0x0026200F)]
	public void InvalidModeOrLayoutThrowsArgumentException(int mode, int layout)
	{
		PixelBuffer b = new PixelBuffer(4, 3, PixelLayout.Format32bppArgb);
		Assert.Throws<ArgumentException>(() => PixelLock.Lock(b, new Rectangle(0, 0, 1, 1), (LockModeKind)mode, (PixelLayout)layout));
	}

	[Fact]
	public void SecondLockThrowsAndUnlockReleases()
	{
		PixelBuffer b = new PixelBuffer(4, 3, PixelLayout.Format24bppRgb);
		PixelLock l = PixelLock.Lock(b, new Rectangle(0, 0, 1, 1), LockModeKind.ReadOnly, PixelLayout.Format24bppRgb);
		Assert.Throws<InvalidOperationException>(() => PixelLock.Lock(b, new Rectangle(2, 2, 1, 1), LockModeKind.ReadOnly, PixelLayout.Format32bppArgb));
		l.Unlock();
		Assert.Throws<InvalidOperationException>(() => l.Unlock());
		l.Dispose();
		PixelLock.Lock(b, new Rectangle(2, 2, 1, 1), LockModeKind.ReadOnly, PixelLayout.Format32bppArgb).Dispose();
	}

	[Fact]
	public void UserBufferTooSmallThrows()
	{
		PixelBuffer b = new PixelBuffer(4, 3, PixelLayout.Format32bppArgb);
		Assert.Throws<ArgumentException>(() => PixelLock.Lock(b, new Rectangle(0, 0, 4, 3), LockModeKind.ReadOnly | LockModeKind.UserInputBuffer, PixelLayout.Format32bppArgb, IntPtr.Zero, 16));
		Assert.Throws<ArgumentException>(() => PixelLock.Lock(b, new Rectangle(0, 0, 4, 3), LockModeKind.ReadOnly | LockModeKind.UserInputBuffer, PixelLayout.Format32bppArgb, (IntPtr)16, 12));
		Assert.Throws<ArgumentException>(() => PixelLock.Lock(b, new Rectangle(0, 0, 4, 3), LockModeKind.ReadOnly | LockModeKind.UserInputBuffer, PixelLayout.Format32bppArgb, (IntPtr)16, 16, 47));
		Assert.False(b.IsLocked);
	}

	[Fact]
	public void WideLockRoundTripsThroughLinear()
	{
		PixelBuffer b = new PixelBuffer(2, 1, PixelLayout.Format32bppArgb);
		PixelOperations.SetPixel(b, 0, 0, 0xFF80FF00);
		using (PixelLock l = PixelLock.Lock(b, new Rectangle(0, 0, 2, 1), LockModeKind.ReadWrite, PixelLayout.Format64bppArgb))
		{
			Span<ushort> w = MemoryMarshal.Cast<byte, ushort>(l.Row(0));
			Assert.Equal(new ushort[] { 0, 8192, 1768, 8192 }, w.Slice(0, 4).ToArray());
		}

		Assert.Equal(0xFF80FF00u, PixelOperations.GetPixel(b, 0, 0));
	}
}
