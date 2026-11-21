// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Jpeg;

/// <summary>The colour model of the decoded components.</summary>
internal enum JpegColorSpace
{
	/// <summary>One component, luminance.</summary>
	Grayscale,

	/// <summary>Three components, YCbCr per JFIF 1.02 (full range, ITU-R BT.601 coefficients).</summary>
	YCbCr,

	/// <summary>Three components stored as RGB (Adobe transform 0, or component ids 'R', 'G', 'B').</summary>
	Rgb,

	/// <summary>Four components, CMYK.</summary>
	Cmyk,

	/// <summary>Four components, YCbCr-encoded CMY plus K (Adobe transform 2).</summary>
	Ycck,
}
