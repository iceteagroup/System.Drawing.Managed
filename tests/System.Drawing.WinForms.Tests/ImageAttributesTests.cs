// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// The settings of <see cref="ImageAttributes"/> and its categories. The expected colors and exceptions are those of GDI+
/// (measured on Windows 11 with System.Drawing.Common 11.0).
/// </summary>
public class ImageAttributesTests
{
	private static readonly ColorMatrix SwapRedAndGreen = new(0, 1, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1);

	[Theory]
	[InlineData(ColorAdjustType.Default)]
	[InlineData(ColorAdjustType.Bitmap)]
	public void TheFirstPairOfARepeatedColorIsUsed(ColorAdjustType type)
	{
		using var attributes = new ImageAttributes();
		attributes.SetRemapTable(Maps((Color.Red, Color.Blue), (Color.White, Color.Black), (Color.Red, Color.Lime)), type);
		Assert.Equal(Color.Blue.ToArgb(), Draw(Color.Red, attributes));

		attributes.SetRemapTable(Maps((Color.Red, Color.Lime), (Color.Red, Color.Blue)), type);
		Assert.Equal(Color.Lime.ToArgb(), Draw(Color.Red, attributes));
	}

	[Fact]
	public void RemappedColorsAreNotRemappedAgain()
	{
		using var attributes = new ImageAttributes();
		attributes.SetRemapTable(Maps((Color.Red, Color.Blue), (Color.Blue, Color.Lime)));
		Assert.Equal(Color.Blue.ToArgb(), Draw(Color.Red, attributes));
	}

	[Fact]
	public void ACategoryWithoutSettingsUsesTheDefaultOnes()
	{
		using var attributes = new ImageAttributes();
		Assert.Equal(Color.Red.ToArgb(), Draw(Color.Red, attributes));

		attributes.SetColorMatrix(SwapRedAndGreen);
		Assert.Equal(Color.Lime.ToArgb(), Draw(Color.Red, attributes));

		// Clearing what was never set is not a setting.
		attributes.ClearColorKey(ColorAdjustType.Bitmap);
		attributes.ClearOutputChannelColorProfile(ColorAdjustType.Bitmap);
		Assert.Equal(Color.Lime.ToArgb(), Draw(Color.Red, attributes));

		using var copy = (ImageAttributes)attributes.Clone();
		attributes.SetGamma(1, ColorAdjustType.Bitmap);
		Assert.Equal(Color.Red.ToArgb(), Draw(Color.Red, attributes));
		Assert.Equal(Color.Lime.ToArgb(), Draw(Color.Red, copy));
	}

	[Fact]
	public void NoOpTurnsTheAdjustmentOff()
	{
		using var attributes = new ImageAttributes();
		attributes.SetColorMatrix(SwapRedAndGreen);
		attributes.SetNoOp();
		Assert.Equal(Color.Red.ToArgb(), Draw(Color.Red, attributes));
		attributes.ClearNoOp();
		Assert.Equal(Color.Lime.ToArgb(), Draw(Color.Red, attributes));
	}

	[Fact]
	public void AColorProfileAloneKeepsTheColors()
	{
		using var attributes = new ImageAttributes();
		attributes.SetOutputChannelColorProfile("sRGB Color Space Profile.icm");
		Assert.Equal(Color.Red.ToArgb(), Draw(Color.Red, attributes));

		// It is a setting of its category, which no longer uses the default ones.
		attributes.SetColorMatrix(SwapRedAndGreen);
		Assert.Equal(Color.Lime.ToArgb(), Draw(Color.Red, attributes));
		attributes.SetOutputChannelColorProfile("sRGB Color Space Profile.icm", ColorAdjustType.Bitmap);
		Assert.Equal(Color.Red.ToArgb(), Draw(Color.Red, attributes));
	}

	[Fact]
	public void InvalidArgumentsThrow()
	{
		using var attributes = new ImageAttributes();
		Assert.Throws<ArgumentNullException>(() => attributes.SetOutputChannelColorProfile(null!));
		Assert.Throws<ArgumentException>(() => attributes.SetOutputChannelColorProfile(string.Empty));
		Assert.Throws<ArgumentException>(() => attributes.SetGamma(0));
		Assert.Throws<ArgumentException>(() => attributes.SetGamma(-1));
		Assert.Throws<ArgumentException>(() => attributes.SetGamma(1, ColorAdjustType.Count));
		Assert.Throws<ArgumentException>(() => attributes.SetColorMatrix(SwapRedAndGreen, ColorMatrixFlag.AltGrays));
		Assert.Throws<ArgumentException>(() => attributes.SetColorMatrix(SwapRedAndGreen, (ColorMatrixFlag)3));
	}

	[Fact]
	public void TheWrapModeIsClampUntilSet()
	{
		using var attributes = new ImageAttributes();
		Assert.Equal(WrapMode.Clamp, attributes.WrapMode);
		attributes.SetWrapMode(WrapMode.TileFlipXY, Color.Lime);
		Assert.Equal((WrapMode.TileFlipXY, Color.Lime), (attributes.WrapMode, attributes.WrapColor));
	}

	private static ColorMap[] Maps(params (Color Old, Color New)[] pairs)
		=> pairs.Select(p => new ColorMap { OldColor = p.Old, NewColor = p.New }).ToArray();

	private static int Draw(Color color, ImageAttributes attributes)
	{
		using var source = new Bitmap(4, 4, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(source))
		{
			g.Clear(color);
		}

		using var target = new Bitmap(4, 4, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(target))
		{
			g.DrawImage(source, new Rectangle(0, 0, 4, 4), 0, 0, 4, 4, GraphicsUnit.Pixel, attributes);
		}

		return target.GetPixel(1, 1).ToArgb();
	}
}
