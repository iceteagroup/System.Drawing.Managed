// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging.Metafiles.Recording;

/// <summary>
/// The reference device of a recording: its logical resolution (the <see cref="Graphics.DpiX"/> of the recording
/// graphics and the EmfPlusHeader resolution), its size in pixels and in millimeters (szlDevice, szlMillimeters and
/// szlMicrometers of the EMR_HEADER), and how the picture frame is written.
/// </summary>
/// <param name="DpiX">The logical horizontal resolution (LOGPIXELSX).</param>
/// <param name="DpiY">The logical vertical resolution (LOGPIXELSY).</param>
/// <param name="Width">The width of the device surface, in pixels (HORZRES).</param>
/// <param name="Height">The height of the device surface, in pixels (VERTRES).</param>
/// <param name="WidthMicrometers">The width of the device surface, in micrometers.</param>
/// <param name="HeightMicrometers">The height of the device surface, in micrometers.</param>
/// <param name="IsDisplay">Whether the device is a video display (the V flag of the EmfPlusHeader).</param>
internal readonly record struct MetafileReferenceDevice(
	float DpiX,
	float DpiY,
	int Width,
	int Height,
	int WidthMicrometers,
	int HeightMicrometers,
	bool IsDisplay)
{
	/// <summary>
	/// Gets the 96 dpi video display of 1920 x 1440 pixels (508 x 381 mm) that SDM records against by default.
	/// </summary>
	public static MetafileReferenceDevice Display { get; } = new(
		MetafileRecorder.ReferenceDpi,
		MetafileRecorder.ReferenceDpi,
		MetafileRecorder.ReferenceWidth,
		MetafileRecorder.ReferenceHeight,
		MetafileRecorder.ReferenceWidthMm * 1000,
		MetafileRecorder.ReferenceHeightMm * 1000,
		true);

	/// <summary>Gets the width of the device surface in whole millimeters (HORZSIZE).</summary>
	public int WidthMillimeters => Math.Max(1, (int)Math.Round(this.WidthMicrometers / 1000D));

	/// <summary>Gets the height of the device surface in whole millimeters (VERTSIZE).</summary>
	public int HeightMillimeters => Math.Max(1, (int)Math.Round(this.HeightMicrometers / 1000D));

	/// <summary>
	/// Creates a printer device: GDI+ records a page of a print preview against the device context of the printer.
	/// </summary>
	/// <param name="dpiX">LOGPIXELSX.</param>
	/// <param name="dpiY">LOGPIXELSY.</param>
	/// <param name="width">HORZRES: the printable width in pixels.</param>
	/// <param name="height">VERTRES: the printable height in pixels.</param>
	/// <param name="widthMm">HORZSIZE, in millimeters.</param>
	/// <param name="heightMm">VERTSIZE, in millimeters.</param>
	/// <returns>The device. Its size in micrometers is the size in whole millimeters, as GDI reports it, so the
	/// resolution of the header is (HORZRES / HORZSIZE) pixels per millimeter, as with GDI+.</returns>
	public static MetafileReferenceDevice Printer(float dpiX, float dpiY, int width, int height, int widthMm, int heightMm)
		=> new(dpiX, dpiY, Math.Max(1, width), Math.Max(1, height), Math.Max(1, widthMm) * 1000, Math.Max(1, heightMm) * 1000, false);

	/// <summary>
	/// Creates a device of an exact resolution (a raster page of a printing backend): its size in micrometers gives
	/// back the resolution, so the recorded frame plays onto the same pixels.
	/// </summary>
	/// <param name="dpi">The resolution.</param>
	/// <param name="width">The width in pixels.</param>
	/// <param name="height">The height in pixels.</param>
	/// <returns>The device.</returns>
	public static MetafileReferenceDevice Raster(float dpi, int width, int height)
	{
		width = Math.Max(1, width);
		height = Math.Max(1, height);
		return new(dpi, dpi, width, height, (int)Math.Round(width * 25400D / dpi), (int)Math.Round(height * 25400D / dpi), true);
	}
}
