// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Drawing2D;

/// <summary>
/// The pixel-centre convention of <see cref="Graphics.DrawImage(Image, PointF)"/> (an internal setting of a
/// <see cref="Graphics"/>, saved and restored with its state).
/// </summary>
internal enum ImagePixelConvention
{
	/// <summary>
	/// GDI+: the source and the device are sampled at the centres selected by <see cref="Graphics.PixelOffsetMode"/>
	/// (a half source pixel shift when scaling with the default mode) and the image edges are not antialiased.
	/// </summary>
	GdiPlus = 0,

	/// <summary>
	/// Earlier versions of System.Drawing.Managed (suits SVG and browsers): the centres are at +0.5 for the source and
	/// the device whatever the pixel offset mode, and the image edges are antialiased (except with nearest neighbour
	/// interpolation).
	/// </summary>
	Legacy = 1,
}
