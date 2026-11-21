// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Paint;

/// <summary>
/// How a brush repeats outside its base tile. Same values as GDI+ <c>WrapMode</c>.
/// </summary>
internal enum PaintWrapMode
{
	/// <summary>Repeats the tile.</summary>
	Tile = 0,

	/// <summary>Mirrors every other tile horizontally.</summary>
	TileFlipX = 1,

	/// <summary>Mirrors every other tile vertically.</summary>
	TileFlipY = 2,

	/// <summary>Mirrors every other tile horizontally and vertically.</summary>
	TileFlipXY = 3,

	/// <summary>No tiling: outside the base tile the brush paints nothing (transparent).</summary>
	Clamp = 4,
}

/// <summary>
/// The 8x8 hatch patterns. Same values as GDI+ <c>HatchStyle</c> (<c>LargeGrid</c> = <c>Cross</c> = 4).
/// </summary>
internal enum PaintHatchStyle
{
	Horizontal = 0,
	Vertical = 1,
	ForwardDiagonal = 2,
	BackwardDiagonal = 3,
	Cross = 4,
	DiagonalCross = 5,
	Percent05 = 6,
	Percent10 = 7,
	Percent20 = 8,
	Percent25 = 9,
	Percent30 = 10,
	Percent40 = 11,
	Percent50 = 12,
	Percent60 = 13,
	Percent70 = 14,
	Percent75 = 15,
	Percent80 = 16,
	Percent90 = 17,
	LightDownwardDiagonal = 18,
	LightUpwardDiagonal = 19,
	DarkDownwardDiagonal = 20,
	DarkUpwardDiagonal = 21,
	WideDownwardDiagonal = 22,
	WideUpwardDiagonal = 23,
	LightVertical = 24,
	LightHorizontal = 25,
	NarrowVertical = 26,
	NarrowHorizontal = 27,
	DarkVertical = 28,
	DarkHorizontal = 29,
	DashedDownwardDiagonal = 30,
	DashedUpwardDiagonal = 31,
	DashedHorizontal = 32,
	DashedVertical = 33,
	SmallConfetti = 34,
	LargeConfetti = 35,
	ZigZag = 36,
	Wave = 37,
	DiagonalBrick = 38,
	HorizontalBrick = 39,
	Weave = 40,
	Plaid = 41,
	Divot = 42,
	DottedGrid = 43,
	DottedDiamond = 44,
	Shingle = 45,
	Trellis = 46,
	Sphere = 47,
	SmallGrid = 48,
	SmallCheckerBoard = 49,
	LargeCheckerBoard = 50,
	OutlinedDiamond = 51,
	SolidDiamond = 52,
}

/// <summary>Orientation of a rectangle-based linear gradient. Same values as GDI+ <c>LinearGradientMode</c>.</summary>
internal enum PaintLinearGradientMode
{
	/// <summary>Left to right (0 degrees).</summary>
	Horizontal = 0,

	/// <summary>Top to bottom (90 degrees).</summary>
	Vertical = 1,

	/// <summary>Upper left to lower right.</summary>
	ForwardDiagonal = 2,

	/// <summary>Upper right to lower left.</summary>
	BackwardDiagonal = 3,
}

/// <summary>Image interpolation. Same values as GDI+ <c>InterpolationMode</c>.</summary>
internal enum PaintInterpolationMode
{
	Invalid = -1,
	Default = 0,
	Low = 1,
	High = 2,
	Bilinear = 3,
	Bicubic = 4,
	NearestNeighbor = 5,
	HighQualityBilinear = 6,
	HighQualityBicubic = 7,
}
