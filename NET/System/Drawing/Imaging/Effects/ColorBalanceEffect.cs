// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER

namespace System.Drawing.Imaging.Effects;

/// <summary>
/// Adjusts the color balance of an image.
/// </summary>
public class ColorBalanceEffect : Effect
{
	/// <summary>
	/// Initializes a new instance of the <see cref="ColorBalanceEffect"/> class.
	/// </summary>
	/// <param name="cyanRed">
	/// Integer in the range -100 through 100 that specifies a change in the amount of red in the image. If the value
	/// is 0, there is no change. As the value moves from 0 to 100, the amount of red in the image increases and the
	/// amount of cyan decreases. As the value moves from 0 to -100, the amount of red in the image decreases and the
	/// amount of cyan increases.
	/// </param>
	/// <param name="magentaGreen">
	/// Integer in the range -100 through 100 that specifies a change in the amount of green in the image (positive:
	/// more green and less magenta).
	/// </param>
	/// <param name="yellowBlue">
	/// Integer in the range -100 through 100 that specifies a change in the amount of blue in the image (positive: more
	/// blue and less yellow).
	/// </param>
	/// <exception cref="ArgumentException">
	/// <paramref name="cyanRed"/>, <paramref name="magentaGreen"/>, or <paramref name="yellowBlue"/> is less than
	/// -100 or greater than 100.
	/// </exception>
	public ColorBalanceEffect(int cyanRed, int magentaGreen, int yellowBlue)
	{
		CheckRange(cyanRed, -100, 100, nameof(cyanRed));
		CheckRange(magentaGreen, -100, 100, nameof(magentaGreen));
		CheckRange(yellowBlue, -100, 100, nameof(yellowBlue));
		this.CyanRed = cyanRed;
		this.MagentaGreen = magentaGreen;
		this.YellowBlue = yellowBlue;
	}

	/// <summary>
	/// Gets the change in the amount of red (positive) or cyan (negative), -100 through 100.
	/// </summary>
	public int CyanRed { get; }

	/// <summary>
	/// Gets the change in the amount of green (positive) or magenta (negative), -100 through 100.
	/// </summary>
	public int MagentaGreen { get; }

	/// <summary>
	/// Gets the change in the amount of blue (positive) or yellow (negative), -100 through 100.
	/// </summary>
	public int YellowBlue { get; }

	/// <inheritdoc/>
	// GDI+ parity: unverified (a positive value moves the channel that part of the way to full intensity, a negative
	// one scales it down by that part).
	internal override void Apply(Bitmap bitmap, Rectangle area)
		=> ApplyTables(bitmap, area, Shift(this.CyanRed), Shift(this.MagentaGreen), Shift(this.YellowBlue), null);

	private static byte[] Shift(int value)
	{
		float v = value / 100F;
		return Table(x => v >= 0 ? x + ((1F - x) * v) : x * (1F + v));
	}
}
#endif
