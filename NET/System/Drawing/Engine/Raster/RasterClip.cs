// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;

namespace System.Drawing.Engine.Raster;

/// <summary>
/// A device-space clip for the compositor: a scan region, optionally refined by an antialiased coverage mask.
/// Drawing through a clip intersects each coverage span with the region's intervals (and multiplies it by the mask)
/// row by row, without copying the target.
/// </summary>
/// <remarks>
/// GDI+ clips aliased: <c>Graphics.Clip</c>/<c>SetClip</c> with a path is converted to region scans with the aliased
/// pixel inclusion rule regardless of <c>SmoothingMode</c>, so clipped edges are hard. That is the default here
/// (<see cref="FromPolygon"/> with <c>antialias: false</c>). The mask form is an opt-in extension for soft clips.
/// GDI+ parity: unverified (whether GDI+ applies the pixel offset mode when converting a clip path to scans).
/// </remarks>
internal sealed class RasterClip
{
	/// <summary>Initializes a new instance of the <see cref="RasterClip"/> class from a region and an optional
	/// mask.</summary>
	public RasterClip(ScanRegion region, CoverageMask? mask = null)
	{
		Arguments.ThrowIfNull(region);
		if (mask != null)
		{
			region = region.Intersect(mask.Bounds);
		}

		this.Region = region;
		this.Mask = mask;
	}

	/// <summary>Gets the clip region (pixels outside are never touched).</summary>
	public ScanRegion Region { get; }

	/// <summary>Gets the optional coverage mask multiplied into the coverage inside <see cref="Region"/>.</summary>
	public CoverageMask? Mask { get; }

	/// <summary>Gets the bounds of the pixels the clip lets through.</summary>
	public Rectangle Bounds => this.Region.GetBounds();

	/// <summary>Gets a value indicating whether the clip lets nothing through.</summary>
	public bool IsEmpty => this.Region.IsEmpty;

	/// <summary>
	/// Creates a clip from a device-space polygon, intersected with <paramref name="current"/> when given (the GDI+
	/// clip combine with <c>CombineMode.Intersect</c>).
	/// </summary>
	/// <param name="polygon">The clip polygon in device coordinates.</param>
	/// <param name="pixelCenter">0 or 0.5, see <see cref="RasterSettings.PixelCenter"/>.</param>
	/// <param name="antialias">false (default, GDI+ behaviour) for a hard region clip; true for a soft clip mask.</param>
	/// <param name="deviceBounds">The device rectangle the clip is computed in (typically the target bounds). Required
	/// for a soft mask; for a region clip an empty rectangle means unbounded.</param>
	/// <param name="current">The clip to intersect with, or null.</param>
	public static RasterClip FromPolygon(Polygon polygon, float pixelCenter, bool antialias = false, Rectangle deviceBounds = default, RasterClip? current = null)
		=> FromPolygon(polygon, pixelCenter, antialias, deviceBounds, current, pooledMask: false);

	/// <summary>
	/// <see cref="FromPolygon(Polygon, float, bool, Rectangle, RasterClip?)"/>; with <paramref name="pooledMask"/> the
	/// soft mask's bytes come from the array pool and the caller calls <see cref="CoverageMask.Release"/> on
	/// <see cref="Mask"/> once no clip uses it (a renderer that makes a clip mask per clipped element and frame).
	/// </summary>
	public static RasterClip FromPolygon(Polygon polygon, float pixelCenter, bool antialias, Rectangle deviceBounds, RasterClip? current, bool pooledMask)
	{
		Arguments.ThrowIfNull(polygon);
		if (!antialias)
		{
			ScanRegion region = ScanRegion.FromPolygon(polygon, pixelCenter, bounds: deviceBounds.IsEmpty ? null : deviceBounds);
			return current == null ? new RasterClip(region) : current.Intersect(region);
		}

		Rectangle bounds = deviceBounds;
		if (current != null)
		{
			bounds = Rectangle.Intersect(bounds, current.Bounds);
		}

		CoverageMask mask = CoverageMask.FromPolygon(polygon, bounds, true, pixelCenter, null, pooledMask);
		if (current != null)
		{
			mask.Intersect(current.Region);
			if (current.Mask != null)
			{
				mask.Intersect(current.Mask);
			}
		}

		return new RasterClip(current?.Region ?? ScanRegion.Infinite, mask);
	}

	/// <summary>Gets this clip intersected with a region.</summary>
	public RasterClip Intersect(ScanRegion region)
	{
		Arguments.ThrowIfNull(region);
		return new RasterClip(this.Region.Intersect(region), this.Mask);
	}
}
