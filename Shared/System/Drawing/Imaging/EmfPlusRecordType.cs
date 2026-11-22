// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging;

/// <summary>
/// Specifies the methods available for use with a metafile to read and write graphic commands: the types of the WMF,
/// EMF and EMF+ records that <c>Graphics.EnumerateMetafile</c> reports, with the numeric values of GDI+.
/// </summary>
public enum EmfPlusRecordType
{
	/// <summary>The base of the WMF record types: a WMF record is reported as this value plus its record function.</summary>
	WmfRecordBase = 65536,

	/// <summary>The WMF record function 0x001E ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSaveDC = 65566,

	/// <summary>The WMF record function 0x0035 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfRealizePalette = 65589,

	/// <summary>The WMF record function 0x0037 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSetPalEntries = 65591,

	/// <summary>The WMF record function 0x00F7 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfCreatePalette = 65783,

	/// <summary>The WMF record function 0x0102 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSetBkMode = 65794,

	/// <summary>The WMF record function 0x0103 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSetMapMode = 65795,

	/// <summary>The WMF record function 0x0104 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSetROP2 = 65796,

	/// <summary>The WMF record function 0x0105 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSetRelAbs = 65797,

	/// <summary>The WMF record function 0x0106 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSetPolyFillMode = 65798,

	/// <summary>The WMF record function 0x0107 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSetStretchBltMode = 65799,

	/// <summary>The WMF record function 0x0108 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSetTextCharExtra = 65800,

	/// <summary>The WMF record function 0x0127 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfRestoreDC = 65831,

	/// <summary>The WMF record function 0x012A ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfInvertRegion = 65834,

	/// <summary>The WMF record function 0x012B ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfPaintRegion = 65835,

	/// <summary>The WMF record function 0x012C ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSelectClipRegion = 65836,

	/// <summary>The WMF record function 0x012D ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSelectObject = 65837,

	/// <summary>The WMF record function 0x012E ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSetTextAlign = 65838,

	/// <summary>The WMF record function 0x0139 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfResizePalette = 65849,

	/// <summary>The WMF record function 0x0142 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfDibCreatePatternBrush = 65858,

	/// <summary>The WMF record function 0x0149 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSetLayout = 65865,

	/// <summary>The WMF record function 0x01F0 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfDeleteObject = 66032,

	/// <summary>The WMF record function 0x01F9 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfCreatePatternBrush = 66041,

	/// <summary>The WMF record function 0x0201 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSetBkColor = 66049,

	/// <summary>The WMF record function 0x0209 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSetTextColor = 66057,

	/// <summary>The WMF record function 0x020A ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSetTextJustification = 66058,

	/// <summary>The WMF record function 0x020B ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSetWindowOrg = 66059,

	/// <summary>The WMF record function 0x020C ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSetWindowExt = 66060,

	/// <summary>The WMF record function 0x020D ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSetViewportOrg = 66061,

	/// <summary>The WMF record function 0x020E ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSetViewportExt = 66062,

	/// <summary>The WMF record function 0x020F ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfOffsetWindowOrg = 66063,

	/// <summary>The WMF record function 0x0211 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfOffsetViewportOrg = 66065,

	/// <summary>The WMF record function 0x0213 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfLineTo = 66067,

	/// <summary>The WMF record function 0x0214 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfMoveTo = 66068,

	/// <summary>The WMF record function 0x0220 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfOffsetCilpRgn = 66080,

	/// <summary>The WMF record function 0x0228 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfFillRegion = 66088,

	/// <summary>The WMF record function 0x0231 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSetMapperFlags = 66097,

	/// <summary>The WMF record function 0x0234 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSelectPalette = 66100,

	/// <summary>The WMF record function 0x02FA ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfCreatePenIndirect = 66298,

	/// <summary>The WMF record function 0x02FB ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfCreateFontIndirect = 66299,

	/// <summary>The WMF record function 0x02FC ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfCreateBrushIndirect = 66300,

	/// <summary>The WMF record function 0x0324 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfPolygon = 66340,

	/// <summary>The WMF record function 0x0325 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfPolyline = 66341,

	/// <summary>The WMF record function 0x0410 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfScaleWindowExt = 66576,

	/// <summary>The WMF record function 0x0412 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfScaleViewportExt = 66578,

	/// <summary>The WMF record function 0x0415 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfExcludeClipRect = 66581,

	/// <summary>The WMF record function 0x0416 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfIntersectClipRect = 66582,

	/// <summary>The WMF record function 0x0418 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfEllipse = 66584,

	/// <summary>The WMF record function 0x0419 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfFloodFill = 66585,

	/// <summary>The WMF record function 0x041B ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfRectangle = 66587,

	/// <summary>The WMF record function 0x041F ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSetPixel = 66591,

	/// <summary>The WMF record function 0x0429 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfFrameRegion = 66601,

	/// <summary>The WMF record function 0x0436 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfAnimatePalette = 66614,

	/// <summary>The WMF record function 0x0521 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfTextOut = 66849,

	/// <summary>The WMF record function 0x0538 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfPolyPolygon = 66872,

	/// <summary>The WMF record function 0x0548 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfExtFloodFill = 66888,

	/// <summary>The WMF record function 0x061C ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfRoundRect = 67100,

	/// <summary>The WMF record function 0x061D ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfPatBlt = 67101,

	/// <summary>The WMF record function 0x0626 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfEscape = 67110,

	/// <summary>The WMF record function 0x06FF ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfCreateRegion = 67327,

	/// <summary>The WMF record function 0x0817 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfArc = 67607,

	/// <summary>The WMF record function 0x081A ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfPie = 67610,

	/// <summary>The WMF record function 0x0830 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfChord = 67632,

	/// <summary>The WMF record function 0x0922 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfBitBlt = 67874,

	/// <summary>The WMF record function 0x0940 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfDibBitBlt = 67904,

	/// <summary>The WMF record function 0x0A32 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfExtTextOut = 68146,

	/// <summary>The WMF record function 0x0B23 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfStretchBlt = 68387,

	/// <summary>The WMF record function 0x0B41 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfDibStretchBlt = 68417,

	/// <summary>The WMF record function 0x0D33 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfSetDibToDev = 68915,

	/// <summary>The WMF record function 0x0F43 ([MS-WMF] 2.1.1.1) plus <see cref="WmfRecordBase"/>.</summary>
	WmfStretchDib = 69443,

	/// <summary>The EMF record type 1 ([MS-EMF] 2.1.1).</summary>
	EmfHeader = 1,

	/// <summary>The smallest EMF record type.</summary>
	EmfMin = 1,

	/// <summary>The EMF record type 2 ([MS-EMF] 2.1.1).</summary>
	EmfPolyBezier = 2,

	/// <summary>The EMF record type 3 ([MS-EMF] 2.1.1).</summary>
	EmfPolygon = 3,

	/// <summary>The EMF record type 4 ([MS-EMF] 2.1.1).</summary>
	EmfPolyline = 4,

	/// <summary>The EMF record type 5 ([MS-EMF] 2.1.1).</summary>
	EmfPolyBezierTo = 5,

	/// <summary>The EMF record type 6 ([MS-EMF] 2.1.1).</summary>
	EmfPolyLineTo = 6,

	/// <summary>The EMF record type 7 ([MS-EMF] 2.1.1).</summary>
	EmfPolyPolyline = 7,

	/// <summary>The EMF record type 8 ([MS-EMF] 2.1.1).</summary>
	EmfPolyPolygon = 8,

	/// <summary>The EMF record type 9 ([MS-EMF] 2.1.1).</summary>
	EmfSetWindowExtEx = 9,

	/// <summary>The EMF record type 10 ([MS-EMF] 2.1.1).</summary>
	EmfSetWindowOrgEx = 10,

	/// <summary>The EMF record type 11 ([MS-EMF] 2.1.1).</summary>
	EmfSetViewportExtEx = 11,

	/// <summary>The EMF record type 12 ([MS-EMF] 2.1.1).</summary>
	EmfSetViewportOrgEx = 12,

	/// <summary>The EMF record type 13 ([MS-EMF] 2.1.1).</summary>
	EmfSetBrushOrgEx = 13,

	/// <summary>The EMF record type 14 ([MS-EMF] 2.1.1).</summary>
	EmfEof = 14,

	/// <summary>The EMF record type 15 ([MS-EMF] 2.1.1).</summary>
	EmfSetPixelV = 15,

	/// <summary>The EMF record type 16 ([MS-EMF] 2.1.1).</summary>
	EmfSetMapperFlags = 16,

	/// <summary>The EMF record type 17 ([MS-EMF] 2.1.1).</summary>
	EmfSetMapMode = 17,

	/// <summary>The EMF record type 18 ([MS-EMF] 2.1.1).</summary>
	EmfSetBkMode = 18,

	/// <summary>The EMF record type 19 ([MS-EMF] 2.1.1).</summary>
	EmfSetPolyFillMode = 19,

	/// <summary>The EMF record type 20 ([MS-EMF] 2.1.1).</summary>
	EmfSetROP2 = 20,

	/// <summary>The EMF record type 21 ([MS-EMF] 2.1.1).</summary>
	EmfSetStretchBltMode = 21,

	/// <summary>The EMF record type 22 ([MS-EMF] 2.1.1).</summary>
	EmfSetTextAlign = 22,

	/// <summary>The EMF record type 23 ([MS-EMF] 2.1.1).</summary>
	EmfSetColorAdjustment = 23,

	/// <summary>The EMF record type 24 ([MS-EMF] 2.1.1).</summary>
	EmfSetTextColor = 24,

	/// <summary>The EMF record type 25 ([MS-EMF] 2.1.1).</summary>
	EmfSetBkColor = 25,

	/// <summary>The EMF record type 26 ([MS-EMF] 2.1.1).</summary>
	EmfOffsetClipRgn = 26,

	/// <summary>The EMF record type 27 ([MS-EMF] 2.1.1).</summary>
	EmfMoveToEx = 27,

	/// <summary>The EMF record type 28 ([MS-EMF] 2.1.1).</summary>
	EmfSetMetaRgn = 28,

	/// <summary>The EMF record type 29 ([MS-EMF] 2.1.1).</summary>
	EmfExcludeClipRect = 29,

	/// <summary>The EMF record type 30 ([MS-EMF] 2.1.1).</summary>
	EmfIntersectClipRect = 30,

	/// <summary>The EMF record type 31 ([MS-EMF] 2.1.1).</summary>
	EmfScaleViewportExtEx = 31,

	/// <summary>The EMF record type 32 ([MS-EMF] 2.1.1).</summary>
	EmfScaleWindowExtEx = 32,

	/// <summary>The EMF record type 33 ([MS-EMF] 2.1.1).</summary>
	EmfSaveDC = 33,

	/// <summary>The EMF record type 34 ([MS-EMF] 2.1.1).</summary>
	EmfRestoreDC = 34,

	/// <summary>The EMF record type 35 ([MS-EMF] 2.1.1).</summary>
	EmfSetWorldTransform = 35,

	/// <summary>The EMF record type 36 ([MS-EMF] 2.1.1).</summary>
	EmfModifyWorldTransform = 36,

	/// <summary>The EMF record type 37 ([MS-EMF] 2.1.1).</summary>
	EmfSelectObject = 37,

	/// <summary>The EMF record type 38 ([MS-EMF] 2.1.1).</summary>
	EmfCreatePen = 38,

	/// <summary>The EMF record type 39 ([MS-EMF] 2.1.1).</summary>
	EmfCreateBrushIndirect = 39,

	/// <summary>The EMF record type 40 ([MS-EMF] 2.1.1).</summary>
	EmfDeleteObject = 40,

	/// <summary>The EMF record type 41 ([MS-EMF] 2.1.1).</summary>
	EmfAngleArc = 41,

	/// <summary>The EMF record type 42 ([MS-EMF] 2.1.1).</summary>
	EmfEllipse = 42,

	/// <summary>The EMF record type 43 ([MS-EMF] 2.1.1).</summary>
	EmfRectangle = 43,

	/// <summary>The EMF record type 44 ([MS-EMF] 2.1.1).</summary>
	EmfRoundRect = 44,

	/// <summary>The EMF record type 45 ([MS-EMF] 2.1.1).</summary>
	EmfRoundArc = 45,

	/// <summary>The EMF record type 46 ([MS-EMF] 2.1.1).</summary>
	EmfChord = 46,

	/// <summary>The EMF record type 47 ([MS-EMF] 2.1.1).</summary>
	EmfPie = 47,

	/// <summary>The EMF record type 48 ([MS-EMF] 2.1.1).</summary>
	EmfSelectPalette = 48,

	/// <summary>The EMF record type 49 ([MS-EMF] 2.1.1).</summary>
	EmfCreatePalette = 49,

	/// <summary>The EMF record type 50 ([MS-EMF] 2.1.1).</summary>
	EmfSetPaletteEntries = 50,

	/// <summary>The EMF record type 51 ([MS-EMF] 2.1.1).</summary>
	EmfResizePalette = 51,

	/// <summary>The EMF record type 52 ([MS-EMF] 2.1.1).</summary>
	EmfRealizePalette = 52,

	/// <summary>The EMF record type 53 ([MS-EMF] 2.1.1).</summary>
	EmfExtFloodFill = 53,

	/// <summary>The EMF record type 54 ([MS-EMF] 2.1.1).</summary>
	EmfLineTo = 54,

	/// <summary>The EMF record type 55 ([MS-EMF] 2.1.1).</summary>
	EmfArcTo = 55,

	/// <summary>The EMF record type 56 ([MS-EMF] 2.1.1).</summary>
	EmfPolyDraw = 56,

	/// <summary>The EMF record type 57 ([MS-EMF] 2.1.1).</summary>
	EmfSetArcDirection = 57,

	/// <summary>The EMF record type 58 ([MS-EMF] 2.1.1).</summary>
	EmfSetMiterLimit = 58,

	/// <summary>The EMF record type 59 ([MS-EMF] 2.1.1).</summary>
	EmfBeginPath = 59,

	/// <summary>The EMF record type 60 ([MS-EMF] 2.1.1).</summary>
	EmfEndPath = 60,

	/// <summary>The EMF record type 61 ([MS-EMF] 2.1.1).</summary>
	EmfCloseFigure = 61,

	/// <summary>The EMF record type 62 ([MS-EMF] 2.1.1).</summary>
	EmfFillPath = 62,

	/// <summary>The EMF record type 63 ([MS-EMF] 2.1.1).</summary>
	EmfStrokeAndFillPath = 63,

	/// <summary>The EMF record type 64 ([MS-EMF] 2.1.1).</summary>
	EmfStrokePath = 64,

	/// <summary>The EMF record type 65 ([MS-EMF] 2.1.1).</summary>
	EmfFlattenPath = 65,

	/// <summary>The EMF record type 66 ([MS-EMF] 2.1.1).</summary>
	EmfWidenPath = 66,

	/// <summary>The EMF record type 67 ([MS-EMF] 2.1.1).</summary>
	EmfSelectClipPath = 67,

	/// <summary>The EMF record type 68 ([MS-EMF] 2.1.1).</summary>
	EmfAbortPath = 68,

	/// <summary>The EMF record type 69 ([MS-EMF] 2.1.1).</summary>
	EmfReserved069 = 69,

	/// <summary>The EMF record type 70 ([MS-EMF] 2.1.1).</summary>
	EmfGdiComment = 70,

	/// <summary>The EMF record type 71 ([MS-EMF] 2.1.1).</summary>
	EmfFillRgn = 71,

	/// <summary>The EMF record type 72 ([MS-EMF] 2.1.1).</summary>
	EmfFrameRgn = 72,

	/// <summary>The EMF record type 73 ([MS-EMF] 2.1.1).</summary>
	EmfInvertRgn = 73,

	/// <summary>The EMF record type 74 ([MS-EMF] 2.1.1).</summary>
	EmfPaintRgn = 74,

	/// <summary>The EMF record type 75 ([MS-EMF] 2.1.1).</summary>
	EmfExtSelectClipRgn = 75,

	/// <summary>The EMF record type 76 ([MS-EMF] 2.1.1).</summary>
	EmfBitBlt = 76,

	/// <summary>The EMF record type 77 ([MS-EMF] 2.1.1).</summary>
	EmfStretchBlt = 77,

	/// <summary>The EMF record type 78 ([MS-EMF] 2.1.1).</summary>
	EmfMaskBlt = 78,

	/// <summary>The EMF record type 79 ([MS-EMF] 2.1.1).</summary>
	EmfPlgBlt = 79,

	/// <summary>The EMF record type 80 ([MS-EMF] 2.1.1).</summary>
	EmfSetDIBitsToDevice = 80,

	/// <summary>The EMF record type 81 ([MS-EMF] 2.1.1).</summary>
	EmfStretchDIBits = 81,

	/// <summary>The EMF record type 82 ([MS-EMF] 2.1.1).</summary>
	EmfExtCreateFontIndirect = 82,

	/// <summary>The EMF record type 83 ([MS-EMF] 2.1.1).</summary>
	EmfExtTextOutA = 83,

	/// <summary>The EMF record type 84 ([MS-EMF] 2.1.1).</summary>
	EmfExtTextOutW = 84,

	/// <summary>The EMF record type 85 ([MS-EMF] 2.1.1).</summary>
	EmfPolyBezier16 = 85,

	/// <summary>The EMF record type 86 ([MS-EMF] 2.1.1).</summary>
	EmfPolygon16 = 86,

	/// <summary>The EMF record type 87 ([MS-EMF] 2.1.1).</summary>
	EmfPolyline16 = 87,

	/// <summary>The EMF record type 88 ([MS-EMF] 2.1.1).</summary>
	EmfPolyBezierTo16 = 88,

	/// <summary>The EMF record type 89 ([MS-EMF] 2.1.1).</summary>
	EmfPolylineTo16 = 89,

	/// <summary>The EMF record type 90 ([MS-EMF] 2.1.1).</summary>
	EmfPolyPolyline16 = 90,

	/// <summary>The EMF record type 91 ([MS-EMF] 2.1.1).</summary>
	EmfPolyPolygon16 = 91,

	/// <summary>The EMF record type 92 ([MS-EMF] 2.1.1).</summary>
	EmfPolyDraw16 = 92,

	/// <summary>The EMF record type 93 ([MS-EMF] 2.1.1).</summary>
	EmfCreateMonoBrush = 93,

	/// <summary>The EMF record type 94 ([MS-EMF] 2.1.1).</summary>
	EmfCreateDibPatternBrushPt = 94,

	/// <summary>The EMF record type 95 ([MS-EMF] 2.1.1).</summary>
	EmfExtCreatePen = 95,

	/// <summary>The EMF record type 96 ([MS-EMF] 2.1.1).</summary>
	EmfPolyTextOutA = 96,

	/// <summary>The EMF record type 97 ([MS-EMF] 2.1.1).</summary>
	EmfPolyTextOutW = 97,

	/// <summary>The EMF record type 98 ([MS-EMF] 2.1.1).</summary>
	EmfSetIcmMode = 98,

	/// <summary>The EMF record type 99 ([MS-EMF] 2.1.1).</summary>
	EmfCreateColorSpace = 99,

	/// <summary>The EMF record type 100 ([MS-EMF] 2.1.1).</summary>
	EmfSetColorSpace = 100,

	/// <summary>The EMF record type 101 ([MS-EMF] 2.1.1).</summary>
	EmfDeleteColorSpace = 101,

	/// <summary>The EMF record type 102 ([MS-EMF] 2.1.1).</summary>
	EmfGlsRecord = 102,

	/// <summary>The EMF record type 103 ([MS-EMF] 2.1.1).</summary>
	EmfGlsBoundedRecord = 103,

	/// <summary>The EMF record type 104 ([MS-EMF] 2.1.1).</summary>
	EmfPixelFormat = 104,

	/// <summary>The EMF record type 105 ([MS-EMF] 2.1.1).</summary>
	EmfDrawEscape = 105,

	/// <summary>The EMF record type 106 ([MS-EMF] 2.1.1).</summary>
	EmfExtEscape = 106,

	/// <summary>The EMF record type 107 ([MS-EMF] 2.1.1).</summary>
	EmfStartDoc = 107,

	/// <summary>The EMF record type 108 ([MS-EMF] 2.1.1).</summary>
	EmfSmallTextOut = 108,

	/// <summary>The EMF record type 109 ([MS-EMF] 2.1.1).</summary>
	EmfForceUfiMapping = 109,

	/// <summary>The EMF record type 110 ([MS-EMF] 2.1.1).</summary>
	EmfNamedEscpae = 110,

	/// <summary>The EMF record type 111 ([MS-EMF] 2.1.1).</summary>
	EmfColorCorrectPalette = 111,

	/// <summary>The EMF record type 112 ([MS-EMF] 2.1.1).</summary>
	EmfSetIcmProfileA = 112,

	/// <summary>The EMF record type 113 ([MS-EMF] 2.1.1).</summary>
	EmfSetIcmProfileW = 113,

	/// <summary>The EMF record type 114 ([MS-EMF] 2.1.1).</summary>
	EmfAlphaBlend = 114,

	/// <summary>The EMF record type 115 ([MS-EMF] 2.1.1).</summary>
	EmfSetLayout = 115,

	/// <summary>The EMF record type 116 ([MS-EMF] 2.1.1).</summary>
	EmfTransparentBlt = 116,

	/// <summary>The EMF record type 117 ([MS-EMF] 2.1.1).</summary>
	EmfReserved117 = 117,

	/// <summary>The EMF record type 118 ([MS-EMF] 2.1.1).</summary>
	EmfGradientFill = 118,

	/// <summary>The EMF record type 119 ([MS-EMF] 2.1.1).</summary>
	EmfSetLinkedUfis = 119,

	/// <summary>The EMF record type 120 ([MS-EMF] 2.1.1).</summary>
	EmfSetTextJustification = 120,

	/// <summary>The EMF record type 121 ([MS-EMF] 2.1.1).</summary>
	EmfColorMatchToTargetW = 121,

	/// <summary>The EMF record type 122 ([MS-EMF] 2.1.1).</summary>
	EmfCreateColorSpaceW = 122,

	/// <summary>The largest EMF record type.</summary>
	EmfMax = 122,

	/// <summary>The base of the EMF+ record types.</summary>
	EmfPlusRecordBase = 16384,

	/// <summary>Indicates invalid data.</summary>
	Invalid = 16384,

	/// <summary>Identifies a record that is the EMF+ header.</summary>
	Header = 16385,

	/// <summary>The minimum EMF+ record type.</summary>
	Min = 16385,

	/// <summary>Identifies a record that marks the last EMF+ record of a metafile.</summary>
	EndOfFile = 16386,

	/// <summary>The EMF+ record type 0x4003 ([MS-EMFPLUS] 2.1.1.1).</summary>
	Comment = 16387,

	/// <summary>The EMF+ record type 0x4004 ([MS-EMFPLUS] 2.1.1.1).</summary>
	GetDC = 16388,

	/// <summary>The EMF+ record type 0x4005 ([MS-EMFPLUS] 2.1.1.1).</summary>
	MultiFormatStart = 16389,

	/// <summary>The EMF+ record type 0x4006 ([MS-EMFPLUS] 2.1.1.1).</summary>
	MultiFormatSection = 16390,

	/// <summary>The EMF+ record type 0x4007 ([MS-EMFPLUS] 2.1.1.1).</summary>
	MultiFormatEnd = 16391,

	/// <summary>The EMF+ record type 0x4008 ([MS-EMFPLUS] 2.1.1.1).</summary>
	Object = 16392,

	/// <summary>The EMF+ record type 0x4009 ([MS-EMFPLUS] 2.1.1.1).</summary>
	Clear = 16393,

	/// <summary>The EMF+ record type 0x400A ([MS-EMFPLUS] 2.1.1.1).</summary>
	FillRects = 16394,

	/// <summary>The EMF+ record type 0x400B ([MS-EMFPLUS] 2.1.1.1).</summary>
	DrawRects = 16395,

	/// <summary>The EMF+ record type 0x400C ([MS-EMFPLUS] 2.1.1.1).</summary>
	FillPolygon = 16396,

	/// <summary>The EMF+ record type 0x400D ([MS-EMFPLUS] 2.1.1.1).</summary>
	DrawLines = 16397,

	/// <summary>The EMF+ record type 0x400E ([MS-EMFPLUS] 2.1.1.1).</summary>
	FillEllipse = 16398,

	/// <summary>The EMF+ record type 0x400F ([MS-EMFPLUS] 2.1.1.1).</summary>
	DrawEllipse = 16399,

	/// <summary>The EMF+ record type 0x4010 ([MS-EMFPLUS] 2.1.1.1).</summary>
	FillPie = 16400,

	/// <summary>The EMF+ record type 0x4011 ([MS-EMFPLUS] 2.1.1.1).</summary>
	DrawPie = 16401,

	/// <summary>The EMF+ record type 0x4012 ([MS-EMFPLUS] 2.1.1.1).</summary>
	DrawArc = 16402,

	/// <summary>The EMF+ record type 0x4013 ([MS-EMFPLUS] 2.1.1.1).</summary>
	FillRegion = 16403,

	/// <summary>The EMF+ record type 0x4014 ([MS-EMFPLUS] 2.1.1.1).</summary>
	FillPath = 16404,

	/// <summary>The EMF+ record type 0x4015 ([MS-EMFPLUS] 2.1.1.1).</summary>
	DrawPath = 16405,

	/// <summary>The EMF+ record type 0x4016 ([MS-EMFPLUS] 2.1.1.1).</summary>
	FillClosedCurve = 16406,

	/// <summary>The EMF+ record type 0x4017 ([MS-EMFPLUS] 2.1.1.1).</summary>
	DrawClosedCurve = 16407,

	/// <summary>The EMF+ record type 0x4018 ([MS-EMFPLUS] 2.1.1.1).</summary>
	DrawCurve = 16408,

	/// <summary>The EMF+ record type 0x4019 ([MS-EMFPLUS] 2.1.1.1).</summary>
	DrawBeziers = 16409,

	/// <summary>The EMF+ record type 0x401A ([MS-EMFPLUS] 2.1.1.1).</summary>
	DrawImage = 16410,

	/// <summary>The EMF+ record type 0x401B ([MS-EMFPLUS] 2.1.1.1).</summary>
	DrawImagePoints = 16411,

	/// <summary>The EMF+ record type 0x401C ([MS-EMFPLUS] 2.1.1.1).</summary>
	DrawString = 16412,

	/// <summary>The EMF+ record type 0x401D ([MS-EMFPLUS] 2.1.1.1).</summary>
	SetRenderingOrigin = 16413,

	/// <summary>The EMF+ record type 0x401E ([MS-EMFPLUS] 2.1.1.1).</summary>
	SetAntiAliasMode = 16414,

	/// <summary>The EMF+ record type 0x401F ([MS-EMFPLUS] 2.1.1.1).</summary>
	SetTextRenderingHint = 16415,

	/// <summary>The EMF+ record type 0x4020 ([MS-EMFPLUS] 2.1.1.1).</summary>
	SetTextContrast = 16416,

	/// <summary>The EMF+ record type 0x4021 ([MS-EMFPLUS] 2.1.1.1).</summary>
	SetInterpolationMode = 16417,

	/// <summary>The EMF+ record type 0x4022 ([MS-EMFPLUS] 2.1.1.1).</summary>
	SetPixelOffsetMode = 16418,

	/// <summary>The EMF+ record type 0x4023 ([MS-EMFPLUS] 2.1.1.1).</summary>
	SetCompositingMode = 16419,

	/// <summary>The EMF+ record type 0x4024 ([MS-EMFPLUS] 2.1.1.1).</summary>
	SetCompositingQuality = 16420,

	/// <summary>The EMF+ record type 0x4025 ([MS-EMFPLUS] 2.1.1.1).</summary>
	Save = 16421,

	/// <summary>The EMF+ record type 0x4026 ([MS-EMFPLUS] 2.1.1.1).</summary>
	Restore = 16422,

	/// <summary>The EMF+ record type 0x4027 ([MS-EMFPLUS] 2.1.1.1).</summary>
	BeginContainer = 16423,

	/// <summary>The EMF+ record type 0x4028 ([MS-EMFPLUS] 2.1.1.1).</summary>
	BeginContainerNoParams = 16424,

	/// <summary>The EMF+ record type 0x4029 ([MS-EMFPLUS] 2.1.1.1).</summary>
	EndContainer = 16425,

	/// <summary>The EMF+ record type 0x402A ([MS-EMFPLUS] 2.1.1.1).</summary>
	SetWorldTransform = 16426,

	/// <summary>The EMF+ record type 0x402B ([MS-EMFPLUS] 2.1.1.1).</summary>
	ResetWorldTransform = 16427,

	/// <summary>The EMF+ record type 0x402C ([MS-EMFPLUS] 2.1.1.1).</summary>
	MultiplyWorldTransform = 16428,

	/// <summary>The EMF+ record type 0x402D ([MS-EMFPLUS] 2.1.1.1).</summary>
	TranslateWorldTransform = 16429,

	/// <summary>The EMF+ record type 0x402E ([MS-EMFPLUS] 2.1.1.1).</summary>
	ScaleWorldTransform = 16430,

	/// <summary>The EMF+ record type 0x402F ([MS-EMFPLUS] 2.1.1.1).</summary>
	RotateWorldTransform = 16431,

	/// <summary>The EMF+ record type 0x4030 ([MS-EMFPLUS] 2.1.1.1).</summary>
	SetPageTransform = 16432,

	/// <summary>The EMF+ record type 0x4031 ([MS-EMFPLUS] 2.1.1.1).</summary>
	ResetClip = 16433,

	/// <summary>The EMF+ record type 0x4032 ([MS-EMFPLUS] 2.1.1.1).</summary>
	SetClipRect = 16434,

	/// <summary>The EMF+ record type 0x4033 ([MS-EMFPLUS] 2.1.1.1).</summary>
	SetClipPath = 16435,

	/// <summary>The EMF+ record type 0x4034 ([MS-EMFPLUS] 2.1.1.1).</summary>
	SetClipRegion = 16436,

	/// <summary>The EMF+ record type 0x4035 ([MS-EMFPLUS] 2.1.1.1).</summary>
	OffsetClip = 16437,

	/// <summary>Specifies a character string, a location, and formatting information.</summary>
	DrawDriverString = 16438,

	/// <summary>The maximum EMF+ record type.</summary>
	Max = 16438,

	/// <summary>Used internally.</summary>
	Total = 16439,
}
