// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>
/// The symbol decoder of a tile (AV1 specification, 8.2: init_symbol, read_symbol with CDF adaptation, read_bool,
/// read_literal, exit_symbol).
/// </summary>
/// <remarks>
/// A CDF of N symbols is N + 1 consecutive values of an array: N cumulative values, the last 32768, then the adaptation
/// counter. Bits past the end of the tile read as zero, as the specification's padding.
/// </remarks>
internal sealed class Av1SymbolDecoder
{
	private const int EcProbShift = 6;
	private const int EcMinProb = 4;

	private readonly byte[] data;
	private readonly int end;
	private readonly bool disableCdfUpdate;
	private long bitPosition;
	private int symbolValue;
	private int symbolRange;
	private int symbolMaxBits;

	/// <summary>Initializes a new instance of the <see cref="Av1SymbolDecoder"/> class (init_symbol( sz )).</summary>
	/// <param name="data">The data.</param>
	/// <param name="offset">The offset of the tile.</param>
	/// <param name="size">The size of the tile in bytes.</param>
	/// <param name="disableCdfUpdate">disable_cdf_update.</param>
	public Av1SymbolDecoder(byte[] data, int offset, int size, bool disableCdfUpdate)
	{
		if (size <= 0 || offset < 0 || offset + size > data.Length)
		{
			throw new InvalidDataException("An AV1 tile lies outside the data.");
		}

		this.data = data;
		this.end = offset + size;
		this.bitPosition = (long)offset * 8;
		this.disableCdfUpdate = disableCdfUpdate;
		int numBits = Math.Min(size * 8, 15);
		int buf = this.ReadBits(numBits);
		int paddedBuf = buf << (15 - numBits);
		this.symbolValue = ((1 << 15) - 1) ^ paddedBuf;
		this.symbolRange = 1 << 15;
		this.symbolMaxBits = (8 * size) - 15;
	}

	/// <summary>Decodes a symbol with an adaptive CDF (read_symbol( cdf )).</summary>
	/// <param name="cdf">The array holding the CDF.</param>
	/// <param name="offset">The offset of the CDF in the array.</param>
	/// <param name="n">The number of symbols N.</param>
	/// <returns>The symbol.</returns>
	public int ReadSymbol(ushort[] cdf, int offset, int n)
	{
		int cur = this.symbolRange;
		int prev;
		int symbol = -1;
		do
		{
			symbol++;
			prev = cur;
			int f = (1 << 15) - cdf[offset + symbol];
			cur = ((this.symbolRange >> 8) * (f >> EcProbShift)) >> (7 - EcProbShift);
			cur += EcMinProb * (n - symbol - 1);
		}
		while (this.symbolValue < cur);

		this.symbolRange = prev - cur;
		this.symbolValue -= cur;
		this.Renormalize();

		if (!this.disableCdfUpdate)
		{
			int count = cdf[offset + n];
			int rate = 3 + (count > 15 ? 1 : 0) + (count > 31 ? 1 : 0) + Math.Min(FloorLog2(n), 2);
			int tmp = 0;
			for (int i = 0; i < n - 1; i++)
			{
				tmp = i == symbol ? 1 << 15 : tmp;
				int c = cdf[offset + i];
				cdf[offset + i] = (ushort)(tmp < c ? c - ((c - tmp) >> rate) : c + ((tmp - c) >> rate));
			}

			if (count < 32)
			{
				cdf[offset + n] = (ushort)(count + 1);
			}
		}

		return symbol;
	}

	/// <summary>Decodes an equiprobable bit (read_bool( )).</summary>
	/// <returns>The bit.</returns>
	public int ReadBool()
	{
		// read_symbol with the CDF { 1 << 14, 1 << 15, 0 }, without adaptation (the CDF is discarded).
		int cur = this.symbolRange;
		int prev;
		int symbol = -1;
		do
		{
			symbol++;
			prev = cur;
			int f = (1 << 15) - (symbol == 0 ? 1 << 14 : 1 << 15);
			cur = ((this.symbolRange >> 8) * (f >> EcProbShift)) >> (7 - EcProbShift);
			cur += EcMinProb * (2 - symbol - 1);
		}
		while (this.symbolValue < cur);

		this.symbolRange = prev - cur;
		this.symbolValue -= cur;
		this.Renormalize();
		return symbol;
	}

	/// <summary>Decodes an unsigned value of <paramref name="n"/> equiprobable bits, MSB first (read_literal( n )).</summary>
	/// <param name="n">The number of bits.</param>
	/// <returns>The value.</returns>
	public int ReadLiteral(int n)
	{
		int x = 0;
		for (int i = 0; i < n; i++)
		{
			x = (2 * x) + this.ReadBool();
		}

		return x;
	}

	/// <summary>Returns FloorLog2(x) for x &gt; 0.</summary>
	/// <param name="x">The value.</param>
	/// <returns>The logarithm.</returns>
	internal static int FloorLog2(int x)
	{
		int s = 0;
		while (x > 1)
		{
			x >>= 1;
			s++;
		}

		return s;
	}

	private void Renormalize()
	{
		int bits = 15 - FloorLog2(this.symbolRange);
		if (bits == 0)
		{
			return;
		}

		this.symbolRange <<= bits;
		int numBits = Math.Min(bits, Math.Max(0, this.symbolMaxBits));
		int newData = this.ReadBits(numBits);
		int paddedData = newData << (bits - numBits);
		this.symbolValue = paddedData ^ (((this.symbolValue + 1) << bits) - 1);
		this.symbolMaxBits -= bits;
	}

	/// <summary>Reads n bits (at most 24) MSB first; bits past the end of the tile are zero.</summary>
	private int ReadBits(int n)
	{
		int x = 0;
		for (int i = 0; i < n; i++)
		{
			long byteIndex = this.bitPosition >> 3;
			int bit = byteIndex < this.end ? (this.data[byteIndex] >> (7 - (int)(this.bitPosition & 7))) & 1 : 0;
			x = (x << 1) | bit;
			this.bitPosition++;
		}

		return x;
	}
}
