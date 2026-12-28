// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Jpeg;

/// <summary>
/// A Huffman decoding table built from a DHT specification (T.81 annex C and F.2.2.3): a direct lookup for codes of up
/// to <see cref="LookupBits"/> bits plus the canonical MAXCODE/VALPTR procedure for longer codes.
/// </summary>
internal sealed class JpegHuffmanTable
{
	/// <summary>The number of bits resolved by the direct lookup.</summary>
	public const int LookupBits = 9;

	/// <summary>Gets the lookup: <c>(length &lt;&lt; 8) | symbol</c> for the code starting with the 9 bits, 0 when longer.</summary>
	public ushort[] Lookup { get; } = new ushort[1 << LookupBits];

	/// <summary>Gets the largest code of each length (index 1..16), -1 when there is none.</summary>
	public int[] MaxCode { get; } = new int[17];

	/// <summary>Gets, per length, the value to add to a code to get its index in <see cref="Values"/>.</summary>
	public int[] ValueOffset { get; } = new int[17];

	/// <summary>Gets the symbols in code order.</summary>
	public byte[] Values { get; } = new byte[256];

	/// <summary>
	/// Gets, for AC tables, the total length (code plus magnitude bits) of a nonzero coefficient whose whole coding fits
	/// in the 9 lookahead bits, or 0; <see cref="FastRun"/> and <see cref="FastValue"/> then give its run and value.
	/// </summary>
	public byte[] FastLength { get; } = new byte[1 << LookupBits];

	/// <summary>Gets the zero run preceding the coefficient of a <see cref="FastLength"/> entry.</summary>
	public byte[] FastRun { get; } = new byte[1 << LookupBits];

	/// <summary>Gets the coefficient value of a <see cref="FastLength"/> entry.</summary>
	public short[] FastValue { get; } = new short[1 << LookupBits];

	/// <summary>The number of bits resolved by <see cref="Codings"/>.</summary>
	public const int CodingBits = 10;

	/// <summary>
	/// Gets, for the next <see cref="CodingBits"/> bits, a whole AC coding: a nonzero coefficient whose code and magnitude
	/// bits fit has its value in the high half, its run plus one in bits 8 to 15 and its total length in the low byte.
	/// The other codes that fit have a high half of 0, their symbol in bits 8 to 15 and the length of the code alone.
	/// Longer codes are 0.
	/// </summary>
	public uint[] Codings { get; } = new uint[1 << CodingBits];

	/// <summary>Gets a value indicating whether a table was defined.</summary>
	public bool IsDefined { get; private set; }

	/// <summary>Builds the table from the 16 code-length counts and the symbols.</summary>
	/// <exception cref="InvalidDataException">The counts overflow the code space or exceed 256 symbols.</exception>
	public void Build(ReadOnlySpan<byte> counts, ReadOnlySpan<byte> values)
	{
		Array.Clear(this.Lookup, 0, this.Lookup.Length);
		int code = 0;
		int k = 0;
		for (int length = 1; length <= 16; length++)
		{
			int n = counts[length - 1];
			if (k + n > values.Length || k + n > 256)
			{
				throw new InvalidDataException("Invalid JPEG Huffman table.");
			}

			this.ValueOffset[length] = k - code;
			for (int j = 0; j < n; j++)
			{
				// The codes of one length must fit in the code space of that length.
				if (code >= (1 << length))
				{
					throw new InvalidDataException("Invalid JPEG Huffman table.");
				}

				byte symbol = values[k];
				this.Values[k] = symbol;
				if (length <= LookupBits)
				{
					int shift = LookupBits - length;
					int start = code << shift;
					ushort entry = (ushort)((length << 8) | symbol);
					this.Lookup.AsSpan(start, 1 << shift).Fill(entry);
				}

				code++;
				k++;
			}

			this.MaxCode[length] = n > 0 ? code - 1 : -1;
			code <<= 1;
		}

		// Combined lookup for (run, size) symbols with size > 0 whose code and magnitude bits fit in 9 bits.
		Array.Clear(this.FastLength, 0, this.FastLength.Length);
		for (int i = 0; i < this.Lookup.Length; i++)
		{
			int entry = this.Lookup[i];
			if (entry == 0)
			{
				continue;
			}

			int length = entry >> 8;
			int symbol = entry & 0xFF;
			int size = symbol & 15;
			if (size == 0 || length + size > LookupBits)
			{
				continue;
			}

			int bits = (i >> (LookupBits - length - size)) & ((1 << size) - 1);
			int value = bits < (1 << (size - 1)) ? bits - (1 << size) + 1 : bits;
			this.FastLength[i] = (byte)(length + size);
			this.FastRun[i] = (byte)(symbol >> 4);
			this.FastValue[i] = (short)value;
		}

		this.BuildCodings(counts);
		this.IsDefined = true;
	}

	/// <summary>Fills <see cref="Codings"/> from the symbols in code order (the counts were checked).</summary>
	private void BuildCodings(ReadOnlySpan<byte> counts)
	{
		uint[] codings = this.Codings;
		Array.Clear(codings, 0, codings.Length);
		int code = 0, k = 0;
		for (int length = 1; length <= CodingBits; length++, code <<= 1)
		{
			for (int j = counts[length - 1]; j > 0; j--, code++, k++)
			{
				int symbol = this.Values[k], size = symbol & 15;
				int free = CodingBits - length;
				Span<uint> entries = codings.AsSpan(code << free, 1 << free);
				if (size == 0 || size > free)
				{
					entries.Fill((uint)((symbol << 8) | length));
					continue;
				}

				int repeat = 1 << (free - size);
				uint low = (uint)((((symbol >> 4) + 1) << 8) | (length + size));
				for (int bits = 0; bits < (1 << size); bits++)
				{
					int value = bits < (1 << (size - 1)) ? bits - (1 << size) + 1 : bits;
					entries.Slice(bits * repeat, repeat).Fill(((uint)value << 16) | low);
				}
			}
		}
	}
}
