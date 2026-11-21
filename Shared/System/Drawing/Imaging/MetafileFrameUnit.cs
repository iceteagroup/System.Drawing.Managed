// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging;

/// <summary>
/// Specifies the unit of measurement for the rectangle used to size and position a metafile.
/// </summary>
public enum MetafileFrameUnit
{
	/// <summary>The unit of measurement is 1 pixel.</summary>
	Pixel = GraphicsUnit.Pixel,

	/// <summary>The unit of measurement is 1 printer's point.</summary>
	Point = GraphicsUnit.Point,

	/// <summary>The unit of measurement is 1 inch.</summary>
	Inch = GraphicsUnit.Inch,

	/// <summary>The unit of measurement is 1/300 of an inch.</summary>
	Document = GraphicsUnit.Document,

	/// <summary>The unit of measurement is 1 millimeter.</summary>
	Millimeter = GraphicsUnit.Millimeter,

	/// <summary>The unit of measurement is 0.01 millimeter. Provided for compatibility with GDI.</summary>
	GdiCompatible,
}
