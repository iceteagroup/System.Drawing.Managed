// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using System.Drawing.Engine.Tests.Pixels;
using System.Drawing.Engine.Text.Layout;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using Xunit;

namespace System.Drawing.Engine.Tests.Raster;

/// <summary>
/// <see cref="PixelMath.SolidOverMask"/> (cached glyph masks blended with a solid colour): every path (AVX2, 128-bit,
/// basic, scalar) gives the bits of the per-pixel definition <c>Over(d, Scale(solid, c))</c>, for opaque and
/// translucent colours, rows of every width and offset, runs of full and zero coverage.
/// </summary>
[Collection(SimdPathCollection.Name)]
public class GlyphMaskBlendTests
{
	[Theory]
	[InlineData(0xFF000000u)]
	[InlineData(0xFF3366CCu)]
	[InlineData(0xC8142896u)]
	[InlineData(0x4D4D0000u)]
	[InlineData(0x00000000u)]
	public void SolidOverMaskIsTheSameOnEveryPathAndMatchesTheDefinition(uint color)
	{
		uint solid = PixelMath.Premultiply(color);
		var random = new Random((int)color);
		for (int round = 0; round < 60; round++)
		{
			int width = 1 + random.Next(48), height = 1 + random.Next(20), stride = (width + random.Next(8)) * 4;
			byte[] coverage = RandomCoverage(random, width, height);
			var mask = new GlyphMask(coverage, width, height, 0, 0);
			uint[] background = Enumerable.Range(0, (stride / 4) * height).Select(_ => PixelMath.Premultiply((uint)random.NextInt64(0, 1L << 32))).ToArray();

			// The definition, pixel by pixel.
			uint[] expected = (uint[])background.Clone();
			for (int y = 0; y < height; y++)
			{
				for (int x = 0; x < width; x++)
				{
					uint c = coverage[(y * width) + x];
					if (c != 0)
					{
						ref uint d = ref expected[(y * (stride / 4)) + x];
						d = PixelMath.Over(d, PixelMath.Scale(solid, c));
					}
				}
			}

			uint[] Blend(bool vectorRows)
			{
				uint[] pixels = (uint[])background.Clone();
				PixelMath.SolidOverMask(MemoryMarshal.AsBytes(pixels.AsSpan()), stride, mask.Coverage, width, vectorRows ? mask.VectorStart : mask.RowStart, vectorRows ? mask.VectorEnd : mask.RowEnd, solid);
				return pixels;
			}

			SimdPaths.AssertSame(() => Blend(false), $"SolidOverMask rows {width}x{height} {color:X8}");
			SimdPaths.AssertSame(() => Blend(true), $"SolidOverMask vector rows {width}x{height} {color:X8}");
			Assert.Equal(expected, SimdPaths.With(SimdLevel.Native, () => Blend(true)));
			Assert.Equal(expected, SimdPaths.With(SimdLevel.Native, () => Blend(false)));
		}
	}

	/// <summary>
	/// The division by 255 of the 128-bit kernel (on ARM64 a rounding shift and a rounding narrowing addition) is
	/// <see cref="PixelMath.Mul255"/> for every pair of bytes, in every byte of the vector.
	/// </summary>
	[Fact]
	public void Scale8IsMul255ForEveryPairOfBytes()
	{
		Span<byte> values = stackalloc byte[16];
		Span<byte> result = stackalloc byte[16];
		for (int f = 0; f < 256; f++)
		{
			for (int v = 0; v < 256; v += 16)
			{
				for (int k = 0; k < 16; k++)
				{
					// Every value in every position (the two halves of the vector take different instructions).
					values[(k + f) & 15] = (byte)(v + k);
				}

				PixelMath.Scale8(Vector128.Create<byte>(values), Vector128.Create((byte)f)).CopyTo(result);
				for (int k = 0; k < 16; k++)
				{
					Assert.Equal((byte)PixelMath.Mul255(values[k], (uint)f), result[k]);
				}
			}
		}
	}

	private static byte[] RandomCoverage(Random random, int width, int height)
	{
		// Glyph-like rows: zero margins, runs of full coverage, antialiased edges.
		byte[] coverage = new byte[width * height];
		for (int y = 0; y < height; y++)
		{
			if (random.Next(6) == 0)
			{
				continue;
			}

			int s = random.Next(width), e = s + random.Next(width - s + 1);
			for (int x = s; x < e; x++)
			{
				int kind = random.Next(4);
				coverage[(y * width) + x] = kind switch { 0 => 255, 1 => 255, 2 => (byte)random.Next(1, 255), _ => 0 };
			}
		}

		return coverage;
	}
}
