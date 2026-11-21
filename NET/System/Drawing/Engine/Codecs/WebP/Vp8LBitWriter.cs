// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>Writes the least-significant-bit-first bit stream of the WebP lossless format.</summary>
internal sealed class Vp8LBitWriter
{
	private byte[] buffer;
	private int length;
	private ulong bits;
	private int count;

	/// <summary>Initializes a new instance of the <see cref="Vp8LBitWriter"/> class.</summary>
	/// <param name="capacity">The initial capacity in bytes.</param>
	public Vp8LBitWriter(int capacity = 4096)
	{
		this.buffer = new byte[Math.Max(capacity, 64)];
	}

	/// <summary>Writes the low <paramref name="n"/> bits (0-32) of <paramref name="value"/>.</summary>
	/// <param name="value">The value.</param>
	/// <param name="n">The number of bits.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void WriteBits(uint value, int n)
	{
		this.bits |= (ulong)(value & (uint)((1UL << n) - 1)) << this.count;
		this.count += n;
		if (this.count >= 32)
		{
			this.Flush32();
		}
	}

	/// <summary>Pads to a whole byte and returns the bytes written.</summary>
	/// <returns>The bit stream.</returns>
	public byte[] ToArray()
	{
		while (this.count > 0)
		{
			this.EnsureCapacity(1);
			this.buffer[this.length++] = (byte)this.bits;
			this.bits >>= 8;
			this.count -= 8;
		}

		this.count = 0;
		this.bits = 0;
		return this.buffer.AsSpan(0, this.length).ToArray();
	}

	private void Flush32()
	{
		this.EnsureCapacity(4);
		BinaryPrimitives.WriteUInt32LittleEndian(this.buffer.AsSpan(this.length, 4), (uint)this.bits);
		this.length += 4;
		this.bits >>= 32;
		this.count -= 32;
	}

	private void EnsureCapacity(int extra)
	{
		if (this.length + extra > this.buffer.Length)
		{
			Array.Resize(ref this.buffer, Math.Max(this.buffer.Length * 2, this.length + extra));
		}
	}
}
