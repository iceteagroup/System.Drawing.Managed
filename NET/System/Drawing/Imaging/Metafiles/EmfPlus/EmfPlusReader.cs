// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Imaging.Metafiles.Emf;
using System.Numerics;

namespace System.Drawing.Imaging.Metafiles.EmfPlus;

/// <summary>
/// A bounds-checked sequential reader of EMF+ record data and serialized objects ([MS-EMFPLUS] 2.2). Every read throws
/// <see cref="EmfFormatException"/> past the end of the data; floats that are not finite read as 0.
/// </summary>
internal ref struct EmfPlusReader
{
	private readonly ReadOnlySpan<byte> data;

	/// <summary>
	/// Initializes a new instance of the <see cref="EmfPlusReader"/> struct.
	/// </summary>
	/// <param name="data">The data.</param>
	public EmfPlusReader(ReadOnlySpan<byte> data)
	{
		this.data = data;
		this.Position = 0;
	}

	/// <summary>Gets or sets the position of the next read.</summary>
	public int Position { get; set; }

	/// <summary>Gets the number of bytes left.</summary>
	public readonly int Remaining => this.data.Length - this.Position;

	/// <summary>Reads a byte.</summary>
	/// <returns>The value.</returns>
	public byte U8() => this.Take(1)[0];

	/// <summary>Reads an unsigned 16-bit integer.</summary>
	/// <returns>The value.</returns>
	public ushort U16() => BinaryPrimitives.ReadUInt16LittleEndian(this.Take(2));

	/// <summary>Reads a signed 16-bit integer.</summary>
	/// <returns>The value.</returns>
	public short I16() => BinaryPrimitives.ReadInt16LittleEndian(this.Take(2));

	/// <summary>Reads an unsigned 32-bit integer.</summary>
	/// <returns>The value.</returns>
	public uint U32() => BinaryPrimitives.ReadUInt32LittleEndian(this.Take(4));

	/// <summary>Reads a signed 32-bit integer.</summary>
	/// <returns>The value.</returns>
	public int I32() => BinaryPrimitives.ReadInt32LittleEndian(this.Take(4));

	/// <summary>Reads a 32-bit float; values that are not finite read as 0.</summary>
	/// <returns>The value.</returns>
	public float F32()
	{
		float v = MathCompat.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(this.Take(4)));
		return MathCompat.IsFinite(v) ? MathCompat.Clamp(v, -1e30f, 1e30f) : 0;
	}

	/// <summary>Reads an EmfPlusARGB colour (Blue, Green, Red, Alpha bytes).</summary>
	/// <returns>The colour.</returns>
	public Color Argb() => Color.FromArgb((int)this.U32());

	/// <summary>Reads an EmfPlusPointF.</summary>
	/// <returns>The point.</returns>
	public PointF PointF() => new(this.F32(), this.F32());

	/// <summary>Reads an EmfPlusRectF (X, Y, Width, Height).</summary>
	/// <returns>The rectangle.</returns>
	public RectangleF RectF() => new(this.F32(), this.F32(), this.F32(), this.F32());

	/// <summary>Reads an EmfPlusRect (16-bit X, Y, Width, Height) or an EmfPlusRectF.</summary>
	/// <param name="compressed">Whether the rectangle is an EmfPlusRect.</param>
	/// <returns>The rectangle.</returns>
	public RectangleF Rect(bool compressed) => compressed ? new RectangleF(this.I16(), this.I16(), this.I16(), this.I16()) : this.RectF();

	/// <summary>Reads an EmfPlusTransformMatrix (M11, M12, M21, M22, Dx, Dy).</summary>
	/// <returns>The matrix.</returns>
	public Matrix3x2 Matrix() => new(this.F32(), this.F32(), this.F32(), this.F32(), this.F32(), this.F32());

	/// <summary>Reads a count and checks it against a limit and the bytes left.</summary>
	/// <param name="elementSize">The minimum size of one element in bytes.</param>
	/// <param name="limit">The maximum count.</param>
	/// <returns>The count.</returns>
	public int Count(int elementSize, int limit)
	{
		uint count = this.U32();
		if (count > (uint)limit || (long)count * elementSize > this.Remaining)
		{
			throw new EmfFormatException("Invalid count.");
		}

		return (int)count;
	}

	/// <summary>
	/// Reads points: EmfPlusPointF, EmfPlusPoint (16-bit, <paramref name="compressed"/>) or EmfPlusPointR (relative
	/// 7- or 15-bit integers, <paramref name="relative"/>).
	/// </summary>
	/// <param name="count">The number of points.</param>
	/// <param name="compressed">The C flag.</param>
	/// <param name="relative">The P flag.</param>
	/// <returns>The points.</returns>
	public PointF[] Points(int count, bool compressed, bool relative)
	{
		if (count < 0 || count > EmfLimits.MaxPoints || (long)count * (relative ? 2 : compressed ? 4 : 8) > this.Remaining)
		{
			throw new EmfFormatException("Invalid point count.");
		}

		PointF[] points = new PointF[count];
		float x = 0, y = 0;
		for (int i = 0; i < count; i++)
		{
			if (relative)
			{
				x += this.RelativeInteger();
				y += this.RelativeInteger();
				points[i] = new PointF(x, y);
			}
			else if (compressed)
			{
				points[i] = new PointF(this.I16(), this.I16());
			}
			else
			{
				points[i] = this.PointF();
			}
		}

		return points;
	}

	/// <summary>Reads a UTF-16 string of a number of characters.</summary>
	/// <param name="chars">The number of characters.</param>
	/// <returns>The string.</returns>
	public string String(int chars)
	{
		if (chars < 0 || (long)chars * 2 > this.Remaining)
		{
			throw new EmfFormatException("String outside of the data.");
		}

		return System.Text.Encoding.Unicode.GetString(this.Take(chars * 2));
	}

	/// <summary>Returns the next bytes and advances.</summary>
	/// <param name="length">The number of bytes.</param>
	/// <returns>The bytes.</returns>
	public ReadOnlySpan<byte> Take(int length)
	{
		if (length < 0 || length > this.Remaining)
		{
			throw new EmfFormatException("Data too short.");
		}

		ReadOnlySpan<byte> bytes = this.data.Slice(this.Position, length);
		this.Position += length;
		return bytes;
	}

	/// <summary>Returns the rest of the data and advances to its end.</summary>
	/// <returns>The bytes.</returns>
	public ReadOnlySpan<byte> Rest() => this.Take(this.Remaining);

	/// <summary>Skips bytes.</summary>
	/// <param name="length">The number of bytes.</param>
	public void Skip(int length) => this.Take(length);

	private int RelativeInteger()
	{
		// EmfPlusInteger7: one byte, bit 7 clear, a signed 7-bit value. EmfPlusInteger15: two bytes (big-endian), bit 15
		// set, a signed 15-bit value.
		byte first = this.U8();
		if ((first & 0x80) == 0)
		{
			return (first & 0x40) != 0 ? first - 0x80 : first;
		}

		int value = ((first & 0x7F) << 8) | this.U8();
		return (value & 0x4000) != 0 ? value - 0x8000 : value;
	}
}
