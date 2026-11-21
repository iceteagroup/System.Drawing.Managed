// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Unicode;

/// <summary>The paragraph direction requested from the bidi algorithm.</summary>
internal enum BidiParagraphDirection
{
	/// <summary>Rules P2 and P3: the first strong character decides (left-to-right when there is none).</summary>
	Auto,

	/// <summary>Paragraph embedding level 0 (the GDI+ default).</summary>
	LeftToRight,

	/// <summary>Paragraph embedding level 1 (GDI+ <c>StringFormatFlags.DirectionRightToLeft</c>).</summary>
	RightToLeft,
}
