// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Layout;

/// <summary>The layout flags of a GDI+ <c>StringFormat</c> (same values as <c>StringFormatFlags</c>).</summary>
[Flags]
internal enum TextLayoutFlags
{
	/// <summary>No flags.</summary>
	None = 0,

	/// <summary>The paragraph direction is right to left.</summary>
	DirectionRightToLeft = 0x0001,

	/// <summary>Lines are vertical: glyphs are rotated 90 degrees clockwise and lines advance from right to left.</summary>
	DirectionVertical = 0x0002,

	/// <summary>Glyph overhangs may extend outside the layout rectangle.</summary>
	FitBlackBox = 0x0004,

	/// <summary>Format control characters are displayed with their glyphs.</summary>
	DisplayFormatControl = 0x0020,

	/// <summary>Characters missing from the font are not taken from fallback fonts.</summary>
	NoFontFallback = 0x0400,

	/// <summary>Trailing white space is measured and aligned.</summary>
	MeasureTrailingSpaces = 0x0800,

	/// <summary>Lines are not wrapped.</summary>
	NoWrap = 0x1000,

	/// <summary>Only whole lines are laid out in the layout rectangle.</summary>
	LineLimit = 0x2000,

	/// <summary>Text is not clipped to the layout rectangle.</summary>
	NoClip = 0x4000,
}
