// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging.Metafiles.Emf;

/// <summary>The EMF record types ([MS-EMF] 2.1.1 RecordType enumeration).</summary>
internal enum EmfRecordType : uint
{
	/// <summary>EMR_HEADER.</summary>
	Header = 1,

	/// <summary>EMR_POLYBEZIER.</summary>
	PolyBezier = 2,

	/// <summary>EMR_POLYGON.</summary>
	Polygon = 3,

	/// <summary>EMR_POLYLINE.</summary>
	Polyline = 4,

	/// <summary>EMR_POLYBEZIERTO.</summary>
	PolyBezierTo = 5,

	/// <summary>EMR_POLYLINETO.</summary>
	PolylineTo = 6,

	/// <summary>EMR_POLYPOLYLINE.</summary>
	PolyPolyline = 7,

	/// <summary>EMR_POLYPOLYGON.</summary>
	PolyPolygon = 8,

	/// <summary>EMR_SETWINDOWEXTEX.</summary>
	SetWindowExtEx = 9,

	/// <summary>EMR_SETWINDOWORGEX.</summary>
	SetWindowOrgEx = 10,

	/// <summary>EMR_SETVIEWPORTEXTEX.</summary>
	SetViewportExtEx = 11,

	/// <summary>EMR_SETVIEWPORTORGEX.</summary>
	SetViewportOrgEx = 12,

	/// <summary>EMR_SETBRUSHORGEX.</summary>
	SetBrushOrgEx = 13,

	/// <summary>EMR_EOF.</summary>
	Eof = 14,

	/// <summary>EMR_SETPIXELV.</summary>
	SetPixelV = 15,

	/// <summary>EMR_SETMAPPERFLAGS.</summary>
	SetMapperFlags = 16,

	/// <summary>EMR_SETMAPMODE.</summary>
	SetMapMode = 17,

	/// <summary>EMR_SETBKMODE.</summary>
	SetBkMode = 18,

	/// <summary>EMR_SETPOLYFILLMODE.</summary>
	SetPolyFillMode = 19,

	/// <summary>EMR_SETROP2.</summary>
	SetRop2 = 20,

	/// <summary>EMR_SETSTRETCHBLTMODE.</summary>
	SetStretchBltMode = 21,

	/// <summary>EMR_SETTEXTALIGN.</summary>
	SetTextAlign = 22,

	/// <summary>EMR_SETCOLORADJUSTMENT.</summary>
	SetColorAdjustment = 23,

	/// <summary>EMR_SETTEXTCOLOR.</summary>
	SetTextColor = 24,

	/// <summary>EMR_SETBKCOLOR.</summary>
	SetBkColor = 25,

	/// <summary>EMR_OFFSETCLIPRGN.</summary>
	OffsetClipRgn = 26,

	/// <summary>EMR_MOVETOEX.</summary>
	MoveToEx = 27,

	/// <summary>EMR_SETMETARGN.</summary>
	SetMetaRgn = 28,

	/// <summary>EMR_EXCLUDECLIPRECT.</summary>
	ExcludeClipRect = 29,

	/// <summary>EMR_INTERSECTCLIPRECT.</summary>
	IntersectClipRect = 30,

	/// <summary>EMR_SCALEVIEWPORTEXTEX.</summary>
	ScaleViewportExtEx = 31,

	/// <summary>EMR_SCALEWINDOWEXTEX.</summary>
	ScaleWindowExtEx = 32,

	/// <summary>EMR_SAVEDC.</summary>
	SaveDC = 33,

	/// <summary>EMR_RESTOREDC.</summary>
	RestoreDC = 34,

	/// <summary>EMR_SETWORLDTRANSFORM.</summary>
	SetWorldTransform = 35,

	/// <summary>EMR_MODIFYWORLDTRANSFORM.</summary>
	ModifyWorldTransform = 36,

	/// <summary>EMR_SELECTOBJECT.</summary>
	SelectObject = 37,

	/// <summary>EMR_CREATEPEN.</summary>
	CreatePen = 38,

	/// <summary>EMR_CREATEBRUSHINDIRECT.</summary>
	CreateBrushIndirect = 39,

	/// <summary>EMR_DELETEOBJECT.</summary>
	DeleteObject = 40,

	/// <summary>EMR_ANGLEARC.</summary>
	AngleArc = 41,

	/// <summary>EMR_ELLIPSE.</summary>
	Ellipse = 42,

	/// <summary>EMR_RECTANGLE.</summary>
	Rectangle = 43,

	/// <summary>EMR_ROUNDRECT.</summary>
	RoundRect = 44,

	/// <summary>EMR_ARC.</summary>
	Arc = 45,

	/// <summary>EMR_CHORD.</summary>
	Chord = 46,

	/// <summary>EMR_PIE.</summary>
	Pie = 47,

	/// <summary>EMR_SELECTPALETTE.</summary>
	SelectPalette = 48,

	/// <summary>EMR_CREATEPALETTE.</summary>
	CreatePalette = 49,

	/// <summary>EMR_SETPALETTEENTRIES.</summary>
	SetPaletteEntries = 50,

	/// <summary>EMR_RESIZEPALETTE.</summary>
	ResizePalette = 51,

	/// <summary>EMR_REALIZEPALETTE.</summary>
	RealizePalette = 52,

	/// <summary>EMR_EXTFLOODFILL.</summary>
	ExtFloodFill = 53,

	/// <summary>EMR_LINETO.</summary>
	LineTo = 54,

	/// <summary>EMR_ARCTO.</summary>
	ArcTo = 55,

	/// <summary>EMR_POLYDRAW.</summary>
	PolyDraw = 56,

	/// <summary>EMR_SETARCDIRECTION.</summary>
	SetArcDirection = 57,

	/// <summary>EMR_SETMITERLIMIT.</summary>
	SetMiterLimit = 58,

	/// <summary>EMR_BEGINPATH.</summary>
	BeginPath = 59,

	/// <summary>EMR_ENDPATH.</summary>
	EndPath = 60,

	/// <summary>EMR_CLOSEFIGURE.</summary>
	CloseFigure = 61,

	/// <summary>EMR_FILLPATH.</summary>
	FillPath = 62,

	/// <summary>EMR_STROKEANDFILLPATH.</summary>
	StrokeAndFillPath = 63,

	/// <summary>EMR_STROKEPATH.</summary>
	StrokePath = 64,

	/// <summary>EMR_FLATTENPATH.</summary>
	FlattenPath = 65,

	/// <summary>EMR_WIDENPATH.</summary>
	WidenPath = 66,

	/// <summary>EMR_SELECTCLIPPATH.</summary>
	SelectClipPath = 67,

	/// <summary>EMR_ABORTPATH.</summary>
	AbortPath = 68,

	/// <summary>EMR_COMMENT.</summary>
	Comment = 70,

	/// <summary>EMR_FILLRGN.</summary>
	FillRgn = 71,

	/// <summary>EMR_FRAMERGN.</summary>
	FrameRgn = 72,

	/// <summary>EMR_INVERTRGN.</summary>
	InvertRgn = 73,

	/// <summary>EMR_PAINTRGN.</summary>
	PaintRgn = 74,

	/// <summary>EMR_EXTSELECTCLIPRGN.</summary>
	ExtSelectClipRgn = 75,

	/// <summary>EMR_BITBLT.</summary>
	BitBlt = 76,

	/// <summary>EMR_STRETCHBLT.</summary>
	StretchBlt = 77,

	/// <summary>EMR_MASKBLT.</summary>
	MaskBlt = 78,

	/// <summary>EMR_PLGBLT.</summary>
	PlgBlt = 79,

	/// <summary>EMR_SETDIBITSTODEVICE.</summary>
	SetDIBitsToDevice = 80,

	/// <summary>EMR_STRETCHDIBITS.</summary>
	StretchDIBits = 81,

	/// <summary>EMR_EXTCREATEFONTINDIRECTW.</summary>
	ExtCreateFontIndirectW = 82,

	/// <summary>EMR_EXTTEXTOUTA.</summary>
	ExtTextOutA = 83,

	/// <summary>EMR_EXTTEXTOUTW.</summary>
	ExtTextOutW = 84,

	/// <summary>EMR_POLYBEZIER16.</summary>
	PolyBezier16 = 85,

	/// <summary>EMR_POLYGON16.</summary>
	Polygon16 = 86,

	/// <summary>EMR_POLYLINE16.</summary>
	Polyline16 = 87,

	/// <summary>EMR_POLYBEZIERTO16.</summary>
	PolyBezierTo16 = 88,

	/// <summary>EMR_POLYLINETO16.</summary>
	PolylineTo16 = 89,

	/// <summary>EMR_POLYPOLYLINE16.</summary>
	PolyPolyline16 = 90,

	/// <summary>EMR_POLYPOLYGON16.</summary>
	PolyPolygon16 = 91,

	/// <summary>EMR_POLYDRAW16.</summary>
	PolyDraw16 = 92,

	/// <summary>EMR_CREATEMONOBRUSH.</summary>
	CreateMonoBrush = 93,

	/// <summary>EMR_CREATEDIBPATTERNBRUSHPT.</summary>
	CreateDIBPatternBrushPt = 94,

	/// <summary>EMR_EXTCREATEPEN.</summary>
	ExtCreatePen = 95,

	/// <summary>EMR_POLYTEXTOUTA.</summary>
	PolyTextOutA = 96,

	/// <summary>EMR_POLYTEXTOUTW.</summary>
	PolyTextOutW = 97,

	/// <summary>EMR_SETICMMODE.</summary>
	SetIcmMode = 98,

	/// <summary>EMR_CREATECOLORSPACE.</summary>
	CreateColorSpace = 99,

	/// <summary>EMR_SETCOLORSPACE.</summary>
	SetColorSpace = 100,

	/// <summary>EMR_DELETECOLORSPACE.</summary>
	DeleteColorSpace = 101,

	/// <summary>EMR_GLSRECORD.</summary>
	GlsRecord = 102,

	/// <summary>EMR_GLSBOUNDEDRECORD.</summary>
	GlsBoundedRecord = 103,

	/// <summary>EMR_PIXELFORMAT.</summary>
	PixelFormat = 104,

	/// <summary>EMR_DRAWESCAPE.</summary>
	DrawEscape = 105,

	/// <summary>EMR_EXTESCAPE.</summary>
	ExtEscape = 106,

	/// <summary>EMR_SMALLTEXTOUT.</summary>
	SmallTextOut = 108,

	/// <summary>EMR_FORCEUFIMAPPING.</summary>
	ForceUfiMapping = 109,

	/// <summary>EMR_NAMEDESCAPE.</summary>
	NamedEscape = 110,

	/// <summary>EMR_COLORCORRECTPALETTE.</summary>
	ColorCorrectPalette = 111,

	/// <summary>EMR_SETICMPROFILEA.</summary>
	SetIcmProfileA = 112,

	/// <summary>EMR_SETICMPROFILEW.</summary>
	SetIcmProfileW = 113,

	/// <summary>EMR_ALPHABLEND.</summary>
	AlphaBlend = 114,

	/// <summary>EMR_SETLAYOUT.</summary>
	SetLayout = 115,

	/// <summary>EMR_TRANSPARENTBLT.</summary>
	TransparentBlt = 116,

	/// <summary>EMR_GRADIENTFILL.</summary>
	GradientFill = 118,

	/// <summary>EMR_SETLINKEDUFIS.</summary>
	SetLinkedUfis = 119,

	/// <summary>EMR_SETTEXTJUSTIFICATION.</summary>
	SetTextJustification = 120,

	/// <summary>EMR_COLORMATCHTOTARGETW.</summary>
	ColorMatchToTargetW = 121,

	/// <summary>EMR_CREATECOLORSPACEW.</summary>
	CreateColorSpaceW = 122,
}
