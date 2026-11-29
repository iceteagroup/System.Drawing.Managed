// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>How a <see cref="FontPaletteSelection"/> chooses its base palette.</summary>
internal enum FontPaletteKind : byte
{
	/// <summary>The first palette.</summary>
	Normal,

	/// <summary>The first palette for a light background.</summary>
	Light,

	/// <summary>The first palette for a dark background.</summary>
	Dark,

	/// <summary>A palette by index.</summary>
	Index,
}
