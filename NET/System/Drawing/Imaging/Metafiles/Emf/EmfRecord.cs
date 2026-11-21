// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Numerics;

namespace System.Drawing.Imaging.Metafiles.Emf;

/// <summary>
/// A bounds-checked view of one EMF record ([MS-EMF] 2.3: Type, Size in bytes, then the fields). Offsets are from the
/// start of the record, as in the specification. Every accessor throws <see cref="EmfFormatException"/> when the
/// record is too short for the requested field.
/// </summary>
internal readonly ref struct EmfRecord
{
	/// <summary>
	/// Initializes a new instance of the <see cref="EmfRecord"/> struct.
	/// </summary>
	/// <param name="type">The record type.</param>
	/// <param name="bytes">The record bytes, Type and Size included.</param>
	public EmfRecord(uint type, ReadOnlySpan<byte> bytes)
	{
		this.Type = type;
		this.Bytes = bytes;
	}

	/// <summary>Gets the record type.</summary>
	public uint Type { get; }

	/// <summary>Gets the record bytes, Type and Size included.</summary>
	public ReadOnlySpan<byte> Bytes { get; }

	/// <summary>Gets the size of the record in bytes.</summary>
	public int Length => this.Bytes.Length;

	/// <summary>Reads a signed 32-bit field.</summary>
	/// <param name="offset">The byte offset in the record.</param>
	/// <returns>The value.</returns>
	public int I32(int offset) => BinaryPrimitives.ReadInt32LittleEndian(this.Slice(offset, 4));

	/// <summary>Reads an unsigned 32-bit field.</summary>
	/// <param name="offset">The byte offset in the record.</param>
	/// <returns>The value.</returns>
	public uint U32(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(this.Slice(offset, 4));

	/// <summary>Reads a signed 16-bit field.</summary>
	/// <param name="offset">The byte offset in the record.</param>
	/// <returns>The value.</returns>
	public short I16(int offset) => BinaryPrimitives.ReadInt16LittleEndian(this.Slice(offset, 2));

	/// <summary>Reads an unsigned 16-bit field.</summary>
	/// <param name="offset">The byte offset in the record.</param>
	/// <returns>The value.</returns>
	public ushort U16(int offset) => BinaryPrimitives.ReadUInt16LittleEndian(this.Slice(offset, 2));

	/// <summary>Reads a 32-bit float field; non-finite values read as 0.</summary>
	/// <param name="offset">The byte offset in the record.</param>
	/// <returns>The value.</returns>
	public float F32(int offset)
	{
		float v = MathCompat.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(this.Slice(offset, 4)));
		return MathCompat.IsFinite(v) ? v : 0;
	}

	/// <summary>Reads a PointL (two 32-bit integers).</summary>
	/// <param name="offset">The byte offset in the record.</param>
	/// <returns>The point.</returns>
	public Vector2 PointL(int offset) => new(this.I32(offset), this.I32(offset + 4));

	/// <summary>Reads a RectL (left, top, right, bottom) as stored.</summary>
	/// <param name="offset">The byte offset in the record.</param>
	/// <returns>The edges.</returns>
	public (int Left, int Top, int Right, int Bottom) RectL(int offset)
		=> (this.I32(offset), this.I32(offset + 4), this.I32(offset + 8), this.I32(offset + 12));

	/// <summary>Reads an XForm ([MS-EMF] 2.2.28: M11, M12, M21, M22, Dx, Dy).</summary>
	/// <param name="offset">The byte offset in the record.</param>
	/// <returns>The matrix.</returns>
	public Matrix3x2 XForm(int offset)
		=> new(this.F32(offset), this.F32(offset + 4), this.F32(offset + 8), this.F32(offset + 12), this.F32(offset + 16), this.F32(offset + 20));

	/// <summary>Returns a range of the record bytes.</summary>
	/// <param name="offset">The byte offset.</param>
	/// <param name="length">The number of bytes.</param>
	/// <returns>The bytes.</returns>
	public ReadOnlySpan<byte> Slice(int offset, long length)
	{
		if (offset < 0 || length < 0 || offset + length > this.Bytes.Length)
		{
			throw new EmfFormatException("Record too short.");
		}

		return this.Bytes.Slice(offset, (int)length);
	}

	/// <summary>Returns a range given by an offset and a size field pair, as unsigned values from the record.</summary>
	/// <param name="offset">The offset from the start of the record.</param>
	/// <param name="size">The size in bytes.</param>
	/// <returns>The bytes.</returns>
	public ReadOnlySpan<byte> Range(uint offset, uint size)
	{
		if (offset > (uint)this.Bytes.Length || size > (uint)this.Bytes.Length - offset)
		{
			throw new EmfFormatException("Field outside of the record.");
		}

		return this.Bytes.Slice((int)offset, (int)size);
	}
}

/// <summary>A malformed EMF or EMF+ record or structure; it stops playback (the drawing done so far is kept).</summary>
internal sealed class EmfFormatException : Exception
{
	/// <summary>
	/// Initializes a new instance of the <see cref="EmfFormatException"/> class.
	/// </summary>
	/// <param name="message">The reason.</param>
	public EmfFormatException(string message)
		: base(message)
	{
	}
}

/// <summary>Limits that bound the work and memory of a playback of untrusted EMF and EMF+ data.</summary>
internal static class EmfLimits
{
	/// <summary>The maximum number of EMF records played (EMF+ records count separately).</summary>
	public const int MaxRecords = 2_000_000;

	/// <summary>The maximum number of EMF+ records played.</summary>
	public const int MaxPlusRecords = 2_000_000;

	/// <summary>The maximum size of the EMF object table (index 0 is reserved).</summary>
	public const int MaxObjects = 65536;

	/// <summary>The size of the EMF+ object table ([MS-EMFPLUS] 2.3.5.1: object IDs 0 to 63).</summary>
	public const int MaxPlusObjects = 64;

	/// <summary>The maximum depth of SAVEDC and of EMF+ Save/BeginContainer.</summary>
	public const int MaxSavedStates = 1024;

	/// <summary>The maximum number of points of one record, path or object.</summary>
	public const int MaxPoints = 1_000_000;

	/// <summary>The maximum number of rectangles of a region (RegionData) and nodes of an EMF+ region.</summary>
	public const int MaxRegionRectangles = 65536;

	/// <summary>The maximum nesting depth of the nodes of an EMF+ region.</summary>
	public const int MaxRegionDepth = 64;

	/// <summary>The maximum number of characters drawn by one text record.</summary>
	public const int MaxTextLength = 8192;

	/// <summary>The maximum number of pixels of a decoded bitmap or EMF+ image.</summary>
	public const int MaxBitmapPixels = 16 * 1024 * 1024;

	/// <summary>The maximum size in bytes of an EMF+ object assembled from continued records.</summary>
	public const int MaxObjectBytes = 64 * 1024 * 1024;

	/// <summary>The maximum nesting depth of metafiles drawn as EMF+ images (a metafile in a metafile).</summary>
	public const int MaxNestingDepth = 4;

	/// <summary>The maximum number of vertices or meshes of a GradientFill record.</summary>
	public const int MaxGradientElements = 65536;

	/// <summary>The maximum number of entries of a dash pattern or compound array.</summary>
	public const int MaxPatternEntries = 1024;
}
