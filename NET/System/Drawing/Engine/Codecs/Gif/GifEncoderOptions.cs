// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Gif;

/// <summary>Options of the <see cref="GifEncoder"/>.</summary>
internal sealed class GifEncoderOptions
{
	/// <summary>Gets the default options (GDI+ behaviour).</summary>
	public static GifEncoderOptions Default { get; } = new();

	/// <summary>Gets the colour reduction for true-colour frames (default: the GDI+ halftone palette).</summary>
	public GifQuantizerKind Quantizer { get; init; } = GifQuantizerKind.Halftone;

	/// <summary>Gets a value indicating whether the octree quantizer uses Floyd-Steinberg error diffusion.</summary>
	public bool Dither { get; init; }

	/// <summary>Gets the largest palette of the octree quantizer (2 to 256).</summary>
	public int MaxColors { get; init; } = 256;

	/// <summary>
	/// Gets a value indicating whether the octree quantizer maps pixels with alpha below 128 to a transparent index. The halftone
	/// (GDI+) path never does: GDI+ drops the alpha of true-colour images saved as GIF.
	/// </summary>
	public bool PreserveTransparency { get; init; }

	/// <summary>
	/// Gets the Netscape loop count of an animation (0 = forever); <c>null</c> writes no NETSCAPE2.0 extension
	/// (browsers then play once). GDI+ parity: unverified (whether GDI+ writes the extension without a LoopCount
	/// property item).
	/// </summary>
	public int? LoopCount { get; init; }

	/// <summary>
	/// Gets a value indicating whether several frames are written as GDI+ writes the frames of
	/// <c>Save(MultiFrame)</c> + <c>SaveAdd</c>: the first image as a single-image save writes it, every later image
	/// without a Graphic Control Extension (so without delay and transparency), and no NETSCAPE2.0 extension. The file
	/// loads back (in GDI+ and in <see cref="GifDecoder"/>) as one frame that shows the last image, with one FrameDelay
	/// value per image (GDI+ goldens <c>codecs/gif-saveadd-file</c> and <c>-stream</c>).
	/// </summary>
	public bool SaveAddLayout { get; init; }
}
