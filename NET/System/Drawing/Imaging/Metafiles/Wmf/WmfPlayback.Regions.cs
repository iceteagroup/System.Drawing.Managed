// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Numerics;

namespace System.Drawing.Imaging.Metafiles.Wmf;

/// <content>
/// Clipping (INTERSECTCLIPRECT, EXCLUDECLIPRECT, OFFSETCLIPRGN, SELECTCLIPREGION), the region drawing records
/// (FILLREGION, FRAMEREGION, INVERTREGION, PAINTREGION) and flood fills. Region coordinates are logical units.
/// </content>
internal sealed partial class WmfPlayback
{
	/// <summary>Sets the effective clip: the caller's clip (and the destination) intersected with the metafile's clip.</summary>
	private void ApplyClip()
	{
		using Region effective = this.baseClip.Clone();
		if (this.dc.Clip is not null)
		{
			effective.Intersect(this.dc.Clip);
		}

		this.graphics.SetDeviceClip(effective);
	}

	private Region ToDeviceRegion(RectangleF logical)
	{
		Region region = new(logical);
		using Matrix matrix = new(this.logicalToDevice);
		region.Transform(matrix);
		return region;
	}

	private WmfRecordStatus ClipRect(RectangleF rect, bool exclude)
	{
		if (!this.EnsureTransform())
		{
			return WmfRecordStatus.Ignored;
		}

		Region device = this.ToDeviceRegion(rect);
		if (exclude)
		{
			this.dc.Clip ??= new Region();
			this.dc.Clip.Exclude(device);
			device.Dispose();
		}
		else if (this.dc.Clip is null)
		{
			this.dc.Clip = device;
		}
		else
		{
			this.dc.Clip.Intersect(device);
			device.Dispose();
		}

		this.ApplyClip();
		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus OffsetClip(int dx, int dy)
	{
		if (!this.EnsureTransform())
		{
			return WmfRecordStatus.Ignored;
		}

		if (this.dc.Clip is not null)
		{
			Vector2 delta = Vector2.TransformNormal(new Vector2(dx, dy), this.logicalToDevice);
			this.dc.Clip.Translate(delta.X, delta.Y);
			this.ApplyClip();
		}

		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus SelectClipRegion(WmfRegion? region)
	{
		if (!this.EnsureTransform())
		{
			return WmfRecordStatus.Ignored;
		}

		// A missing region (a NULL handle) removes the metafile's clip, as SelectClipRgn(NULL) does.
		this.dc.Clip?.Dispose();
		this.dc.Clip = region?.ToDeviceRegion(this.logicalToDevice);
		this.ApplyClip();
		return WmfRecordStatus.Played;
	}

	private (WmfRegion? Region, WmfBrush? Brush) GetRegionAndBrush(int first, int second)
	{
		// The fields are Region then Brush; accept the swapped order some writers produce.
		WmfObject? a = this.GetObject(first), b = this.GetObject(second);
		return (a as WmfRegion ?? b as WmfRegion, a as WmfBrush ?? b as WmfBrush);
	}

	private static GraphicsPath RegionPath(WmfRegion region)
	{
		GraphicsPath path = new(FillMode.Winding);
		foreach (Rectangle rectangle in region.Rectangles)
		{
			path.AddRectangle(rectangle);
		}

		return path;
	}

	private WmfRecordStatus FillRegion(int regionIndex, int brushIndex)
	{
		(WmfRegion? region, WmfBrush? brush) = this.GetRegionAndBrush(regionIndex, brushIndex);
		if (region is null || brush is null)
		{
			return WmfRecordStatus.Ignored;
		}

		return this.FillRegionWith(region, brush);
	}

	private WmfRecordStatus PaintRegion(int regionIndex)
		=> this.GetObject(regionIndex) is WmfRegion region ? this.FillRegionWith(region, this.dc.Brush) : WmfRecordStatus.Ignored;

	private WmfRecordStatus FillRegionWith(WmfRegion region, WmfBrush brush)
	{
		if (!this.EnsureTransform() || region.Rectangles.Length == 0 || this.dc.Rop2 == WmfRasterOps.R2Nop)
		{
			return WmfRecordStatus.Played;
		}

		using GraphicsPath path = RegionPath(region);
		using Brush? fill = this.CreateBrush(brush);
		if (fill is not null)
		{
			this.Render(path, fill, null);
		}

		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus InvertRegion(int regionIndex)
	{
		if (this.GetObject(regionIndex) is not WmfRegion region)
		{
			return WmfRecordStatus.Ignored;
		}

		if (!this.EnsureTransform() || region.Rectangles.Length == 0)
		{
			return WmfRecordStatus.Played;
		}

		using GraphicsPath path = RegionPath(region);
		using SolidBrush any = new(Color.Black);
		if (!this.CompositeRop2(path, any, null, WmfRasterOps.R2Not))
		{
			this.report.Warn("INVERTREGION needs the destination pixels, which are only available on Bitmap targets.");
			return WmfRecordStatus.Ignored;
		}

		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus FrameRegion(int regionIndex, int brushIndex, int width, int height)
	{
		(WmfRegion? region, WmfBrush? brush) = this.GetRegionAndBrush(regionIndex, brushIndex);
		if (region is null || brush is null)
		{
			return WmfRecordStatus.Ignored;
		}

		if (!this.EnsureTransform() || region.Rectangles.Length == 0)
		{
			return WmfRecordStatus.Played;
		}

		// The frame is the region minus the region eroded by the border width and height (an erosion by the four
		// axis offsets, exact for the rectilinear shapes regions are made of except at concave corners).
		width = Math.Max(Math.Abs(width), 1);
		height = Math.Max(Math.Abs(height), 1);
		using GraphicsPath path = RegionPath(region);
		using Region frame = new(path);
		using Region eroded = new(path);
		foreach ((int dx, int dy) in new[] { (width, 0), (-width, 0), (0, height), (0, -height) })
		{
			using Region shifted = new(path);
			shifted.Translate(dx, dy);
			eroded.Intersect(shifted);
		}

		frame.Exclude(eroded);
		using Brush? fill = this.CreateBrush(brush);
		if (fill is not null)
		{
			this.graphics.FillRegion(fill, frame);
		}

		return this.dc.Rop2 == WmfRasterOps.R2CopyPen ? WmfRecordStatus.Played : WmfRecordStatus.Approximated;
	}

	/// <summary>
	/// FLOODFILL and EXTFLOODFILL: fills with the brush, from a point, the connected device pixels that differ from a
	/// border colour (FLOODFILLBORDER) or that have a colour (FLOODFILLSURFACE). Needs the destination pixels.
	/// </summary>
	private WmfRecordStatus FloodFill(Vector2 point, uint colorRef, bool surface)
	{
		if (!this.EnsureTransform())
		{
			return WmfRecordStatus.Played;
		}

		using Brush? brush = this.CreateBrush(this.dc.Brush);
		Vector2 device = Vector2.Transform(point, this.logicalToDevice);
		int color = this.Resolve(colorRef).ToArgb() & 0xFFFFFF;
		if (brush is not null && !this.Compositor.FloodFill((int)MathF.Floor(device.X), (int)MathF.Floor(device.Y), color, surface, brush, this.logicalToDevice))
		{
			this.report.Warn("Flood fills need the destination pixels, which are only available on Bitmap targets.");
			return WmfRecordStatus.Ignored;
		}

		return WmfRecordStatus.Played;
	}
}
