// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Layout;

/// <summary>The alignment of text along a layout axis (same values as GDI+ <c>StringAlignment</c>).</summary>
internal enum TextAlignment
{
	/// <summary>The start of the axis (left, or right for right-to-left text; top for line alignment).</summary>
	Near = 0,

	/// <summary>The center of the axis.</summary>
	Center = 1,

	/// <summary>The end of the axis.</summary>
	Far = 2,
}
