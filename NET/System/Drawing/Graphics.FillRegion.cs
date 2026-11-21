// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Raster;
using System.Numerics;

namespace System.Drawing;

/// <summary>
/// Encapsulates a GDI+ drawing surface.
/// </summary>
public partial class Graphics
{
	/// <summary>
	/// Fills the interior of a <see cref="Region"/>.
	/// </summary>
	/// <param name="brush"><see cref="Brush"/> that determines the characteristics of the fill.</param>
	/// <param name="region"><see cref="Region"/> that represents the area to fill.</param>
	/// <remarks>
	/// As in GDI+, the region is transformed to the device and filled as its scans (whole pixels, no antialiasing).
	/// </remarks>
	public void FillRegion(Brush brush, Region region)
	{
		Arguments.ThrowIfNull(brush);
		Arguments.ThrowIfNull(region);
		this.ThrowIfDisposed();
		if (this.recorder is { } recorder)
		{
			recorder.FillRegion(this, brush, region);
			return;
		}

		// Regions are scans with the GDI+ rule (pixel centres at integers); with StrictPixelOffset the pixel offset mode
		// applies like for any fill.
		float center = this.StrictPixelOffset ? this.FillPixelCenter : 0F;
		Size size = this.image.GetDrawingBuffer() is not null ? this.SurfaceSize : Size.Empty;
		Rectangle bounds = new(Point.Empty, size);
		Matrix3x2 worldToDevice = this.GetWorldToDevice();
		if (worldToDevice.IsIdentity)
		{
			this.FillScans(brush, region.GetScans(center, bounds));
			return;
		}

		using Region device = region.Clone();
		device.Transform(worldToDevice);
		ScanRegion scans = device.GetScans(center, bounds);
		this.FillScans(brush, scans);
	}
}
