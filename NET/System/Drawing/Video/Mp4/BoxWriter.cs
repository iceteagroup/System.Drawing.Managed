// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Video.Mp4;

/// <summary>Builds the boxes of an MP4 file in memory: big-endian numbers, and boxes inside boxes (ISO/IEC 14496-12, 4.2).</summary>
internal sealed class BoxWriter
{
	private readonly Stack<int> open = new();
	private byte[] data = new byte[1024];
	private int length;

	/// <summary>Starts a box. Its length is filled in by <see cref="End"/>.</summary>
	/// <param name="type">The four characters of the type.</param>
	public void Begin(string type)
	{
		this.open.Push(this.length);
		this.UInt32(0);
		this.Text(type);
	}

	/// <summary>Starts a box with a version and flags.</summary>
	/// <param name="type">The four characters of the type.</param>
	/// <param name="version">The version.</param>
	/// <param name="flags">The flags, 24 bits.</param>
	public void Begin(string type, int version, uint flags)
	{
		this.Begin(type);
		this.UInt32(((uint)version << 24) | flags);
	}

	/// <summary>Ends the box started last.</summary>
	public void End()
	{
		int start = this.open.Pop();
		uint size = (uint)(this.length - start);
		for (int i = 0; i < 4; i++)
		{
			this.data[start + i] = (byte)(size >> (24 - (8 * i)));
		}
	}

	/// <summary>Writes a byte.</summary>
	/// <param name="value">The value.</param>
	public void Byte(int value)
	{
		this.Room(1);
		this.data[this.length++] = (byte)value;
	}

	/// <summary>Writes a 16-bit number.</summary>
	/// <param name="value">The value.</param>
	public void UInt16(int value)
	{
		this.Byte(value >> 8);
		this.Byte(value);
	}

	/// <summary>Writes a 32-bit number.</summary>
	/// <param name="value">The value.</param>
	public void UInt32(uint value)
	{
		this.UInt16((int)(value >> 16));
		this.UInt16((int)(value & 0xFFFF));
	}

	/// <summary>Writes a 64-bit number.</summary>
	/// <param name="value">The value.</param>
	public void UInt64(ulong value)
	{
		this.UInt32((uint)(value >> 32));
		this.UInt32((uint)value);
	}

	/// <summary>Writes a time in a box whose version 1 has 64-bit times.</summary>
	/// <param name="value">The value.</param>
	/// <param name="wide">Whether the box has version 1.</param>
	public void Time(long value, bool wide)
	{
		if (wide)
		{
			this.UInt64((ulong)value);
		}
		else
		{
			this.UInt32((uint)value);
		}
	}

	/// <summary>Writes a number of zero bytes.</summary>
	/// <param name="count">The number.</param>
	public void Zeros(int count)
	{
		for (int i = 0; i < count; i++)
		{
			this.Byte(0);
		}
	}

	/// <summary>Writes ASCII characters.</summary>
	/// <param name="value">The characters.</param>
	public void Text(string value)
	{
		foreach (char c in value)
		{
			this.Byte(c);
		}
	}

	/// <summary>Writes bytes.</summary>
	/// <param name="value">The bytes.</param>
	public void Bytes(byte[] value)
	{
		this.Room(value.Length);
		Buffer.BlockCopy(value, 0, this.data, this.length, value.Length);
		this.length += value.Length;
	}

	/// <summary>Writes the boxes to a stream.</summary>
	/// <param name="stream">The stream.</param>
	public void CopyTo(Stream stream) => stream.Write(this.data, 0, this.length);

	/// <summary>Returns the boxes.</summary>
	/// <returns>The bytes.</returns>
	public byte[] ToArray() => this.data.AsSpan(0, this.length).ToArray();

	private void Room(int count)
	{
		if (this.data.Length - this.length < count)
		{
			Array.Resize(ref this.data, Math.Max(checked(this.length + count), this.data.Length * 2));
		}
	}
}
