// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>The container format a font file was loaded from.</summary>
internal enum FontContainer
{
	/// <summary>A single sfnt font (TrueType or OpenType/CFF).</summary>
	Sfnt,

	/// <summary>A TrueType/OpenType collection (<c>ttcf</c>).</summary>
	Collection,

	/// <summary>WOFF 1.0 (decoded to sfnt).</summary>
	Woff,

	/// <summary>WOFF 2.0 (decoded to sfnt or collection).</summary>
	Woff2,
}
