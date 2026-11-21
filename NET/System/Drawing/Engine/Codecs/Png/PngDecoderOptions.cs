// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Png;

/// <summary>Options of <see cref="PngDecoder"/>.</summary>
internal sealed class PngDecoderOptions
{
	/// <summary>Gets the default options: strict decoding with the most precise layouts.</summary>
	public static PngDecoderOptions Default { get; } = new();

	/// <summary>Gets the options System.Drawing uses: GDI+ layouts and GDI+ leniency (see the GDI+ goldens).</summary>
	public static PngDecoderOptions GdiPlus { get; } = new() { GdiPlusLayouts = true, Lenient = true };

	/// <summary>
	/// Gets a value indicating whether a gAMA chunk is applied when there is no sRGB or iCCP chunk, as browsers do:
	/// <c>sample ^ (1 / (gAMA × 2.2))</c>. Off by default: GDI+ loads the samples unchanged (GDI+ goldens
	/// <c>codecs/decode-png-gamma-*</c>) and only reports the gamma as <c>PropertyTagGamma</c>.
	/// </summary>
	public bool ApplyGamma { get; init; }

	/// <summary>
	/// Gets a value indicating whether the output uses the pixel layouts GDI+ reports (from the GDI+ goldens): 16-bit
	/// samples reduced to 8-bit 32bpp ARGB, greyscale deeper than 1 bit and indexed images with tRNS as 32bpp ARGB.
	/// When <c>false</c>, the decoder keeps more precision (indexed greyscale, 48/64bpp for 16-bit samples).
	/// </summary>
	public bool GdiPlusLayouts { get; init; }

	/// <summary>
	/// Gets a value indicating whether damaged files load as far as possible, as GDI+ does (GDI+ goldens): CRC errors
	/// are ignored, a truncated IDAT chunk is used up to the end of the file and image rows missing from a truncated
	/// stream are left transparent black.
	/// </summary>
	public bool Lenient { get; init; }

	/// <summary>Gets a value indicating whether metadata chunks are exposed as property items.</summary>
	public bool ReadMetadata { get; init; } = true;

	/// <summary>Gets the largest decompressed size of one zTXt chunk; larger ones are skipped.</summary>
	public int MaxTextBytes { get; init; } = 1 << 20;

	/// <summary>Gets the largest decompressed ICC profile; larger ones are skipped.</summary>
	public int MaxIccProfileBytes { get; init; } = 16 << 20;
}
