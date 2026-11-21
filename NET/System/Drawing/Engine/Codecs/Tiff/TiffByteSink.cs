// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;

namespace System.Drawing.Engine.Codecs.Tiff;

/// <summary>A growable byte buffer the TIFF encoders write into (compressed chunks and the file itself).</summary>
internal sealed class TiffByteSink
{
	private byte[] buffer;

	/// <summary>Initializes a new instance of the <see cref="TiffByteSink"/> class.</summary>
	/// <param name="capacity">The initial capacity.</param>
	public TiffByteSink(int capacity = 4096)
	{
		this.buffer = new byte[Math.Max(16, capacity)];
	}

	/// <summary>Gets the number of bytes written.</summary>
	public int Length { get; private set; }

	/// <summary>Gets the bytes written so far.</summary>
	public ReadOnlySpan<byte> WrittenSpan => this.buffer.AsSpan(0, this.Length);

	/// <summary>Gets the underlying array (valid up to <see cref="Length"/>).</summary>
	public byte[] Buffer => this.buffer;

	/// <summary>Forgets the written bytes, keeping the capacity.</summary>
	public void Clear() => this.Length = 0;

	/// <summary>Makes room for <paramref name="count"/> more bytes and returns the span to write them into.</summary>
	/// <param name="count">The number of bytes.</param>
	/// <returns>The span (call <see cref="Advance"/> afterwards).</returns>
	public Span<byte> GetSpan(int count)
	{
		this.Ensure(count);
		return this.buffer.AsSpan(this.Length, count);
	}

	/// <summary>Commits bytes written into the span of <see cref="GetSpan"/>.</summary>
	/// <param name="count">The number of bytes written.</param>
	public void Advance(int count) => this.Length += count;

	/// <summary>Appends one byte.</summary>
	/// <param name="value">The byte.</param>
	public void WriteByte(byte value)
	{
		if (this.Length == this.buffer.Length)
		{
			this.Ensure(1);
		}

		this.buffer[this.Length++] = value;
	}

	/// <summary>Appends bytes.</summary>
	/// <param name="data">The bytes.</param>
	public void Write(ReadOnlySpan<byte> data)
	{
		this.Ensure(data.Length);
		data.CopyTo(this.buffer.AsSpan(this.Length));
		this.Length += data.Length;
	}

	/// <summary>Appends a little-endian 16-bit value.</summary>
	/// <param name="value">The value.</param>
	public void WriteUInt16(ushort value)
	{
		BinaryPrimitives.WriteUInt16LittleEndian(this.GetSpan(2), value);
		this.Length += 2;
	}

	/// <summary>Appends a little-endian 32-bit value.</summary>
	/// <param name="value">The value.</param>
	public void WriteUInt32(uint value)
	{
		BinaryPrimitives.WriteUInt32LittleEndian(this.GetSpan(4), value);
		this.Length += 4;
	}

	/// <summary>Overwrites a little-endian 32-bit value at <paramref name="offset"/>.</summary>
	/// <param name="offset">The offset (inside the written bytes).</param>
	/// <param name="value">The value.</param>
	public void PatchUInt32(int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(this.buffer.AsSpan(offset, 4), value);

	/// <summary>Pads with a zero byte to an even length (TIFF word alignment).</summary>
	public void AlignWord()
	{
		if ((this.Length & 1) != 0)
		{
			this.WriteByte(0);
		}
	}

	/// <summary>Returns a copy of the written bytes.</summary>
	/// <returns>The bytes.</returns>
	public byte[] ToArray() => this.WrittenSpan.ToArray();

	private void Ensure(int count)
	{
		long needed = (long)this.Length + count;
		if (needed <= this.buffer.Length)
		{
			return;
		}

		if (needed > ArrayCompat.MaxLength)
		{
			throw new InvalidOperationException("The TIFF data is too large.");
		}

		long size = Math.Min(ArrayCompat.MaxLength, Math.Max(needed, this.buffer.Length * 2L));
		Array.Resize(ref this.buffer, (int)size);
	}
}
