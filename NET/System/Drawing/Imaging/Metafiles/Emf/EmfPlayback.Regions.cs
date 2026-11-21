// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging.Metafiles.Wmf;
using System.Numerics;

namespace System.Drawing.Imaging.Metafiles.Emf;

/// <content>
/// Clipping (EMR_INTERSECTCLIPRECT, EMR_EXCLUDECLIPRECT, EMR_OFFSETCLIPRGN, EMR_EXTSELECTCLIPRGN, EMR_SETMETARGN,
/// EMR_SELECTCLIPPATH) and the region drawing records (EMR_FILLRGN, EMR_FRAMERGN, EMR_INVERTRGN, EMR_PAINTRGN) with
/// the RegionData structure ([MS-EMF] 2.2.24). Clip regions are kept in target pixels, as GDI keeps them in device
/// space; the regions of EMR_EXTSELECTCLIPRGN are in reference device pixels, the others in logical units.
/// </content>
internal sealed partial class EmfPlayback
{
	/// <summary>Sets the effective clip: the caller's clip (and the destination), the meta region and the clip region.</summary>
	private void ApplyClip()
	{
		using Region effective = this.baseClip.Clone();
		if (this.dc.MetaClip is not null)
		{
			effective.Intersect(this.dc.MetaClip);
		}

		if (this.dc.Clip is not null)
		{
			effective.Intersect(this.dc.Clip);
		}

		this.graphics.SetDeviceClip(effective);
	}

	/// <summary>Combines a region (owned by this method) into the clip with a RegionMode ([MS-EMF] 2.1.29).</summary>
	private WmfRecordStatus CombineClip(Region region, int mode)
	{
		Region? clip = this.dc.Clip;
		switch (mode)
		{
			case 1: // RGN_AND
				if (clip is null)
				{
					this.dc.Clip = region;
				}
				else
				{
					clip.Intersect(region);
					region.Dispose();
				}

				break;
			case 2: // RGN_OR: the union with the whole surface stays the whole surface.
				if (clip is not null)
				{
					clip.Union(region);
				}

				region.Dispose();
				break;
			case 3: // RGN_XOR
			case 4: // RGN_DIFF
				clip ??= this.dc.Clip = new Region();
				if (mode == 3)
				{
					clip.Xor(region);
				}
				else
				{
					clip.Exclude(region);
				}

				region.Dispose();
				break;
			case 5: // RGN_COPY
				clip?.Dispose();
				this.dc.Clip = region;
				break;
			default:
				region.Dispose();
				return WmfRecordStatus.Ignored;
		}

		this.ApplyClip();
		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus ClipRect((int Left, int Top, int Right, int Bottom) rect, bool exclude)
	{
		if (!this.EnsureTransform())
		{
			return WmfRecordStatus.Ignored;
		}

		Region region = new(Ltrb(rect));
		using (Matrix m = new(this.logicalToTarget))
		{
			region.Transform(m);
		}

		return this.CombineClip(region, exclude ? 4 : 1);
	}

	private WmfRecordStatus OffsetClip(Vector2 offset)
	{
		if (!this.EnsureTransform())
		{
			return WmfRecordStatus.Ignored;
		}

		if (this.dc.Clip is not null)
		{
			Vector2 delta = Vector2.TransformNormal(offset, this.logicalToTarget);
			this.dc.Clip.Translate(delta.X, delta.Y);
			this.ApplyClip();
		}

		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus ExtSelectClipRgn(in EmfRecord r)
	{
		// RgnDataSize, RegionMode, RgnData (in reference device pixels).
		uint size = r.U32(8);
		int mode = (int)r.U32(12);
		if (size == 0)
		{
			if (mode != 5)
			{
				return WmfRecordStatus.Ignored;
			}

			// RGN_COPY without a region: no clip.
			this.dc.Clip?.Dispose();
			this.dc.Clip = null;
			this.ApplyClip();
			return WmfRecordStatus.Played;
		}

		Rectangle[] rectangles = ReadRegionData(r.Slice(16, Math.Min(size, (uint)(r.Length - 16))));
		Region region = new WmfRegion(rectangles).ToDeviceRegion(this.refToTarget);
		return this.CombineClip(region, mode);
	}

	private WmfRecordStatus SetMetaRegion()
	{
		// The meta region becomes the intersection with the clip region, and the clip region is reset.
		if (this.dc.Clip is not null)
		{
			if (this.dc.MetaClip is null)
			{
				this.dc.MetaClip = this.dc.Clip;
			}
			else
			{
				this.dc.MetaClip.Intersect(this.dc.Clip);
				this.dc.Clip.Dispose();
			}

			this.dc.Clip = null;
		}

		this.ApplyClip();
		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus SelectClipPath(int mode)
	{
		if (this.pathOpen || this.path is null)
		{
			return WmfRecordStatus.Ignored;
		}

		using GraphicsPath device = this.path;
		this.path = null;
		device.FillMode = this.CurrentFillMode;
		device.CloseAllFigures();
		Region region = new(device);
		using (Matrix m = new(this.refToTarget))
		{
			region.Transform(m);
		}

		return this.CombineClip(region, mode);
	}

	/// <summary>Reads a RegionData object: a RegionDataHeader (Size, Type, CountRects, RgnSize, Bounds) and rectangles.</summary>
	private static Rectangle[] ReadRegionData(ReadOnlySpan<byte> data)
	{
		if (data.Length < 32)
		{
			throw new EmfFormatException("RegionData too short.");
		}

		uint headerSize = BinaryPrimitives.ReadUInt32LittleEndian(data);
		uint count = BinaryPrimitives.ReadUInt32LittleEndian(data[8..]);
		if (headerSize < 32 || headerSize > data.Length || count > EmfLimits.MaxRegionRectangles || headerSize + ((long)count * 16) > data.Length)
		{
			throw new EmfFormatException("Invalid RegionData.");
		}

		List<Rectangle> rectangles = new((int)count);
		for (int i = 0; i < count; i++)
		{
			ReadOnlySpan<byte> rect = data.Slice((int)headerSize + (i * 16), 16);
			int left = BinaryPrimitives.ReadInt32LittleEndian(rect), top = BinaryPrimitives.ReadInt32LittleEndian(rect[4..]);
			int right = BinaryPrimitives.ReadInt32LittleEndian(rect[8..]), bottom = BinaryPrimitives.ReadInt32LittleEndian(rect[12..]);
			if (right > left && bottom > top)
			{
				rectangles.Add(new Rectangle(left, top, right - left, bottom - top));
			}
		}

		return rectangles.ToArray();
	}

	private static GraphicsPath RegionPath(Rectangle[] rectangles)
	{
		GraphicsPath shape = new(FillMode.Winding);
		foreach (Rectangle rectangle in rectangles)
		{
			shape.AddRectangle(rectangle);
		}

		return shape;
	}

	private WmfRecordStatus FillRgn(in EmfRecord r)
	{
		// Bounds, RgnDataSize, ihBrush, RgnData.
		Rectangle[] rectangles = ReadRegionData(r.Slice(32, Math.Min(r.U32(24), (uint)(r.Length - 32))));
		return this.GetObject(r.U32(28)) is WmfBrush brush ? this.FillRegion(rectangles, brush) : WmfRecordStatus.Ignored;
	}

	private WmfRecordStatus PaintRgn(in EmfRecord r)
	{
		// Bounds, RgnDataSize, RgnData.
		Rectangle[] rectangles = ReadRegionData(r.Slice(28, Math.Min(r.U32(24), (uint)(r.Length - 28))));
		return this.FillRegion(rectangles, this.dc.Brush);
	}

	private WmfRecordStatus FillRegion(Rectangle[] rectangles, WmfBrush brush)
	{
		if (!this.EnsureTransform() || rectangles.Length == 0 || this.dc.Rop2 == WmfRasterOps.R2Nop)
		{
			return WmfRecordStatus.Played;
		}

		using GraphicsPath shape = RegionPath(rectangles);
		using Brush? fill = this.CreateBrush(brush);
		if (fill is not null)
		{
			this.Render(shape, fill, null);
		}

		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus InvertRgn(in EmfRecord r)
	{
		Rectangle[] rectangles = ReadRegionData(r.Slice(28, Math.Min(r.U32(24), (uint)(r.Length - 28))));
		if (!this.EnsureTransform() || rectangles.Length == 0)
		{
			return WmfRecordStatus.Played;
		}

		using GraphicsPath shape = RegionPath(rectangles);
		using SolidBrush any = new(Color.Black);
		if (!this.compositor.CompositeRop2(shape, any, null, WmfRasterOps.R2Not, this.logicalToTarget))
		{
			this.report.Warn("EMR_INVERTRGN needs the destination pixels, which are only available on Bitmap targets.");
			return WmfRecordStatus.Ignored;
		}

		return WmfRecordStatus.Played;
	}

	private WmfRecordStatus FrameRgn(in EmfRecord r)
	{
		// Bounds, RgnDataSize, ihBrush, Width, Height, RgnData.
		Rectangle[] rectangles = ReadRegionData(r.Slice(40, Math.Min(r.U32(24), (uint)(r.Length - 40))));
		if (this.GetObject(r.U32(28)) is not WmfBrush brush)
		{
			return WmfRecordStatus.Ignored;
		}

		if (!this.EnsureTransform() || rectangles.Length == 0)
		{
			return WmfRecordStatus.Played;
		}

		// The frame is the region minus the region eroded by the border width and height.
		int width = MathCompat.Clamp(Math.Abs(r.I32(32)), 1, 1 << 20);
		int height = MathCompat.Clamp(Math.Abs(r.I32(36)), 1, 1 << 20);
		using GraphicsPath shape = RegionPath(rectangles);
		using Region frame = new(shape);
		using Region eroded = new(shape);
		foreach ((int dx, int dy) in new[] { (width, 0), (-width, 0), (0, height), (0, -height) })
		{
			using Region shifted = new(shape);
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
}
