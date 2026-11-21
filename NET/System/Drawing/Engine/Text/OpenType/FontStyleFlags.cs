// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>Style bits of a font request, with the numeric values of GDI+ <c>FontStyle</c>.</summary>
[Flags]
internal enum FontStyleFlags
{
	/// <summary>Regular.</summary>
	Regular = 0,

	/// <summary>Bold.</summary>
	Bold = 1,

	/// <summary>Italic.</summary>
	Italic = 2,

	/// <summary>Underline (decoration only, not used for matching).</summary>
	Underline = 4,

	/// <summary>Strikeout (decoration only, not used for matching).</summary>
	Strikeout = 8,
}
