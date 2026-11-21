// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;

namespace System.Drawing.Engine.Codecs.Common;

/// <summary>
/// A bounds-checked forward reader over untrusted bytes. Every read past the end throws
/// <see cref="InvalidDataException"/> (never <see cref="IndexOutOfRangeException"/>), so parsers can read fields
/// without checking lengths first.
/// </summary>
internal ref struct SpanReader
{
	private readonly ReadOnlySpan<byte> data;
	private int position;

	/// <summary>Initializes a new instance of the <see cref="SpanReader"/> struct at the start of <paramref name="data"/>.</summary>
	/// <param name="data">The bytes to read.</param>
	public SpanReader(ReadOnlySpan<byte> data)
	{
		this.data = data;
		this.position = 0;
	}

	/// <summary>Gets the total length.</summary>
	public readonly int Length => this.data.Length;

	/// <summary>Gets the number of bytes left.</summary>
	public readonly int Remaining => this.data.Length - this.position;

	/// <summary>Gets or sets the position; setting it outside [0, Length] throws <see cref="InvalidDataException"/>.</summary>
	public int Position
	{
		readonly get => this.position;
		set
		{
			if ((uint)value > (uint)this.data.Length)
			{
				throw new InvalidDataException("Offset outside the data.");
			}

			this.position = value;
		}
	}

	/// <summary>Skips <paramref name="count"/> bytes.</summary>
	/// <param name="count">The number of bytes to skip.</param>
	public void Skip(int count) => this.Bytes(count);

	/// <summary>Reads <paramref name="count"/> bytes.</summary>
	/// <param name="count">The number of bytes.</param>
	/// <returns>A slice of the underlying data.</returns>
	public ReadOnlySpan<byte> Bytes(int count)
	{
		if (count < 0 || count > this.data.Length - this.position)
		{
			throw new InvalidDataException("Unexpected end of data.");
		}

		ReadOnlySpan<byte> result = this.data.Slice(this.position, count);
		this.position += count;
		return result;
	}

	/// <summary>Reads one byte.</summary>
	/// <returns>The byte.</returns>
	public byte U8() => this.Bytes(1)[0];

	/// <summary>Reads a little-endian unsigned 16-bit value.</summary>
	/// <returns>The value.</returns>
	public ushort U16LE() => BinaryPrimitives.ReadUInt16LittleEndian(this.Bytes(2));

	/// <summary>Reads a little-endian signed 16-bit value.</summary>
	/// <returns>The value.</returns>
	public short I16LE() => BinaryPrimitives.ReadInt16LittleEndian(this.Bytes(2));

	/// <summary>Reads a little-endian unsigned 32-bit value.</summary>
	/// <returns>The value.</returns>
	public uint U32LE() => BinaryPrimitives.ReadUInt32LittleEndian(this.Bytes(4));

	/// <summary>Reads a little-endian signed 32-bit value.</summary>
	/// <returns>The value.</returns>
	public int I32LE() => BinaryPrimitives.ReadInt32LittleEndian(this.Bytes(4));

	/// <summary>Reads a big-endian unsigned 16-bit value.</summary>
	/// <returns>The value.</returns>
	public ushort U16BE() => BinaryPrimitives.ReadUInt16BigEndian(this.Bytes(2));

	/// <summary>Reads a big-endian unsigned 32-bit value.</summary>
	/// <returns>The value.</returns>
	public uint U32BE() => BinaryPrimitives.ReadUInt32BigEndian(this.Bytes(4));

	/// <summary>Reads a big-endian signed 32-bit value.</summary>
	/// <returns>The value.</returns>
	public int I32BE() => BinaryPrimitives.ReadInt32BigEndian(this.Bytes(4));
}
