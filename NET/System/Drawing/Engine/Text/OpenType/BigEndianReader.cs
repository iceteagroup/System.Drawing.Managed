// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.OpenType;

/// <summary>
/// Sequential bounds-checked big-endian reader over a span.
/// </summary>
internal ref struct BigEndianReader
{
	private readonly ReadOnlySpan<byte> data;
	private int position;

	/// <summary>Initializes a new instance of the <see cref="BigEndianReader"/> struct.</summary>
	/// <remarks>Initializes a reader at <paramref name="position"/>.</remarks>
	public BigEndianReader(ReadOnlySpan<byte> data, int position = 0)
	{
		this.data = data;
		this.position = position;
	}

	/// <summary>Gets or sets the read position.</summary>
	public int Position
	{
		readonly get => this.position;
		set => this.position = value;
	}

	/// <summary>Gets the number of bytes left after the position.</summary>
	public readonly int Remaining => Math.Max(0, this.data.Length - this.position);

	/// <summary>Reads an unsigned byte.</summary>
	public byte U8()
	{
		byte value = BigEndian.U8(this.data, this.position);
		this.position++;
		return value;
	}

	/// <summary>Reads a signed byte.</summary>
	public sbyte I8() => (sbyte)this.U8();

	/// <summary>Reads an unsigned 16-bit integer.</summary>
	public ushort U16()
	{
		ushort value = BigEndian.U16(this.data, this.position);
		this.position += 2;
		return value;
	}

	/// <summary>Reads a signed 16-bit integer.</summary>
	public short I16() => (short)this.U16();

	/// <summary>Reads an unsigned 24-bit integer.</summary>
	public int U24()
	{
		int value = BigEndian.U24(this.data, this.position);
		this.position += 3;
		return value;
	}

	/// <summary>Reads an unsigned 32-bit integer.</summary>
	public uint U32()
	{
		uint value = BigEndian.U32(this.data, this.position);
		this.position += 4;
		return value;
	}

	/// <summary>Reads a signed 32-bit integer.</summary>
	public int I32() => (int)this.U32();

	/// <summary>Reads a 16.16 fixed-point number.</summary>
	public float Fixed() => this.I32() / 65536F;

	/// <summary>Reads a 2.14 fixed-point number.</summary>
	public float F2Dot14() => this.I16() / 16384F;

	/// <summary>Reads <paramref name="length"/> bytes.</summary>
	public ReadOnlySpan<byte> Bytes(int length)
	{
		ReadOnlySpan<byte> value = BigEndian.Slice(this.data, this.position, length);
		this.position += length;
		return value;
	}

	/// <summary>Skips <paramref name="count"/> bytes (checked against the end of the data).</summary>
	public void Skip(int count)
	{
		if (count < 0 || count > this.data.Length - this.position)
		{
			throw BigEndian.Truncated();
		}

		this.position += count;
	}
}
