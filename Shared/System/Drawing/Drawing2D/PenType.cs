// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Drawing2D;

/// <summary>
/// PenType Type  Specifies the type of fill a <see cref='Pen'/> uses to
///       fill lines.
/// </summary>
public enum PenType
{
	/// <summary>
	/// Specifies a solid fill.
	/// </summary>
	SolidColor = BrushType.SolidColor,

	/// <summary>
	/// Specifies a hatch fill.
	/// </summary>
	HatchFill = BrushType.HatchFill,

	/// <summary>
	/// Specifies a bitmap texture fill.
	/// </summary>
	TextureFill = BrushType.TextureFill,

	/// <summary>
	/// Specifies a path gradient fill.
	/// </summary>
	PathGradient = BrushType.PathGradient,

	/// <summary>
	/// Specifies a linear gradient fill.
	/// </summary>
	LinearGradient = BrushType.LinearGradient,
}
