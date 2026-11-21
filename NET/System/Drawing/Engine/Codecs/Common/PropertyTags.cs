// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Text;

namespace System.Drawing.Engine.Codecs.Common;

/// <summary>
/// GDI+ property tag ids and types (the PropertyTagXXX constants of gdiplusimaging.h, documented under "Property
/// Item Descriptions" on learn.microsoft.com) and helpers that build <see cref="PropertyEntry"/> values.
/// </summary>
internal static class PropertyTags
{
	/// <summary>PropertyTagTypeByte.</summary>
	public const short TypeByte = 1;

	/// <summary>PropertyTagTypeASCII (null-terminated).</summary>
	public const short TypeAscii = 2;

	/// <summary>PropertyTagTypeShort (16-bit unsigned).</summary>
	public const short TypeShort = 3;

	/// <summary>PropertyTagTypeLong (32-bit unsigned).</summary>
	public const short TypeLong = 4;

	/// <summary>PropertyTagTypeRational (two 32-bit unsigned: numerator, denominator).</summary>
	public const short TypeRational = 5;

	/// <summary>PropertyTagTypeUndefined.</summary>
	public const short TypeUndefined = 7;

	/// <summary>PropertyTagImageDescription.</summary>
	public const int ImageDescription = 0x010E;

	/// <summary>PropertyTagEquipMake.</summary>
	public const int EquipMake = 0x010F;

	/// <summary>PropertyTagEquipModel.</summary>
	public const int EquipModel = 0x0110;

	/// <summary>PropertyTagSoftwareUsed.</summary>
	public const int SoftwareUsed = 0x0131;

	/// <summary>PropertyTagDateTime ("YYYY:MM:DD HH:MM:SS").</summary>
	public const int DateTime = 0x0132;

	/// <summary>PropertyTagArtist.</summary>
	public const int Artist = 0x013B;

	/// <summary>PropertyTagHostComputer.</summary>
	public const int HostComputer = 0x013C;

	/// <summary>PropertyTagWhitePoint (2 rationals).</summary>
	public const int WhitePoint = 0x013E;

	/// <summary>PropertyTagPrimaryChromaticities (6 rationals).</summary>
	public const int PrimaryChromaticities = 0x013F;

	/// <summary>PropertyTagGamma (rational, numerator 100000).</summary>
	public const int Gamma = 0x0301;

	/// <summary>PropertyTagICCProfileDescriptor.</summary>
	public const int IccProfileDescriptor = 0x0302;

	/// <summary>PropertyTagSRGBRenderingIntent (byte).</summary>
	public const int SrgbRenderingIntent = 0x0303;

	/// <summary>PropertyTagImageTitle.</summary>
	public const int ImageTitle = 0x0320;

	/// <summary>PropertyTagPixelUnit (byte: 0 unknown, 1 metre).</summary>
	public const int PixelUnit = 0x5110;

	/// <summary>PropertyTagPixelPerUnitX (long).</summary>
	public const int PixelPerUnitX = 0x5111;

	/// <summary>PropertyTagPixelPerUnitY (long).</summary>
	public const int PixelPerUnitY = 0x5112;

	/// <summary>PropertyTagFrameDelay (long per frame). Added by the WebP stream (C5).</summary>
	public const int FrameDelay = 0x5100;

	/// <summary>PropertyTagLoopCount (short). Added by the WebP stream (C5).</summary>
	public const int LoopCount = 0x5101;

	/// <summary>PropertyTagCopyright.</summary>
	public const int Copyright = 0x8298;

	/// <summary>PropertyTagICCProfile.</summary>
	public const int IccProfile = 0x8773;

	/// <summary>Builds an ASCII property from Latin-1 text (null terminator added).</summary>
	/// <param name="id">The tag id.</param>
	/// <param name="text">The text.</param>
	/// <returns>The property.</returns>
	public static PropertyEntry Ascii(int id, string text)
	{
		byte[] value = new byte[text.Length + 1];
		RuntimeCompat.Latin1.GetBytes(text, value);
		return new PropertyEntry(id, TypeAscii, value);
	}

	/// <summary>Builds an ASCII property from raw bytes (null terminator added).</summary>
	/// <param name="id">The tag id.</param>
	/// <param name="text">The text bytes, without terminator.</param>
	/// <returns>The property.</returns>
	public static PropertyEntry Ascii(int id, ReadOnlySpan<byte> text)
	{
		byte[] value = new byte[text.Length + 1];
		text.CopyTo(value);
		return new PropertyEntry(id, TypeAscii, value);
	}

	/// <summary>Builds a one-byte property.</summary>
	/// <param name="id">The tag id.</param>
	/// <param name="value">The value.</param>
	/// <returns>The property.</returns>
	public static PropertyEntry Byte(int id, byte value) => new(id, TypeByte, new[] { value });

	/// <summary>Builds a one-value long (32-bit unsigned, little-endian) property.</summary>
	/// <param name="id">The tag id.</param>
	/// <param name="value">The value.</param>
	/// <returns>The property.</returns>
	public static PropertyEntry Long(int id, uint value)
	{
		byte[] bytes = new byte[4];
		BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
		return new PropertyEntry(id, TypeLong, bytes);
	}

	/// <summary>Builds a rational property from numerator/denominator pairs (little-endian).</summary>
	/// <param name="id">The tag id.</param>
	/// <param name="pairs">Numerator, denominator, numerator, denominator, ...</param>
	/// <returns>The property.</returns>
	public static PropertyEntry Rational(int id, params uint[] pairs)
	{
		byte[] bytes = new byte[pairs.Length * 4];
		for (int i = 0; i < pairs.Length; i++)
		{
			BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * 4), pairs[i]);
		}

		return new PropertyEntry(id, TypeRational, bytes);
	}

	/// <summary>Builds an undefined (opaque bytes) property.</summary>
	/// <param name="id">The tag id.</param>
	/// <param name="value">The bytes.</param>
	/// <returns>The property.</returns>
	public static PropertyEntry Undefined(int id, byte[] value) => new(id, TypeUndefined, value);
}
