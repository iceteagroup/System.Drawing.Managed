// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER

namespace System.Drawing.Imaging.Effects;

/// <summary>
/// Color matrix adjustment effect.
/// </summary>
/// <remarks>
/// <para>
/// See <see href="https://learn.microsoft.com/windows/win32/gdiplus/-gdiplus-recoloring-use">Recoloring</see>
/// for examples of using a color matrix to adjust the colors of an image.
/// </para>
/// </remarks>
public class ColorMatrixEffect : Effect
{
	// The matrix as it was when the effect was created (the effect does not follow later changes).
	private readonly float[] elements = new float[25];

	/// <summary>
	/// Initializes a new instance of the <see cref="ColorMatrixEffect"/> class.
	/// </summary>
	/// <param name="matrix">Color transform matrix.</param>
	/// <exception cref="ArgumentNullException"><paramref name="matrix"/> is <see langword="null"/>.</exception>
	public ColorMatrixEffect(ColorMatrix matrix)
	{
		Arguments.ThrowIfNull(matrix);
		for (int row = 0; row < 5; row++)
		{
			for (int column = 0; column < 5; column++)
			{
				this.elements[(row * 5) + column] = matrix[row, column];
			}
		}

		this.Matrix = matrix;
	}

	/// <summary>
	/// Gets the color transform matrix.
	/// </summary>
	/// <remarks>
	/// <para>
	/// <see cref="ColorMatrix"/> is mutable, but effects do not support changing the matrix after creation.
	/// </para>
	/// </remarks>
	public ColorMatrix Matrix { get; }

	/// <inheritdoc/>
	// GDI+ parity: unverified (the row vector (r, g, b, a, 1) on [0, 1] times the matrix, clamped, as ImageAttributes
	// applies a color matrix).
	internal override void Apply(Bitmap bitmap, Rectangle area)
	{
		float[] m = this.elements;
		ApplyRows(bitmap, area, row =>
		{
			for (int i = 0; i < row.Length; i += 4)
			{
				float b = row[i] / 255F, g = row[i + 1] / 255F, r = row[i + 2] / 255F, a = row[i + 3] / 255F;
				row[i + 2] = ToByte((r * m[0]) + (g * m[5]) + (b * m[10]) + (a * m[15]) + m[20]);
				row[i + 1] = ToByte((r * m[1]) + (g * m[6]) + (b * m[11]) + (a * m[16]) + m[21]);
				row[i] = ToByte((r * m[2]) + (g * m[7]) + (b * m[12]) + (a * m[17]) + m[22]);
				row[i + 3] = ToByte((r * m[3]) + (g * m[8]) + (b * m[13]) + (a * m[18]) + m[23]);
			}
		});
	}
}
#endif
