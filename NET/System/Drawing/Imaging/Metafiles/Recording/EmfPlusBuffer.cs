// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Numerics;

namespace System.Drawing.Imaging.Metafiles.Recording;

/// <summary>
/// A growable little-endian byte buffer for the EMF and EMF+ records and objects that the recorder writes
/// ([MS-EMF] 2.1, [MS-EMFPLUS] 2.2): integers, floats, colours, points, rectangles, matrices and UTF-16 strings.
/// </summary>
internal sealed class EmfPlusBuffer
{
	private byte[] data;
	private int length;

	/// <summary>
	/// Initializes a new instance of the <see cref="EmfPlusBuffer"/> class.
	/// </summary>
	/// <param name="capacity">The initial capacity in bytes.</param>
	public EmfPlusBuffer(int capacity = 256) => this.data = new byte[Math.Max(16, capacity)];

	/// <summary>Gets the number of bytes written.</summary>
	public int Length => this.length;

	/// <summary>Gets the bytes written.</summary>
	public ReadOnlySpan<byte> Span => new(this.data, 0, this.length);

	/// <summary>Empties the buffer, keeping its capacity.</summary>
	public void Clear() => this.length = 0;

	/// <summary>Returns a copy of the bytes written.</summary>
	/// <returns>The bytes.</returns>
	public byte[] ToArray() => this.Span.ToArray();

	/// <summary>Writes a byte.</summary>
	/// <param name="value">The value.</param>
	public void U8(byte value) => this.Reserve(1)[0] = value;

	/// <summary>Writes an unsigned 16-bit integer.</summary>
	/// <param name="value">The value.</param>
	public void U16(ushort value) => BinaryPrimitives.WriteUInt16LittleEndian(this.Reserve(2), value);

	/// <summary>Writes a signed 16-bit integer.</summary>
	/// <param name="value">The value.</param>
	public void I16(short value) => BinaryPrimitives.WriteInt16LittleEndian(this.Reserve(2), value);

	/// <summary>Writes an unsigned 32-bit integer.</summary>
	/// <param name="value">The value.</param>
	public void U32(uint value) => BinaryPrimitives.WriteUInt32LittleEndian(this.Reserve(4), value);

	/// <summary>Writes a signed 32-bit integer.</summary>
	/// <param name="value">The value.</param>
	public void I32(int value) => BinaryPrimitives.WriteInt32LittleEndian(this.Reserve(4), value);

	/// <summary>Writes a 32-bit float.</summary>
	/// <param name="value">The value.</param>
	public void F32(float value) => BinaryPrimitives.WriteInt32LittleEndian(this.Reserve(4), MathCompat.SingleToInt32Bits(value));

	/// <summary>Writes an EmfPlusARGB colour (Blue, Green, Red, Alpha bytes).</summary>
	/// <param name="color">The colour.</param>
	public void Argb(Color color) => this.U32((uint)color.ToArgb());

	/// <summary>Writes an EmfPlusPointF.</summary>
	/// <param name="point">The point.</param>
	public void PointF(PointF point)
	{
		this.F32(point.X);
		this.F32(point.Y);
	}

	/// <summary>Writes an EmfPlusRectF (X, Y, Width, Height).</summary>
	/// <param name="rect">The rectangle.</param>
	public void RectF(RectangleF rect)
	{
		this.F32(rect.X);
		this.F32(rect.Y);
		this.F32(rect.Width);
		this.F32(rect.Height);
	}

	/// <summary>Writes an EmfPlusTransformMatrix (M11, M12, M21, M22, Dx, Dy).</summary>
	/// <param name="m">The matrix.</param>
	public void Matrix(in Matrix3x2 m)
	{
		this.F32(m.M11);
		this.F32(m.M12);
		this.F32(m.M21);
		this.F32(m.M22);
		this.F32(m.M31);
		this.F32(m.M32);
	}

	/// <summary>Writes the UTF-16 code units of a string (no terminator, no padding).</summary>
	/// <param name="value">The string.</param>
	public void Utf16(string value)
	{
		Span<byte> target = this.Reserve(checked(value.Length * 2));
		for (int i = 0; i < value.Length; i++)
		{
			BinaryPrimitives.WriteUInt16LittleEndian(target[(i * 2)..], value[i]);
		}
	}

	/// <summary>Writes bytes.</summary>
	/// <param name="bytes">The bytes.</param>
	public void Bytes(ReadOnlySpan<byte> bytes) => bytes.CopyTo(this.Reserve(bytes.Length));

	/// <summary>Writes zero bytes up to the next multiple of 4.</summary>
	public void Align4()
	{
		int pad = (4 - (this.length & 3)) & 3;
		this.Reserve(pad).Clear();
	}

	/// <summary>Overwrites an unsigned 32-bit integer written earlier.</summary>
	/// <param name="offset">The offset of the value.</param>
	/// <param name="value">The value.</param>
	public void PatchU32(int offset, uint value)
	{
		if ((uint)offset > (uint)(this.length - 4))
		{
			throw new ArgumentOutOfRangeException(nameof(offset));
		}

		BinaryPrimitives.WriteUInt32LittleEndian(this.data.AsSpan(offset), value);
	}

	/// <summary>Overwrites an unsigned 16-bit integer written earlier.</summary>
	/// <param name="offset">The offset of the value.</param>
	/// <param name="value">The value.</param>
	public void PatchU16(int offset, ushort value)
	{
		if ((uint)offset > (uint)(this.length - 2))
		{
			throw new ArgumentOutOfRangeException(nameof(offset));
		}

		BinaryPrimitives.WriteUInt16LittleEndian(this.data.AsSpan(offset), value);
	}

	/// <summary>Appends <paramref name="size"/> bytes and returns them to be written.</summary>
	/// <param name="size">The number of bytes.</param>
	/// <returns>The new bytes.</returns>
	/// <exception cref="InvalidOperationException">The buffer would exceed <see cref="Metafile.MaxDataLength"/>.</exception>
	public Span<byte> Reserve(int size)
	{
		int needed = checked(this.length + size);
		if (needed > Metafile.MaxDataLength)
		{
			throw new InvalidOperationException("The recorded metafile is too large.");
		}

		if (needed > this.data.Length)
		{
			int capacity = (int)Math.Min(Metafile.MaxDataLength, Math.Max(needed, (long)this.data.Length * 2));
			Array.Resize(ref this.data, capacity);
		}

		Span<byte> span = this.data.AsSpan(this.length, size);
		this.length = needed;
		return span;
	}
}
