// Copyright (c) Ice Tea Group LLC.

// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
// Modified by Ice Tea Group LLC. Modifications copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging;

/// <summary>
/// Used to specify the parameter value passed to a JPEG or TIFF image encoder when using the
/// <see cref="Image.Save(Stream, ImageCodecInfo, EncoderParameters)"/> or <see cref="Image.SaveAdd(EncoderParameters)"/> methods.
/// </summary>
public enum EncoderValue
{
	/// <summary>Not used in GDI+ version 1.0.</summary>
	ColorTypeCMYK = 0,

	/// <summary>Not used in GDI+ version 1.0.</summary>
	ColorTypeYCCK = 1,

	/// <summary>For a TIFF image, specifies the LZW compression method.</summary>
	CompressionLZW = 2,

	/// <summary>For a TIFF image, specifies the CCITT3 compression method.</summary>
	CompressionCCITT3 = 3,

	/// <summary>For a TIFF image, specifies the CCITT4 compression method.</summary>
	CompressionCCITT4 = 4,

	/// <summary>For a TIFF image, specifies the RLE compression method.</summary>
	CompressionRle = 5,

	/// <summary>For a TIFF image, specifies no compression.</summary>
	CompressionNone = 6,

	/// <summary>Not used in GDI+ version 1.0.</summary>
	ScanMethodInterlaced = 7,

	/// <summary>Not used in GDI+ version 1.0.</summary>
	ScanMethodNonInterlaced = 8,

	/// <summary>Not used in GDI+ version 1.0.</summary>
	VersionGif87 = 9,

	/// <summary>Not used in GDI+ version 1.0.</summary>
	VersionGif89 = 10,

	/// <summary>Not used in GDI+ version 1.0.</summary>
	RenderProgressive = 11,

	/// <summary>Not used in GDI+ version 1.0.</summary>
	RenderNonProgressive = 12,

	/// <summary>For a JPEG image, specifies lossless 90-degree clockwise rotation.</summary>
	TransformRotate90 = 13,

	/// <summary>For a JPEG image, specifies lossless 180-degree rotation.</summary>
	TransformRotate180 = 14,

	/// <summary>For a JPEG image, specifies lossless 270-degree clockwise rotation.</summary>
	TransformRotate270 = 15,

	/// <summary>For a JPEG image, specifies a lossless horizontal flip.</summary>
	TransformFlipHorizontal = 16,

	/// <summary>For a JPEG image, specifies a lossless vertical flip.</summary>
	TransformFlipVertical = 17,

	/// <summary>Specifies that the image has more than one frame (page). Can be passed to the TIFF encoder as a parameter that belongs to the save flag category.</summary>
	MultiFrame = 18,

	/// <summary>Specifies the last frame in a multiple-frame image. Can be passed to the TIFF encoder as a parameter that belongs to the save flag category.</summary>
	LastFrame = 19,

	/// <summary>Specifies that a multiple-frame file or stream should be closed. Can be passed to the TIFF encoder as a parameter that belongs to the save flag category.</summary>
	Flush = 20,

	/// <summary>Not used in GDI+ version 1.0.</summary>
	FrameDimensionTime = 21,

	/// <summary>Not used in GDI+ version 1.0.</summary>
	FrameDimensionResolution = 22,

	/// <summary>For a TIFF image, specifies the page frame dimension.</summary>
	FrameDimensionPage = 23,

	/// <summary>Specifies a gray color type.</summary>
	ColorTypeGray = 24,

	/// <summary>Specifies an RGB color type.</summary>
	ColorTypeRGB = 25,
}
