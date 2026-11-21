// Copyright (c) Ice Tea Group LLC.

using System.Numerics;
using System.Drawing.Svg.Filters;
using Xunit;

namespace System.Drawing.Svg.Tests.Filters;

public class FilterColorSpaceTests
{
	[Fact]
	public void TablesMatchExactTransferFunctions()
	{
		for (int i = 0; i <= 10000; i++)
		{
			float c = i / 10000f;
			Assert.InRange(FilterColorSpace.ToLinear(c) - FilterColorSpace.SrgbToLinearExact(c), -2e-5, 2e-5);
			Assert.InRange(FilterColorSpace.ToSrgb(c) - FilterColorSpace.LinearToSrgbExact(c), -2e-5, 2e-5);
		}
	}

	[Fact]
	public void KnownValues()
	{
		Assert.Equal(0f, FilterColorSpace.ToLinear(0f));
		Assert.Equal(1f, FilterColorSpace.ToLinear(1f));
		Assert.Equal(0.21404, FilterColorSpace.ToLinear(0.5f), 4);
		Assert.Equal(0.73536, FilterColorSpace.ToSrgb(0.5f), 4);
		Assert.Equal(0f, FilterColorSpace.ToLinear(-1f));
		Assert.Equal(1f, FilterColorSpace.ToSrgb(2f));
	}

	[Fact]
	public void RoundTripsEveryByteValue()
	{
		for (int i = 0; i < 256; i++)
		{
			float c = i / 255f;
			float back = FilterColorSpace.ToSrgb(FilterColorSpace.ToLinear(c));
			Assert.Equal(i, (int)Math.Round(back * 255f));
			Assert.InRange(back - c, -1e-4f, 1e-4f);
		}
	}

	[Fact]
	public void ConvertsPremultipliedBuffersAndBack()
	{
		var src = new SvgPixelBuffer(3, 1);
		FilterTestHelper.Set(src, 0, 0, 0.25f, 0.1f, 0f, 0.5f);
		FilterTestHelper.Set(src, 1, 0, 1f, 1f, 1f, 1f);
		FilterTestHelper.Set(src, 2, 0, 0f, 0f, 0f, 0f);
		var linear = new SvgPixelBuffer(3, 1);
		var back = new SvgPixelBuffer(3, 1);
		FilterColorSpace.Convert(src, linear, new Rectangle(0, 0, 3, 1), toLinear: true);
		FilterColorSpace.Convert(linear, back, new Rectangle(0, 0, 3, 1), toLinear: false);

		// Straight 0.5 → linear 0.214, premultiplied by 0.5.
		Assert.Equal(0.21404f * 0.5f, FilterTestHelper.Get(linear, 0, 0).R, 4);
		Assert.Equal(0.5f, FilterTestHelper.Get(linear, 0, 0).A);
		for (int i = 0; i < src.Data.Length; i++)
		{
			Assert.Equal(src.Data[i], back.Data[i], 4);
		}
	}
}
