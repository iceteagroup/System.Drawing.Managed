// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

namespace System.Drawing
{
	/// <summary>
	/// Specifies how much an image is rotated and the axis used to flip the image.
	/// </summary>
	public enum RotateFlipType
	{
		/// <summary>
		/// Specifies no clockwise rotation and no flipping.
		/// </summary>
		RotateNoneFlipNone = 0,

		/// <summary>
		/// Specifies a 90-degree clockwise rotation without flipping.
		/// </summary>
		Rotate90FlipNone = 1,

		/// <summary>
		/// Specifies a 180-degree clockwise rotation without flipping.
		/// </summary>
		Rotate180FlipNone = 2,

		/// <summary>
		/// Specifies a 270-degree clockwise rotation without flipping.
		/// </summary>
		Rotate270FlipNone = 3,

		/// <summary>
		/// Specifies no clockwise rotation followed by a horizontal flip.
		/// </summary>
		RotateNoneFlipX = 4,

		/// <summary>
		/// Specifies a 90-degree clockwise rotation followed by a horizontal flip.
		/// </summary>
		Rotate90FlipX = 5,

		/// <summary>
		/// Specifies a 180-degree clockwise rotation followed by a horizontal flip.
		/// </summary>
		Rotate180FlipX = 6,

		/// <summary>
		/// Specifies a 270-degree clockwise rotation followed by a horizontal flip.
		/// </summary>
		Rotate270FlipX = 7,

		/// <summary>Specifies no rotation followed by a vertical flip (the same as <see cref="Rotate180FlipX"/>).</summary>
		RotateNoneFlipY = Rotate180FlipX,

		/// <summary>Specifies a 90-degree clockwise rotation followed by a vertical flip (the same as <see cref="Rotate270FlipX"/>).</summary>
		Rotate90FlipY = Rotate270FlipX,

		/// <summary>Specifies a 180-degree clockwise rotation followed by a vertical flip (the same as <see cref="RotateNoneFlipX"/>).</summary>
		Rotate180FlipY = RotateNoneFlipX,

		/// <summary>Specifies a 270-degree clockwise rotation followed by a vertical flip (the same as <see cref="Rotate90FlipX"/>).</summary>
		Rotate270FlipY = Rotate90FlipX,

		/// <summary>Specifies no rotation followed by a horizontal and a vertical flip (the same as <see cref="Rotate180FlipNone"/>).</summary>
		RotateNoneFlipXY = Rotate180FlipNone,

		/// <summary>Specifies a 90-degree clockwise rotation followed by a horizontal and a vertical flip (the same as <see cref="Rotate270FlipNone"/>).</summary>
		Rotate90FlipXY = Rotate270FlipNone,

		/// <summary>Specifies a 180-degree clockwise rotation followed by a horizontal and a vertical flip (the same as <see cref="RotateNoneFlipNone"/>).</summary>
		Rotate180FlipXY = RotateNoneFlipNone,

		/// <summary>Specifies a 270-degree clockwise rotation followed by a horizontal and a vertical flip (the same as <see cref="Rotate90FlipNone"/>).</summary>
		Rotate270FlipXY = Rotate90FlipNone,
	}
}
