// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER

namespace System.Drawing.Imaging.Effects;

/// <summary>
/// Changes the brightness and contrast of an image.
/// </summary>
public class BrightnessContrastEffect : Effect
{
	/// <summary>
	/// Initializes a new instance of the <see cref="BrightnessContrastEffect"/> class.
	/// </summary>
	/// <param name="brightnessLevel">
	/// Integer in the range -255 through 255 that specifies the brightness level. If the value is 0, the brightness
	/// remains the same. As the value moves from 0 to 255, the brightness of the image increases. As the value moves
	/// from 0 to -255, the brightness of the image decreases.
	/// </param>
	/// <param name="contrastLevel">
	/// Integer in the range -100 through 100 that specifies the contrast level. If the value is 0, the contrast
	/// remains the same. As the value moves from 0 to 100, the contrast of the image increases. As the value moves
	/// from 0 to -100, the contrast of the image decreases.
	/// </param>
	/// <exception cref="ArgumentException">
	/// <paramref name="brightnessLevel"/> is less than -255 or greater than 255 or <paramref name="contrastLevel"/>
	/// is less than -100 or greater than 100.
	/// </exception>
	public BrightnessContrastEffect(int brightnessLevel, int contrastLevel)
	{
		CheckRange(brightnessLevel, -255, 255, nameof(brightnessLevel));
		CheckRange(contrastLevel, -100, 100, nameof(contrastLevel));
		this.BrightnessLevel = brightnessLevel;
		this.ContrastLevel = contrastLevel;
	}

	/// <summary>
	/// Gets the brightness level, -255 through 255.
	/// </summary>
	public int BrightnessLevel { get; }

	/// <summary>
	/// Gets the contrast level, -100 through 100.
	/// </summary>
	public int ContrastLevel { get; }

	/// <inheritdoc/>
	// GDI+ parity: unverified (the brightness is added to each channel, then the contrast scales the distance to the
	// middle grey).
	internal override void Apply(Bitmap bitmap, Rectangle area)
	{
		float add = this.BrightnessLevel / 255F;
		float k = ContrastFactor(this.ContrastLevel);
		byte[] table = Table(x => ((x + add - 0.5F) * k) + 0.5F);
		ApplyTables(bitmap, area, table, table, table, null);
	}
}
#endif
