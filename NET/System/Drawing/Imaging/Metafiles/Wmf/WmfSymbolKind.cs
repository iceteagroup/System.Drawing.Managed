// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging.Metafiles.Wmf;

/// <summary>How the characters of a font face map to Unicode.</summary>
internal enum WmfSymbolKind
{
	/// <summary>A text font: the characters are decoded with the code page of the character set.</summary>
	None,

	/// <summary>The Symbol font: the bytes map to Unicode through the Symbol encoding.</summary>
	Symbol,

	/// <summary>A dingbat font (Wingdings, Webdings, ...): drawn only when the face is installed.</summary>
	Dingbats,
}
