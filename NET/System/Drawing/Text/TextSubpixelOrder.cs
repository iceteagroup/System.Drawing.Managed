// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Text;

/// <summary>
/// The order of the color subpixels of the device that ClearType text is drawn for (see
/// <see cref="Graphics.TextSubpixelOrder"/>). This is an extension of System.Drawing.Managed.
/// </summary>
public enum TextSubpixelOrder
{
	/// <summary>No subpixel rendering: <see cref="TextRenderingHint.ClearTypeGridFit"/> text is drawn as grayscale (the default).</summary>
	None = 0,

	/// <summary>Horizontal red, green, blue stripes (most LCD monitors; Windows <c>FE_FONTSMOOTHINGORIENTATIONRGB</c>).</summary>
	Rgb = 1,

	/// <summary>Horizontal blue, green, red stripes (Windows <c>FE_FONTSMOOTHINGORIENTATIONBGR</c>).</summary>
	Bgr = 2,
}
