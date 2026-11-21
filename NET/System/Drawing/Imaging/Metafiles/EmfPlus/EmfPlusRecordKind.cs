// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging.Metafiles.EmfPlus;

/// <summary>The EMF+ record types ([MS-EMFPLUS] 2.1.1.1 RecordType enumeration).</summary>
internal enum EmfPlusRecordKind : ushort
{
	/// <summary>EmfPlusHeader.</summary>
	Header = 0x4001,

	/// <summary>EmfPlusEndOfFile.</summary>
	EndOfFile = 0x4002,

	/// <summary>EmfPlusComment.</summary>
	Comment = 0x4003,

	/// <summary>EmfPlusGetDC.</summary>
	GetDC = 0x4004,

	/// <summary>EmfPlusMultiFormatStart.</summary>
	MultiFormatStart = 0x4005,

	/// <summary>EmfPlusMultiFormatSection.</summary>
	MultiFormatSection = 0x4006,

	/// <summary>EmfPlusMultiFormatEnd.</summary>
	MultiFormatEnd = 0x4007,

	/// <summary>EmfPlusObject.</summary>
	Object = 0x4008,

	/// <summary>EmfPlusClear.</summary>
	Clear = 0x4009,

	/// <summary>EmfPlusFillRects.</summary>
	FillRects = 0x400A,

	/// <summary>EmfPlusDrawRects.</summary>
	DrawRects = 0x400B,

	/// <summary>EmfPlusFillPolygon.</summary>
	FillPolygon = 0x400C,

	/// <summary>EmfPlusDrawLines.</summary>
	DrawLines = 0x400D,

	/// <summary>EmfPlusFillEllipse.</summary>
	FillEllipse = 0x400E,

	/// <summary>EmfPlusDrawEllipse.</summary>
	DrawEllipse = 0x400F,

	/// <summary>EmfPlusFillPie.</summary>
	FillPie = 0x4010,

	/// <summary>EmfPlusDrawPie.</summary>
	DrawPie = 0x4011,

	/// <summary>EmfPlusDrawArc.</summary>
	DrawArc = 0x4012,

	/// <summary>EmfPlusFillRegion.</summary>
	FillRegion = 0x4013,

	/// <summary>EmfPlusFillPath.</summary>
	FillPath = 0x4014,

	/// <summary>EmfPlusDrawPath.</summary>
	DrawPath = 0x4015,

	/// <summary>EmfPlusFillClosedCurve.</summary>
	FillClosedCurve = 0x4016,

	/// <summary>EmfPlusDrawClosedCurve.</summary>
	DrawClosedCurve = 0x4017,

	/// <summary>EmfPlusDrawCurve.</summary>
	DrawCurve = 0x4018,

	/// <summary>EmfPlusDrawBeziers.</summary>
	DrawBeziers = 0x4019,

	/// <summary>EmfPlusDrawImage.</summary>
	DrawImage = 0x401A,

	/// <summary>EmfPlusDrawImagePoints.</summary>
	DrawImagePoints = 0x401B,

	/// <summary>EmfPlusDrawString.</summary>
	DrawString = 0x401C,

	/// <summary>EmfPlusSetRenderingOrigin.</summary>
	SetRenderingOrigin = 0x401D,

	/// <summary>EmfPlusSetAntiAliasMode.</summary>
	SetAntiAliasMode = 0x401E,

	/// <summary>EmfPlusSetTextRenderingHint.</summary>
	SetTextRenderingHint = 0x401F,

	/// <summary>EmfPlusSetTextContrast.</summary>
	SetTextContrast = 0x4020,

	/// <summary>EmfPlusSetInterpolationMode.</summary>
	SetInterpolationMode = 0x4021,

	/// <summary>EmfPlusSetPixelOffsetMode.</summary>
	SetPixelOffsetMode = 0x4022,

	/// <summary>EmfPlusSetCompositingMode.</summary>
	SetCompositingMode = 0x4023,

	/// <summary>EmfPlusSetCompositingQuality.</summary>
	SetCompositingQuality = 0x4024,

	/// <summary>EmfPlusSave.</summary>
	Save = 0x4025,

	/// <summary>EmfPlusRestore.</summary>
	Restore = 0x4026,

	/// <summary>EmfPlusBeginContainer.</summary>
	BeginContainer = 0x4027,

	/// <summary>EmfPlusBeginContainerNoParams.</summary>
	BeginContainerNoParams = 0x4028,

	/// <summary>EmfPlusEndContainer.</summary>
	EndContainer = 0x4029,

	/// <summary>EmfPlusSetWorldTransform.</summary>
	SetWorldTransform = 0x402A,

	/// <summary>EmfPlusResetWorldTransform.</summary>
	ResetWorldTransform = 0x402B,

	/// <summary>EmfPlusMultiplyWorldTransform.</summary>
	MultiplyWorldTransform = 0x402C,

	/// <summary>EmfPlusTranslateWorldTransform.</summary>
	TranslateWorldTransform = 0x402D,

	/// <summary>EmfPlusScaleWorldTransform.</summary>
	ScaleWorldTransform = 0x402E,

	/// <summary>EmfPlusRotateWorldTransform.</summary>
	RotateWorldTransform = 0x402F,

	/// <summary>EmfPlusSetPageTransform.</summary>
	SetPageTransform = 0x4030,

	/// <summary>EmfPlusResetClip.</summary>
	ResetClip = 0x4031,

	/// <summary>EmfPlusSetClipRect.</summary>
	SetClipRect = 0x4032,

	/// <summary>EmfPlusSetClipPath.</summary>
	SetClipPath = 0x4033,

	/// <summary>EmfPlusSetClipRegion.</summary>
	SetClipRegion = 0x4034,

	/// <summary>EmfPlusOffsetClip.</summary>
	OffsetClip = 0x4035,

	/// <summary>EmfPlusDrawDriverString.</summary>
	DrawDriverString = 0x4036,

	/// <summary>EmfPlusStrokeFillPath.</summary>
	StrokeFillPath = 0x4037,

	/// <summary>EmfPlusSerializableObject.</summary>
	SerializableObject = 0x4038,

	/// <summary>EmfPlusSetTSGraphics.</summary>
	SetTSGraphics = 0x4039,

	/// <summary>EmfPlusSetTSClip.</summary>
	SetTSClip = 0x403A,
}
