// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging.Metafiles.Wmf;

/// <summary>
/// The WMF record functions ([MS-WMF] 2.1.1.1 RecordType Enumeration). The high byte of each value is the number of
/// 16-bit parameters of the record's fixed part, which also identifies the bitmap-less variants of the blit records.
/// </summary>
internal enum WmfRecordType : ushort
{
	/// <summary>META_EOF.</summary>
	Eof = 0x0000,

	/// <summary>META_REALIZEPALETTE.</summary>
	RealizePalette = 0x0035,

	/// <summary>META_SETPALENTRIES.</summary>
	SetPalEntries = 0x0037,

	/// <summary>META_SETBKMODE.</summary>
	SetBkMode = 0x0102,

	/// <summary>META_SETMAPMODE.</summary>
	SetMapMode = 0x0103,

	/// <summary>META_SETROP2.</summary>
	SetRop2 = 0x0104,

	/// <summary>META_SETRELABS.</summary>
	SetRelAbs = 0x0105,

	/// <summary>META_SETPOLYFILLMODE.</summary>
	SetPolyFillMode = 0x0106,

	/// <summary>META_SETSTRETCHBLTMODE.</summary>
	SetStretchBltMode = 0x0107,

	/// <summary>META_SETTEXTCHAREXTRA.</summary>
	SetTextCharExtra = 0x0108,

	/// <summary>META_RESTOREDC.</summary>
	RestoreDC = 0x0127,

	/// <summary>META_RESIZEPALETTE.</summary>
	ResizePalette = 0x0139,

	/// <summary>META_DIBCREATEPATTERNBRUSH.</summary>
	DibCreatePatternBrush = 0x0142,

	/// <summary>META_SETLAYOUT.</summary>
	SetLayout = 0x0149,

	/// <summary>META_SETBKCOLOR.</summary>
	SetBkColor = 0x0201,

	/// <summary>META_SETTEXTCOLOR.</summary>
	SetTextColor = 0x0209,

	/// <summary>META_OFFSETVIEWPORTORG.</summary>
	OffsetViewportOrg = 0x0211,

	/// <summary>META_LINETO.</summary>
	LineTo = 0x0213,

	/// <summary>META_MOVETO.</summary>
	MoveTo = 0x0214,

	/// <summary>META_OFFSETCLIPRGN.</summary>
	OffsetClipRgn = 0x0220,

	/// <summary>META_FILLREGION.</summary>
	FillRegion = 0x0228,

	/// <summary>META_SETMAPPERFLAGS.</summary>
	SetMapperFlags = 0x0231,

	/// <summary>META_SELECTPALETTE.</summary>
	SelectPalette = 0x0234,

	/// <summary>META_POLYGON.</summary>
	Polygon = 0x0324,

	/// <summary>META_POLYLINE.</summary>
	Polyline = 0x0325,

	/// <summary>META_SETTEXTJUSTIFICATION.</summary>
	SetTextJustification = 0x020A,

	/// <summary>META_SETWINDOWORG.</summary>
	SetWindowOrg = 0x020B,

	/// <summary>META_SETWINDOWEXT.</summary>
	SetWindowExt = 0x020C,

	/// <summary>META_SETVIEWPORTORG.</summary>
	SetViewportOrg = 0x020D,

	/// <summary>META_SETVIEWPORTEXT.</summary>
	SetViewportExt = 0x020E,

	/// <summary>META_OFFSETWINDOWORG.</summary>
	OffsetWindowOrg = 0x020F,

	/// <summary>META_SCALEWINDOWEXT.</summary>
	ScaleWindowExt = 0x0410,

	/// <summary>META_SCALEVIEWPORTEXT.</summary>
	ScaleViewportExt = 0x0412,

	/// <summary>META_EXCLUDECLIPRECT.</summary>
	ExcludeClipRect = 0x0415,

	/// <summary>META_INTERSECTCLIPRECT.</summary>
	IntersectClipRect = 0x0416,

	/// <summary>META_ELLIPSE.</summary>
	Ellipse = 0x0418,

	/// <summary>META_FLOODFILL.</summary>
	FloodFill = 0x0419,

	/// <summary>META_FRAMEREGION.</summary>
	FrameRegion = 0x0429,

	/// <summary>META_ANIMATEPALETTE.</summary>
	AnimatePalette = 0x0436,

	/// <summary>META_TEXTOUT.</summary>
	TextOut = 0x0521,

	/// <summary>META_POLYPOLYGON.</summary>
	PolyPolygon = 0x0538,

	/// <summary>META_EXTFLOODFILL.</summary>
	ExtFloodFill = 0x0548,

	/// <summary>META_RECTANGLE.</summary>
	Rectangle = 0x041B,

	/// <summary>META_SETPIXEL.</summary>
	SetPixel = 0x041F,

	/// <summary>META_ROUNDRECT.</summary>
	RoundRect = 0x061C,

	/// <summary>META_PATBLT.</summary>
	PatBlt = 0x061D,

	/// <summary>META_SAVEDC.</summary>
	SaveDC = 0x001E,

	/// <summary>META_PIE.</summary>
	Pie = 0x081A,

	/// <summary>META_STRETCHBLT.</summary>
	StretchBlt = 0x0B23,

	/// <summary>META_ESCAPE.</summary>
	Escape = 0x0626,

	/// <summary>META_INVERTREGION.</summary>
	InvertRegion = 0x012A,

	/// <summary>META_PAINTREGION.</summary>
	PaintRegion = 0x012B,

	/// <summary>META_SELECTCLIPREGION.</summary>
	SelectClipRegion = 0x012C,

	/// <summary>META_SELECTOBJECT.</summary>
	SelectObject = 0x012D,

	/// <summary>META_SETTEXTALIGN.</summary>
	SetTextAlign = 0x012E,

	/// <summary>META_ARC.</summary>
	Arc = 0x0817,

	/// <summary>META_CHORD.</summary>
	Chord = 0x0830,

	/// <summary>META_BITBLT.</summary>
	BitBlt = 0x0922,

	/// <summary>META_EXTTEXTOUT.</summary>
	ExtTextOut = 0x0A32,

	/// <summary>META_SETDIBTODEV.</summary>
	SetDibToDev = 0x0D33,

	/// <summary>META_DIBBITBLT.</summary>
	DibBitBlt = 0x0940,

	/// <summary>META_DIBSTRETCHBLT.</summary>
	DibStretchBlt = 0x0B41,

	/// <summary>META_STRETCHDIB.</summary>
	StretchDib = 0x0F43,

	/// <summary>META_DELETEOBJECT.</summary>
	DeleteObject = 0x01F0,

	/// <summary>META_CREATEPALETTE.</summary>
	CreatePalette = 0x00F7,

	/// <summary>META_CREATEPATTERNBRUSH.</summary>
	CreatePatternBrush = 0x01F9,

	/// <summary>META_CREATEPENINDIRECT.</summary>
	CreatePenIndirect = 0x02FA,

	/// <summary>META_CREATEFONTINDIRECT.</summary>
	CreateFontIndirect = 0x02FB,

	/// <summary>META_CREATEBRUSHINDIRECT.</summary>
	CreateBrushIndirect = 0x02FC,

	/// <summary>META_CREATEREGION.</summary>
	CreateRegion = 0x06FF,
}
