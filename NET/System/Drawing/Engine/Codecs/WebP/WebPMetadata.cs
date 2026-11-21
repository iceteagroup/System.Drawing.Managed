// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>The container-level description of a WebP file: canvas, bit stream kind, frames and metadata chunks.</summary>
internal sealed class WebPMetadata
{
	/// <summary>Gets or sets the canvas width.</summary>
	public int Width { get; set; }

	/// <summary>Gets or sets the canvas height.</summary>
	public int Height { get; set; }

	/// <summary>Gets or sets a value indicating whether the file uses the extended format (a 'VP8X' chunk).</summary>
	public bool IsExtended { get; set; }

	/// <summary>Gets or sets a value indicating whether the file is animated ('VP8X' animation flag with 'ANMF' frames).</summary>
	public bool IsAnimated { get; set; }

	/// <summary>Gets or sets a value indicating whether the (first) image is lossless ('VP8L').</summary>
	public bool IsLossless { get; set; }

	/// <summary>Gets or sets a value indicating whether the image has an alpha channel (VP8L, 'ALPH', the 'VP8X' alpha flag or animation).</summary>
	public bool HasAlpha { get; set; }

	/// <summary>Gets or sets the animation background colour (0xAARRGGBB) from the 'ANIM' chunk.</summary>
	public uint BackgroundColor { get; set; }

	/// <summary>Gets or sets the animation loop count (0 = forever).</summary>
	public int LoopCount { get; set; }

	/// <summary>Gets the animation frames (empty for a still image).</summary>
	public List<WebPFrameInfo> Frames { get; } = new();

	/// <summary>Gets or sets the ICC profile ('ICCP'), or <c>null</c>.</summary>
	public byte[]? IccProfile { get; set; }

	/// <summary>Gets or sets the EXIF metadata ('EXIF', a TIFF structure), or <c>null</c>.</summary>
	public byte[]? Exif { get; set; }

	/// <summary>Gets or sets the XMP packet ('XMP '), or <c>null</c>. GDI+ has no property item for XMP.</summary>
	public byte[]? Xmp { get; set; }

	/// <summary>Gets or sets the chunks of a still image (the whole canvas), or <c>null</c> for an animation.</summary>
	internal WebPFrameInfo? Still { get; set; }
}
