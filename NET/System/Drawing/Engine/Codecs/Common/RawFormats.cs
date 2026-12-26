// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Common;

/// <summary>
/// The GDI+ image format GUIDs (<c>ImageFormat.*.Guid</c>, documented in gdiplusimaging.h as ImageFormatXXX), for
/// <see cref="DecodedImage.RawFormat"/>.
/// </summary>
internal static class RawFormats
{
	/// <summary>ImageFormatMemoryBMP: a bitmap created in memory.</summary>
	public static readonly Guid MemoryBmp = new("b96b3caa-0728-11d3-9d7b-0000f81ef32e");

	/// <summary>ImageFormatBMP.</summary>
	public static readonly Guid Bmp = new("b96b3cab-0728-11d3-9d7b-0000f81ef32e");

	/// <summary>ImageFormatEMF.</summary>
	public static readonly Guid Emf = new("b96b3cac-0728-11d3-9d7b-0000f81ef32e");

	/// <summary>ImageFormatWMF.</summary>
	public static readonly Guid Wmf = new("b96b3cad-0728-11d3-9d7b-0000f81ef32e");

	/// <summary>ImageFormatJPEG.</summary>
	public static readonly Guid Jpeg = new("b96b3cae-0728-11d3-9d7b-0000f81ef32e");

	/// <summary>ImageFormatPNG.</summary>
	public static readonly Guid Png = new("b96b3caf-0728-11d3-9d7b-0000f81ef32e");

	/// <summary>ImageFormatGIF.</summary>
	public static readonly Guid Gif = new("b96b3cb0-0728-11d3-9d7b-0000f81ef32e");

	/// <summary>ImageFormatTIFF.</summary>
	public static readonly Guid Tiff = new("b96b3cb1-0728-11d3-9d7b-0000f81ef32e");

	/// <summary>ImageFormatEXIF.</summary>
	public static readonly Guid Exif = new("b96b3cb2-0728-11d3-9d7b-0000f81ef32e");

	/// <summary>ImageFormatIcon.</summary>
	public static readonly Guid Icon = new("b96b3cb5-0728-11d3-9d7b-0000f81ef32e");

	/// <summary>
	/// WebP: the GUID SDM's <c>ImageFormat.Webp</c> uses (GDI+ has no WebP codec; WIC's GUID_ContainerFormatWebp
	/// differs). Added by the WebP stream (C5).
	/// </summary>
	public static readonly Guid Webp = new("b96b3cb7-0728-11d3-9d7b-0000f81ef32e");

	/// <summary>HEIF (AVIF and HEIC): the GUID of System.Drawing.Common's <c>ImageFormat.Heif</c>.</summary>
	public static readonly Guid Heif = new("b96b3cb6-0728-11d3-9d7b-0000f81ef32e");

	/// <summary>JPEG 2000 (JP2 files and codestreams): the GUID of SDM's <c>ImageFormat.Jpeg2000</c>, not a GDI+ one.</summary>
	public static readonly Guid Jpeg2000 = new("7c1a9f3e-52d4-4b0e-8f6b-2e9d4c7a1b58");

	/// <summary>Photoshop (PSD, PSB): the GUID of SDM's <c>ImageFormat.Psd</c>, not a GDI+ one.</summary>
	public static readonly Guid Psd = new("e3b7d2c4-1f86-4a59-9d0c-6b5a8e2f7c13");

	/// <summary>JPEG XL: the GUID of SDM's <c>ImageFormat.JpegXl</c>, not a GDI+ one.</summary>
	public static readonly Guid JpegXl = new("fc682742-ddfe-4510-b009-f0cd91b50906");
}
