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

	/// <summary>
	/// Corrects a block of data and error correction codewords: the error locator by the algorithm of Berlekamp and Massey, its
	/// roots by trial, the values by Forney's formula.
	/// </summary>
	/// <param name="block">The codewords, that of the highest power first. They are corrected in place.</param>
	/// <param name="count">The number of error correction codewords.</param>
	/// <param name="limit">The largest number of errors to correct.</param>
	/// <returns>The number of wrong codewords, or -1 when there are too many.</returns>
	public int Correct(Span<byte> block, int count, int limit)
	{
		byte[] syndromes = new byte[count];
		bool wrong = false;
		for (int i = 0; i < count; i++)
		{
			int root = (this.firstRoot + i) % 255;
			byte sum = 0;
			foreach (byte b in block)
			{
				sum = (byte)(this.Multiply(sum, root) ^ b);
			}

			syndromes[i] = sum;
			wrong |= sum != 0;
		}

		if (!wrong)
		{
			return 0;
		}

		byte[] locator = new byte[count + 1], previous = new byte[count + 1];
		locator[0] = previous[0] = 1;
		int errors = 0, shift = 1, previousLogarithm = 0;
		for (int n = 0; n < count; n++)
		{
			int discrepancy = syndromes[n];
			for (int i = 1; i <= errors; i++)
			{
				discrepancy ^= this.Product(locator[i], syndromes[n - i]);
			}

			if (discrepancy == 0)
			{
				shift++;
				continue;
			}

			byte[] old = (byte[])locator.Clone();
			int factor = (this.logarithms[discrepancy] + 255 - previousLogarithm) % 255;
			for (int i = 0; i + shift <= count; i++)
			{
				locator[i + shift] ^= this.Multiply(previous[i], factor);
			}

			if (2 * errors <= n)
			{
				errors = n + 1 - errors;
				previous = old;
				previousLogarithm = this.logarithms[discrepancy];
				shift = 1;
			}
			else
			{
				shift++;
			}
		}

		if (errors > Math.Min(limit, count / 2))
		{
			return -1;
		}

		byte[] evaluator = new byte[count];
		for (int i = 0; i < count; i++)
		{
			for (int j = 0; j <= Math.Min(i, errors); j++)
			{
				evaluator[i] ^= this.Product(locator[j], syndromes[i - j]);
			}
		}

		int found = 0;
		Span<int> places = stackalloc int[errors];
		Span<byte> values = stackalloc byte[errors];
		for (int power = 0; power < block.Length; power++)
		{
			int inverse = (255 - (power % 255)) % 255;
			if (this.Evaluate(locator, inverse) != 0)
			{
				continue;
			}

			// The derivative has only the odd powers of the locator.
			int derivative = 0;
			for (int i = 1; i <= errors; i += 2)
			{
				derivative ^= this.Multiply(locator[i], (inverse * (i - 1)) % 255);
			}

			if (derivative == 0 || found == errors)
			{
				return -1;
			}

			byte value = this.Multiply(this.Evaluate(evaluator, inverse), 255 - this.logarithms[derivative]);
			places[found] = block.Length - 1 - power;
			values[found++] = this.Multiply(value, ((((1 - this.firstRoot) * power) % 255) + 255) % 255);
		}

		if (found != errors)
		{
			return -1;
		}

		for (int i = 0; i < errors; i++)
		{
			block[places[i]] ^= values[i];
		}

		return errors;
	}

	/// <summary>Returns the value of a polynomial, with the lowest power first, at a power of 2.</summary>
	private byte Evaluate(byte[] polynomial, int power)
	{
		byte sum = 0;
		for (int i = polynomial.Length - 1; i >= 0; i--)
		{
			sum = (byte)(this.Multiply(sum, power) ^ polynomial[i]);
		}

		return sum;
	}

	private byte Product(byte a, byte b) => b == 0 ? (byte)0 : this.Multiply(a, this.logarithms[b]);

	/// <summary>Multiplies a value by a power of 2.</summary>
	private byte Multiply(byte value, int power) => value == 0 ? (byte)0 : this.exponents[this.logarithms[value] + power];
}
