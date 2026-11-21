// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Layout;

/// <summary>How a line that does not fit is trimmed (same values as GDI+ <c>StringTrimming</c>).</summary>
internal enum TextTrimming
{
	/// <summary>No trimming: the layout continues to the end of the text.</summary>
	None = 0,

	/// <summary>The last visible line ends at the last character that fits.</summary>
	Character = 1,

	/// <summary>The last visible line ends at the last word that fits.</summary>
	Word = 2,

	/// <summary>The last visible line ends at the last character that fits, followed by an ellipsis.</summary>
	EllipsisCharacter = 3,

	/// <summary>The last visible line ends at the last word that fits, followed by an ellipsis.</summary>
	EllipsisWord = 4,

	/// <summary>The middle of the last visible line is replaced by an ellipsis, keeping its last path segment.</summary>
	EllipsisPath = 5,
}
