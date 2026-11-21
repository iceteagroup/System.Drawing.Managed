// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Gif;

/// <summary>The colour reduction used when a true-colour image is saved as GIF.</summary>
internal enum GifQuantizerKind
{
	/// <summary>
	/// GDI+ behaviour (default): map every pixel to the nearest entry of the fixed 256-colour halftone palette, without
	/// dithering, ignoring alpha.
	/// </summary>
	Halftone = 0,

	/// <summary>Opt-in: an adaptive octree palette of up to <see cref="GifEncoderOptions.MaxColors"/> colours.</summary>
	Octree = 1,
}
