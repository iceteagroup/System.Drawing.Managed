// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;

namespace System.Drawing.Imaging.Metafiles.Wmf;

/// <summary>
/// A bounds-checked view of one WMF record ([MS-WMF] 2.3: RecordSize in 16-bit words, RecordFunction, parameters).
/// Every accessor throws <see cref="WmfFormatException"/> when the record is too short for the requested field.
/// </summary>
internal readonly ref struct WmfRecord
{
	/// <summary>
	/// Initializes a new instance of the <see cref="WmfRecord"/> struct.
	/// </summary>
	/// <param name="function">The record function.</param>
	/// <param name="parameters">The parameter bytes (after RecordSize and RecordFunction).</param>
	public WmfRecord(ushort function, ReadOnlySpan<byte> parameters)
	{
		this.Function = function;
		this.Parameters = parameters;
	}

	/// <summary>Gets the record function.</summary>
	public ushort Function { get; }

	/// <summary>Gets the parameter bytes.</summary>
	public ReadOnlySpan<byte> Parameters { get; }

	/// <summary>Gets the number of complete 16-bit parameter words.</summary>
	public int WordCount => this.Parameters.Length / 2;

	/// <summary>Reads a signed 16-bit parameter.</summary>
	/// <param name="word">The index of the parameter word.</param>
	/// <returns>The value.</returns>
	public short I16(int word) => BinaryPrimitives.ReadInt16LittleEndian(this.Slice(word * 2, 2));

	/// <summary>Reads an unsigned 16-bit parameter.</summary>
	/// <param name="word">The index of the parameter word.</param>
	/// <returns>The value.</returns>
	public ushort U16(int word) => BinaryPrimitives.ReadUInt16LittleEndian(this.Slice(word * 2, 2));

	/// <summary>Reads an unsigned 32-bit value that starts at a parameter word.</summary>
	/// <param name="word">The index of the first parameter word.</param>
	/// <returns>The value.</returns>
	public uint U32(int word) => BinaryPrimitives.ReadUInt32LittleEndian(this.Slice(word * 2, 4));

	/// <summary>Returns the bytes starting at a byte offset of the parameters.</summary>
	/// <param name="offset">The byte offset.</param>
	/// <returns>The remaining bytes.</returns>
	public ReadOnlySpan<byte> From(int offset)
	{
		if (offset < 0 || offset > this.Parameters.Length)
		{
			throw new WmfFormatException("Record too short.");
		}

		return this.Parameters[offset..];
	}

	/// <summary>Returns a range of the parameter bytes.</summary>
	/// <param name="offset">The byte offset.</param>
	/// <param name="length">The number of bytes.</param>
	/// <returns>The bytes.</returns>
	public ReadOnlySpan<byte> Slice(int offset, int length)
	{
		if (offset < 0 || length < 0 || (long)offset + length > this.Parameters.Length)
		{
			throw new WmfFormatException("Record too short.");
		}

		return this.Parameters.Slice(offset, length);
	}

	/// <summary>Reads a COLORREF ([MS-WMF] 2.2.2.8) that starts at a parameter word.</summary>
	/// <param name="word">The index of the first parameter word.</param>
	/// <returns>The raw COLORREF value (0x00bbggrr plus the flags byte).</returns>
	public uint ColorRef(int word) => this.U32(word);
}

/// <summary>A malformed WMF record or structure; it stops playback (the drawing done so far is kept).</summary>
internal sealed class WmfFormatException : Exception
{
	/// <summary>
	/// Initializes a new instance of the <see cref="WmfFormatException"/> class.
	/// </summary>
	/// <param name="message">The reason.</param>
	public WmfFormatException(string message)
		: base(message)
	{
	}
}

/// <summary>Limits that bound the work and memory of a playback of untrusted data.</summary>
internal static class WmfLimits
{
	/// <summary>The maximum number of records played.</summary>
	public const int MaxRecords = 2_000_000;

	/// <summary>The maximum number of entries of the object table (the index is 16-bit).</summary>
	public const int MaxObjects = 65535;

	/// <summary>The maximum depth of SAVEDC.</summary>
	public const int MaxSavedStates = 1024;

	/// <summary>The maximum number of points of one polygon, polyline or poly-polygon record.</summary>
	public const int MaxPoints = 1_000_000;

	/// <summary>The maximum number of polygons of one poly-polygon record.</summary>
	public const int MaxPolygons = 65535;

	/// <summary>The maximum number of pixels of a decoded bitmap (DIB, Bitmap16 or pattern).</summary>
	public const int MaxBitmapPixels = 16 * 1024 * 1024;

	/// <summary>The maximum number of characters drawn by one text record.</summary>
	public const int MaxTextLength = 8192;

	/// <summary>The maximum number of rectangles of a region.</summary>
	public const int MaxRegionRectangles = 65536;

	/// <summary>The maximum number of pixels touched by one raster-operation composite or flood fill.</summary>
	public const int MaxCompositePixels = 64 * 1024 * 1024;

	/// <summary>The maximum size in bytes of an embedded EMF reassembled from META_ESCAPE records.</summary>
	public const int MaxEmbeddedEmfBytes = 256 * 1024 * 1024;

	/// <summary>The maximum number of palette entries.</summary>
	public const int MaxPaletteEntries = 4096;
}
