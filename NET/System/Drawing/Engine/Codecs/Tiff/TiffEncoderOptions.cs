// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Tiff;

/// <summary>
/// Options of <see cref="TiffEncoder"/> for one page. The GDI+ encoder parameters map as: <c>Encoder.Compression</c>
/// CompressionLZW (default) → <see cref="TiffCompression.Lzw"/>, CompressionNone → <see cref="TiffCompression.None"/>,
/// CompressionCCITT3 → <see cref="TiffCompression.CcittT4"/>, CompressionCCITT4 → <see cref="TiffCompression.CcittT6"/>,
/// CompressionRle → <see cref="TiffCompression.CcittRle"/>; <c>Encoder.ColorDepth</c> → <see cref="ColorDepth"/>.
/// The remaining options are extensions (GDI+ cannot set them) used for tests and conformance files.
/// </summary>
internal sealed class TiffEncoderOptions
{
	/// <summary>Gets the default options.</summary>
	public static TiffEncoderOptions Default { get; } = new();

	/// <summary>
	/// Gets the compression: None, Lzw, PackBits, AdobeDeflate, or (bilevel only; other pixels are reduced to black and
	/// white) CcittRle, CcittT4, CcittT6.
	/// </summary>
	public TiffCompression Compression { get; init; } = TiffCompression.Lzw;

	/// <summary>Gets the bits per pixel written: 1, 4, 8, 24, 32, 48 or 64; 0 keeps the depth of the pixel layout.</summary>
	public int ColorDepth { get; init; }

	/// <summary>Gets a value indicating whether horizontal differencing (Predictor 2) is used with LZW and Deflate.</summary>
	public bool HorizontalPredictor { get; init; }

	/// <summary>Gets a value indicating whether the file is written big-endian ("MM"); only the first page's value counts.</summary>
	public bool BigEndian { get; init; }

	/// <summary>Gets the rows per strip; 0 picks about 64 KB per strip (one strip for CCITT compression).</summary>
	public int RowsPerStrip { get; init; }

	/// <summary>Gets the tile width (a multiple of 16); 0 writes strips.</summary>
	public int TileWidth { get; init; }

	/// <summary>Gets the tile height (a multiple of 16); used when <see cref="TileWidth"/> is set.</summary>
	public int TileHeight { get; init; }

	/// <summary>Gets a value indicating whether samples are written as separate planes (PlanarConfiguration 2).</summary>
	public bool Planar { get; init; }

	/// <summary>
	/// Gets the property items written with the page (values little-endian, as in <c>PropertyItem.Value</c>).
	/// Structural tags the encoder writes itself are ignored; EXIF and GPS ids go to EXIF and GPS IFDs.
	/// </summary>
	public IReadOnlyList<PropertyEntry>? Properties { get; init; }
}

/// <summary>One page for <see cref="TiffEncoder"/>: its pixels and, optionally, its own options (GDI+ <c>SaveAdd</c> parameters).</summary>
/// <param name="Pixels">The pixels.</param>
/// <param name="Options">The page options, or <c>null</c> to use the options passed to the encoder.</param>
internal sealed record TiffEncoderFrame(Pixels.PixelBuffer Pixels, TiffEncoderOptions? Options = null);
