// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Svg.Tests.Infrastructure;
using Xunit;

namespace System.Drawing.Svg.Tests.Conformance;

public class ImageComparerTests
{
	private const uint White = 0xFFFFFFFF;

	private const uint Black = 0xFF000000;

	[Fact]
	public void IdenticalImagesScoreZero()
	{
		RgbaImage a = Shape(480, 360, 100.0);
		RgbaImage b = Shape(480, 360, 100.0);
		ImageComparison result = ImageComparer.Default.Compare(a, b);
		Assert.Equal(0, result.Score);
		Assert.Equal(0, result.TextFreeScore);
		Assert.Equal(0, result.DifferingPixels);
		Assert.Equal(0, result.MaxDistance);
	}

	[Fact]
	public void OnePixelShiftOfAntialiasedEdgeScoresAboutZero()
	{
		RgbaImage a = Shape(480, 360, 100.0);
		RgbaImage b = Shape(480, 360, 101.0);
		ImageComparison result = ImageComparer.Default.Compare(a, b);
		Assert.True(result.MaxDistance > ImageComparer.DefaultThreshold, "the shift must produce real differences");
		Assert.True(result.ToleratedPixels > 0);
		Assert.True(result.Score < 0.01, $"score {result.Score}");
	}

	[Fact]
	public void SubPixelShiftOfAntialiasedEdgeLeavesOnlyEdgeResidue()
	{
		// A 0.6 px shift changes mid-coverage edge pixels by more than the threshold, and their
		// neighbours do not always hold a close value: by design only part of the edge remains.
		RgbaImage a = Shape(480, 360, 100.0);
		RgbaImage b = Shape(480, 360, 100.6);
		ImageComparison result = ImageComparer.Default.Compare(a, b);
		Assert.True(result.Score < 0.5, $"score {result.Score}");
	}

	[Fact]
	public void SolidColorChangeScoresHundred()
	{
		RgbaImage a = RgbaImage.Filled(480, 360, 0xFFFF0000);
		RgbaImage b = RgbaImage.Filled(480, 360, 0xFF00FF00);
		ImageComparison result = ImageComparer.Default.Compare(a, b);
		Assert.Equal(100, result.Score);
		Assert.Equal(100, result.TextFreeScore);
		Assert.Equal(255, result.MaxDistance);
	}

	[Fact]
	public void SmallColorDifferenceIsWithinThreshold()
	{
		RgbaImage a = RgbaImage.Filled(40, 30, RgbaImage.Pack(255, 100, 100, 100));
		RgbaImage b = RgbaImage.Filled(40, 30, RgbaImage.Pack(255, 132, 68, 100));
		Assert.Equal(0, ImageComparer.Default.Compare(a, b).Score);

		RgbaImage c = RgbaImage.Filled(40, 30, RgbaImage.Pack(255, 133, 100, 100));
		Assert.Equal(100, ImageComparer.Default.Compare(a, c).Score);
	}

	[Fact]
	public void ThinLineInOnlyOneImageIsCounted()
	{
		RgbaImage a = RgbaImage.Filled(100, 100, White);
		RgbaImage b = RgbaImage.Filled(100, 100, White);
		for (int y = 10; y < 90; y++)
		{
			b[50, y] = Black;
		}

		ImageComparison result = ImageComparer.Default.Compare(a, b);
		Assert.Equal(80, result.DifferingPixels);

		// And symmetrically.
		Assert.Equal(80, ImageComparer.Default.Compare(b, a).DifferingPixels);
	}

	[Fact]
	public void TransparentEqualsWhite()
	{
		RgbaImage a = RgbaImage.Filled(20, 20, 0x00000000);
		RgbaImage b = RgbaImage.Filled(20, 20, White);
		Assert.Equal(0, ImageComparer.Default.Compare(a, b).Score);
	}

	[Fact]
	public void SemiTransparentIsComparedOverWhite()
	{
		// 50% black over white is mid grey.
		RgbaImage a = RgbaImage.Filled(20, 20, RgbaImage.Pack(128, 0, 0, 0));
		RgbaImage b = RgbaImage.Filled(20, 20, RgbaImage.Pack(255, 127, 127, 127));
		ImageComparison result = ImageComparer.Default.Compare(a, b);
		Assert.Equal(0, result.Score);
		Assert.True(result.MaxDistance <= 1);
	}

	[Fact]
	public void OverWhiteFlattensAlpha()
	{
		Assert.Equal(0xFFFFFFu, ImageComparer.OverWhite(0x00123456));
		Assert.Equal(0x123456u, ImageComparer.OverWhite(0xFF123456));
		Assert.Equal(0x80FFFFu, ImageComparer.OverWhite(0x80000000 | 0x00FFFF) & 0xFFFFFF, new ToleranceComparer(1));
	}

	[Fact]
	public void TextFreeScoreIgnoresBottomBand()
	{
		RgbaImage a = RgbaImage.Filled(480, 360, White);
		RgbaImage b = RgbaImage.Filled(480, 360, White);
		for (int y = 300; y < 360; y++)
		{
			for (int x = 0; x < 480; x++)
			{
				b[x, y] = Black;
			}
		}

		ImageComparison result = ImageComparer.Default.Compare(a, b);
		Assert.Equal(0, result.TextFreeScore);
		Assert.Equal(100.0 * 60 / 360, result.Score, 6);
	}

	[Fact]
	public void DifferentSizesCountTheMissingArea()
	{
		RgbaImage a = RgbaImage.Filled(10, 10, White);
		RgbaImage b = RgbaImage.Filled(10, 5, White);
		ImageComparison result = ImageComparer.Default.Compare(a, b);
		Assert.Equal(50, result.DifferingPixels);
		Assert.Equal(10, result.Height);
	}

	[Fact]
	public void HeatMapMarksDifferences()
	{
		RgbaImage a = RgbaImage.Filled(10, 10, White);
		RgbaImage b = RgbaImage.Filled(10, 10, White);
		b[5, 5] = Black;
		ImageComparison result = ImageComparer.Default.Compare(a, b, createHeatMap: true);
		Assert.NotNull(result.HeatMap);
		Assert.Equal(10, result.HeatMap!.Width);
		uint marked = result.HeatMap[5, 5];
		Assert.Equal(0xFFu, (marked >> 16) & 0xFF);
		Assert.True(((marked >> 8) & 0xFF) < 128, "a differing pixel is red");
		uint same = result.HeatMap[0, 0];
		Assert.Equal((same >> 16) & 0xFF, same & 0xFF);
	}

	[Fact]
	public void RoundTripsThroughBitmapAndPng()
	{
		RgbaImage image = Shape(64, 48, 20.5);
		image[1, 1] = RgbaImage.Pack(128, 10, 20, 30);
		using (Bitmap bitmap = image.ToBitmap())
		{
			RgbaImage back = RgbaImage.FromBitmap(bitmap);
			Assert.Equal(image.Pixels, back.Pixels);
		}

		string path = Path.Combine(Path.GetTempPath(), "svg-h-" + Guid.NewGuid().ToString("N") + ".png");
		try
		{
			image.SavePng(path);
			RgbaImage loaded = RgbaImage.Load(path);
			Assert.Equal(0, ImageComparer.Default.Compare(image, loaded).Score);
			Assert.Equal(image[30, 30], loaded[30, 30]);
		}
		finally
		{
			File.Delete(path);
		}
	}

	/// <summary>
	/// Draws an antialiased black disk on white, analytically (area coverage by 4×4 supersampling),
	/// so that a shifted copy has real antialiased edge differences.
	/// </summary>
	private static RgbaImage Shape(int width, int height, double centerX)
	{
		var image = new RgbaImage(width, height);
		double cy = height / 2.0;
		double radius = height / 3.0;
		for (int y = 0; y < height; y++)
		{
			for (int x = 0; x < width; x++)
			{
				int inside = 0;
				for (int sy = 0; sy < 4; sy++)
				{
					for (int sx = 0; sx < 4; sx++)
					{
						double px = x + ((sx + 0.5) / 4) - centerX;
						double py = y + ((sy + 0.5) / 4) - cy;
						if ((px * px) + (py * py) <= radius * radius)
						{
							inside++;
						}
					}
				}

				int v = 255 - (255 * inside / 16);
				image[x, y] = RgbaImage.Pack(255, v, v, v);
			}
		}

		return image;
	}

	private sealed class ToleranceComparer : IEqualityComparer<uint>
	{
		private readonly int tolerance;

		public ToleranceComparer(int tolerance)
		{
			this.tolerance = tolerance;
		}

		public bool Equals(uint x, uint y) => ImageComparer.Distance(x, y) <= this.tolerance;

		public int GetHashCode(uint obj) => 0;
	}
}
