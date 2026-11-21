// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Printing;

/// <summary>
/// The device of a printer for a page, as GDI reports it for its device context: the logical resolution and the
/// printable surface in pixels and in whole millimeters. A print preview records its pages against it, as GDI+ does.
/// </summary>
/// <param name="DpiX">LOGPIXELSX.</param>
/// <param name="DpiY">LOGPIXELSY.</param>
/// <param name="Width">HORZRES: the printable width in pixels.</param>
/// <param name="Height">VERTRES: the printable height in pixels.</param>
/// <param name="WidthMm">HORZSIZE: the printable width in millimeters.</param>
/// <param name="HeightMm">VERTSIZE: the printable height in millimeters.</param>
internal readonly record struct PrinterDevice(float DpiX, float DpiY, int Width, int Height, int WidthMm, int HeightMm)
{
	/// <summary>
	/// Returns the device of a printable area at a resolution, its size in millimeters rounded as GDI rounds it.
	/// </summary>
	/// <param name="dpiX">The horizontal resolution.</param>
	/// <param name="dpiY">The vertical resolution.</param>
	/// <param name="area">The printable area in hundredths of an inch, in the orientation of the page.</param>
	/// <returns>The device.</returns>
	public static PrinterDevice FromArea(float dpiX, float dpiY, RectangleF area)
	{
		int width = Math.Max(1, (int)Math.Round(area.Width * dpiX / 100F));
		int height = Math.Max(1, (int)Math.Round(area.Height * dpiY / 100F));
		return new PrinterDevice(
			dpiX,
			dpiY,
			width,
			height,
			Math.Max(1, (int)Math.Round(width * 25.4 / dpiX)),
			Math.Max(1, (int)Math.Round(height * 25.4 / dpiY)));
	}
}
