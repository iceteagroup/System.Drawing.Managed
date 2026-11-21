// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using Xunit;

namespace System.Drawing.Engine.Tests;

public class PixelBufferTests
{
	[Theory]
	[InlineData((int)PixelLayout.Format1bppIndexed, 33, 8)]
	[InlineData((int)PixelLayout.Format8bppIndexed, 5, 8)]
	[InlineData((int)PixelLayout.Format24bppRgb, 5, 16)]
	[InlineData((int)PixelLayout.Format32bppArgb, 5, 20)]
	[InlineData((int)PixelLayout.Format64bppArgb, 3, 24)]
	public void StrideMatchesGdiPlus(int layout, int width, int stride)
	{
		Assert.Equal(stride, new PixelBuffer(width, 2, (PixelLayout)layout).Stride);
	}

	[Fact]
	public void IndexedLayoutsHaveAPalette()
	{
		Assert.Equal(256, new PixelBuffer(1, 1, PixelLayout.Format8bppIndexed).Palette!.Length);
		Assert.Null(new PixelBuffer(1, 1, PixelLayout.Format32bppArgb).Palette);
	}
}
