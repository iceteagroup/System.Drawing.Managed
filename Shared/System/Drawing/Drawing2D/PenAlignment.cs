// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Drawing2D;

/// <summary>
/// Pen alignment constants. Specifies the alignment of a <see cref='Pen'/> in relation
/// to the line being drawn.
/// </summary>
public enum PenAlignment
{
	/// <summary>
	/// Specifies that the <see cref='Pen'/> is positioned at the center of
	/// the line being drawn.
	/// </summary>
	Center = 0,

	/// <summary>
	/// Specifies that the <see cref='Pen'/> is positioned on the inside of
	/// the line being drawn.
	/// </summary>
	Inset = 1,

	/// <summary>
	/// Specifies that the <see cref='Pen'/> is positioned on the outside
	/// of the line being drawn.
	/// </summary>
	Outset = 2,

	/// <summary>
	/// Specifies that the <see cref='Pen'/> is positioned to the left of
	/// the line being drawn.
	/// </summary>
	Left = 3,

	/// <summary>
	/// Specifies that the <see cref='Pen'/> is positioned to the right of
	/// the line being drawn.
	/// </summary>
	Right = 4
}
