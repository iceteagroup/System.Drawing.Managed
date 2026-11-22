// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER

namespace System.Drawing.Imaging.Effects;

/// <summary>
/// Simulates increasing or decreasing the exposure of a photograph.
/// </summary>
public class ExposureCurveEffect : ColorCurveEffect
{
	/// <summary>
	/// Initializes a new instance of the <see cref="ExposureCurveEffect"/> class.
	/// </summary>
	/// <param name="channel">The channel or channels that the effect is applied to.</param>
	/// <param name="exposure">
	/// A value in the range of -256 through 256. A value of 0 specifies no change in exposure. Positive values
	/// specify increased exposure and negative values specify decreased exposure.
	/// </param>
	/// <exception cref="ArgumentException"><paramref name="exposure"/> is less than -256 or greater than 256.</exception>
	public ExposureCurveEffect(CurveChannel channel, int exposure)
		: base(channel, exposure, -256, 256, nameof(exposure))
	{
	}

	/// <summary>
	/// Gets the exposure adjustment, -256 through 256.
	/// </summary>
	public int Exposure => this.AdjustValue;

	/// <inheritdoc/>
	// GDI+ parity: unverified (the channels are multiplied by 2 ^ (Exposure / 128)).
	private protected override float Curve(float x) => x * MathF.Pow(2F, this.AdjustValue / 128F);
}
#endif
