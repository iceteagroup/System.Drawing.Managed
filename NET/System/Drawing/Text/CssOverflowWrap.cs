// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Text;

/// <summary>The CSS <c>overflow-wrap</c> property: whether a word longer than the line may be broken.</summary>
public enum CssOverflowWrap
{
	/// <summary><c>normal</c>: lines break only at the break opportunities; a longer word overflows the line.</summary>
	Normal = 0,

	/// <summary>
	/// <c>break-word</c>: a word that does not fit on a line by itself is broken between two characters (grapheme
	/// clusters). For the layout in a given width it is the same as <see cref="Anywhere"/>.
	/// </summary>
	BreakWord = 1,

	/// <summary><c>anywhere</c>: as <see cref="BreakWord"/>.</summary>
	Anywhere = 2,
}
