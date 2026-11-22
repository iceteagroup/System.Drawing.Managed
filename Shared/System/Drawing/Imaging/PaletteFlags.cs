// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging;

/// <summary>Specifies the type of color data in a palette: with alpha, grayscale only, or halftone.</summary>
[Flags]
public enum PaletteFlags
{
	/// <summary>The palette has alpha data.</summary>
	HasAlpha = 0x0001,

	/// <summary>The palette has grayscale data only.</summary>
	GrayScale = 0x0002,

	/// <summary>The palette has halftone data.</summary>
	Halftone = 0x0004,
}
