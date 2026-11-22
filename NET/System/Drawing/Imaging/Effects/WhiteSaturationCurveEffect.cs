// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER

namespace System.Drawing.Imaging.Effects;

/// <summary>
/// Sets the white saturation of an image. The white saturation is the point at which the lightest areas of the image
/// are converted to white.
/// </summary>
public class WhiteSaturationCurveEffect : ColorCurveEffect
{
	/// <summary>
	/// Initializes a new instance of the <see cref="WhiteSaturationCurveEffect"/> class.
	/// </summary>
	/// <param name="channel">The channel or channels that the effect is applied to.</param>
	/// <param name="whiteSaturation">
	/// A value of t specifies that the interval [0, t] is mapped linearly to the interval [0, 255]. For example, if
	/// the value is 240, then color channel values in the interval [0, 240] are adjusted so that they spread out
	/// over the interval [0, 255]. Color channel values greater than 240 are set to 255.
	/// </param>
	/// <exception cref="ArgumentException"><paramref name="whiteSaturation"/> is less than 1 or greater than 255.</exception>
	public WhiteSaturationCurveEffect(CurveChannel channel, int whiteSaturation)
		: base(channel, whiteSaturation, 1, 255, nameof(whiteSaturation))
	{
	}

	/// <summary>
	/// Gets the white saturation: the interval [0, t] is mapped to [0, 255].
	/// </summary>
	public int WhiteSaturation => this.AdjustValue;

	/// <inheritdoc/>
	// GDI+ parity: unverified (the interval [0, t] is stretched over [0, 255], as documented).
	private protected override float Curve(float x) => x * 255F / this.AdjustValue;
}
#endif
