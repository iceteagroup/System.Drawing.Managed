// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>The VP8 boolean entropy encoder (RFC 6386 section 7.3), the exact counterpart of <see cref="Vp8BoolDecoder"/>.</summary>
internal sealed class Vp8BoolEncoder
{
	private byte[] output;
	private int length;
	private uint range = 255;
	private uint bottom;
	private int bitCount = 24;

	/// <summary>Initializes a new instance of the <see cref="Vp8BoolEncoder"/> class.</summary>
	/// <param name="capacity">The initial capacity in bytes.</param>
	public Vp8BoolEncoder(int capacity = 1024)
	{
		this.output = new byte[Math.Max(capacity, 16)];
	}

	/// <summary>Gets the number of bytes written so far (before <see cref="Finish"/>).</summary>
	public int Length => this.length;

	/// <summary>Writes one bool whose probability of being zero is <paramref name="probability"/>/256.</summary>
	/// <param name="probability">The probability (1-255; 0 is treated as 1).</param>
	/// <param name="bit">The bool.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void WriteBit(int probability, bool bit)
	{
		uint split = 1 + (((this.range - 1) * (uint)probability) >> 8);
		if (bit)
		{
			this.bottom += split;
			this.range -= split;
		}
		else
		{
			this.range = split;
		}

		while (this.range < 128)
		{
			this.range <<= 1;
			if ((this.bottom & (1u << 31)) != 0)
			{
				this.PropagateCarry();
			}

			this.bottom <<= 1;
			if (--this.bitCount == 0)
			{
				this.Append((byte)(this.bottom >> 24));
				this.bottom &= (1u << 24) - 1;
				this.bitCount = 8;
			}
		}
	}

	/// <summary>Writes an unsigned literal of <paramref name="bits"/> bits, most significant first (L(n)).</summary>
	/// <param name="value">The value.</param>
	/// <param name="bits">The number of bits.</param>
	public void WriteLiteral(int value, int bits)
	{
		while (bits-- > 0)
		{
			this.WriteBit(128, ((value >> bits) & 1) != 0);
		}
	}

	/// <summary>Flushes the coder and returns the partition bytes.</summary>
	/// <returns>The bytes.</returns>
	public byte[] Finish()
	{
		int c = this.bitCount;
		uint v = this.bottom;
		if ((v & (1u << (32 - c))) != 0)
		{
			this.PropagateCarry();
		}

		v <<= c & 7;
		c >>= 3;
		while (--c >= 0)
		{
			v <<= 8;
		}

		for (int i = 0; i < 4; i++)
		{
			this.Append((byte)(v >> 24));
			v <<= 8;
		}

		return this.output.AsSpan(0, this.length).ToArray();
	}

	private void PropagateCarry()
	{
		int q = this.length;
		while (--q >= 0 && this.output[q] == 255)
		{
			this.output[q] = 0;
		}

		if (q >= 0)
		{
			this.output[q]++;
		}
	}

	private void Append(byte b)
	{
		if (this.length == this.output.Length)
		{
			Array.Resize(ref this.output, this.output.Length * 2);
		}

		this.output[this.length++] = b;
	}
}
