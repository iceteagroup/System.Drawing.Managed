// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER

namespace System.Drawing.Imaging.Effects;

/// <summary>
/// Base class for several effects that can be applied to an image.
/// </summary>
public abstract class ColorCurveEffect : Effect
{
	private protected ColorCurveEffect(CurveChannel channel, int adjustValue, int min, int max, string name)
	{
		if (channel is < CurveChannel.All or > CurveChannel.Blue)
		{
			throw new ArgumentException("Parameter is not valid.", nameof(channel));
		}

		CheckRange(adjustValue, min, max, name);
		this.Channel = channel;
		this.AdjustValue = adjustValue;
	}

	/// <summary>
	/// Gets the channel or channels that the effect is applied to.
	/// </summary>
	public CurveChannel Channel { get; }

	/// <summary>
	/// Gets the adjustment value.
	/// </summary>
	private protected int AdjustValue { get; }

	/// <inheritdoc/>
	internal override void Apply(Bitmap bitmap, Rectangle area)
	{
		byte[] curve = Table(this.Curve);
		byte[] identity = Identity();
		ApplyTables(
			bitmap,
			area,
			this.Channel is CurveChannel.All or CurveChannel.Red ? curve : identity,
			this.Channel is CurveChannel.All or CurveChannel.Green ? curve : identity,
			this.Channel is CurveChannel.All or CurveChannel.Blue ? curve : identity,
			null);
	}

	/// <summary>Returns the adjusted value of a channel.</summary>
	/// <param name="x">The channel value on [0, 1].</param>
	/// <returns>The adjusted value (clamped by the caller).</returns>
	private protected abstract float Curve(float x);

	/// <summary>
	/// Moves <paramref name="x"/> by <paramref name="weight"/> times <paramref name="value"/> / 100 of the way to white
	/// (positive) or black (negative).
	/// </summary>
	/// <param name="x">The channel value on [0, 1].</param>
	/// <param name="weight">How much the value is concerned, 0 through 1.</param>
	/// <param name="value">The adjustment, -100 through 100.</param>
	/// <returns>The adjusted value.</returns>
	private protected static float Tone(float x, float weight, int value)
	{
		float v = value / 100F * weight;
		return v >= 0 ? x + ((1F - x) * v) : x + (x * v);
	}
}
#endif
