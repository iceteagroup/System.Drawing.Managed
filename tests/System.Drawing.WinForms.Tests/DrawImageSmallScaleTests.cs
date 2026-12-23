// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Svg;
using System.IO;
using System.Text;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// DrawImage at very small scales (dotnet/winforms#11248): an image reduced a thousand times or more in both directions
/// keeps its color and its opacity.
/// </summary>
public class DrawImageSmallScaleTests
{
	private static readonly Color Fill = Color.FromArgb(255, 200, 100, 50);

	[Theory]
	[InlineData(1000, 1)]
	[InlineData(1001, 1)]
	[InlineData(2048, 2)]
	[InlineData(4096, 1)]
	[InlineData(4096, 3)]
	public void ReducedBitmapKeepsItsColor(int size, int target)
	{
		using Bitmap source = CreateBitmap(size);
		foreach (InterpolationMode mode in new[] { InterpolationMode.NearestNeighbor, InterpolationMode.Bilinear, InterpolationMode.Bicubic })
		{
			using Bitmap result = Draw(target, g =>
			{
				g.InterpolationMode = mode;
				g.PixelOffsetMode = PixelOffsetMode.Half;
				g.DrawImage(source, new Rectangle(0, 0, target, target), 0, 0, size, size, GraphicsUnit.Pixel);
			});
			AssertFilled(result);
		}
	}

	// With mirrored edges the high quality filters have no transparent pixels to blend with.
	[Theory]
	[InlineData(InterpolationMode.HighQualityBilinear)]
	[InlineData(InterpolationMode.HighQualityBicubic)]
	public void HighQualityFiltersKeepTheColorWithMirroredEdges(InterpolationMode mode)
	{
		using Bitmap source = CreateBitmap(4096);
		using ImageAttributes attributes = new();
		attributes.SetWrapMode(WrapMode.TileFlipXY);
		using Bitmap result = Draw(3, g =>
		{
			g.InterpolationMode = mode;
			g.PixelOffsetMode = PixelOffsetMode.Half;
			g.DrawImage(source, new Rectangle(0, 0, 3, 3), 0, 0, 4096, 4096, GraphicsUnit.Pixel, attributes);
		});
		AssertFilled(result);
	}

	[Fact]
	public void WorldTransformationCountsLikeTheDestinationSize()
	{
		using Bitmap source = CreateBitmap(2048);
		using Bitmap result = Draw(1, g =>
		{
			g.ScaleTransform(1F / 2048F, 1F / 2048F);
			g.DrawImage(source, 0, 0, 2048, 2048);
		});
		AssertFilled(result);
	}

	[Fact]
	public void ReducedSvgImageIsDrawn()
	{
		using MemoryStream stream = new(Encoding.UTF8.GetBytes(
			"<svg xmlns='http://www.w3.org/2000/svg' width='4000' height='4000'><rect width='4000' height='4000' fill='rgb(200,100,50)'/></svg>"));
		using Image svg = Image.FromStream(stream);
		Assert.IsType<SvgImage>(svg);
		using Bitmap result = Draw(2, g => g.DrawImage(svg, 0, 0, 2, 2));
		AssertFilled(result);
	}

	// Destinations without an area, or too small to reach a pixel, draw nothing and do not throw.
	[Theory]
	[InlineData(0F, 10F)]
	[InlineData(10F, 0F)]
	[InlineData(1E-20F, 1E-20F)]
	[InlineData(1E-38F, 1E-38F)]
	[InlineData(1E-45F, 1E-45F)]
	public void DestinationWithoutAreaDrawsNothing(float width, float height)
	{
		using Bitmap source = CreateBitmap(100);
		using Bitmap result = Draw(4, g => g.DrawImage(source, new RectangleF(1.3F, 1.3F, width, height)));
		for (int y = 0; y < 4; y++)
		{
			for (int x = 0; x < 4; x++)
			{
				Assert.Equal(0, result.GetPixel(x, y).ToArgb());
			}
		}
	}

	[Fact]
	public void ParallelogramWithParallelSidesDrawsNothing()
	{
		using Bitmap source = CreateBitmap(100);
		using Bitmap result = Draw(4, g => g.DrawImage(source, new PointF[] { new(0, 0), new(4, 4), new(2, 2) }));
		Assert.Equal(0, result.GetPixel(1, 1).ToArgb());
	}

	private static Bitmap CreateBitmap(int size)
	{
		Bitmap bitmap = new(size, size, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Fill);
		return bitmap;
	}

	private static Bitmap Draw(int size, Action<Graphics> draw)
	{
		Bitmap bitmap = new(size, size, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		draw(g);
		return bitmap;
	}

	private static void AssertFilled(Bitmap bitmap)
	{
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				Color c = bitmap.GetPixel(x, y);
				Assert.InRange(c.A, 254, 255);
				Assert.InRange(c.R, Fill.R - 1, Fill.R + 1);
				Assert.InRange(c.G, Fill.G - 1, Fill.G + 1);
				Assert.InRange(c.B, Fill.B - 1, Fill.B + 1);
			}
		}
	}
}
