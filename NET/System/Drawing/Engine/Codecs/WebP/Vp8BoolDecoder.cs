// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>
/// The VP8 boolean entropy decoder (RFC 6386 section 7), reading up to 56 bits at a time.
/// </summary>
/// <remarks>
/// The state is the RFC's <c>range</c> minus one (127-254 between calls) and a bit window whose top bits above
/// <c>bits</c> are the RFC's 8-bit comparison value. Data past the end of the partition reads as zero bytes, which
/// keeps decoding of a truncated partition bounded. Hot loops copy the state into locals (<see cref="Save"/>,
/// <see cref="Restore"/>) and call <see cref="Bit"/> directly so the JIT keeps it in registers.
/// </remarks>
internal sealed class Vp8BoolDecoder
{
	private readonly byte[] data;
	private readonly int end;
	private int position;
	private uint range;
	private ulong value;
	private int bits;

	/// <summary>Initializes a new instance of the <see cref="Vp8BoolDecoder"/> class.</summary>
	/// <param name="data">The bytes.</param>
	/// <param name="offset">The offset of the partition.</param>
	/// <param name="length">The partition length.</param>
	public Vp8BoolDecoder(byte[] data, int offset, int length)
	{
		this.data = data;
		this.position = offset;
		this.end = offset + length;
		this.range = 255 - 1;
		this.value = 0;
		this.bits = -8;
	}

	/// <summary>Gets the number of zero bytes read past the end of the partition.</summary>
	public int Overrun => Math.Max(0, this.position - this.end);

	/// <summary>Gets the data.</summary>
	public byte[] Data => this.data;

	/// <summary>Gets the end of the partition.</summary>
	public int End => this.end;

	/// <summary>Copies the state into locals.</summary>
	/// <param name="range">Receives the range minus one.</param>
	/// <param name="value">Receives the bit window.</param>
	/// <param name="bits">Receives the window position.</param>
	/// <param name="position">Receives the read position.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Save(out uint range, out ulong value, out int bits, out int position)
	{
		range = this.range;
		value = this.value;
		bits = this.bits;
		position = this.position;
	}

	/// <summary>Stores the state back from locals.</summary>
	/// <param name="range">The range minus one.</param>
	/// <param name="value">The bit window.</param>
	/// <param name="bits">The window position.</param>
	/// <param name="position">The read position.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Restore(uint range, ulong value, int bits, int position)
	{
		this.range = range;
		this.value = value;
		this.bits = bits;
		this.position = position;
	}

	/// <summary>Reads one bool from a state held in locals.</summary>
	/// <param name="range">The range minus one.</param>
	/// <param name="value">The bit window.</param>
	/// <param name="bits">The window position.</param>
	/// <param name="position">The read position.</param>
	/// <param name="data">The bytes.</param>
	/// <param name="end">The end of the partition.</param>
	/// <param name="probability">The probability of a zero, in 1/256.</param>
	/// <returns>The bool as 0 or 1.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static int Bit(ref uint range, ref ulong value, ref int bits, ref int position, byte[] data, int end, int probability)
	{
		if (bits < 0)
		{
			ulong next = position + 8 <= end
				? BinaryPrimitives.ReadUInt64BigEndian(data.AsSpan(position, 8)) >> 8
				: ReadTail(data, position, end);
			value = (value << 56) | next;
			bits += 56;
			position += 7;
		}

		uint split = (range * (uint)probability) >> 8;
		uint top = (uint)(value >> bits);
		int bit;
		if (top > split)
		{
			range -= split + 1;
			value -= (ulong)(split + 1) << bits;
			bit = 1;
		}
		else
		{
			range = split;
			bit = 0;
		}

		if (range < 127)
		{
			int shift = 7 - BitOperations.Log2(range + 1);
			range = ((range + 1) << shift) - 1;
			bits -= shift;
		}

		return bit;
	}

	/// <summary>Reads one bool whose probability of being zero is <paramref name="probability"/>/256.</summary>
	/// <param name="probability">The probability (0-255).</param>
	/// <returns>The bool as 0 or 1.</returns>
	public int ReadBit(int probability) => Bit(ref this.range, ref this.value, ref this.bits, ref this.position, this.data, this.end, probability);

	/// <summary>Reads an unsigned <paramref name="count"/>-bit literal, most significant bit first (L(n)).</summary>
	/// <param name="count">The number of bits.</param>
	/// <returns>The value.</returns>
	public int ReadLiteral(int count)
	{
		int v = 0;
		while (count-- > 0)
		{
			v = (v << 1) | this.ReadBit(128);
		}

		return v;
	}

	/// <summary>Reads a magnitude of <paramref name="count"/> bits followed by a sign bit (1 = negative).</summary>
	/// <param name="count">The number of magnitude bits.</param>
	/// <returns>The value.</returns>
	public int ReadSignedValue(int count)
	{
		int v = this.ReadLiteral(count);
		return this.ReadBit(128) != 0 ? -v : v;
	}

	/// <summary>Reads a flag; when it is set, reads a signed value of <paramref name="count"/> magnitude bits, else returns 0.</summary>
	/// <param name="count">The number of magnitude bits.</param>
	/// <returns>The value.</returns>
	public int ReadOptionalSigned(int count) => this.ReadBit(128) != 0 ? this.ReadSignedValue(count) : 0;

	/// <summary>Reads 7 bytes big-endian at <paramref name="position"/>, zeros past <paramref name="end"/>.</summary>
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static ulong ReadTail(byte[] data, int position, int end)
	{
		ulong v = 0;
		for (int i = 0; i < 7; i++)
		{
			int p = position + i;
			v = (v << 8) | (p < end && p >= 0 ? data[p] : 0UL);
		}

		return v;
	}
}
