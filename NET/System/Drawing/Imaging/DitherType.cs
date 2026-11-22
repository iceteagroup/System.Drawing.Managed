// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER
namespace System.Drawing.Imaging;

/// <summary>The algorithm for dithering an image to a reduced color palette (<see cref="Bitmap.ConvertFormat(PixelFormat, DitherType, PaletteType, ColorPalette?, float)"/>).</summary>
public enum DitherType
{
	/// <summary>No dithering: each pixel takes the nearest color of the palette (any palette but <see cref="PaletteType.Custom"/>).</summary>
	None = 0,

	/// <summary>No dithering: each pixel takes the nearest color of the palette (any palette).</summary>
	Solid = 1,

	/// <summary>Ordered dithering with a 4 x 4 matrix, for the fixed palettes and 16 bits-per-pixel formats.</summary>
	Ordered4x4 = 2,

	/// <summary>Ordered dithering with an 8 x 8 matrix, for the fixed palettes.</summary>
	Ordered8x8 = 3,

	/// <summary>Ordered dithering with a 16 x 16 matrix, for the fixed palettes.</summary>
	Ordered16x16 = 4,

	/// <summary>Spiral dithering with a 4 x 4 matrix, for the fixed palettes.</summary>
	Spiral4x4 = 5,

	/// <summary>Spiral dithering with an 8 x 8 matrix, for the fixed palettes.</summary>
	Spiral8x8 = 6,

	/// <summary>Dual spiral dithering with a 4 x 4 matrix, for the fixed palettes.</summary>
	DualSpiral4x4 = 7,

	/// <summary>Dual spiral dithering with an 8 x 8 matrix, for the fixed palettes.</summary>
	DualSpiral8x8 = 8,

	/// <summary>Error diffusion, for any palette.</summary>
	ErrorDiffusion = 9,
}
#endif
