// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Text;

/// <summary>The CSS <c>white-space</c> property: how white space is collapsed and whether lines wrap.</summary>
public enum CssWhiteSpace
{
	/// <summary>
	/// <c>normal</c>: sequences of spaces, tabs and line feeds collapse to one space, spaces at the start and end of a
	/// line are removed, lines wrap.
	/// </summary>
	Normal = 0,

	/// <summary><c>nowrap</c>: white space collapses as with <see cref="Normal"/>, lines do not wrap.</summary>
	NoWrap = 1,

	/// <summary><c>pre</c>: white space is preserved, line feeds break lines, lines do not wrap.</summary>
	Pre = 2,

	/// <summary>
	/// <c>pre-wrap</c>: white space is preserved, line feeds break lines, lines wrap; spaces at the end of a wrapped
	/// line hang (they do not make the line wrap).
	/// </summary>
	PreWrap = 3,

	/// <summary><c>pre-line</c>: spaces and tabs collapse, line feeds break lines, lines wrap.</summary>
	PreLine = 4,
}
