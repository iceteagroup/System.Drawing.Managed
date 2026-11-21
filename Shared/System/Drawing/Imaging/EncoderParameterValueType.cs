// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Imaging;

/// <summary>
/// Specifies the data type of the <see cref="EncoderParameter"/> used with the
/// <see cref="Image.Save(Stream, ImageCodecInfo, EncoderParameters)"/> or <see cref="Image.SaveAdd(EncoderParameters)"/> method of an image.
/// </summary>
public enum EncoderParameterValueType
{
	/// <summary>Specifies that each value in the array is an 8-bit unsigned integer.</summary>
	ValueTypeByte = 1,

	/// <summary>Specifies that the array of values is a null-terminated ASCII character string.</summary>
	ValueTypeAscii = 2,

	/// <summary>Specifies that each value in the array is a 16-bit, unsigned integer.</summary>
	ValueTypeShort = 3,

	/// <summary>Specifies that each value in the array is a 32-bit unsigned integer.</summary>
	ValueTypeLong = 4,

	/// <summary>Specifies that each value in the array is a pair of 32-bit unsigned integers (numerator and denominator).</summary>
	ValueTypeRational = 5,

	/// <summary>Specifies that each value in the array is a pair of 32-bit unsigned integers that represent a range of numbers.</summary>
	ValueTypeLongRange = 6,

	/// <summary>Specifies that the array of values is an array of bytes that has no data type defined.</summary>
	ValueTypeUndefined = 7,

	/// <summary>Specifies that each value in the array is a set of four 32-bit unsigned integers that represent a range of rational numbers.</summary>
	ValueTypeRationalRange = 8,

	/// <summary>Specifies that the parameter is a pointer to a block of custom metadata.</summary>
	ValueTypePointer = 9,
}
