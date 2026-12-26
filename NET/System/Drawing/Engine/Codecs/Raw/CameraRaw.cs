// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Common;
using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Codecs.Tiff;

namespace System.Drawing.Engine.Codecs.Raw;

/// <summary>
/// Finds the JPEG preview that cameras store in raw files based on TIFF: CR2 (Canon), NEF (Nikon), ARW (Sony), DNG and
/// others with the same structure. The sensor data is not decoded.
/// </summary>
/// <remarks>
/// A TIFF file is a camera raw file when it has the Canon CR2 signature, a DNGVersion tag, or an image of sensor data
/// (photometric interpretation color filter array or linear raw). The preview is the largest JPEG image of the
/// directory chain and its sub-directories; the lossless JPEG streams that hold sensor data are not previews.
/// </remarks>
internal static class CameraRaw
{
	private const int TagJpegOffset = 0x0201;
	private const int TagJpegLength = 0x0202;
	private const int TagDngVersion = 0xC612;
	private const uint PhotometricColorFilterArray = 32803;
	private const uint PhotometricLinearRaw = 34892;

	/// <summary>The most directories read from one file.</summary>
	private const int MaxDirectories = 64;

	/// <summary>Returns the largest JPEG preview of a camera raw file.</summary>
	/// <param name="data">The file.</param>
	/// <param name="limits">The limits.</param>
	/// <param name="properties">
	/// Receives the property items of the raw file that describe the picture: camera, orientation, date, exposure, GPS, ...
	/// </param>
	/// <returns>The JPEG file, or <c>null</c> when the data is not a camera raw file or has no JPEG preview.</returns>
	public static byte[]? FindPreview(byte[] data, CodecLimits limits, out List<PropertyEntry> properties)
	{
		properties = new List<PropertyEntry>();
		if (!TiffFile.IsTiff(data) || data.Length < 16)
		{
			return null;
		}

		List<TiffDirectory> directories = ReadDirectories(data);
		bool raw = data[0] == 'I' && data[8] == 'C' && data[9] == 'R' && data[10] == 2;
		foreach (TiffDirectory directory in directories)
		{
			raw |= directory.Has(TagDngVersion) || IsSensorData(directory);
		}

		if (!raw)
		{
			return null;
		}

		(int Offset, int Length) best = default;
		long bestPixels = 0;
		foreach (TiffDirectory directory in directories)
		{
			if (IsSensorData(directory))
			{
				continue;
			}

			Consider(directory.GetUInt(TagJpegOffset, 0), directory.GetUInt(TagJpegLength, 0));
			if (directory.GetUInt(TiffTags.Compression, 1) is 6 or 7
				&& directory.GetUInts(TiffTags.StripOffsets, 1) is { Length: 1 } offset
				&& directory.GetUInts(TiffTags.StripByteCounts, 1) is { Length: 1 } length)
			{
				Consider(offset[0], length[0]);
			}
		}

		if (bestPixels == 0)
		{
			return null;
		}

		foreach (PropertyEntry entry in TiffProperties.Read(directories[0]))
		{
			if (DescribesPicture(entry.Id))
			{
				properties.Add(entry);
			}
		}

		return data.AsSpan(best.Offset, best.Length).ToArray();

		void Consider(uint offset, uint length)
		{
			if (length < 4 || offset >= data.Length || length > data.Length - offset || (offset, length) == ((uint)best.Offset, (uint)best.Length))
			{
				return;
			}

			if (ReadSize(data.AsSpan((int)offset, (int)length)) is long pixels && pixels > bestPixels && pixels <= limits.MaxPixels)
			{
				best = ((int)offset, (int)length);
				bestPixels = pixels;
			}
		}
	}

	private static bool IsSensorData(TiffDirectory directory)
		=> directory.GetUInt(TiffTags.Photometric, 0) is PhotometricColorFilterArray or PhotometricLinearRaw;

	/// <summary>Reads the chain of directories and their sub-directories.</summary>
	private static List<TiffDirectory> ReadDirectories(byte[] data)
	{
		bool little = data[0] == 'I';
		List<TiffDirectory> result = new();
		HashSet<long> visited = new();
		Queue<long> offsets = new();
		offsets.Enqueue(little ? new SpanReader(data.AsSpan(4)).U32LE() : new SpanReader(data.AsSpan(4)).U32BE());
		while (offsets.Count > 0 && result.Count < MaxDirectories)
		{
			long offset = offsets.Dequeue();
			if (offset == 0 || !visited.Add(offset))
			{
				continue;
			}

			TiffDirectory directory;
			try
			{
				directory = TiffDirectory.Read(data, data.Length, little, offset);
			}
			catch (InvalidDataException)
			{
				continue;
			}

			result.Add(directory);
			offsets.Enqueue(directory.NextOffset);
			foreach (uint sub in directory.GetUInts(TiffTags.SubIfds, MaxDirectories) ?? Array.Empty<uint>())
			{
				offsets.Enqueue(sub);
			}
		}

		return result;
	}

	/// <summary>
	/// Returns the pixel count of a JPEG file that <see cref="JpegDecoder"/> decodes (baseline, extended or progressive,
	/// 8 bits), or <c>null</c> for other data, such as the lossless JPEG of sensor data.
	/// </summary>
	private static long? ReadSize(ReadOnlySpan<byte> jpeg)
	{
		if (!JpegDecoder.IsJpeg(jpeg))
		{
			return null;
		}

		SpanReader reader = new(jpeg);
		reader.Skip(2);
		while (reader.Remaining >= 4)
		{
			if (reader.U8() != 0xFF)
			{
				return null;
			}

			byte marker = reader.U8();
			if (marker == 0xFF)
			{
				// Fill bytes before a marker.
				reader.Position--;
				continue;
			}

			int length = reader.U16BE();
			if (length < 2 || length - 2 > reader.Remaining)
			{
				return null;
			}

			if (marker is 0xC0 or 0xC1 or 0xC2)
			{
				if (length < 8 || reader.U8() != 8)
				{
					return null;
				}

				long height = reader.U16BE();
				return height * reader.U16BE();
			}

			if (marker is >= 0xC3 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC) || marker == 0xDA)
			{
				return null;
			}

			reader.Skip(length - 2);
		}

		return null;
	}

	/// <summary>Returns whether a tag describes the picture, and not how the raw file stores it.</summary>
	private static bool DescribesPicture(int id) => id switch
	{
		PropertyTags.ImageDescription or PropertyTags.EquipMake or PropertyTags.EquipModel or 0x0112
			or PropertyTags.SoftwareUsed or PropertyTags.DateTime or PropertyTags.Artist or PropertyTags.Copyright => true,

		// The maker note refers to offsets of the raw file, and the pixel size is that of the full picture.
		0x927C or 0xA002 or 0xA003 => false,
		<= 0x001F => true,
		_ => JpegExif.IsExifTag(id),
	};
}
