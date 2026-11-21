// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Drawing2D;

/// <summary>
/// Specifies the type of point in a <see cref="GraphicsPath"/> object.
/// </summary>
public enum PathPointType
{
	/// <summary>
	/// Specifies the starting point of a <see cref='GraphicsPath'/>.
	/// </summary>
	Start = 0,

	/// <summary>
	/// Specifies a line segment.
	/// </summary>
	Line = 1,

	/// <summary>
	/// Specifies a default Bezier curve.
	/// </summary>
	Bezier = 3,

	/// <summary>
	/// Specifies a mask point.
	/// </summary>
	PathTypeMask = 0x07, // type mask (lowest 3 bits).

	/// <summary>
	/// Specifies that the corresponding segment is dashed.
	/// </summary>
	DashMode = 0x10,

	/// <summary>
	/// Specifies a path marker.
	/// </summary>
	PathMarker = 0x20,

	/// <summary>
	/// Specifies the ending point of a sub path.
	/// </summary>
	CloseSubpath = 0x80,

	// Path types used for advanced path.

	/// <summary>
	/// Specifies a cubic Bezier curve.
	/// </summary>
	Bezier3 = 3,
}
