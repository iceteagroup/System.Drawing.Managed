// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Jpeg;
using System.Runtime.Intrinsics;
using Xunit;

namespace System.Drawing.Engine.Tests.Codecs.Jpeg;

public unsafe class JpegDctTests
{
	/// <summary>The inverse DCT of T.81 A.3.3, straight from the formula.</summary>
	internal static double[] ReferenceIdct(ReadOnlySpan<int> coefficients)
	{
		double[] result = new double[64];
		for (int y = 0; y < 8; y++)
		{
			for (int x = 0; x < 8; x++)
			{
				double sum = 0;
				for (int v = 0; v < 8; v++)
				{
					for (int u = 0; u < 8; u++)
					{
						double cu = u == 0 ? 1 / Math.Sqrt(2) : 1;
						double cv = v == 0 ? 1 / Math.Sqrt(2) : 1;
						sum += cu * cv * coefficients[(v * 8) + u] * Math.Cos(((2 * x) + 1) * u * Math.PI / 16) * Math.Cos(((2 * y) + 1) * v * Math.PI / 16);
					}
				}

				result[(y * 8) + x] = sum / 4;
			}
		}

		return result;
	}

	[SkippableTheory]
	[InlineData(false)]
	[InlineData(true)]
	public void InverseMatchesTheFormula(bool vector)
	{
		if (vector && !System.Runtime.Intrinsics.X86.Avx2.IsSupported)
		{
			throw new SkipException("The processor has no AVX2.");
		}

		var random = new Random(1234);
		ushort[] q = new ushort[64];
		for (int i = 0; i < 64; i++)
		{
			q[i] = (ushort)random.Next(1, 20);
		}

		using var pins = new ArrayPins();
		float[] dq = JpegIdct.PrepareDequantization(q, pins);
		short[] block = new short[64];
		int[] dequantized = new int[64];
		byte[] output = new byte[8 * 10];
		int worst = 0;
		for (int iteration = 0; iteration < 2000; iteration++)
		{
			for (int i = 0; i < 64; i++)
			{
				int range = i == 0 ? 60 : iteration % 3 == 0 ? 20 : 4;
				block[i] = (short)(random.Next(-range, range + 1) * (random.Next(4) == 0 ? 1 : 0));
				dequantized[i] = block[i] * q[i];
			}

			fixed (short* c = block)
			fixed (float* d = dq)
			fixed (byte* o = output)
			{
				if (vector)
				{
					JpegIdct.Transform(c, d, o, 10);
				}
				else
				{
					JpegIdct.TransformScalar(c, d, o, 10);
				}
			}

			double[] reference = ReferenceIdct(dequantized);
			for (int y = 0; y < 8; y++)
			{
				for (int x = 0; x < 8; x++)
				{
					int expected = (int)Math.Clamp(Math.Round(reference[(y * 8) + x] + 128), 0, 255);
					worst = Math.Max(worst, Math.Abs(expected - output[(y * 10) + x]));
				}
			}
		}

		Assert.True(worst <= 1, $"worst error {worst}");
	}

	[SkippableFact]
	public void TransposeTransposes()
	{
		if (!System.Runtime.Intrinsics.X86.Avx.IsSupported)
		{
			throw new SkipException("The processor has no AVX.");
		}

		var r = new Vector256<float>[8];
		for (int i = 0; i < 8; i++)
		{
			r[i] = Vector256.Create(i * 8f, (i * 8) + 1, (i * 8) + 2, (i * 8) + 3, (i * 8) + 4, (i * 8) + 5, (i * 8) + 6, (i * 8) + 7);
		}

		JpegIdct.Transpose(ref r[0], ref r[1], ref r[2], ref r[3], ref r[4], ref r[5], ref r[6], ref r[7]);
		for (int i = 0; i < 8; i++)
		{
			for (int j = 0; j < 8; j++)
			{
				Assert.Equal((j * 8) + i, r[i].GetElement(j));
			}
		}
	}
}
