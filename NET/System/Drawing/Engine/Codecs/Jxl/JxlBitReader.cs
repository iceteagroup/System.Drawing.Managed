// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.IO;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>
/// Reads bits from a JPEG XL codestream, least significant bit first, and the field encodings the headers are made of
/// (ISO/IEC 18181-1, 6.2).
/// </summary>
/// <remarks>
/// The 64-bit buffer holds at least 56 bits after <see cref="Refill"/>. Bits past the end of the data read as zero, so
/// a decoder may look ahead; consuming clearly more than the data holds throws, and <see cref="CheckEnd"/> finds the
/// rest at the end of a section.
/// </remarks>
internal sealed class JxlBitReader
{
	private readonly byte[] data;
	private readonly int start;
	private readonly int end;
	private int position;
	private ulong buffer;
	private int count;

	/// <summary>Creates a reader for a range of bytes.</summary>
	/// <param name="data">The data.</param>
	/// <param name="offset">The first byte.</param>
	/// <param name="length">The number of bytes.</param>
	public JxlBitReader(byte[] data, int offset, int length)
	{
		if (offset < 0 || length < 0 || offset > data.Length - length)
		{
			throw new InvalidDataException("The JPEG XL data is truncated.");
		}

		this.data = data;
		this.start = offset;
		this.position = offset;
		this.end = offset + length;
	}

	/// <summary>Gets the number of bits read.</summary>
	public long BitsRead => ((long)(this.position - this.start) * 8) - this.count;

	/// <summary>Gets the offset in the data of the byte that holds the next bit.</summary>
	public int ByteOffset => this.start + (int)((this.BitsRead + 7) / 8);

	/// <summary>Fills the buffer to at least 56 bits.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Refill()
	{
		if (this.position + 8 <= this.end)
		{
			// The bits above the count are the ones the next refill adds again: or-ing them twice changes nothing.
			this.buffer |= BinaryPrimitives.ReadUInt64LittleEndian(this.data.AsSpan(this.position)) << this.count;
			int bytes = (63 - this.count) >> 3;
			this.position += bytes;
			this.count += bytes << 3;
		}
		else
		{
			this.RefillAtEnd();
		}
	}

	/// <summary>Returns the next bits without consuming them; the buffer must hold them.</summary>
	/// <param name="bits">The number of bits, at most 32.</param>
	/// <returns>The bits.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public uint Peek(int bits) => (uint)(this.buffer & ((1UL << bits) - 1));

	/// <summary>Consumes bits of the buffer.</summary>
	/// <param name="bits">The number of bits.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Consume(int bits)
	{
		this.buffer >>= bits;
		this.count -= bits;
	}

	/// <summary>Reads bits.</summary>
	/// <param name="bits">The number of bits, at most 32.</param>
	/// <returns>The value.</returns>
	public uint ReadBits(int bits)
	{
		this.Refill();
		uint value = this.Peek(bits);
		this.Consume(bits);
		return value;
	}

	/// <summary>Reads one bit.</summary>
	/// <returns>True for 1.</returns>
	public bool ReadBool() => this.ReadBits(1) != 0;

	/// <summary>Reads a value with one of four encodings, chosen by two bits.</summary>
	/// <param name="offset0">The value added by the first encoding.</param>
	/// <param name="bits0">The number of bits read by the first encoding.</param>
	/// <param name="offset1">The value added by the second encoding.</param>
	/// <param name="bits1">The number of bits read by the second encoding.</param>
	/// <param name="offset2">The value added by the third encoding.</param>
	/// <param name="bits2">The number of bits read by the third encoding.</param>
	/// <param name="offset3">The value added by the fourth encoding.</param>
	/// <param name="bits3">The number of bits read by the fourth encoding.</param>
	/// <returns>The value.</returns>
	public uint ReadU32(uint offset0, int bits0, uint offset1, int bits1, uint offset2, int bits2, uint offset3, int bits3) => this.ReadBits(2) switch
	{
		0 => offset0 + this.ReadBits(bits0),
		1 => offset1 + this.ReadBits(bits1),
		2 => offset2 + this.ReadBits(bits2),
		_ => offset3 + this.ReadBits(bits3),
	};

	/// <summary>Reads a value of an enumeration.</summary>
	/// <returns>The value.</returns>
	public int ReadEnum()
	{
		uint value = this.ReadU32(0, 0, 1, 0, 2, 4, 18, 6);
		return value < 64 ? (int)value : throw new InvalidDataException("A JPEG XL header value is invalid.");
	}

	/// <summary>Reads a value of up to 64 bits.</summary>
	/// <returns>The value.</returns>
	public ulong ReadU64()
	{
		switch (this.ReadBits(2))
		{
			case 0:
				return 0;
			case 1:
				return 1 + this.ReadBits(4);
			case 2:
				return 17 + this.ReadBits(8);
			default:
				ulong value = this.ReadBits(12);
				for (int shift = 12; this.ReadBool(); shift += 8)
				{
					if (shift == 60)
					{
						return value | ((ulong)this.ReadBits(4) << 60);
					}

					value |= (ulong)this.ReadBits(8) << shift;
				}

				return value;
		}
	}

	/// <summary>Reads a 16-bit floating point value.</summary>
	/// <returns>The value.</returns>
	public float ReadF16()
	{
		uint bits = this.ReadBits(16);
		int exponent = (int)(bits >> 10) & 0x1F;
		int mantissa = (int)bits & 0x3FF;
		if (exponent == 31)
		{
			throw new InvalidDataException("A JPEG XL header holds an infinite value.");
		}

		float value = exponent == 0 ? mantissa * (1f / (1 << 24)) : (1024 + mantissa) * (float)Math.Pow(2, exponent - 25);
		return (bits & 0x8000) != 0 ? -value : value;
	}

	/// <summary>Skips bits.</summary>
	/// <param name="bits">The number of bits.</param>
	public void Skip(ulong bits)
	{
		if (bits > (ulong)(this.end - this.start) * 8)
		{
			throw new InvalidDataException("The JPEG XL data is truncated.");
		}

		for (; bits > 32; bits -= 32)
		{
			this.ReadBits(32);
		}

		this.ReadBits((int)bits);
	}

	/// <summary>Skips the extension fields at the end of a header.</summary>
	public void SkipExtensions()
	{
		ulong extensions = this.ReadU64();
		ulong total = 0;
		for (; extensions != 0; extensions &= extensions - 1)
		{
			total = checked(total + this.ReadU64());
		}

		this.Skip(total);
	}

	/// <summary>Skips to the next byte.</summary>
	public void AlignToByte() => this.ReadBits((int)(-this.BitsRead & 7));

	/// <summary>Throws when more was read than the data holds.</summary>
	public void CheckEnd()
	{
		if (this.BitsRead > (long)(this.end - this.start) * 8)
		{
			throw new InvalidDataException("The JPEG XL data is truncated.");
		}
	}

	private void RefillAtEnd()
	{
		while (this.count < 56)
		{
			if (this.position >= this.end)
			{
				if (this.position >= this.end + 16)
				{
					throw new InvalidDataException("The JPEG XL data is truncated.");
				}
			}
			else
			{
				this.buffer |= (ulong)this.data[this.position] << this.count;
			}

			this.position++;
			this.count += 8;
		}
	}
}
