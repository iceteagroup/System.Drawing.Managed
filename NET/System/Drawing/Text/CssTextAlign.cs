// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Text;

/// <summary>The CSS <c>text-align</c> property, for what <see cref="StringFormat.Alignment"/> cannot express.</summary>
public enum CssTextAlign
{
	/// <summary>The alignment of the <see cref="StringFormat"/> (near, center or far).</summary>
	Auto = 0,

	/// <summary>
	/// <c>justify</c>: each line that wraps is stretched to the width (see <see cref="CssTextOptions.TextJustify"/>); the
	/// last line of a paragraph and lines ending at a line feed keep the alignment of the <see cref="StringFormat"/>.
	/// </summary>
	Justify = 1,
}
