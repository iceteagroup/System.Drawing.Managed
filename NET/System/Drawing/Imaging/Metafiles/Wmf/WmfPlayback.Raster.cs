// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;

namespace System.Drawing.Imaging.Metafiles.Wmf;

/// <content>
/// The raster operations, delegated to the shared <see cref="MetafileCompositor"/> with the current logical mapping.
/// </content>
internal sealed partial class WmfPlayback
{
	private MetafileCompositor? compositor;

	private MetafileCompositor Compositor => this.compositor ??= new MetafileCompositor(this.graphics, this.report.Warn);

	/// <summary>Draws a path with a binary raster operation. Returns <c>false</c> when the destination is not readable.</summary>
	private bool CompositeRop2(GraphicsPath path, Brush? brush, Pen? pen, int rop2)
		=> this.Compositor.CompositeRop2(path, brush, pen, rop2, this.logicalToDevice);

	/// <summary>
	/// Draws a bitmap and/or the brush into a parallelogram (logical coordinates) with a ternary raster operation.
	/// Returns <c>false</c> when the destination is needed but not readable.
	/// </summary>
	private bool CompositeRop3(PointF[] parallelogram, Bitmap? source, RectangleF sourceRect, int rop, ImageAttributes? attributes)
	{
		using Brush? pattern = WmfRasterOps.UsesPattern(rop) ? this.CreateBrush(this.dc.Brush) : null;
		return this.Compositor.CompositeRop3(parallelogram, source, sourceRect, rop, attributes, pattern, this.Resolve(this.dc.BkColor), this.logicalToDevice);
	}
}
