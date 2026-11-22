// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER

namespace System.Drawing.Imaging.Effects;

/// <summary>
/// Sharpens an image.
/// </summary>
public class SharpenEffect : Effect
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SharpenEffect"/> class.
	/// </summary>
	/// <param name="radius">
	/// Real number that specifies the sharpening radius (the radius of the convolution kernel) in pixels. The radius
	/// must be in the range 0 through 256. As the radius increases, more surrounding pixels are involved in calculating
	/// the new value of a given pixel.
	/// </param>
	/// <param name="amount">
	/// Real number in the range 0 through 100 that specifies the amount of sharpening to be applied. A value of 0
	/// specifies no sharpening. As the value of amount increases, the sharpness increases.
	/// </param>
	/// <exception cref="ArgumentException">
	/// <paramref name="radius"/> is less than 0 or greater than 256 or <paramref name="amount"/> is less than 0
	/// or greater than 100.
	/// </exception>
	public SharpenEffect(float radius, float amount)
	{
		CheckRange(radius, 0, 256, nameof(radius));
		CheckRange(amount, 0, 100, nameof(amount));
		this.Radius = radius;
		this.Amount = amount;
	}

	/// <summary>
	/// Gets the sharpening radius (the radius of the convolution kernel) in pixels, 0 through 256.
	/// </summary>
	public float Radius { get; }

	/// <summary>
	/// Gets the amount of sharpening, 0 (none) through 100.
	/// </summary>
	public float Amount { get; }

	/// <inheritdoc/>
	// GDI+ parity: unverified (an unsharp mask: each channel moves away from the Gaussian blur of the area, standard
	// deviation a third of the radius, by Amount / 100 of the difference).
	internal override unsafe void Apply(Bitmap bitmap, Rectangle area)
	{
		if (this.Radius == 0 || this.Amount == 0)
		{
			return;
		}

		using Bitmap blurred = bitmap.Clone(area, PixelFormat.Format32bppArgb);
		ImageEffects.GaussianBlur(blurred, new Rectangle(0, 0, area.Width, area.Height), this.Radius / 3F, BlurEdgeMode.Duplicate);
		BitmapData soft = blurred.LockBits(new Rectangle(0, 0, area.Width, area.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			float k = this.Amount / 100F;
			byte* source = (byte*)soft.Scan0;
			int stride = soft.Stride;
			int y = 0;
			ApplyRows(bitmap, area, row =>
			{
				var b = new ReadOnlySpan<byte>(source + ((long)y * stride), row.Length);
				for (int i = 0; i < row.Length; i++)
				{
					if ((i & 3) != 3)
					{
						row[i] = (byte)Math.Clamp((int)MathF.Round(row[i] + ((row[i] - b[i]) * k)), 0, 255);
					}
				}

				y++;
			});
		}
		finally
		{
			blurred.UnlockBits(soft);
		}
	}
}
#endif
