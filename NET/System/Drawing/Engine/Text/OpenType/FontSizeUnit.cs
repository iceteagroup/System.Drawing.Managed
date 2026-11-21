// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>Units of a font size, with the numeric values of GDI+ <c>GraphicsUnit</c>.</summary>
internal enum FontSizeUnit
{
	/// <summary>World units (treated as pixels for fonts).</summary>
	World = 0,

	/// <summary>Display units (rejected by the GDI+ Font constructor).</summary>
	Display = 1,

	/// <summary>Device pixels.</summary>
	Pixel = 2,

	/// <summary>Points (1/72 inch), the default of <c>Font</c>.</summary>
	Point = 3,

	/// <summary>Inches.</summary>
	Inch = 4,

	/// <summary>Document units (1/300 inch).</summary>
	Document = 5,

	/// <summary>Millimeters.</summary>
	Millimeter = 6,
}
