// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Raster;

/// <summary>Helpers that map GDI+ graphics settings to raster parameters.</summary>
internal static class RasterSettings
{
	/// <summary>
	/// Gets the position of a pixel centre relative to its integer coordinate for a GDI+ pixel offset mode: 0 for
	/// None/Default/HighSpeed (pixel <c>x</c> covers [x - 0.5, x + 0.5)), 0.5 for Half/HighQuality (pixel <c>x</c>
	/// covers [x, x + 1)).
	/// </summary>
	public static float PixelCenter(PixelOffsetMode mode) => mode is PixelOffsetMode.Half or PixelOffsetMode.HighQuality ? 0.5f : 0f;

	/// <summary>Gets whether a GDI+ <c>SmoothingMode</c> value (Invalid -1, Default 0, HighSpeed 1, HighQuality 2,
	/// None 3, AntiAlias 4, AntiAlias8x4 5, AntiAlias8x8 6) antialiases.</summary>
	public static bool IsAntialiased(int smoothingMode) => smoothingMode is 2 or 4 or 5 or 6;

	/// <summary>Gets whether a compositing quality blends in linear light.</summary>
	public static bool IsGammaCorrected(CompositingQuality quality)
	{
		// GDI+ parity: unverified (whether HighQuality really blends gamma corrected like GammaCorrected, and which
		// transfer curve GDI+ uses: we use the sRGB curve).
		return quality is CompositingQuality.GammaCorrected or CompositingQuality.HighQuality;
	}
}
