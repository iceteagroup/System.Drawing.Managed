// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER
namespace System.Drawing.Imaging;

/// <summary>The color palette types of <see cref="ColorPalette(PaletteType)"/> and <see cref="Bitmap.ConvertFormat(PixelFormat, DitherType, PaletteType, ColorPalette?, float)"/>.</summary>
public enum PaletteType
{
	/// <summary>A custom palette given by the caller.</summary>
	Custom = 0,

	/// <summary>A palette computed from the colors of a bitmap (<see cref="ColorPalette.CreateOptimalPalette"/>).</summary>
	Optimal = 1,

	/// <summary>Two colors, black and white (1 bit per pixel).</summary>
	FixedBlackAndWhite = 2,

	/// <summary>The 16 colors of the system palette, which contain the 8 on/off combinations of red, green and blue (4 bits per pixel).</summary>
	FixedHalftone8 = 3,

	/// <summary>Three intensities of red, green and blue and the 16 system colors: 35 colors.</summary>
	FixedHalftone27 = 4,

	/// <summary>Four intensities of red, green and blue and the 16 system colors: 72 colors.</summary>
	FixedHalftone64 = 5,

	/// <summary>Five intensities of red, green and blue and the 16 system colors: 133 colors.</summary>
	FixedHalftone125 = 6,

	/// <summary>Six intensities of red, green and blue and the 16 system colors: 224 colors (the Windows halftone or Web palette).</summary>
	FixedHalftone216 = 7,

	/// <summary>Six intensities of red, seven of green and six of blue, without the system colors: 252 colors.</summary>
	FixedHalftone252 = 8,

	/// <summary>Eight intensities of red, eight of green and four of blue, without the system colors: 256 colors.</summary>
	FixedHalftone256 = 9,
}
#endif
