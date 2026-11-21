// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Dom;
using System.Drawing.Svg.Filters;
using System.Numerics;
using Xunit;

namespace System.Drawing.Svg.Tests.Filters;

public class FilterTurbulenceTests
{
	[Fact]
	public void RandomGeneratorMatchesTheSpecCheckValue()
	{
		// The spec: starting from seed 1, the 10,000th generated number is 1043618065.
		long seed = 1;
		for (int i = 0; i < 10000; i++)
		{
			seed = FilterTurbulence.Random(seed);
		}

		Assert.Equal(1043618065L, seed);
	}

	[Theory]
	[InlineData(0L, 1L)]
	[InlineData(1L, 1L)]
	[InlineData(-1L, 2L)]
	[InlineData(5L, 5L)]
	[InlineData(3000000000L, 2147483646L)]
	public void SeedSetup(long seed, long expected)
	{
		Assert.Equal(expected, FilterTurbulence.SetupSeed(seed));
	}

	[Fact]
	public void SameSeedIsDeterministicAndDifferentSeedsDiffer()
	{
		SvgPixelBuffer a = Render("3", "0.05", "2", "turbulence");
		SvgPixelBuffer b = Render("3", "0.05", "2", "turbulence");
		SvgPixelBuffer c = Render("4", "0.05", "2", "turbulence");
		Assert.Equal(a.Data, b.Data);
		Assert.NotEqual(a.Data, c.Data);
		Assert.True(FilterTestHelper.SumAlpha(a) > 0f);
	}

	[Fact]
	public void FractionalSeedsAreTruncated()
	{
		// -0.8, 0.5 and 1.5 truncate to 0, 0 and 1; seeds 0 and 1 both start the generator at 1.
		SvgPixelBuffer reference = Render("0", "0.1", "1", "turbulence");
		Assert.Equal(reference.Data, Render("-0.8", "0.1", "1", "turbulence").Data);
		Assert.Equal(reference.Data, Render("0.5", "0.1", "1", "turbulence").Data);
		Assert.Equal(reference.Data, Render("1.5", "0.1", "1", "turbulence").Data);
		Assert.NotEqual(reference.Data, Render("-1", "0.1", "1", "turbulence").Data);
	}

	[Fact]
	public void ZeroFrequencyFractalNoiseIsMidGray()
	{
		SvgPixelBuffer result = Render("0", "0", "3", "fractalNoise");
		FilterPrimitiveTests.AssertPixel((0.25f, 0.25f, 0.25f, 0.5f), FilterTestHelper.Get(result, 3, 3));

		SvgPixelBuffer turbulence = Render("0", "0", "3", "turbulence");
		Assert.Equal(0f, FilterTestHelper.SumAlpha(turbulence));
	}

	[Fact]
	public void ValuesStayInRange()
	{
		SvgPixelBuffer result = Render("7", "0.2", "6", "fractalNoise");
		for (int i = 0; i < result.Data.Length; i += 4)
		{
			float a = result.Data[i + 3];
			Assert.InRange(a, 0f, 1f);
			Assert.InRange(result.Data[i], 0f, a);
		}
	}

	[Fact]
	public void StitchingContinuesTheFirstLatticeCellAfterTheTile()
	{
		// Tile 40 × 30 with frequencies 0.11 → 0.1 (4 cells) and 0.07 → 1/15 (2 cells). The lattice points at the
		// right and bottom edges of the tile are copies of the left and top ones, so the cell after the tile
		// repeats the first cell of the tile.
		var noise = new FilterTurbulence(1);
		var tile = new RectangleF(0, 0, 40, 30);
		var settings = new TurbulenceSettings(0.11, 0.07, 1, false, true, tile);
		Assert.Equal(0.1, settings.FrequencyX, 9);
		Assert.Equal(1.0 / 15, settings.FrequencyY, 9);
		for (double y = 0.5; y < 30; y += 3.7)
		{
			for (double x = 0.25; x < 10; x += 1.3)
			{
				Assert.Equal(noise.Turbulence(0, x, y, settings), noise.Turbulence(0, x + tile.Width, y, settings), 9);
			}
		}

		for (double y = 0.5; y < 15; y += 1.9)
		{
			for (double x = 0.5; x < 40; x += 4.1)
			{
				Assert.Equal(noise.Turbulence(2, x, y, settings), noise.Turbulence(2, x, y + tile.Height, settings), 9);
			}
		}

		// Without stitching the noise does not repeat.
		var plain = new TurbulenceSettings(0.1, 1.0 / 15, 1, false, false, tile);
		Assert.NotEqual(noise.Turbulence(0, 3.3, 5, plain), noise.Turbulence(0, 43.3, 5, plain));
	}

	[Fact]
	public void InvalidTurbulenceAttributesInvalidateTheFilter()
	{
		foreach ((string name, string value) in new[] { ("type", "noise"), ("stitchTiles", "yes"), ("baseFrequency", "-1"), ("numOctaves", "-2"), ("seed", "x") })
		{
			var h = new FilterTestHelper();
			SvgElement filter = h.FullFilter(4, 4);
			h.Add(filter, "feTurbulence", (name, value));
			Assert.Null(SvgFilterEngine.Apply(filter, h.Context(new SvgPixelBuffer(4, 4))));
		}
	}

	private static SvgPixelBuffer Render(string seed, string frequency, string octaves, string type)
	{
		var h = new FilterTestHelper();
		SvgElement filter = h.FullFilter(24, 24);
		h.Add(filter, "feTurbulence", ("seed", seed), ("baseFrequency", frequency), ("numOctaves", octaves), ("type", type));
		return FilterPrimitiveTests.Apply(h, filter, new SvgPixelBuffer(24, 24), Matrix3x2.Identity);
	}
}
