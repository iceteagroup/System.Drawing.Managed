// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>How a face stores its glyph outlines.</summary>
internal enum OutlineFormat
{
	/// <summary>No outlines (bitmap-only fonts such as color emoji fonts): glyphs render empty.</summary>
	None,

	/// <summary>TrueType quadratic outlines (<c>glyf</c>/<c>loca</c>).</summary>
	TrueType,

	/// <summary>CFF cubic outlines (<c>CFF </c>).</summary>
	Cff,

	/// <summary>CFF2 cubic outlines (<c>CFF2</c>), default instance.</summary>
	Cff2,
}
