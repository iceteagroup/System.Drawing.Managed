// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Common;

namespace System.Drawing.Engine.Codecs.Png;

/// <summary>Options of <see cref="PngEncoder"/>.</summary>
internal sealed class PngEncoderOptions
{
	/// <summary>Gets the default options.</summary>
	public static PngEncoderOptions Default { get; } = new();

	/// <summary>
	/// Gets the zlib compression level, 0 (stored) to 9 (smallest). The default 2 compresses about as well as zlib's
	/// default level 6 on filtered image data at a fraction of its time (see <see cref="Zlib.CreateCompressor"/> for
	/// how levels map on .NET 8).
	/// </summary>
	public int Level { get; init; } = Zlib.DefaultImageLevel;

	/// <summary>Gets the filter strategy.</summary>
	public PngFilterStrategy Filter { get; init; } = PngFilterStrategy.Adaptive;

	/// <summary>Gets a value indicating whether a pHYs chunk with the buffer resolution is written.</summary>
	/// <remarks>GDI+ parity: unverified (check whether GDI+ writes pHYs for a 96 dpi bitmap).</remarks>
	public bool WriteResolution { get; init; } = true;

	/// <summary>Gets the image gamma to write in a gAMA chunk (e.g. 1/2.2), or <c>null</c> to write none.</summary>
	public double? Gamma { get; init; }

	/// <summary>
	/// Gets property items to write as tEXt chunks (ImageTitle, Artist, ImageDescription, Copyright, SoftwareUsed,
	/// EquipModel; the inverse of the decoder mapping), or <c>null</c>.
	/// </summary>
	public IReadOnlyList<PropertyEntry>? Properties { get; init; }

	/// <summary>Gets the largest data size of one IDAT chunk.</summary>
	public int MaxIdatSize { get; init; } = 1 << 16;
}
