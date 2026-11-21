// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Jpeg;

/// <summary>The chroma subsampling of a colour JPEG written by <see cref="JpegEncoder"/>.</summary>
internal enum JpegChromaSubsampling
{
	/// <summary>No subsampling (all components 1×1).</summary>
	Ratio444,

	/// <summary>Chroma halved horizontally (luminance 2×1).</summary>
	Ratio422,

	/// <summary>Chroma halved in both directions (luminance 2×2), the GDI+ default.</summary>
	Ratio420,
}
