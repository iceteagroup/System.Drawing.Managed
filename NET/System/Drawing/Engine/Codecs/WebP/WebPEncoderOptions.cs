// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>Options of <see cref="WebPEncoder"/>.</summary>
/// <remarks>
/// The defaults reproduce what SDM writes today for <c>Image.Save(stream, ImageFormat.Webp)</c> of a new bitmap: lossy
/// at quality 75 (alpha, when present, in an 'ALPH' chunk compressed losslessly). SDM today re-encodes an image that was
/// decoded from a lossless WebP file as lossless; the caller expresses that with <see cref="Lossless"/> (see
/// <see cref="WebPMetadata.IsLossless"/>).
/// </remarks>
internal sealed class WebPEncoderOptions
{
	/// <summary>Gets or sets a value indicating whether to encode losslessly (VP8L) instead of lossy (VP8).</summary>
	public bool Lossless { get; set; }

	/// <summary>Gets or sets the lossy quality, 0 (smallest) to 100 (best); the default is 75.</summary>
	public int Quality { get; set; } = 75;

	/// <summary>Gets or sets the effort, 0 (fastest) to 9 (smallest output); the default is 4.</summary>
	public int Effort { get; set; } = 4;

	/// <summary>Gets or sets the property items to write: the ICC profile (0x8773) to 'ICCP', EXIF tags to 'EXIF'.</summary>
	public IReadOnlyList<PropertyEntry>? Properties { get; set; }

	/// <summary>Gets or sets an XMP packet to write in an 'XMP ' chunk, or <c>null</c>.</summary>
	public byte[]? Xmp { get; set; }

	/// <summary>Gets or sets the animation loop count (0 = forever).</summary>
	public int LoopCount { get; set; }

	/// <summary>Gets or sets the animation background colour hint (0xAARRGGBB).</summary>
	public uint BackgroundColor { get; set; }
}
