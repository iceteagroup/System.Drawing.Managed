// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs.Common;

namespace System.Drawing.Engine.Codecs.Bmp;

/// <summary>
/// Decodes BMP files: a BITMAPFILEHEADER ("BM") followed by a DIB (see <see cref="DibDecoder"/> for the layouts).
/// </summary>
/// <remarks>
/// bfSize is ignored (often wrong in real files). bfOffBits locates the bits when it points inside the file after
/// the header; otherwise the bits are taken to follow the colour table. OS/2 bitmap arrays ("BA") and the other
/// OS/2 file types are not supported. BI_JPEG/BI_PNG bitmaps are returned as an embedded payload for the caller to
/// decode (GDI+ documents those compressions for printers only and is expected to reject such files:
/// GDI+ parity: unverified).
/// </remarks>
internal static class BmpDecoder
{
	private const int FileHeaderSize = 14;

	/// <summary>Returns whether <paramref name="data"/> starts like a BMP file.</summary>
	/// <param name="data">The file bytes.</param>
	/// <returns><c>true</c> for "BM".</returns>
	public static bool IsBmp(ReadOnlySpan<byte> data) => data.Length >= 2 && data[0] == (byte)'B' && data[1] == (byte)'M';

	/// <summary>Decodes a BMP from a stream (read to the end, up to <see cref="CodecInput.DefaultMaxFileBytes"/>).</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="limits">The limits, or <c>null</c> for the defaults.</param>
	/// <returns>The image, or the embedded JPEG/PNG payload.</returns>
	public static DibDecodeResult Decode(Stream stream, CodecLimits? limits = null) => Decode(CodecInput.ReadAll(stream), limits);

	/// <summary>Decodes a BMP file.</summary>
	/// <param name="data">The file bytes.</param>
	/// <param name="limits">The limits, or <c>null</c> for the defaults.</param>
	/// <returns>The image (<see cref="RawFormats.Bmp"/>), or the embedded JPEG/PNG payload.</returns>
	/// <exception cref="InvalidDataException">The data is not a valid BMP or exceeds the limits.</exception>
	/// <exception cref="NotSupportedException">The BMP uses an unsupported variant.</exception>
	public static DibDecodeResult Decode(ReadOnlyMemory<byte> data, CodecLimits? limits = null)
	{
		ReadOnlySpan<byte> span = data.Span;
		if (span.Length < FileHeaderSize + 12)
		{
			throw new InvalidDataException("The BMP file is too short.");
		}

		if (!IsBmp(span))
		{
			if (span[0] is (byte)'B' or (byte)'C' or (byte)'I' or (byte)'P')
			{
				string type = $"{(char)span[0]}{(char)span[1]}";
				if (type is "BA" or "CI" or "CP" or "IC" or "PT")
				{
					throw new NotSupportedException("OS/2 bitmap arrays, icons and pointers are not supported.");
				}
			}

			throw new InvalidDataException("Not a BMP file.");
		}

		uint offBits = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(10));
		ReadOnlyMemory<byte> dib = data.Slice(FileHeaderSize);
		int tableLimit = offBits > FileHeaderSize && offBits <= span.Length ? (int)offBits - FileHeaderSize : -1;
		int headerSize = BinaryPrimitives.ReadInt32LittleEndian(dib.Span);
		DibInfo info = DibInfo.Parse(dib.Span, tableLimit >= headerSize ? tableLimit - headerSize : -1);
		int bitsStart = tableLimit >= info.BitsOffset ? tableLimit : info.BitsOffset;
		return DibDecoder.Decode(info, dib.Slice(Math.Min(bitsStart, dib.Length)), limits);
	}
}
