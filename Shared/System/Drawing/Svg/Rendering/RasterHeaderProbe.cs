// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs.Tiff;

namespace System.Drawing.Svg.Rendering;

/// <summary>
/// Reads the pixel dimensions of an encoded raster image from its header, without decoding it, so that an
/// <c>&lt;image&gt;</c> larger than <see cref="SvgLimits.MaxPixels"/> is refused before any pixel memory is allocated.
/// </summary>
/// <remarks>
/// Supports PNG, GIF, JPEG, BMP, WebP and TIFF (first page). Other formats (icons, whose entries are at most 256 pixels
/// wide, and HEIF) report no size: they are decoded under the codec defaults.
/// </remarks>
internal static class RasterHeaderProbe
{
	/// <summary>
	/// Returns whether the declared dimensions have more pixels than a limit. The comparison divides, because the
	/// product of two 32-bit dimensions (a PNG declares up to 4,294,967,295 by 4,294,967,295) overflows a <see cref="long"/>.
	/// </summary>
	/// <param name="width">The declared width in pixels.</param>
	/// <param name="height">The declared height in pixels.</param>
	/// <param name="maxPixels">The limit.</param>
	/// <returns>True when <c>width * height</c> exceeds <paramref name="maxPixels"/>.</returns>
	public static bool ExceedsPixels(long width, long height, long maxPixels)
		=> width > 0 && height > 0 && width > maxPixels / height;

	/// <summary>Returns the dimensions the header declares, or false when the format is not recognized or its header is unreadable.</summary>
	/// <param name="data">The whole file.</param>
	/// <param name="width">The width in pixels.</param>
	/// <param name="height">The height in pixels.</param>
	/// <returns>True when the dimensions were read.</returns>
	public static bool TryGetDimensions(byte[] data, out long width, out long height)
	{
		width = 0;
		height = 0;
		try
		{
			if (data.Length >= 24 && data[0] == 0x89 && data[1] == 'P' && data[2] == 'N' && data[3] == 'G')
			{
				width = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(16, 4));
				height = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(20, 4));
				return true;
			}

			if (data.Length >= 10 && data[0] == 'G' && data[1] == 'I' && data[2] == 'F' && data[3] == '8')
			{
				width = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(6, 2));
				height = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(8, 2));
				return true;
			}

			if (data.Length >= 4 && data[0] == 0xFF && data[1] == 0xD8)
			{
				return TryGetJpeg(data, out width, out height);
			}

			if (data.Length >= 26 && data[0] == 'B' && data[1] == 'M')
			{
				return TryGetBmp(data, out width, out height);
			}

			if (data.Length >= 30 && data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F' && data[8] == 'W' && data[9] == 'E' && data[10] == 'B' && data[11] == 'P')
			{
				return TryGetWebP(data, out width, out height);
			}

			if (TiffFile.IsTiff(data))
			{
				TiffPage page = TiffFile.Open(data, data.Length).GetPage(0);
				width = page.Width;
				height = page.Height;
				return true;
			}
		}
		catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or ArgumentException or IndexOutOfRangeException or OverflowException or EndOfStreamException)
		{
			// Unreadable: the decoder reports it (or limits it) itself.
		}

		return false;
	}

	private static bool TryGetJpeg(byte[] data, out long width, out long height)
	{
		width = 0;
		height = 0;
		int i = 2;
		while (i + 4 <= data.Length)
		{
			if (data[i] != 0xFF)
			{
				i++;
				continue;
			}

			int marker = data[i + 1];
			if (marker == 0xFF)
			{
				i++;
				continue;
			}

			if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD8) || marker == 0x00)
			{
				i += 2;
				continue;
			}

			if (marker == 0xD9 || marker == 0xDA)
			{
				return false;
			}

			int length = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(i + 2, 2));
			bool isFrame = marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC;
			if (isFrame)
			{
				if (i + 9 > data.Length)
				{
					return false;
				}

				height = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(i + 5, 2));
				width = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(i + 7, 2));
				return true;
			}

			i += 2 + Math.Max(2, length);
		}

		return false;
	}

	private static bool TryGetBmp(byte[] data, out long width, out long height)
	{
		width = 0;
		height = 0;
		uint headerSize = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(14, 4));
		if (headerSize == 12)
		{
			width = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(18, 2));
			height = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(20, 2));
			return true;
		}

		if (headerSize >= 40)
		{
			width = Math.Abs((long)BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(18, 4)));
			height = Math.Abs((long)BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(22, 4)));
			return true;
		}

		return false;
	}

	private static bool TryGetWebP(byte[] data, out long width, out long height)
	{
		width = 0;
		height = 0;
		if (data[12] == 'V' && data[13] == 'P' && data[14] == '8' && data[15] == 'X')
		{
			width = 1 + (data[24] | (data[25] << 8) | (data[26] << 16));
			height = 1 + (data[27] | (data[28] << 8) | (data[29] << 16));
			return true;
		}

		if (data[12] == 'V' && data[13] == 'P' && data[14] == '8' && data[15] == 'L' && data[20] == 0x2F)
		{
			uint bits = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(21, 4));
			width = 1 + (bits & 0x3FFF);
			height = 1 + ((bits >> 14) & 0x3FFF);
			return true;
		}

		if (data[12] == 'V' && data[13] == 'P' && data[14] == '8' && data[15] == ' ' && data[23] == 0x9D && data[24] == 0x01 && data[25] == 0x2A)
		{
			width = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(26, 2)) & 0x3FFF;
			height = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(28, 2)) & 0x3FFF;
			return true;
		}

		return false;
	}
}
