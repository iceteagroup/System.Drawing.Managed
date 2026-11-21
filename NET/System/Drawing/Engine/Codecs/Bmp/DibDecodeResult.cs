// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Bmp;

/// <summary>The result of decoding a DIB or BMP file.</summary>
internal sealed class DibDecodeResult
{
	/// <summary>Gets the decoded image, or <c>null</c> when <see cref="Embedded"/> is not None.</summary>
	public DecodedImage? Image { get; init; }

	/// <summary>Gets the embedded format (BI_JPEG/BI_PNG) whose payload the caller must decode.</summary>
	public DibEmbeddedFormat Embedded { get; init; }

	/// <summary>Gets the embedded JPEG or PNG stream.</summary>
	public ReadOnlyMemory<byte> EmbeddedPayload { get; init; }

	/// <summary>Gets the header.</summary>
	public DibInfo Info { get; init; } = null!;
}
