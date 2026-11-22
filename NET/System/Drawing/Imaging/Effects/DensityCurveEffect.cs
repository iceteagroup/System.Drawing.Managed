// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER

namespace System.Drawing.Imaging.Effects;

/// <summary>
/// Simulates increasing or decreasing the film density of a photograph.
/// </summary>
public class DensityCurveEffect : ColorCurveEffect
{
	/// <summary>
	/// Initializes a new instance of the <see cref="DensityCurveEffect"/> class.
	/// </summary>
	/// <param name="channel">The channel or channels that the effect is applied to.</param>
	/// <param name="density">
	/// A value in the range of -256 through 256. A value of 0 specifies no change in density. Positive values specify
	/// increased density (lighter picture) and negative values specify decreased density (darker picture).
	/// </param>
	/// <exception cref="ArgumentException"><paramref name="density"/> is less than -256 or greater than 256.</exception>
	public DensityCurveEffect(CurveChannel channel, int density)
		: base(channel, density, -256, 256, nameof(density))
	{
	}

	/// <summary>
	/// Gets the density adjustment, -256 through 256.
	/// </summary>
	public int Density => this.AdjustValue;

	/// <inheritdoc/>
	// GDI+ parity: unverified (a gamma of 2 ^ (-Density / 128)).
	private protected override float Curve(float x) => MathF.Pow(x, MathF.Pow(2F, -this.AdjustValue / 128F));
}
#endif
