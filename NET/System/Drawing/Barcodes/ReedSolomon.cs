// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Barcodes;

/// <summary>
/// Reed-Solomon error correction codewords over the field of 256 elements.
/// </summary>
internal sealed class ReedSolomon
{
	private readonly byte[] exponents = new byte[510];
	private readonly byte[] logarithms = new byte[256];
	private readonly int firstRoot;

	/// <summary>Initializes a new instance of the <see cref="ReedSolomon"/> class.</summary>
	/// <param name="modulus">The polynomial that defines the field, with 2 as the primitive element.</param>
	/// <param name="firstRoot">The power of 2 that is the first root of the generator polynomials.</param>
	public ReedSolomon(int modulus, int firstRoot)
	{
		this.firstRoot = firstRoot;
		int value = 1;
		for (int i = 0; i < 255; i++)
		{
			this.exponents[i] = this.exponents[i + 255] = (byte)value;
			this.logarithms[value] = (byte)i;
			value <<= 1;
			if (value > 255)
			{
				value ^= modulus;
			}
		}
	}

	/// <summary>Returns the error correction codewords of a block of data: the remainder of the division by the generator.</summary>
	/// <param name="data">The data codewords, that of the highest power first.</param>
	/// <param name="count">The number of error correction codewords.</param>
	/// <returns>The codewords, that of the highest power first.</returns>
	public byte[] Encode(byte[] data, int count)
	{
		// The generator (x - 2^first)(x - 2^(first + 1))..., without its leading 1, the highest power first.
		byte[] generator = new byte[count];
		generator[count - 1] = 1;
		for (int i = 0; i < count; i++)
		{
			int root = (this.firstRoot + i) % 255;
			for (int j = 0; j < count; j++)
			{
				generator[j] = (byte)(this.Multiply(generator[j], root) ^ (j + 1 < count ? generator[j + 1] : 0));
			}
		}

		byte[] remainder = new byte[count];
		foreach (byte b in data)
		{
			int factor = b ^ remainder[0];
			Array.Copy(remainder, 1, remainder, 0, count - 1);
			remainder[count - 1] = 0;
			if (factor != 0)
			{
				int logarithm = this.logarithms[factor];
				for (int j = 0; j < count; j++)
				{
					remainder[j] ^= this.Multiply(generator[j], logarithm);
				}
			}
		}

		return remainder;
	}

	/// <summary>Multiplies a value by a power of 2.</summary>
	private byte Multiply(byte value, int power) => value == 0 ? (byte)0 : this.exponents[this.logarithms[value] + power];
}
