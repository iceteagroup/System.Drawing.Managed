// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER

namespace System.Drawing.Imaging.Effects;

/// <summary>
/// Allows you to apply a tint to an image.
/// </summary>
public class TintEffect : Effect
{
	// The hue as GDI+ takes it, -180 through 180.
	private readonly int hue;

	/// <summary>
	/// Initializes a new instance of the <see cref="TintEffect"/> class.
	/// </summary>
	/// <param name="color">
	/// The color to be applied to the image.
	/// </param>
	/// <param name="amount">
	/// Integer in the range -100 through 100 that specifies how much the hue (given by the hue parameter) is
	/// strengthened or weakened. A value of 0 specifies no change. Positive values specify that the hue is
	/// strengthened and negative values specify that the hue is weakened.
	/// </param>
	/// <exception cref="ArgumentException"><paramref name="amount"/> is less than -100 or greater than 100.</exception>
	public TintEffect(Color color, int amount)
		: this((int)color.GetHue(), color.IsEmpty || color == Color.White ? 0 : amount)
	{
		// Without a color the hue is 0 (red): an amount of 0 keeps the image as it is.
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="TintEffect"/> class.
	/// </summary>
	/// <param name="hue">
	/// Integer in the range of 0 to 360 that specifies the hue to be strengthened or weakened.
	/// </param>
	/// <param name="amount">
	/// Integer in the range -100 through 100 that specifies how much the hue is strengthened or weakened. A value of 0
	/// specifies no change.
	/// </param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="hue"/> is less than 0 or greater than 360.</exception>
	/// <exception cref="ArgumentException"><paramref name="amount"/> is less than -100 or greater than 100.</exception>
	public TintEffect(int hue, int amount)
	{
		if (hue is < 0 or > 360)
		{
			throw new ArgumentOutOfRangeException(nameof(hue));
		}

		CheckRange(amount, -100, 100, nameof(amount));
		this.hue = hue > 180 ? hue - 360 : hue;
		this.Amount = amount;
	}

	/// <summary>
	/// Gets the hue to be strengthened or weakened, 0 through 360.
	/// </summary>
	public int Hue => this.hue < 0 ? this.hue + 360 : this.hue;

	/// <summary>
	/// Gets how much the hue is strengthened (positive) or weakened (negative), -100 through 100.
	/// </summary>
	public int Amount { get; }

	/// <inheritdoc/>
	// GDI+ parity: unverified (each pixel moves by |Amount| / 100 towards the color of the hue, or of the opposite hue
	// for a negative amount, at full saturation and the pixel's own luminance).
	internal override void Apply(Bitmap bitmap, Rectangle area)
	{
		if (this.Amount == 0)
		{
			return;
		}

		float h = (this.hue + (this.Amount < 0 ? 180F : 0F) + 360F) % 360F;
		float k = Math.Abs(this.Amount) / 100F;
		ApplyRows(bitmap, area, row =>
		{
			for (int i = 0; i < row.Length; i += 4)
			{
				float b = row[i] / 255F, g = row[i + 1] / 255F, r = row[i + 2] / 255F;
				float luminance = (0.299F * r) + (0.587F * g) + (0.114F * b);
				Hsl(h, luminance, out float tr, out float tg, out float tb);
				row[i] = ToByte(b + ((tb - b) * k));
				row[i + 1] = ToByte(g + ((tg - g) * k));
				row[i + 2] = ToByte(r + ((tr - r) * k));
			}
		});
	}

	/// <summary>Returns the color of a hue at full saturation and lightness <paramref name="l"/>.</summary>
	/// <param name="hue">The hue in degrees, 0 through 360.</param>
	/// <param name="l">The lightness on [0, 1].</param>
	/// <param name="r">The red channel.</param>
	/// <param name="g">The green channel.</param>
	/// <param name="b">The blue channel.</param>
	private static void Hsl(float hue, float l, out float r, out float g, out float b)
	{
		float c = 1F - Math.Abs((2F * l) - 1F);
		float x = c * (1F - Math.Abs(((hue / 60F) % 2F) - 1F));
		float m = l - (c / 2F);
		(r, g, b) = (int)(hue / 60F) switch
		{
			0 => (c, x, 0F),
			1 => (x, c, 0F),
			2 => (0F, c, x),
			3 => (0F, x, c),
			4 => (x, 0F, c),
			_ => (c, 0F, x),
		};
		r += m;
		g += m;
		b += m;
	}
}
#endif
