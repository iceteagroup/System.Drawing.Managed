// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>How a face stores its glyph outlines.</summary>
internal enum OutlineFormat
{
	/// <summary>
	/// No outlines (bitmap-only fonts such as color emoji fonts): their glyphs are drawn from their color bitmaps
	/// (<c>CBDT</c>, <c>sbix</c>) or monochrome bitmaps (<c>EBDT</c>) when the face has them, else empty. Such faces are not
	/// listed as families (GDI+ does not list them either); font fallback finds the color emoji fonts by name.
	/// </summary>
	None,

	/// <summary>TrueType quadratic outlines (<c>glyf</c>/<c>loca</c>).</summary>
	TrueType,

	/// <summary>CFF cubic outlines (<c>CFF </c>).</summary>
	Cff,

	/// <summary>CFF2 cubic outlines (<c>CFF2</c>), default instance.</summary>
	Cff2,
}
