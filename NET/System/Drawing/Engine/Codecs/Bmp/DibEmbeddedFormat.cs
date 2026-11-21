// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Bmp;

/// <summary>What a DIB contains when it is not plain pixels.</summary>
internal enum DibEmbeddedFormat
{
	/// <summary>Pixels (decoded).</summary>
	None,

	/// <summary>A JPEG image (BI_JPEG): hand <see cref="DibDecodeResult.EmbeddedPayload"/> to the JPEG decoder.</summary>
	Jpeg,

	/// <summary>A PNG image (BI_PNG): hand <see cref="DibDecodeResult.EmbeddedPayload"/> to the PNG decoder.</summary>
	Png,
}
