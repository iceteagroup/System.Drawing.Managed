// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Gif;

/// <summary>A growable byte buffer used to assemble GIF files.</summary>
internal sealed class GifByteWriter
{
	private byte[] buffer;

	/// <summary>Initializes a new instance of the <see cref="GifByteWriter"/> class.</summary>
	/// <param name="capacity">The initial capacity in bytes.</param>
	public GifByteWriter(int capacity = 4096)
	{
		this.buffer = new byte[Math.Max(16, capacity)];
	}

	/// <summary>Gets the number of bytes written.</summary>
	public int Length { get; private set; }

	/// <summary>Gets the bytes written so far.</summary>
	public ReadOnlySpan<byte> WrittenSpan => this.buffer.AsSpan(0, this.Length);

	/// <summary>Appends one byte.</summary>
	public void WriteByte(byte value)
	{
		if (this.Length == this.buffer.Length)
		{
			this.Grow(1);
		}

		this.buffer[this.Length++] = value;
	}

	/// <summary>Appends a 16-bit little-endian value.</summary>
	public void WriteUInt16(int value)
	{
		this.WriteByte((byte)value);
		this.WriteByte((byte)(value >> 8));
	}

	/// <summary>Appends bytes.</summary>
	public void Write(ReadOnlySpan<byte> bytes)
	{
		if (this.buffer.Length - this.Length < bytes.Length)
		{
			this.Grow(bytes.Length);
		}

		bytes.CopyTo(this.buffer.AsSpan(this.Length));
		this.Length += bytes.Length;
	}

	/// <summary>Returns a copy of the bytes written.</summary>
	public byte[] ToArray() => this.WrittenSpan.ToArray();

	private void Grow(int extra)
	{
		long size = Math.Max((long)this.buffer.Length * 2, (long)this.Length + extra);
		if (size > ArrayCompat.MaxLength)
		{
			size = checked(this.Length + extra);
		}

		Array.Resize(ref this.buffer, (int)size);
	}
}
