// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Layout;

/// <summary>How ampersands are processed (same values as GDI+ <c>HotkeyPrefix</c>).</summary>
internal enum HotkeyPrefixMode
{
	/// <summary>Ampersands are displayed.</summary>
	None = 0,

	/// <summary>An ampersand is removed and the next character is underlined; "&amp;&amp;" displays one ampersand.</summary>
	Show = 1,

	/// <summary>An ampersand is removed without underlining; "&amp;&amp;" displays one ampersand.</summary>
	Hide = 2,
}
