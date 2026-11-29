// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Text;

/// <summary>The CSS <c>text-justify</c> property: where justified lines are stretched.</summary>
public enum CssTextJustify
{
	/// <summary><c>auto</c>: between words, and between the characters of CJK text (as Chromium).</summary>
	Auto = 0,

	/// <summary><c>inter-word</c>: between words only (a line without spaces is not stretched).</summary>
	InterWord = 1,

	/// <summary><c>inter-character</c>: between characters.</summary>
	InterCharacter = 2,

	/// <summary><c>none</c>: lines are not stretched.</summary>
	None = 3,
}
