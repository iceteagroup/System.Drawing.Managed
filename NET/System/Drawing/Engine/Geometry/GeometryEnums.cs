// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Geometry;

/// <summary>
/// Point type bytes of a path, with the same values as GDI+ <c>PathPointType</c>. The low three bits hold the segment
/// type of the segment that ends at the point; the high bits are flags.
/// </summary>
[Flags]
internal enum PathPointFlags : byte
{
	/// <summary>The point starts a figure.</summary>
	Start = 0,

	/// <summary>The point ends a straight segment.</summary>
	Line = 1,

	/// <summary>The point is a control or end point of a cubic Bézier (three points per curve).</summary>
	Bezier = 3,

	/// <summary>Mask of the segment type bits.</summary>
	TypeMask = 0x07,

	/// <summary>The segment is dashed (kept, not interpreted by the engine).</summary>
	DashMode = 0x10,

	/// <summary>The point ends a marked section (<c>GraphicsPath.SetMarkers</c>).</summary>
	PathMarker = 0x20,

	/// <summary>The point is the last point of a closed figure.</summary>
	CloseSubpath = 0x80,
}

/// <summary>Line join, same values as GDI+ <c>LineJoin</c>.</summary>
internal enum JoinStyle
{
	/// <summary>Mitered join; a miter longer than the limit is clipped at the limit (GDI+ <c>Miter</c>).</summary>
	Miter = 0,

	/// <summary>Beveled join.</summary>
	Bevel = 1,

	/// <summary>Round join.</summary>
	Round = 2,

	/// <summary>Mitered join; a miter longer than the limit becomes a bevel (GDI+ <c>MiterClipped</c>).</summary>
	MiterClipped = 3,
}

/// <summary>Line cap, same values as GDI+ <c>LineCap</c>.</summary>
internal enum CapStyle
{
	/// <summary>No cap: the line ends at the end point.</summary>
	Flat = 0,

	/// <summary>A square extending half the width beyond the end point.</summary>
	Square = 1,

	/// <summary>A half disc of the pen width.</summary>
	Round = 2,

	/// <summary>A triangle with its tip half the width beyond the end point.</summary>
	Triangle = 3,

	/// <summary>No anchor (drawn flat).</summary>
	NoAnchor = 0x10,

	/// <summary>A square anchor centered on the end point.</summary>
	SquareAnchor = 0x11,

	/// <summary>A round anchor centered on the end point.</summary>
	RoundAnchor = 0x12,

	/// <summary>A diamond anchor centered on the end point.</summary>
	DiamondAnchor = 0x13,

	/// <summary>An arrow anchor with its tip on the end point.</summary>
	ArrowAnchor = 0x14,

	/// <summary>Mask of the anchor caps.</summary>
	AnchorMask = 0xf0,

	/// <summary>A custom cap (<see cref="CustomCapDescription"/>).</summary>
	Custom = 0xff,
}

/// <summary>Cap of the inner ends of dashes, same values as GDI+ <c>DashCap</c>.</summary>
internal enum DashCapStyle
{
	/// <summary>Flat dash ends.</summary>
	Flat = 0,

	/// <summary>Round dash ends.</summary>
	Round = 2,

	/// <summary>Triangular dash ends.</summary>
	Triangle = 3,
}

/// <summary>Dash style, same values as GDI+ <c>DashStyle</c>.</summary>
internal enum DashPatternStyle
{
	/// <summary>A solid line.</summary>
	Solid = 0,

	/// <summary>Dashes: 3 on, 1 off (pen widths).</summary>
	Dash = 1,

	/// <summary>Dots: 1 on, 1 off.</summary>
	Dot = 2,

	/// <summary>Dash-dot: 3, 1, 1, 1.</summary>
	DashDot = 3,

	/// <summary>Dash-dot-dot: 3, 1, 1, 1, 1, 1.</summary>
	DashDotDot = 4,

	/// <summary>The pattern in <see cref="PenDescription.DashPattern"/>.</summary>
	Custom = 5,
}

/// <summary>Pen alignment, same values as GDI+ <c>PenAlignment</c>.</summary>
internal enum PenAlign
{
	/// <summary>Centered on the path.</summary>
	Center = 0,

	/// <summary>Inside closed figures (open figures are centered).</summary>
	Inset = 1,

	/// <summary>Treated as <see cref="Center"/> (GDI+ draws Outset, Left and Right like Center).</summary>
	Outset = 2,

	/// <summary>Treated as <see cref="Center"/>.</summary>
	Left = 3,

	/// <summary>Treated as <see cref="Center"/>.</summary>
	Right = 4,
}

/// <summary>Warp mode, same values as GDI+ <c>WarpMode</c>.</summary>
internal enum WarpKind
{
	/// <summary>Perspective (projective) warp.</summary>
	Perspective = 0,

	/// <summary>Bilinear warp.</summary>
	Bilinear = 1,
}
