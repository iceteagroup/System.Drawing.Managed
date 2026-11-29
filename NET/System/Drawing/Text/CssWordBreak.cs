// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Text;

/// <summary>The CSS <c>word-break</c> property: where lines may break within words.</summary>
public enum CssWordBreak
{
	/// <summary><c>normal</c>: the Unicode line breaking rules (between CJK characters, not within words of letters).</summary>
	Normal = 0,

	/// <summary><c>break-all</c>: lines may break between any two letters.</summary>
	BreakAll = 1,

	/// <summary><c>keep-all</c>: lines do not break between CJK characters (only at spaces and punctuation).</summary>
	KeepAll = 2,
}
