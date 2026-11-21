// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Printing;

/// <summary>
/// Specifies how <see cref="PdfPrintController"/> compresses the page images. This is an extension of
/// System.Drawing.Managed.
/// </summary>
public enum PdfImageCompression
{
	/// <summary>
	/// Lossless Deflate compression (the PDF FlateDecode filter): the pixels are exactly those that were drawn.
	/// </summary>
	Deflate = 0,

	/// <summary>
	/// JPEG compression (the PDF DCTDecode filter), with <see cref="PdfPrintController.JpegQuality"/>: smaller files
	/// for photographs, approximate pixels.
	/// </summary>
	Jpeg = 1,
}
