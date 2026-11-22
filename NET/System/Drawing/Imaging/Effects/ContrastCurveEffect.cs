// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER

namespace System.Drawing.Imaging.Effects;

/// <summary>
/// Increases or decreases the contrast of an image.
/// </summary>
public class ContrastCurveEffect : ColorCurveEffect
{
	/// <summary>
	/// Initializes a new instance of the <see cref="ContrastCurveEffect"/> class.
	/// </summary>
	/// <param name="channel">The channel or channels that the effect is applied to.</param>
	/// <param name="contrast">
	/// A value in the range of -100 through 100. A value of 0 specifies no change in contrast. Positive values
	/// specify increased contrast and negative values specify decreased contrast.
	/// </param>
	/// <exception cref="ArgumentException"><paramref name="contrast"/> is less than -100 or greater than 100.</exception>
	public ContrastCurveEffect(CurveChannel channel, int contrast)
		: base(channel, contrast, -100, 100, nameof(contrast))
	{
	}

	/// <summary>
	/// Gets the contrast adjustment, -100 through 100.
	/// </summary>
	public int Contrast => this.AdjustValue;

	/// <inheritdoc/>
	// GDI+ parity: unverified (the distance to the middle grey is scaled).
	private protected override float Curve(float x) => ((x - 0.5F) * ContrastFactor(this.AdjustValue)) + 0.5F;
}
#endif
