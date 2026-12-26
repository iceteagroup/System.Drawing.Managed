// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;

namespace System.Drawing.Engine.Codecs.Png;

/// <summary>PNG constants (W3C PNG 3rd edition, sections 5 and 11).</summary>
internal static class PngFormat
{
	/// <summary>Chunk type IHDR.</summary>
	public const uint IHDR = 0x49484452;

	/// <summary>Chunk type PLTE.</summary>
	public const uint PLTE = 0x504C5445;

	/// <summary>Chunk type IDAT.</summary>
	public const uint IDAT = 0x49444154;

	/// <summary>Chunk type IEND.</summary>
	public const uint IEND = 0x49454E44;

	/// <summary>Chunk type tRNS.</summary>
	public const uint Trns = 0x74524E53;

	/// <summary>Chunk type gAMA.</summary>
	public const uint Gama = 0x67414D41;

	/// <summary>Chunk type cHRM.</summary>
	public const uint Chrm = 0x6348524D;

	/// <summary>Chunk type sRGB.</summary>
	public const uint Srgb = 0x73524742;

	/// <summary>Chunk type iCCP.</summary>
	public const uint Iccp = 0x69434350;

	/// <summary>Chunk type pHYs.</summary>
	public const uint Phys = 0x70485973;

	/// <summary>Chunk type tEXt.</summary>
	public const uint Text = 0x74455874;

	/// <summary>Chunk type zTXt.</summary>
	public const uint Ztxt = 0x7A545874;

	/// <summary>Chunk type iTXt.</summary>
	public const uint Itxt = 0x69545874;

	/// <summary>Chunk type tIME.</summary>
	public const uint Time = 0x74494D45;

	/// <summary>Chunk type acTL (animation control).</summary>
	public const uint Actl = 0x6163544C;

	/// <summary>Chunk type fcTL (frame control).</summary>
	public const uint Fctl = 0x6663544C;

	/// <summary>Chunk type fdAT (frame data).</summary>
	public const uint Fdat = 0x66644154;

	/// <summary>Colour type 0: greyscale.</summary>
	public const int ColorGrey = 0;

	/// <summary>Colour type 2: truecolour.</summary>
	public const int ColorRgb = 2;

	/// <summary>Colour type 3: indexed-colour.</summary>
	public const int ColorPalette = 3;

	/// <summary>Colour type 4: greyscale with alpha.</summary>
	public const int ColorGreyAlpha = 4;

	/// <summary>Colour type 6: truecolour with alpha.</summary>
	public const int ColorRgba = 6;

	/// <summary>Gets the PNG signature (section 5.2).</summary>
	public static ReadOnlySpan<byte> Signature => new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

	/// <summary>Gets the Adam7 pass origins and steps (section 8.2): x0, y0, dx, dy for each of the 7 passes.</summary>
	public static ReadOnlySpan<byte> Adam7 => new byte[]
	{
		0, 0, 8, 8,
		4, 0, 8, 8,
		0, 4, 4, 8,
		2, 0, 4, 4,
		0, 2, 2, 4,
		1, 0, 2, 2,
		0, 1, 1, 2,
	};

	/// <summary>Gets the number of channels of a colour type.</summary>
	/// <param name="colorType">The colour type.</param>
	/// <returns>The channel count.</returns>
	public static int Channels(int colorType) => colorType switch
	{
		ColorRgb => 3,
		ColorGreyAlpha => 2,
		ColorRgba => 4,
		_ => 1,
	};

	/// <summary>Returns whether a bit depth is allowed for a colour type (section 11.2.1, table 11.1).</summary>
	/// <param name="colorType">The colour type.</param>
	/// <param name="bitDepth">The bit depth.</param>
	/// <returns><c>true</c> when the combination is valid.</returns>
	public static bool IsValid(int colorType, int bitDepth) => colorType switch
	{
		ColorGrey => bitDepth is 1 or 2 or 4 or 8 or 16,
		ColorPalette => bitDepth is 1 or 2 or 4 or 8,
		ColorRgb or ColorGreyAlpha or ColorRgba => bitDepth is 8 or 16,
		_ => false,
	};

	/// <summary>Returns whether a chunk type is critical (bit 5 of the first byte clear, section 5.4).</summary>
	/// <param name="type">The chunk type.</param>
	/// <returns><c>true</c> for critical chunks.</returns>
	public static bool IsCritical(uint type) => (type & 0x20000000) == 0;

	/// <summary>Returns whether all four bytes of a chunk type are ASCII letters (section 5.3).</summary>
	/// <param name="type">The chunk type.</param>
	/// <returns><c>true</c> when valid.</returns>
	public static bool IsValidType(uint type)
	{
		for (int i = 0; i < 4; i++)
		{
			uint c = (type >> (i * 8)) & 0xFF;
			if (!((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')))
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>Writes a chunk (length, type, data, CRC) to a stream.</summary>
	/// <param name="stream">The output.</param>
	/// <param name="type">The chunk type.</param>
	/// <param name="data">The chunk data.</param>
	public static void WriteChunk(Stream stream, uint type, ReadOnlySpan<byte> data)
	{
		Span<byte> header = stackalloc byte[8];
		BinaryPrimitives.WriteUInt32BigEndian(header, (uint)data.Length);
		BinaryPrimitives.WriteUInt32BigEndian(header.Slice(4), type);
		stream.Write(header);
		stream.Write(data);
		uint crc = Common.Crc32.Compute(header.Slice(4), data);
		BinaryPrimitives.WriteUInt32BigEndian(header, crc);
		stream.Write(header.Slice(0, 4));
	}
}
