// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Text;

/// <summary>
/// Specifies how <see cref="Graphics"/> measures and lays out text. This is an extension of System.Drawing.Managed.
/// </summary>
public enum TextLayoutMode
{
	/// <summary>
	/// The GDI+ layout (the default): the advances of the default <see cref="StringFormat"/> are widened by GDI+'s
	/// tracking and each line is padded by 1/6 em, measured heights add 1/8 em, there is no kerning, and lines are
	/// spaced by the font's line spacing.
	/// </summary>
	Gdi = 0,

	/// <summary>
	/// The layout of a CSS inline formatting context as Chromium does it: fractional advances with kerning and the
	/// standard ligatures, no padding, <c>line-height: normal</c> from the font's rounded ascent, descent and line gap,
	/// and the line breaking of <c>white-space: pre-wrap</c> (<c>pre</c> with <see cref="StringFormatFlags.NoWrap"/>)
	/// and <c>overflow-wrap: break-word</c>. Not supported on the .NET Framework (GDI+ lays out the text there).
	/// </summary>
	Css = 1,
}
