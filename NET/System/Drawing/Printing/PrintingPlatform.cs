// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Drawing.Imaging.Metafiles.Recording;
using System.Drawing.Printing.Native;

namespace System.Drawing.Printing;

/// <summary>
/// The platform parts of printing on .NET: the native backend (winspool on Windows, CUPS on Linux and macOS), page
/// metafiles recorded by the managed EMF+ recorder, and page graphics in the print mode of <see cref="Graphics"/>.
/// </summary>
internal static class PrintingPlatform
{
	/// <summary>Creates the native backend of the platform.</summary>
	/// <returns>The winspool backend on Windows; the CUPS backend on Linux and macOS when libcups loads; otherwise
	/// <see langword="null"/> (Android, iOS, browsers).</returns>
	public static PrintingBackend? CreateNativeBackend()
	{
		if (OperatingSystem.IsWindows())
		{
			return new WinspoolPrintingBackend();
		}

#if NET
		if (OperatingSystem.IsLinux() || OperatingSystem.IsMacOS() || OperatingSystem.IsFreeBSD())
		{
			return CupsPrintingBackend.TryCreate();
		}
#endif

		return null;
	}

	/// <summary>Creates an in-memory EMF+ metafile to record a page into.</summary>
	/// <param name="frameInches">The frame, in inches.</param>
	/// <param name="printer">The device of the printer to record against, as GDI+ does, or <see langword="null"/>
	/// for the 96 dpi reference display.</param>
	/// <param name="dpi">The resolution to record at, or <see langword="null"/> for the resolution of the printer (or 96
	/// dpi without one). With a printer its printable surface keeps its size; without one the device is the page.</param>
	/// <returns>The metafile.</returns>
	public static Metafile CreatePageMetafile(RectangleF frameInches, PrinterDevice? printer, float? dpi)
	{
		if (printer is { } p)
		{
			float sx = dpi is { } d ? d / p.DpiX : 1F, sy = dpi is { } e ? e / p.DpiY : 1F;
			MetafileReferenceDevice device = MetafileReferenceDevice.Printer(
				p.DpiX * sx,
				p.DpiY * sy,
				Math.Max(1, (int)MathF.Round(p.Width * sx)),
				Math.Max(1, (int)MathF.Round(p.Height * sy)),
				p.WidthMm,
				p.HeightMm);
			return Metafile.CreateRecording(frameInches, MetafileFrameUnit.Inch, EmfType.EmfPlusOnly, device);
		}

		if (dpi is { } r)
		{
			// The page at that resolution, its size in micrometers exact: the image is the page in whole pixels.
			MetafileReferenceDevice device = MetafileReferenceDevice.Raster(
				r,
				Math.Max(1, (int)MathF.Round(frameInches.Width * r)),
				Math.Max(1, (int)MathF.Round(frameInches.Height * r)));
			return Metafile.CreateRecording(frameInches, MetafileFrameUnit.Inch, EmfType.EmfPlusOnly, device);
		}

		return new(IntPtr.Zero, frameInches, MetafileFrameUnit.Inch, EmfType.EmfPlusOnly);
	}

	/// <summary>Makes <see cref="GraphicsUnit.Display"/> a hundredth of an inch on a page graphics.</summary>
	/// <param name="graphics">The graphics.</param>
	public static void SetPageUnit(Graphics graphics) => graphics.SetPrintPageMode();
}
