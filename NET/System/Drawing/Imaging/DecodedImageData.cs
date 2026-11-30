// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Imaging;

/// <summary>An image decoded by <see cref="ImageCodecs.Decode(byte[])"/>: the first frame plus the file's metadata.</summary>
internal sealed class DecodedImageData
{
	/// <summary>Initializes a new instance of the <see cref="DecodedImageData"/> class.</summary>
	/// <param name="firstFrame">The first frame.</param>
	/// <param name="rawFormat">The GDI+ format GUID.</param>
	public DecodedImageData(PixelBuffer firstFrame, Guid rawFormat)
	{
		this.FirstFrame = firstFrame;
		this.RawFormat = rawFormat;
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="DecodedImageData"/> class for a file whose pixels are decoded when
	/// they are first needed.
	/// </summary>
	/// <param name="deferred">The file and its header.</param>
	/// <param name="rawFormat">The GDI+ format GUID.</param>
	public DecodedImageData(DeferredJpeg deferred, Guid rawFormat)
	{
		this.Deferred = deferred;
		this.RawFormat = rawFormat;
	}

	/// <summary>Gets the first frame, in the pixel layout GDI+ reports for the file; <see langword="null"/> when <see cref="Deferred"/> is set.</summary>
	public PixelBuffer? FirstFrame { get; }

	/// <summary>Gets the file whose pixels are decoded on first use, or <see langword="null"/>.</summary>
	public DeferredJpeg? Deferred { get; }

	/// <summary>Gets the GDI+ raw format GUID.</summary>
	public Guid RawFormat { get; }

	/// <summary>Gets or sets the frames when the file has more than one, else <see langword="null"/>.</summary>
	public ImageFrameProvider? Frames { get; set; }

	/// <summary>Gets the property items of the file.</summary>
	public List<PropertyEntry> Properties { get; } = new();

	/// <summary>Gets or sets the embedded thumbnail of the file (a JPEG EXIF thumbnail), or <see langword="null"/>.</summary>
	public byte[]? EmbeddedThumbnail { get; set; }

	/// <summary>Gets or sets a value indicating whether the file was lossless WebP (re-saved losslessly as WebP).</summary>
	public bool Lossless { get; set; }

	/// <summary>Gets or sets a value indicating whether the file stores a resolution (GDI+ <see cref="ImageFlags.HasRealDpi"/>).</summary>
	public bool HasRealDpi { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether GDI+ reports the image as opaque (no <see cref="ImageFlags.HasAlpha"/>)
	/// although its frames are 32bpp ARGB: an animated GIF whose first image has no transparent index.
	/// </summary>
	public bool Opaque { get; set; }

	/// <summary>Gets or sets the CICP color primaries and transfer characteristics of the colors (AVIF, HEIC), or <see langword="null"/>.</summary>
	public (int Primaries, int Transfer)? Cicp { get; set; }

	/// <summary>
	/// Gets or sets a value indicating whether the colors are sRGB already: converted by <see cref="ColorManagement"/>,
	/// or by the decoder (ImageIO).
	/// </summary>
	public bool ColorManaged { get; set; }
}
