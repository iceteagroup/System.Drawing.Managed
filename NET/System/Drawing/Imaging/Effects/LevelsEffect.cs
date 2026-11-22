// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER

namespace System.Drawing.Imaging.Effects;

/// <summary>
/// Adjusts the light, mid-tone, or dark areas of an image.
/// </summary>
public class LevelsEffect : Effect
{
	/// <summary>
	/// Initializes a new instance of the <see cref="LevelsEffect"/> class.
	/// </summary>
	/// <param name="highlight">
	/// Integer in the range 0 through 100 that specifies which pixels should be lightened. Setting highlight to 100
	/// specifies no change. Setting highlight to t specifies that a color channel value is increased if it is already
	/// greater than t percent of full intensity.
	/// </param>
	/// <param name="midtone">
	/// Integer in the range -100 through 100 that specifies how much to lighten or darken an image. Color channel values
	/// in the middle of the intensity range are altered more than color channel values near the minimum or maximum
	/// intensity. A value of 0 specifies no change. Positive values specify that the mid-tones are made lighter, and
	/// negative values specify that the mid-tones are made darker.
	/// </param>
	/// <param name="shadow">
	/// Integer in the range 0 through 100 that specifies which pixels should be darkened. Setting shadow to 0 specifies
	/// no change. Setting shadow to t specifies that a color channel value is decreased if it is already less than t
	/// percent of full intensity.
	/// </param>
	/// <exception cref="ArgumentException">
	/// <paramref name="highlight"/> or <paramref name="shadow"/> is less than 0 or greater than 100 or
	/// <paramref name="midtone"/> is less than -100 or greater than 100.
	/// </exception>
	public LevelsEffect(int highlight, int midtone, int shadow)
	{
		CheckRange(highlight, 0, 100, nameof(highlight));
		CheckRange(midtone, -100, 100, nameof(midtone));
		CheckRange(shadow, 0, 100, nameof(shadow));
		this.Highlight = highlight;
		this.Midtone = midtone;
		this.Shadow = shadow;
	}

	/// <summary>
	/// Gets the highlight threshold.
	/// </summary>
	public int Highlight { get; }

	/// <summary>
	/// Gets the midtone adjustment.
	/// </summary>
	public int Midtone { get; }

	/// <summary>
	/// Gets the shadow threshold.
	/// </summary>
	public int Shadow { get; }

	/// <inheritdoc/>
	// GDI+ parity: unverified (the channels from Shadow to Highlight percent are stretched over the full range, then
	// the mid-tones are moved by a gamma of 2 ^ (-Midtone / 100)).
	internal override void Apply(Bitmap bitmap, Rectangle area)
	{
		float black = this.Shadow / 100F;
		float white = Math.Max(this.Highlight / 100F, black + (1F / 255F));
		float gamma = MathF.Pow(2F, -this.Midtone / 100F);
		byte[] table = Table(x => MathF.Pow(Math.Clamp((x - black) / (white - black), 0F, 1F), gamma));
		ApplyTables(bitmap, area, table, table, table, null);
	}
}
#endif
