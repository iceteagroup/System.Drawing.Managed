// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER

namespace System.Drawing.Imaging.Effects;

/// <summary>
/// Sets the black saturation of an image. The black saturation is the point at which the darkest areas of the image
/// are converted to black.
/// </summary>
public class BlackSaturationCurveEffect : ColorCurveEffect
{
	/// <summary>
	/// Initializes a new instance of the <see cref="BlackSaturationCurveEffect"/> class.
	/// </summary>
	/// <param name="channel">The channel or channels that the effect is applied to.</param>
	/// <param name="blackSaturation">
	/// A value of t specifies that the interval [t, 255] is mapped linearly to the interval [0, 255]. For example, if
	/// the value is 15, then color channel values in the interval [15, 255] are adjusted so that they spread out
	/// over the interval [0, 255]. Color channel values less than 15 are set to 0.
	/// </param>
	/// <exception cref="ArgumentException"><paramref name="blackSaturation"/> is less than 0 or greater than 254.</exception>
	public BlackSaturationCurveEffect(CurveChannel channel, int blackSaturation)
		: base(channel, blackSaturation, 0, 254, nameof(blackSaturation))
	{
	}

	/// <summary>
	/// Gets the black saturation: the interval [t, 255] is mapped to [0, 255].
	/// </summary>
	public int BlackSaturation => this.AdjustValue;

	/// <inheritdoc/>
	// GDI+ parity: unverified (the interval [t, 255] is stretched over [0, 255], as documented).
	private protected override float Curve(float x) => ((x * 255F) - this.AdjustValue) / (255F - this.AdjustValue);
}
#endif
