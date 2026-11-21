// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>
/// Reads the least-significant-bit-first bit stream of the WebP lossless format (RFC 9649 section 3.2).
/// </summary>
/// <remarks>
/// Up to 64 bits are buffered. Peeking past the end of the data yields zero bits; consuming bits that are not in the
/// data throws <see cref="InvalidDataException"/>, so a truncated stream can never be decoded into garbage silently.
/// </remarks>
internal sealed class Vp8LBitReader
{
	private readonly byte[] data;
	private readonly int end;
	private ulong buffer;
	private int count;
	private int position;

	/// <summary>Initializes a new instance of the <see cref="Vp8LBitReader"/> class.</summary>
	/// <param name="data">The bytes.</param>
	/// <param name="offset">The offset of the first byte of the bit stream.</param>
	/// <param name="length">The number of bytes of the bit stream.</param>
	public Vp8LBitReader(byte[] data, int offset, int length)
	{
		if ((uint)offset > (uint)data.Length || (uint)length > (uint)(data.Length - offset))
		{
			throw new InvalidDataException("The lossless bit stream is out of range.");
		}

		this.data = data;
		this.position = offset;
		this.end = offset + length;
		this.Fill();
	}

	/// <summary>Gets the number of buffered bits (at most 64).</summary>
	public int BufferedBits => this.count;

	/// <summary>Gets the data.</summary>
	public byte[] Data => this.data;

	/// <summary>Gets the end of the bit stream in <see cref="Data"/>.</summary>
	public int End => this.end;

	/// <summary>Copies the state into locals for a hot loop.</summary>
	/// <param name="buffer">Receives the bit buffer.</param>
	/// <param name="count">Receives the number of buffered bits.</param>
	/// <param name="position">Receives the read position.</param>
	public void Save(out ulong buffer, out int count, out int position)
	{
		buffer = this.buffer;
		count = this.count;
		position = this.position;
	}

	/// <summary>Stores the state back from locals.</summary>
	/// <param name="buffer">The bit buffer.</param>
	/// <param name="count">The number of buffered bits (must not be negative).</param>
	/// <param name="position">The read position.</param>
	public void Restore(ulong buffer, int count, int position)
	{
		if (count < 0)
		{
			throw new InvalidDataException("The lossless bit stream ends early.");
		}

		this.buffer = buffer;
		this.count = count;
		this.position = position;
	}

	/// <summary>
	/// Refills a bit buffer held in locals to at least 57 bits when the data allows it. A negative
	/// <paramref name="count"/> (bits consumed that the data does not have) throws.
	/// </summary>
	/// <param name="buffer">The bit buffer.</param>
	/// <param name="count">The number of buffered bits.</param>
	/// <param name="position">The read position.</param>
	/// <param name="data">The bytes.</param>
	/// <param name="end">The end of the bit stream.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void Refill(ref ulong buffer, ref int count, ref int position, byte[] data, int end)
	{
		if (position + 8 <= end && count >= 0)
		{
			ulong next = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(position, 8));
			int take = (63 - count) >> 3;
			buffer |= (next & ((1UL << (take << 3)) - 1)) << count;
			position += take;
			count += take << 3;
			return;
		}

		RefillSlow(ref buffer, ref count, ref position, data, end);
	}

	/// <summary>Reads <paramref name="n"/> bits (0-32) as an unsigned integer, first bit in the least significant position.</summary>
	/// <param name="n">The number of bits.</param>
	/// <returns>The value.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public uint ReadBits(int n)
	{
		if (this.count < n)
		{
			this.Fill();
			if (this.count < n)
			{
				throw new InvalidDataException("The lossless bit stream ends early.");
			}
		}

		uint value = (uint)(this.buffer & ((1UL << n) - 1));
		this.buffer >>= n;
		this.count -= n;
		return value;
	}

	/// <summary>Returns the next 32 bits without consuming them (missing bits past the end read as zero).</summary>
	/// <returns>The bits.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public uint Peek()
	{
		if (this.count < 32)
		{
			this.Fill();
		}

		return (uint)this.buffer;
	}

	/// <summary>Consumes <paramref name="n"/> bits previously peeked.</summary>
	/// <param name="n">The number of bits (at most 32).</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Skip(int n)
	{
		if (n > this.count)
		{
			throw new InvalidDataException("The lossless bit stream ends early.");
		}

		this.buffer >>= n;
		this.count -= n;
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void RefillSlow(ref ulong buffer, ref int count, ref int position, byte[] data, int end)
	{
		if (count < 0)
		{
			throw new InvalidDataException("The lossless bit stream ends early.");
		}

		while (count <= 56 && position < end)
		{
			buffer |= (ulong)data[position++] << count;
			count += 8;
		}
	}

	/// <summary>Refills the buffer to at least 57 bits when the data allows it.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Fill()
	{
		if (this.position + 8 <= this.end)
		{
			// Load 8 bytes and keep the whole bytes that fit above the buffered bits.
			ulong next = BinaryPrimitives.ReadUInt64LittleEndian(this.data.AsSpan(this.position, 8));
			int take = (63 - this.count) >> 3;
			if (take > 0)
			{
				this.buffer |= (next & ((1UL << (take << 3)) - 1)) << this.count;
				this.position += take;
				this.count += take << 3;
			}

			return;
		}

		while (this.count <= 56 && this.position < this.end)
		{
			this.buffer |= (ulong)this.data[this.position++] << this.count;
			this.count += 8;
		}
	}
}
