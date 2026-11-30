// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>
/// The bit reader of the AV1 headers (AV1 specification, 4.10 and 8.1): fixed-width fields read MSB first, and the
/// <c>uvlc</c>, <c>le</c>, <c>leb128</c>, <c>su</c> and <c>ns</c> descriptors. Reads past the end throw
/// <see cref="InvalidDataException"/>.
/// </summary>
internal ref struct Av1BitReader
{
	private readonly ReadOnlySpan<byte> data;
	private long position;

	/// <summary>Initializes a new instance of the <see cref="Av1BitReader"/> struct.</summary>
	/// <param name="data">The bytes.</param>
	public Av1BitReader(ReadOnlySpan<byte> data)
	{
		this.data = data;
		this.position = 0;
	}

	/// <summary>Gets the position in bits.</summary>
	public readonly long BitPosition => this.position;

	/// <summary>Gets the position in bytes, rounded up.</summary>
	public readonly int BytePosition => (int)((this.position + 7) >> 3);

	/// <summary>Reads an unsigned value of <paramref name="n"/> bits (f(n)), n at most 32.</summary>
	/// <param name="n">The number of bits.</param>
	/// <returns>The value.</returns>
	public uint F(int n)
	{
		uint x = 0;
		for (int i = 0; i < n; i++)
		{
			x = (x << 1) | this.Bit();
		}

		return x;
	}

	/// <summary>Reads one bit.</summary>
	/// <returns>The bit.</returns>
	public uint Bit()
	{
		long byteIndex = this.position >> 3;
		if (byteIndex >= this.data.Length)
		{
			throw new InvalidDataException("The AV1 header is truncated.");
		}

		uint bit = (uint)(this.data[(int)byteIndex] >> (7 - (int)(this.position & 7))) & 1;
		this.position++;
		return bit;
	}

	/// <summary>Reads a flag (f(1)).</summary>
	/// <returns>The flag.</returns>
	public bool Flag() => this.Bit() != 0;

	/// <summary>Reads a signed value of 1 + <paramref name="n"/> - 1 bits (su(n)).</summary>
	/// <param name="n">The number of bits, sign included.</param>
	/// <returns>The value.</returns>
	public int Su(int n)
	{
		int value = (int)this.F(n);
		int signMask = 1 << (n - 1);
		return (value & signMask) != 0 ? value - (2 * signMask) : value;
	}

	/// <summary>Reads a value in [0, n) with the non-symmetric code (ns(n)).</summary>
	/// <param name="n">The number of values.</param>
	/// <returns>The value.</returns>
	public uint Ns(uint n)
	{
		int w = 0;
		for (uint x = n; x != 0; x >>= 1)
		{
			w++;
		}

		uint m = (1u << w) - n;
		uint v = this.F(w - 1);
		if (v < m)
		{
			return v;
		}

		uint extra = this.Bit();
		return (v << 1) - m + extra;
	}

	/// <summary>Reads a variable-length unsigned value (uvlc()).</summary>
	/// <returns>The value.</returns>
	public uint Uvlc()
	{
		int leadingZeros = 0;
		while (this.Bit() == 0)
		{
			if (++leadingZeros >= 32)
			{
				return uint.MaxValue;
			}
		}

		return leadingZeros == 0 ? 0 : this.F(leadingZeros) + (1u << leadingZeros) - 1;
	}

	/// <summary>Reads a little-endian value of <paramref name="n"/> bytes (le(n)), at a byte boundary.</summary>
	/// <param name="n">The number of bytes.</param>
	/// <returns>The value.</returns>
	public uint Le(int n)
	{
		uint t = 0;
		for (int i = 0; i < n; i++)
		{
			t += this.F(8) << (i * 8);
		}

		return t;
	}

	/// <summary>Reads an unsigned LEB128 value (leb128()), at a byte boundary.</summary>
	/// <returns>The value.</returns>
	public ulong Leb128()
	{
		ulong value = 0;
		for (int i = 0; i < 8; i++)
		{
			uint b = this.F(8);
			value |= (ulong)(b & 0x7F) << (i * 7);
			if ((b & 0x80) == 0)
			{
				break;
			}
		}

		return value;
	}

	/// <summary>Skips to the next byte boundary (byte_alignment()).</summary>
	public void ByteAlign() => this.position = (this.position + 7) & ~7L;
}
