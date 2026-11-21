// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging;

/// <summary>
/// An <see cref="Encoder"/> object encapsulates a globally unique identifier (GUID) that identifies the category of
/// an image encoder parameter.
/// </summary>
/// <remarks>The GUIDs are the EncoderXXX constants of gdiplusimaging.h.</remarks>
public sealed class Encoder
{
	/// <summary>An <see cref="Encoder"/> object that is initialized with the globally unique identifier for the compression parameter category.</summary>
	public static readonly Encoder Compression = new(new Guid(unchecked((int)0xe09d739d), unchecked((short)0xccd4), unchecked((short)0x44ee), 0x8e, 0xba, 0x3f, 0xbf, 0x8b, 0xe4, 0xfc, 0x58));

	/// <summary>An <see cref="Encoder"/> object that is initialized with the globally unique identifier for the color depth parameter category.</summary>
	public static readonly Encoder ColorDepth = new(new Guid(0x66087055, unchecked((short)0xad66), unchecked((short)0x4c7c), 0x9a, 0x18, 0x38, 0xa2, 0x31, 0x0b, 0x83, 0x37));

	/// <summary>An <see cref="Encoder"/> object that is initialized with the globally unique identifier for the scan method parameter category.</summary>
	public static readonly Encoder ScanMethod = new(new Guid(0x3a4e2661, (short)0x3109, (short)0x4e56, 0x85, 0x36, 0x42, 0xc1, 0x56, 0xe7, 0xdc, 0xfa));

	/// <summary>An <see cref="Encoder"/> object that is initialized with the globally unique identifier for the version parameter category.</summary>
	public static readonly Encoder Version = new(new Guid(0x24d18c76, unchecked((short)0x814a), 0x41a4, 0xbf, 0x53, 0x1c, 0x21, 0x9c, 0xcc, 0xf7, 0x97));

	/// <summary>An <see cref="Encoder"/> object that is initialized with the globally unique identifier for the render method parameter category.</summary>
	public static readonly Encoder RenderMethod = new(new Guid(0x6d42c53a, (short)0x229a, (short)0x4825, 0x8b, 0xb7, 0x5c, 0x99, 0xe2, 0xb9, 0xa8, 0xb8));

	/// <summary>An <see cref="Encoder"/> object that is initialized with the globally unique identifier for the quality parameter category.</summary>
	public static readonly Encoder Quality = new(new Guid(0x1d5be4b5, unchecked((short)0xfa4a), (short)0x452d, 0x9c, 0xdd, 0x5d, 0xb3, 0x51, 0x05, 0xe7, 0xeb));

	/// <summary>An <see cref="Encoder"/> object that is initialized with the globally unique identifier for the transformation parameter category.</summary>
	public static readonly Encoder Transformation = new(new Guid(unchecked((int)0x8d0eb2d1), unchecked((short)0xa58e), 0x4ea8, 0xaa, 0x14, 0x10, 0x80, 0x74, 0xb7, 0xb6, 0xf9));

	/// <summary>An <see cref="Encoder"/> object that is initialized with the globally unique identifier for the luminance table parameter category.</summary>
	public static readonly Encoder LuminanceTable = new(new Guid(unchecked((int)0xedb33bce), (short)0x0266, (short)0x4a77, 0xb9, 0x04, 0x27, 0x21, 0x60, 0x99, 0xe7, 0x17));

	/// <summary>An <see cref="Encoder"/> object that is initialized with the globally unique identifier for the chrominance table parameter category.</summary>
	public static readonly Encoder ChrominanceTable = new(new Guid(unchecked((int)0xf2e455dc), (short)0x09b3, (short)0x4316, 0x82, 0x60, 0x67, 0x6a, 0xda, 0x32, 0x48, 0x1c));

	/// <summary>An <see cref="Encoder"/> object that is initialized with the globally unique identifier for the save flag parameter category.</summary>
	public static readonly Encoder SaveFlag = new(new Guid(0x292266fc, unchecked((short)0xac40), 0x47bf, 0x8c, 0xfc, 0xa8, 0x5b, 0x89, 0xa6, 0x55, 0xde));

	/// <summary>An <see cref="Encoder"/> object that is initialized with the globally unique identifier for the color space category.</summary>
	public static readonly Encoder ColorSpace = new(new Guid(unchecked((int)0xae7a62a0), unchecked((short)0xee2c), 0x49d8, 0x9d, 0x07, 0x1b, 0xa8, 0xa9, 0x27, 0x59, 0x6e));

	/// <summary>An <see cref="Encoder"/> object that is initialized with the globally unique identifier for the image items category.</summary>
	public static readonly Encoder ImageItems = new(new Guid(0x63875e13, 0x1f1d, 0x45ab, 0x91, 0x95, 0xa2, 0x9b, 0x60, 0x66, 0xa6, 0x50));

	/// <summary>An <see cref="Encoder"/> object that is initialized with the globally unique identifier for the save as CMYK category.</summary>
	public static readonly Encoder SaveAsCmyk = new(new Guid(unchecked((int)0xa219bbc9), 0x0a9d, 0x4005, 0xa3, 0xee, 0x3a, 0x42, 0x1b, 0x8b, 0xb0, 0x6c));

	/// <summary>
	/// Initializes a new instance of the <see cref="Encoder"/> class from the specified globally unique identifier
	/// (GUID). The GUID specifies an image encoder parameter category.
	/// </summary>
	/// <param name="guid">A globally unique identifier that identifies an image encoder parameter category.</param>
	public Encoder(Guid guid) => this.Guid = guid;

	/// <summary>Gets a globally unique identifier (GUID) that identifies an image encoder parameter category.</summary>
	public Guid Guid { get; }
}
