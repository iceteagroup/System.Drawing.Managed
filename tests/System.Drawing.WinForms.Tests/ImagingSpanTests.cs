// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.WinForms.Tests;

public class ImagingSpanTests
{
	[Fact]
	public void RemapSpanOverloadsEqualTheArrayVersion()
	{
		ColorMap[] maps =
		[
			new ColorMap { OldColor = Color.Red, NewColor = Color.Blue },
			new ColorMap { OldColor = Color.Lime, NewColor = Color.FromArgb(128, 255, 255, 0) },
		];
		(Color OldColor, Color NewColor)[] pairs = [(Color.Red, Color.Blue), (Color.Lime, Color.FromArgb(128, 255, 255, 0))];

		int[] expected = DrawRemapped(a => a.SetRemapTable(maps));
		Assert.Equal(expected, DrawRemapped(a => a.SetRemapTable(maps.AsSpan())));
		Assert.Equal(expected, DrawRemapped(a => a.SetRemapTable(pairs.AsSpan())));
		Assert.Equal(expected, DrawRemapped(a => a.SetRemapTable(ColorAdjustType.Bitmap, maps.AsSpan())));
		Assert.Equal(expected, DrawRemapped(a => a.SetRemapTable(ColorAdjustType.Default, pairs.AsSpan())));
		Assert.Equal(DrawRemapped(a => a.SetRemapTable(maps, ColorAdjustType.Brush)), DrawRemapped(a => a.SetBrushRemapTable(pairs.AsSpan())));
		Assert.Equal(DrawRemapped(a => a.SetBrushRemapTable(maps)), DrawRemapped(a => a.SetBrushRemapTable(maps.AsSpan())));

		// The remap changes the drawing: blue where the source is red.
		Assert.NotEqual(DrawRemapped(_ => { }), expected);
	}

	[Fact]
	public void RemapSpanIsCopied()
	{
		ColorMap[] maps = [new ColorMap { OldColor = Color.Red, NewColor = Color.Blue }];
		int[] expected = DrawRemapped(a => a.SetRemapTable(maps));
		Assert.Equal(expected, DrawRemapped(a =>
		{
			a.SetRemapTable(maps.AsSpan());
			maps[0].NewColor = Color.Green;
		}));
		maps[0].NewColor = Color.Blue;
	}

	[Fact]
	public void ColorMatrixSpanIsRowMajor()
	{
		float[] values = new float[25];
		for (int i = 0; i < 25; i++)
		{
			values[i] = i * 0.5F;
		}

		var matrix = new ColorMatrix(values);
		Assert.Equal(0F, matrix.Matrix00);
		Assert.Equal(0.5F, matrix.Matrix01);
		Assert.Equal(2.5F, matrix.Matrix10);
		Assert.Equal(12F, matrix.Matrix44);
		Assert.Equal(3.5F, matrix[1, 2]);

		float[][] jagged = new float[5][];
		for (int r = 0; r < 5; r++)
		{
			jagged[r] = values.AsSpan(r * 5, 5).ToArray();
		}

		var reference = new ColorMatrix(jagged);
		for (int r = 0; r < 5; r++)
		{
			for (int c = 0; c < 5; c++)
			{
				Assert.Equal(reference[r, c], matrix[r, c]);
			}
		}
	}

	[Theory]
	[InlineData(0)]
	[InlineData(24)]
	[InlineData(26)]
	public void ColorMatrixSpanOfAnotherLengthThrows(int length)
		=> Assert.Throws<ArgumentOutOfRangeException>(() => new ColorMatrix(new float[length].AsSpan()));

	private static int[] DrawRemapped(Action<ImageAttributes> setup)
	{
		using Bitmap source = new(4, 2, PixelFormat.Format32bppArgb);
		source.SetPixel(0, 0, Color.Red);
		source.SetPixel(1, 0, Color.Lime);
		source.SetPixel(2, 0, Color.White);
		source.SetPixel(3, 1, Color.Red);
		using Bitmap target = new(4, 2, PixelFormat.Format32bppArgb);
		using ImageAttributes attributes = new();
		setup(attributes);
		using (Graphics g = Graphics.FromImage(target))
		{
			g.DrawImage(source, new Rectangle(0, 0, 4, 2), 0, 0, 4, 2, GraphicsUnit.Pixel, attributes);
		}

		return RoundedRectangleTests.Pixels(target);
	}
}
