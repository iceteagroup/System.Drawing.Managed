// Copyright (c) Ice Tea Group LLC.

using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.Concurrency.Tests;

/// <summary>
/// <see cref="TextureBrush.InterpolationMode"/>, which GDI+ does not have: nearest-neighbour sampling of a brush.
/// </summary>
public class TextureBrushInterpolationTests
{
	private static readonly Color[] Texels = [Color.FromArgb(Color.Red.ToArgb()), Color.FromArgb(Color.Lime.ToArgb()), Color.FromArgb(Color.Blue.ToArgb()), Color.FromArgb(Color.White.ToArgb())];

	[Fact]
	public void DefaultIsBilinearAsInGdiPlus()
	{
		using Bitmap texture = Texture();
		using TextureBrush brush = new(texture);
		Assert.Equal(InterpolationMode.Bilinear, brush.InterpolationMode);

		// An enlarged texture is blended between its texels, also when the graphics asks for nearest neighbour.
		using Bitmap filled = Fill(brush, 8, InterpolationMode.NearestNeighbor);
		Assert.Contains(Pixels(filled), c => Array.IndexOf(Texels, c) < 0);
	}

	[Theory]
	[InlineData(8)]
	[InlineData(3)]
	public void NearestNeighborKeepsHardTexelEdges(int scale)
	{
		using Bitmap texture = Texture();
		using TextureBrush brush = new(texture) { InterpolationMode = InterpolationMode.NearestNeighbor };
		using Bitmap filled = Fill(brush, scale, InterpolationMode.Bilinear);
		for (int y = 0; y < filled.Height; y++)
		{
			for (int x = 0; x < filled.Width; x++)
			{
				Color expected = Texels[((y / scale % 2) * 2) + (x / scale % 2)];
				Assert.Equal(expected.ToArgb(), filled.GetPixel(x, y).ToArgb());
			}
		}
	}

	[Fact]
	public void NearestNeighborUnderRotationUsesOnlyTexelColors()
	{
		using Bitmap texture = Texture();
		using TextureBrush brush = new(texture) { InterpolationMode = InterpolationMode.NearestNeighbor };
		brush.RotateTransform(30);
		brush.ScaleTransform(5, 5);
		using Bitmap filled = new(40, 40, PixelFormat.Format32bppArgb);
		using (Graphics graphics = Graphics.FromImage(filled))
		{
			graphics.FillRectangle(brush, 0, 0, 40, 40);
		}

		Assert.All(Pixels(filled), c => Assert.True(Array.IndexOf(Texels, c) >= 0, c.ToString()));
	}

	[Fact]
	public void CloneKeepsTheMode()
	{
		using Bitmap texture = Texture();
		using TextureBrush brush = new(texture) { InterpolationMode = InterpolationMode.NearestNeighbor };
		using TextureBrush clone = (TextureBrush)brush.Clone();
		Assert.Equal(InterpolationMode.NearestNeighbor, clone.InterpolationMode);
	}

	[Fact]
	public void InvalidModeThrows()
	{
		using Bitmap texture = Texture();
		using TextureBrush brush = new(texture);
		Assert.Throws<InvalidEnumArgumentException>(() => brush.InterpolationMode = InterpolationMode.Invalid);
		Assert.Throws<InvalidEnumArgumentException>(() => brush.InterpolationMode = (InterpolationMode)8);
	}

	private static Bitmap Texture()
	{
		Bitmap texture = new(2, 2, PixelFormat.Format32bppArgb);
		for (int i = 0; i < 4; i++)
		{
			texture.SetPixel(i % 2, i / 2, Texels[i]);
		}

		return texture;
	}

	private static Bitmap Fill(TextureBrush brush, int scale, InterpolationMode graphicsMode)
	{
		brush.ScaleTransform(scale, scale);
		Bitmap filled = new(scale * 4, scale * 4, PixelFormat.Format32bppArgb);
		using Graphics graphics = Graphics.FromImage(filled);
		graphics.InterpolationMode = graphicsMode;
		graphics.FillRectangle(brush, 0, 0, filled.Width, filled.Height);
		return filled;
	}

	private static IEnumerable<Color> Pixels(Bitmap bitmap)
	{
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				yield return Color.FromArgb(bitmap.GetPixel(x, y).ToArgb());
			}
		}
	}
}
