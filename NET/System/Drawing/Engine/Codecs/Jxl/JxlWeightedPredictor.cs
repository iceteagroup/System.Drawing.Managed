// Copyright (c) Ice Tea Group LLC.

// Portions ported from libjxl, Copyright (c) the JPEG XL Project Authors (see THIRD-PARTY-NOTICES.txt).

using System.Numerics;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.Jxl;

/// <summary>The parameters of <see cref="JxlWeightedPredictor"/>.</summary>
internal sealed class JxlWeightedParameters
{
	/// <summary>Gets the factors of the errors: one of the second predictor, one of the third, five of the fourth.</summary>
	public int[] Factors { get; } = { 16, 10, 7, 7, 7, 0, 0 };

	/// <summary>Gets the largest weight of each predictor.</summary>
	public int[] Weights { get; } = { 13, 12, 12, 12 };

	/// <summary>Reads the parameters.</summary>
	/// <param name="reader">The reader.</param>
	/// <returns>The parameters.</returns>
	public static JxlWeightedParameters Read(JxlBitReader reader)
	{
		JxlWeightedParameters parameters = new();
		if (!reader.ReadBool())
		{
			for (int i = 0; i < 7; i++)
			{
				parameters.Factors[i] = (int)reader.ReadBits(5);
			}

			for (int i = 0; i < 4; i++)
			{
				parameters.Weights[i] = (int)reader.ReadBits(4);
			}
		}

		return parameters;
	}
}

/// <summary>
/// Predicts samples of a modular channel by the average of four predictors, weighted by how well each did for the
/// neighbors (ISO/IEC 18181-1, H.5).
/// </summary>
internal sealed unsafe class JxlWeightedPredictor
{
	private static readonly uint[] Reciprocals = CreateReciprocals();

	private readonly int factor1;
	private readonly int factor2;
	private readonly int factor3A;
	private readonly int factor3B;
	private readonly int factor3C;
	private readonly int factor3D;
	private readonly int factor3E;
	private readonly uint weight0;
	private readonly uint weight1;
	private readonly uint weight2;
	private readonly uint weight3;
	private readonly int width;
	private uint[] errors;
	private uint[] previousErrors;
	private int[] differences;
	private int[] previousDifferences;
	private long prediction0;
	private long prediction1;
	private long prediction2;
	private long prediction3;
	private long prediction;

	/// <summary>Creates a predictor for a channel.</summary>
	/// <param name="parameters">The parameters.</param>
	/// <param name="width">The width of the channel.</param>
	public JxlWeightedPredictor(JxlWeightedParameters parameters, int width)
	{
		this.factor1 = parameters.Factors[0];
		this.factor2 = parameters.Factors[1];
		this.factor3A = parameters.Factors[2];
		this.factor3B = parameters.Factors[3];
		this.factor3C = parameters.Factors[4];
		this.factor3D = parameters.Factors[5];
		this.factor3E = parameters.Factors[6];
		this.weight0 = (uint)parameters.Weights[0];
		this.weight1 = (uint)parameters.Weights[1];
		this.weight2 = (uint)parameters.Weights[2];
		this.weight3 = (uint)parameters.Weights[3];
		this.width = width;

		// Four errors per sample, with one sample more on the right.
		this.errors = new uint[(width + 2) * 4];
		this.previousErrors = new uint[(width + 2) * 4];
		this.differences = new int[width + 2];
		this.previousDifferences = new int[width + 2];
	}

	/// <summary>Gets the largest error of the neighbors: a property of the decision trees.</summary>
	public int MaxError { get; private set; }

	/// <summary>Starts the next row.</summary>
	public void NextRow()
	{
		(this.errors, this.previousErrors) = (this.previousErrors, this.errors);
		(this.differences, this.previousDifferences) = (this.previousDifferences, this.differences);
	}

	/// <summary>Predicts a sample.</summary>
	/// <param name="x">The column.</param>
	/// <param name="top">The sample above.</param>
	/// <param name="left">The sample to the left.</param>
	/// <param name="topRight">The sample above to the right.</param>
	/// <param name="topLeft">The sample above to the left.</param>
	/// <param name="topTop">The sample two rows above.</param>
	/// <returns>The prediction.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public long Predict(int x, long top, long left, long topRight, long topLeft, long topTop)
	{
		int right = x < this.width - 1 ? x + 1 : x;
		int before = x > 0 ? x - 1 : x;
		uint w0;
		uint w1;
		uint w2;
		uint w3;
		fixed (uint* row = this.previousErrors, reciprocals = Reciprocals)
		{
			uint* n = row + (x * 4);
			uint* e = row + (right * 4);
			uint* w = row + (before * 4);
			w0 = Weight(reciprocals, n[0] + e[0] + w[0], this.weight0);
			w1 = Weight(reciprocals, n[1] + e[1] + w[1], this.weight1);
			w2 = Weight(reciprocals, n[2] + e[2] + w[2], this.weight2);
			w3 = Weight(reciprocals, n[3] + e[3] + w[3], this.weight3);

			top <<= 3;
			left <<= 3;
			topRight <<= 3;
			topLeft <<= 3;
			topTop <<= 3;
			long errorW = x == 0 ? 0 : this.differences[x - 1];
			long errorN = this.previousDifferences[x];
			long errorNw = this.previousDifferences[before];
			long errorNe = this.previousDifferences[right];
			long max = errorW;
			max = Math.Abs(errorN) > Math.Abs(max) ? errorN : max;
			max = Math.Abs(errorNw) > Math.Abs(max) ? errorNw : max;
			max = Math.Abs(errorNe) > Math.Abs(max) ? errorNe : max;
			this.MaxError = (int)max;

			long p0 = left + topRight - top;
			long p1 = top - (((errorN + errorW + errorNe) * this.factor1) >> 5);
			long p2 = left - (((errorN + errorW + errorNw) * this.factor2) >> 5);
			long p3 = top - (((errorNw * this.factor3A) + (errorN * this.factor3B) + (errorNe * this.factor3C) + ((topTop - top) * this.factor3D) + ((topLeft - left) * this.factor3E)) >> 5);
			this.prediction0 = p0;
			this.prediction1 = p1;
			this.prediction2 = p2;
			this.prediction3 = p3;

			int shift = BitOperations.Log2(w0 + w1 + w2 + w3) - 4;
			w0 >>= shift;
			w1 >>= shift;
			w2 >>= shift;
			w3 >>= shift;
			uint sum = w0 + w1 + w2 + w3;
			long result = (long)(sum >> 1) - 1 + (p0 * w0) + (p1 * w1) + (p2 * w2) + (p3 * w3);
			result = (result * reciprocals[sum - 1]) >> 24;
			if (((errorN ^ errorW) | (errorN ^ errorNw)) <= 0)
			{
				long largest = Math.Max(left, Math.Max(topRight, top));
				long smallest = Math.Min(left, Math.Min(topRight, top));
				result = Math.Max(smallest, Math.Min(largest, result));
			}

			this.prediction = result;
			return (result + 3) >> 3;
		}
	}

	/// <summary>Stores how far the last prediction was off.</summary>
	/// <param name="x">The column.</param>
	/// <param name="sample">The sample.</param>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public void Update(int x, long sample)
	{
		sample <<= 3;
		this.differences[x] = (int)(this.prediction - sample);
		uint e0 = (uint)((Math.Abs(this.prediction0 - sample) + 3) >> 3);
		uint e1 = (uint)((Math.Abs(this.prediction1 - sample) + 3) >> 3);
		uint e2 = (uint)((Math.Abs(this.prediction2 - sample) + 3) >> 3);
		uint e3 = (uint)((Math.Abs(this.prediction3 - sample) + 3) >> 3);
		fixed (uint* row = this.errors, above = this.previousErrors)
		{
			uint* current = row + (x * 4);
			current[0] = e0;
			current[1] = e1;
			current[2] = e2;
			current[3] = e3;

			// The error also counts for the sample above to the right, for the next column.
			uint* next = above + ((x + 1) * 4);
			next[0] += e0;
			next[1] += e1;
			next[2] += e2;
			next[3] += e3;
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static uint Weight(uint* reciprocals, uint error, uint maxWeight)
	{
		int shift = Math.Max(0, 58 - BitOperations.LeadingZeroCount((ulong)error + 1));
		return 4 + ((maxWeight * reciprocals[error >> shift]) >> shift);
	}

	private static uint[] CreateReciprocals()
	{
		uint[] values = new uint[64];
		for (int i = 0; i < values.Length; i++)
		{
			values[i] = (1u << 24) / (uint)(i + 1);
		}

		return values;
	}
}
