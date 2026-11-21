// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Drawing2D;

/// <summary>
/// Specifies the type of warp transformation applied in a GraphicsPath.Warp method.
/// </summary>
public enum WarpMode
{
	/// <summary>Specifies a perspective warp.</summary>
	Perspective = 0,

	/// <summary>Specifies a bilinear warp.</summary>
	Bilinear = 1,
}
