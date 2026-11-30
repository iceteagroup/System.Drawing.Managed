// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Codecs;

/// <summary>The output of every decoder: one or more frames plus metadata.</summary>
/// <remarks>Shared contract of the codec streams (C1-C5); changes go through the coordinator.</remarks>
internal sealed class DecodedImage
{
	/// <summary>Gets the frames (pages of a TIFF, frames of an animated GIF/WebP); never empty after decoding.</summary>
	public List<DecodedFrame> Frames { get; } = new();

	/// <summary>Gets or sets the GDI+ raw format GUID (ImageFormat.Png.Guid, ...).</summary>
	public Guid RawFormat { get; set; }

	/// <summary>Gets or sets the animation loop count (0 = forever), or <c>null</c> when not animated.</summary>
	public int? LoopCount { get; set; }

	/// <summary>Gets the metadata as GDI+ property items (EXIF, GPS, text chunks, ...).</summary>
	public List<PropertyEntry> Properties { get; } = new();

	/// <summary>
	/// Gets or sets the embedded thumbnail of the file (a JPEG EXIF thumbnail), or <c>null</c>: what
	/// <c>Image.GetThumbnailImage</c> uses, independent of the property items.
	/// </summary>
	public byte[]? EmbeddedThumbnail { get; set; }

	/// <summary>
	/// Gets or sets the CICP color primaries and transfer characteristics (ITU-T H.273) of the colors, when the file
	/// describes them so (AVIF and HEIC without an ICC profile), else <c>null</c>.
	/// </summary>
	public (int Primaries, int Transfer)? Cicp { get; set; }

	/// <summary>Gets or sets a value indicating whether the decoder converted the colors to sRGB already (ImageIO).</summary>
	public bool ColorManaged { get; set; }
}

/// <summary>One frame of a <see cref="DecodedImage"/>.</summary>
internal sealed class DecodedFrame
{
	/// <summary>Initializes a frame.</summary>
	public DecodedFrame(PixelBuffer pixels)
	{
		this.Pixels = pixels;
	}

	/// <summary>Gets the pixels, in the layout GDI+ reports for this file (e.g. 8bpp indexed for a palette PNG).</summary>
	public PixelBuffer Pixels { get; }

	/// <summary>Gets or sets the frame delay in milliseconds (animations), or 0.</summary>
	public int DelayMilliseconds { get; set; }
}

/// <summary>A GDI+ property item: id, type (1 byte, 2 ASCII, 3 short, 4 long, 5 rational, 7 undefined, ...) and value.</summary>
internal readonly record struct PropertyEntry(int Id, short Type, byte[] Value);

/// <summary>Limits applied by every decoder to untrusted input; exceeding one throws <see cref="InvalidDataException"/>.</summary>
internal sealed class CodecLimits
{
	/// <summary>Gets the default limits.</summary>
	public static CodecLimits Default { get; } = new();

	/// <summary>Gets or sets the largest width or height.</summary>
	public int MaxDimension { get; init; } = PixelBuffer.MaxDimension;

	/// <summary>Gets or sets the largest pixel count of one frame.</summary>
	public long MaxPixels { get; init; } = 1L << 28;

	/// <summary>Gets or sets the largest number of frames.</summary>
	public int MaxFrames { get; init; } = 10_000;

	/// <summary>Gets or sets the largest total decoded size in bytes across frames.</summary>
	public long MaxTotalBytes { get; init; } = 2L << 30;
}
