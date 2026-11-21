// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Jpeg;

/// <summary>Options of <see cref="JpegEncoder"/> (the GDI+ encoder parameters plus a few engine choices).</summary>
internal sealed class JpegEncoderOptions
{
	/// <summary>Gets or sets the quality, 0..100 (GDI+ Encoder.Quality; the GDI+ default is 75).</summary>
	public int Quality { get; set; } = 75;

	/// <summary>Gets or sets a custom luminance quantization table (64 entries, natural order), overriding <see cref="Quality"/>.</summary>
	/// <remarks>GDI+ parity: unverified (order GDI+ expects for Encoder.LuminanceTable: natural or zig-zag).</remarks>
	public ushort[]? LuminanceTable { get; set; }

	/// <summary>Gets or sets a custom chrominance quantization table (64 entries, natural order).</summary>
	public ushort[]? ChrominanceTable { get; set; }

	/// <summary>Gets or sets the chroma subsampling of colour images.</summary>
	/// <remarks>GDI+ parity: unverified (GDI+ is believed to always write 4:2:0, also at quality 100).</remarks>
	public JpegChromaSubsampling Subsampling { get; set; } = JpegChromaSubsampling.Ratio420;

	/// <summary>Gets or sets a value indicating whether to compute optimal Huffman tables (T.81 K.2) instead of the Annex K ones.</summary>
	public bool OptimizeHuffman { get; set; }

	/// <summary>Gets or sets the restart interval in MCUs (0 = none).</summary>
	public int RestartInterval { get; set; }

	/// <summary>
	/// Gets or sets whether to write a single-component greyscale file; <c>null</c> chooses it for 16bpp greyscale and
	/// for indexed images whose palette is entirely grey.
	/// </summary>
	/// <remarks>GDI+ parity: unverified (whether GDI+ writes greyscale JPEGs for grey-palette 8bpp bitmaps).</remarks>
	public bool? Grayscale { get; set; }

	/// <summary>Gets or sets the property items to write back (EXIF APP1, ICC APP2), as GDI+ does on Save.</summary>
	public IReadOnlyList<PropertyEntry>? Properties { get; set; }
}
