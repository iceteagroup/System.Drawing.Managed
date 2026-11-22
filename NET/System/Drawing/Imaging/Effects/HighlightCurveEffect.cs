// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER

namespace System.Drawing.Imaging.Effects;

/// <summary>
/// Increases or decreases the value of a color channel if that channel already has a value that is above half
/// intensity. You can use this effect to get more definition in the light areas of an image without affecting
/// the dark areas.
/// </summary>
public class HighlightCurveEffect : ColorCurveEffect
{
	/// <summary>
	/// Initializes a new instance of the <see cref="HighlightCurveEffect"/> class.
	/// </summary>
	/// <param name="channel">The channel or channels that the effect is applied to.</param>
	/// <param name="highlight">
	/// A value in the range of -100 through 100. A value of 0 specifies no change. Positive values specify that the
	/// light areas are made lighter, and negative values specify that the light areas are made darker.
	/// </param>
	/// <exception cref="ArgumentException"><paramref name="highlight"/> is less than -100 or greater than 100.</exception>
	public HighlightCurveEffect(CurveChannel channel, int highlight)
		: base(channel, highlight, -100, 100, nameof(highlight))
	{
	}

	/// <summary>
	/// Gets the highlight adjustment, -100 through 100.
	/// </summary>
	public int Highlight => this.AdjustValue;

	/// <inheritdoc/>
	// GDI+ parity: unverified (values above half intensity move towards white or black, more the lighter they are).
	private protected override float Curve(float x) => Tone(x, Math.Max(0F, (x - 0.5F) * 2F), this.AdjustValue);
}
#endif
