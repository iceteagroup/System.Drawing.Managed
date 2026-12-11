// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Common;

namespace System.Drawing.Engine.Codecs.Tiff;

/// <summary>
/// Decodes TIFF files (TIFF 6.0 baseline and extensions: strips and tiles, chunky and planar samples, PackBits, LZW,
/// Deflate, CCITT RLE/Group 3/Group 4, new-style JPEG per Technical Note 2) into a <see cref="DecodedImage"/> whose
/// frames are the pages (GDI+ <c>FrameDimension.Page</c>).
/// </summary>
/// <remarks>
/// <para><see cref="DecodedImage.Properties"/> holds the property items of the first page; the items of every page are
/// available through the <c>pageProperties</c> overload or <see cref="TiffFile.GetProperties"/> (GDI+ exposes the items
/// of the active frame).</para>
/// <para>The first page must decode; a later page that is invalid or unsupported ends the page list there (GDI+ parity:
/// unverified, GDI+ counts it and fails when it is selected). Use <see cref="TiffFile"/> to decode pages lazily.</para>
/// </remarks>
internal static class TiffDecoder
{
	/// <summary>Gets whether <paramref name="header"/> starts like a TIFF file.</summary>
	/// <param name="header">The first bytes.</param>
	/// <returns>Whether it is TIFF.</returns>
	public static bool IsTiff(ReadOnlySpan<byte> header) => TiffFile.IsTiff(header);

	/// <summary>Decodes all pages of a TIFF file.</summary>
	/// <param name="data">The file bytes.</param>
	/// <param name="limits">The limits, or <c>null</c> for the defaults.</param>
	/// <returns>The image.</returns>
	/// <exception cref="InvalidDataException">The data is not a valid TIFF file or exceeds the limits.</exception>
	/// <exception cref="NotSupportedException">The first page uses an unsupported feature.</exception>
	public static DecodedImage Decode(ReadOnlySpan<byte> data, CodecLimits? limits = null)
	{
		byte[] copy = data.ToArray();
		return Decode(copy, copy.Length, limits, out _);
	}

	/// <summary>Decodes a TIFF file read from the current position of <paramref name="stream"/> to its end.</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="limits">The limits, or <c>null</c> for the defaults.</param>
	/// <returns>The image.</returns>
	public static DecodedImage Decode(Stream stream, CodecLimits? limits = null)
	{
		limits ??= CodecLimits.Default;
		byte[] data = CodecInput.ReadAll(stream, Math.Min(CodecInput.DefaultMaxFileBytes, limits.MaxTotalBytes));
		return Decode(data, data.Length, limits, out _);
	}

	/// <summary>Decodes all pages of a TIFF file held in memory without copying it.</summary>
	/// <param name="data">The file bytes (must not change while decoding).</param>
	/// <param name="length">The number of valid bytes.</param>
	/// <param name="limits">The limits, or <c>null</c> for the defaults.</param>
	/// <param name="pageProperties">Receives the property items of every decoded page.</param>
	/// <returns>The image.</returns>
	public static DecodedImage Decode(byte[] data, int length, CodecLimits? limits, out IReadOnlyList<IReadOnlyList<PropertyEntry>> pageProperties)
	{
		TiffFile file = TiffFile.Open(data, length, limits);
		var image = new DecodedImage { RawFormat = RawFormats.Tiff };
		var properties = new List<IReadOnlyList<PropertyEntry>>();
		long totalBytes = 0;
		for (int i = 0; i < file.PageCount; i++)
		{
			DecodedFrame frame;
			try
			{
				frame = new DecodedFrame(file.DecodePage(i, ref totalBytes));
			}
			catch (Exception e) when (i > 0 && e is InvalidDataException or NotSupportedException)
			{
				break;
			}

			image.Frames.Add(frame);
			properties.Add(file.GetProperties(i));
		}

		image.Properties.AddRange(properties[0]);
		pageProperties = properties;
		return image;
	}
}
