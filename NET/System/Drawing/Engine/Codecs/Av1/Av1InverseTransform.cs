// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.Av1;

/// <summary>
/// The inverse transform process of the AV1 specification (7.13): the 1D transforms (7.13.2: butterflies, inverse DCT
/// 4 to 64, inverse ADST 4 to 16, inverse Walsh-Hadamard and the identity transforms) and the 2D inverse transform
/// process (7.13.3), bit exact.
/// </summary>
/// <remarks>
/// Intermediate products are computed with 64-bit integers, so every result the specification defines (also for
/// values a conformant stream never produces) is computed without overflow; only the stores into T are 32-bit, as the
/// specification requires them to be representable in at most 32 bits.
/// </remarks>
internal static class Av1InverseTransform
{
	/// <summary>The 1D transform kind DCT.</summary>
	private const int KindDct = 0;

	/// <summary>The 1D transform kind ADST.</summary>
	private const int KindAdst = 1;

	/// <summary>The 1D transform kind identity.</summary>
	private const int KindIdentity = 2;

	/// <summary>cos128( angle ) for angle &amp; 255 = 0..255 (sin128( angle ) is the entry of angle - 64).</summary>
	private static readonly int[] Cos128Table = MakeCos128Table();

	/// <summary>brev( 6, i ) for i = 0..63.</summary>
	private static readonly byte[] Brev6 = MakeBrev6();

	/// <summary>The scratch buffers of the current thread.</summary>
	[ThreadStatic]
	private static Scratch? scratch;

	/// <summary>
	/// 7.13.3 2D inverse transform process: transforms <paramref name="dequant"/> (Dequant[ i ][ j ] at
	/// <c>i * Min( 32, w ) + j</c>, for i below Min( 32, h )) of the transform size <paramref name="txSz"/> and the
	/// type <paramref name="planeTxType"/> (PlaneTxType) into <paramref name="residual"/> (Residual[ i ][ j ] at
	/// <c>i * w + j</c>, w * h values).
	/// </summary>
	/// <param name="dequant">The dequantized coefficients (Dequant); not modified.</param>
	/// <param name="txSz">The transform size (TX_4X4 to TX_64X16).</param>
	/// <param name="planeTxType">The transform type (PlaneTxType).</param>
	/// <param name="lossless">Lossless (the Walsh-Hadamard transform, for TX_4X4 only).</param>
	/// <param name="bitDepth">BitDepth (8, 10 or 12).</param>
	/// <param name="residual">Receives the residual (Residual); at least w * h values.</param>
	public static void Inverse2D(int[] dequant, int txSz, int planeTxType, bool lossless, int bitDepth, int[] residual)
	{
		Scratch s = scratch ??= new Scratch();
		int[] t = s.T, copyT = s.CopyT;
		int log2W = Av1Tables.TxWidthLog2[txSz];
		int log2H = Av1Tables.TxHeightLog2[txSz];
		int w = 1 << log2W;
		int h = 1 << log2H;
		int tw = Math.Min(32, w);
		int th = Math.Min(32, h);
		int rowShift = lossless ? 0 : Av1Tables.TransformRowShift[txSz];
		int colShift = lossless ? 0 : 4;
		int rowClampRange = bitDepth + 8;
		int colClampRange = Math.Max(bitDepth + 6, 16);
		int colMin = -(1 << (colClampRange - 1));
		int colMax = (1 << (colClampRange - 1)) - 1;
		bool rect2 = Math.Abs(log2W - log2H) == 1;
		int rowKind = RowKind(planeTxType);
		int colKind = ColKind(planeTxType);

		// The row transforms, i = 0..(h-1).
		for (int i = 0; i < h; i++)
		{
			int rowOffset = i * w;

			// T[ j ] is Dequant[ i ][ j ] for i and j below 32, else 0. Every 1D transform maps zeros to zeros (and
			// Round2( 0, n ) and the clamping keep them), so a row of zero coefficients has a zero residual.
			bool zero = true;
			if (i < th)
			{
				int src = i * tw;
				for (int j = 0; j < tw; j++)
				{
					if (dequant[src + j] != 0)
					{
						zero = false;
						break;
					}
				}
			}

			if (zero)
			{
				Array.Clear(residual, rowOffset, w);
				continue;
			}

			{
				int src = i * tw;
				for (int j = 0; j < tw; j++)
				{
					t[j] = dequant[src + j];
				}

				for (int j = tw; j < w; j++)
				{
					t[j] = 0;
				}
			}

			// If Abs( log2W - log2H ) is equal to 1, T[ j ] = Round2( T[ j ] * 2896, 12 ).
			if (rect2)
			{
				for (int j = 0; j < w; j++)
				{
					t[j] = (int)Round2((long)t[j] * 2896, 12);
				}
			}

			if (lossless)
			{
				InverseWht(t, 2);
			}
			else
			{
				Transform1D(t, copyT, rowKind, log2W, rowClampRange);
			}

			// Residual[ i ][ j ] = Round2( T[ j ], rowShift ), then (between the row and column transforms) clamped to
			// colClampRange bits.
			for (int j = 0; j < w; j++)
			{
				residual[rowOffset + j] = (int)MathCompat.Clamp(Round2(t[j], rowShift), colMin, colMax);
			}
		}

		// The column transforms, j = 0..(w-1).
		for (int j = 0; j < w; j++)
		{
			for (int i = 0; i < h; i++)
			{
				t[i] = residual[(i * w) + j];
			}

			if (lossless)
			{
				InverseWht(t, 0);
			}
			else
			{
				Transform1D(t, copyT, colKind, log2H, colClampRange);
			}

			for (int i = 0; i < h; i++)
			{
				residual[(i * w) + j] = (int)Round2(t[i], colShift);
			}
		}
	}

	/// <summary>Round2( x, n ) of the specification (4.7): ( x + ( 1 &lt;&lt; ( n - 1 ) ) ) &gt;&gt; n, x for n = 0.</summary>
	/// <param name="x">The value.</param>
	/// <param name="n">The shift.</param>
	/// <returns>The rounded value.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal static long Round2(long x, int n) => n == 0 ? x : (x + (1L << (n - 1))) >> n;

	/// <summary>The 1D transform kind of the rows (7.13.3): 0 DCT, 1 ADST, 2 identity.</summary>
	/// <param name="type">PlaneTxType.</param>
	/// <returns>The kind.</returns>
	private static int RowKind(int type)
	{
		switch (type)
		{
			case Av1Const.DCT_DCT:
			case Av1Const.ADST_DCT:
			case Av1Const.FLIPADST_DCT:
			case Av1Const.H_DCT:
				return KindDct;
			case Av1Const.DCT_ADST:
			case Av1Const.ADST_ADST:
			case Av1Const.DCT_FLIPADST:
			case Av1Const.FLIPADST_FLIPADST:
			case Av1Const.ADST_FLIPADST:
			case Av1Const.FLIPADST_ADST:
			case Av1Const.H_ADST:
			case Av1Const.H_FLIPADST:
				return KindAdst;
			default:
				return KindIdentity;
		}
	}

	/// <summary>The 1D transform kind of the columns (7.13.3): 0 DCT, 1 ADST, 2 identity.</summary>
	/// <param name="type">PlaneTxType.</param>
	/// <returns>The kind.</returns>
	private static int ColKind(int type)
	{
		switch (type)
		{
			case Av1Const.DCT_DCT:
			case Av1Const.DCT_ADST:
			case Av1Const.DCT_FLIPADST:
			case Av1Const.V_DCT:
				return KindDct;
			case Av1Const.ADST_DCT:
			case Av1Const.ADST_ADST:
			case Av1Const.FLIPADST_DCT:
			case Av1Const.FLIPADST_FLIPADST:
			case Av1Const.ADST_FLIPADST:
			case Av1Const.FLIPADST_ADST:
			case Av1Const.V_ADST:
			case Av1Const.V_FLIPADST:
				return KindAdst;
			default:
				return KindIdentity;
		}
	}

	/// <summary>Applies the 1D transform of a kind to T.</summary>
	/// <param name="t">T.</param>
	/// <param name="copyT">The scratch of the permutations (copyT).</param>
	/// <param name="kind">The kind (DCT, ADST or identity).</param>
	/// <param name="n">The base 2 logarithm of the length.</param>
	/// <param name="r">The intermediate clamping range.</param>
	private static void Transform1D(int[] t, int[] copyT, int kind, int n, int r)
	{
		if (kind == KindDct)
		{
			InverseDct(t, copyT, n, r);
		}
		else if (kind == KindAdst)
		{
			InverseAdst(t, copyT, n, r);
		}
		else
		{
			InverseIdentity(t, n);
		}
	}

	/// <summary>brev( numBits, x ) (7.13.2.1): the bit reversal of the numBits low bits of x.</summary>
	/// <param name="numBits">The number of bits.</param>
	/// <param name="x">The value.</param>
	/// <returns>The reversed bits.</returns>
	private static int Brev(int numBits, int x)
	{
		int t = 0;
		for (int i = 0; i < numBits; i++)
		{
			int bit = (x >> i) & 1;
			t += bit << (numBits - 1 - i);
		}

		return t;
	}

	/// <summary>cos128( angle ) (7.13.2.1): 4096 * cos( angle * pi / 128 ), rounded.</summary>
	/// <param name="angle">The angle.</param>
	/// <returns>The cosine.</returns>
	private static int Cos128(int angle)
	{
		int angle2 = angle & 255;
		if (angle2 <= 64)
		{
			return Av1Tables.Cos128Lookup[angle2];
		}

		if (angle2 <= 128)
		{
			return -Av1Tables.Cos128Lookup[128 - angle2];
		}

		if (angle2 <= 192)
		{
			return -Av1Tables.Cos128Lookup[angle2 - 128];
		}

		return Av1Tables.Cos128Lookup[256 - angle2];
	}

	/// <summary>Tabulates cos128 for the 256 angles.</summary>
	/// <returns>The table.</returns>
	private static int[] MakeCos128Table()
	{
		var table = new int[256];
		for (int angle = 0; angle < 256; angle++)
		{
			table[angle] = Cos128(angle);
		}

		return table;
	}

	/// <summary>Tabulates brev( 6, i ).</summary>
	/// <returns>The table.</returns>
	private static byte[] MakeBrev6()
	{
		var table = new byte[64];
		for (int i = 0; i < 64; i++)
		{
			table[i] = (byte)Brev(6, i);
		}

		return table;
	}

	/// <summary>
	/// The butterfly rotation B( a, b, angle, flip, r ) (7.13.2.1), with sin128( angle ) = cos128( angle - 64 ). (The
	/// two-multiplication form for angles 32 + 64 * k gives the same results.)
	/// </summary>
	/// <param name="t">T.</param>
	/// <param name="a">The first index.</param>
	/// <param name="b">The second index.</param>
	/// <param name="angle">The angle.</param>
	/// <param name="flip">Whether T[ a ] and T[ b ] are exchanged afterwards.</param>
	private static void B(int[] t, int a, int b, int angle, bool flip)
	{
		long cos = Cos128Table[angle & 255], sin = Cos128Table[(angle - 64) & 255];
		long x = (t[a] * cos) - (t[b] * sin);
		long y = (t[a] * sin) + (t[b] * cos);
		int ra = (int)Round2(x, 12), rb = (int)Round2(y, 12);
		if (flip)
		{
			t[a] = rb;
			t[b] = ra;
		}
		else
		{
			t[a] = ra;
			t[b] = rb;
		}
	}

	/// <summary>The Hadamard rotation H( a, b, flip, r ) (7.13.2.1), with the results clamped to r bits.</summary>
	/// <param name="t">T.</param>
	/// <param name="a">The first index.</param>
	/// <param name="b">The second index.</param>
	/// <param name="flip">Whether the indices are flipped (H( b, a, 0, r )).</param>
	/// <param name="r">The intermediate clamping range.</param>
	private static void H(int[] t, int a, int b, bool flip, int r)
	{
		if (flip)
		{
			(a, b) = (b, a);
		}

		long x = t[a], y = t[b];
		long min = -(1L << (r - 1)), max = (1L << (r - 1)) - 1;
		t[a] = (int)MathCompat.Clamp(x + y, min, max);
		t[b] = (int)MathCompat.Clamp(x - y, min, max);
	}

	/// <summary>7.13.2.3 inverse DCT process on T of length 2^n (2 &lt;= n &lt;= 6), with the array permutation of 7.13.2.2.</summary>
	/// <param name="t">T.</param>
	/// <param name="copyT">The scratch of the permutations (copyT).</param>
	/// <param name="n">The base 2 logarithm of the length.</param>
	/// <param name="r">The intermediate clamping range.</param>
	private static void InverseDct(int[] t, int[] copyT, int n, int r)
	{
		// 1. 7.13.2.2 inverse DCT array permutation: T[ i ] = copyT[ brev( n, i ) ] (brev( n, i ) is brev( 6, i ) >> ( 6 - n )).
		int n0 = 1 << n;
		Array.Copy(t, copyT, n0);
		for (int i = 0; i < n0; i++)
		{
			t[i] = copyT[Brev6[i] >> (6 - n)];
		}

		// 2.
		if (n == 6)
		{
			for (int i = 0; i < 16; i++)
			{
				B(t, 32 + i, 63 - i, 63 - (4 * Brev(4, i)), false);
			}
		}

		// 3.
		if (n >= 5)
		{
			for (int i = 0; i < 8; i++)
			{
				B(t, 16 + i, 31 - i, 6 + (Brev(3, 7 - i) << 3), false);
			}
		}

		// 4.
		if (n == 6)
		{
			for (int i = 0; i < 16; i++)
			{
				H(t, 32 + (i * 2), 33 + (i * 2), (i & 1) != 0, r);
			}
		}

		// 5.
		if (n >= 4)
		{
			for (int i = 0; i < 4; i++)
			{
				B(t, 8 + i, 15 - i, 12 + (Brev(2, 3 - i) << 4), false);
			}
		}

		// 6.
		if (n >= 5)
		{
			for (int i = 0; i < 8; i++)
			{
				H(t, 16 + (2 * i), 17 + (2 * i), (i & 1) != 0, r);
			}
		}

		// 7.
		if (n == 6)
		{
			for (int i = 0; i < 4; i++)
			{
				for (int j = 0; j < 2; j++)
				{
					B(t, 62 - (i * 4) - j, 33 + (i * 4) + j, 60 - (16 * Brev(2, i)) + (64 * j), true);
				}
			}
		}

		// 8.
		if (n >= 3)
		{
			for (int i = 0; i < 2; i++)
			{
				B(t, 4 + i, 7 - i, 56 - (32 * i), false);
			}
		}

		// 9.
		if (n >= 4)
		{
			for (int i = 0; i < 4; i++)
			{
				H(t, 8 + (2 * i), 9 + (2 * i), (i & 1) != 0, r);
			}
		}

		// 10.
		if (n >= 5)
		{
			for (int i = 0; i < 2; i++)
			{
				for (int j = 0; j < 2; j++)
				{
					B(t, 30 - (4 * i) - j, 17 + (4 * i) + j, 24 + (j << 6) + ((1 - i) << 5), true);
				}
			}
		}

		// 11.
		if (n == 6)
		{
			for (int i = 0; i < 8; i++)
			{
				for (int j = 0; j < 2; j++)
				{
					H(t, 32 + (i * 4) + j, 35 + (i * 4) - j, (i & 1) != 0, r);
				}
			}
		}

		// 12.
		for (int i = 0; i < 2; i++)
		{
			B(t, 2 * i, (2 * i) + 1, 32 + (16 * i), i == 0);
		}

		// 13.
		if (n >= 3)
		{
			for (int i = 0; i < 2; i++)
			{
				H(t, 4 + (2 * i), 5 + (2 * i), i != 0, r);
			}
		}

		// 14.
		if (n >= 4)
		{
			for (int i = 0; i < 2; i++)
			{
				B(t, 14 - i, 9 + i, 48 + (64 * i), true);
			}
		}

		// 15.
		if (n >= 5)
		{
			for (int i = 0; i < 4; i++)
			{
				for (int j = 0; j < 2; j++)
				{
					H(t, 16 + (4 * i) + j, 19 + (4 * i) - j, (i & 1) != 0, r);
				}
			}
		}

		// 16.
		if (n == 6)
		{
			for (int i = 0; i < 2; i++)
			{
				for (int j = 0; j < 4; j++)
				{
					B(t, 61 - (i * 8) - j, 34 + (i * 8) + j, 56 - (i * 32) + ((j >> 1) * 64), true);
				}
			}
		}

		// 17.
		for (int i = 0; i < 2; i++)
		{
			H(t, i, 3 - i, false, r);
		}

		// 18.
		if (n >= 3)
		{
			B(t, 6, 5, 32, true);
		}

		// 19.
		if (n >= 4)
		{
			for (int i = 0; i < 2; i++)
			{
				for (int j = 0; j < 2; j++)
				{
					H(t, 8 + (4 * i) + j, 11 + (4 * i) - j, i != 0, r);
				}
			}
		}

		// 20.
		if (n >= 5)
		{
			for (int i = 0; i < 4; i++)
			{
				B(t, 29 - i, 18 + i, 48 + ((i >> 1) * 64), true);
			}
		}

		// 21.
		if (n == 6)
		{
			for (int i = 0; i < 4; i++)
			{
				for (int j = 0; j < 4; j++)
				{
					H(t, 32 + (8 * i) + j, 39 + (8 * i) - j, (i & 1) != 0, r);
				}
			}
		}

		// 22.
		if (n >= 3)
		{
			for (int i = 0; i < 4; i++)
			{
				H(t, i, 7 - i, false, r);
			}
		}

		// 23.
		if (n >= 4)
		{
			for (int i = 0; i < 2; i++)
			{
				B(t, 13 - i, 10 + i, 32, true);
			}
		}

		// 24.
		if (n >= 5)
		{
			for (int i = 0; i < 2; i++)
			{
				for (int j = 0; j < 4; j++)
				{
					H(t, 16 + (i * 8) + j, 23 + (i * 8) - j, i != 0, r);
				}
			}
		}

		// 25.
		if (n == 6)
		{
			for (int i = 0; i < 8; i++)
			{
				B(t, 59 - i, 36 + i, i < 4 ? 48 : 112, true);
			}
		}

		// 26.
		if (n >= 4)
		{
			for (int i = 0; i < 8; i++)
			{
				H(t, i, 15 - i, false, r);
			}
		}

		// 27.
		if (n >= 5)
		{
			for (int i = 0; i < 4; i++)
			{
				B(t, 27 - i, 20 + i, 32, true);
			}
		}

		// 28.
		if (n == 6)
		{
			for (int i = 0; i < 8; i++)
			{
				H(t, 32 + i, 47 - i, false, r);
				H(t, 48 + i, 63 - i, true, r);
			}
		}

		// 29.
		if (n >= 5)
		{
			for (int i = 0; i < 16; i++)
			{
				H(t, i, 31 - i, false, r);
			}
		}

		// 30.
		if (n == 6)
		{
			for (int i = 0; i < 8; i++)
			{
				B(t, 55 - i, 40 + i, 32, true);
			}
		}

		// 31.
		if (n == 6)
		{
			for (int i = 0; i < 32; i++)
			{
				H(t, i, 63 - i, false, r);
			}
		}
	}

	/// <summary>7.13.2.4 inverse ADST input array permutation process (3 &lt;= n &lt;= 4).</summary>
	/// <param name="t">T.</param>
	/// <param name="copyT">The scratch of the permutations (copyT).</param>
	/// <param name="n">The base 2 logarithm of the length.</param>
	private static void AdstInputPermutation(int[] t, int[] copyT, int n)
	{
		int n0 = 1 << n;
		Array.Copy(t, copyT, n0);
		for (int i = 0; i < n0; i++)
		{
			int idx = (i & 1) != 0 ? i - 1 : n0 - i - 1;
			t[i] = copyT[idx];
		}
	}

	/// <summary>7.13.2.5 inverse ADST output array permutation process (3 &lt;= n &lt;= 4).</summary>
	/// <param name="t">T.</param>
	/// <param name="copyT">The scratch of the permutations (copyT).</param>
	/// <param name="n">The base 2 logarithm of the length.</param>
	private static void AdstOutputPermutation(int[] t, int[] copyT, int n)
	{
		int n0 = 1 << n;
		Array.Copy(t, copyT, n0);
		for (int i = 0; i < n0; i++)
		{
			int a = (i >> 3) & 1;
			int b = ((i >> 2) & 1) ^ ((i >> 3) & 1);
			int c = ((i >> 1) & 1) ^ ((i >> 2) & 1);
			int d = (i & 1) ^ ((i >> 1) & 1);
			int idx = ((d << 3) | (c << 2) | (b << 1) | a) >> (4 - n);
			t[i] = (i & 1) != 0 ? -copyT[idx] : copyT[idx];
		}
	}

	/// <summary>7.13.2.6 inverse ADST4 process.</summary>
	/// <param name="t">T.</param>
	private static void InverseAdst4(int[] t)
	{
		long t0 = t[0], t1 = t[1], t2 = t[2], t3 = t[3];
		long s0 = Av1Const.SINPI_1_9 * t0;
		long s1 = Av1Const.SINPI_2_9 * t0;
		long s2 = Av1Const.SINPI_3_9 * t1;
		long s3 = Av1Const.SINPI_4_9 * t2;
		long s4 = Av1Const.SINPI_1_9 * t2;
		long s5 = Av1Const.SINPI_2_9 * t3;
		long s6 = Av1Const.SINPI_4_9 * t3;
		long a7 = t0 - t2;
		long b7 = a7 + t3;

		s0 += s3;
		s1 -= s4;
		s3 = s2;
		s2 = Av1Const.SINPI_3_9 * b7;

		s0 += s5;
		s1 -= s6;

		long x0 = s0 + s3;
		long x1 = s1 + s3;
		long x2 = s2;
		long x3 = s0 + s1;

		x3 -= s3;

		t[0] = (int)Round2(x0, 12);
		t[1] = (int)Round2(x1, 12);
		t[2] = (int)Round2(x2, 12);
		t[3] = (int)Round2(x3, 12);
	}

	/// <summary>7.13.2.7 inverse ADST8 process.</summary>
	/// <param name="t">T.</param>
	/// <param name="copyT">The scratch of the permutations (copyT).</param>
	/// <param name="r">The intermediate clamping range.</param>
	private static void InverseAdst8(int[] t, int[] copyT, int r)
	{
		AdstInputPermutation(t, copyT, 3);
		for (int i = 0; i < 4; i++)
		{
			B(t, 2 * i, (2 * i) + 1, 60 - (16 * i), true);
		}

		for (int i = 0; i < 4; i++)
		{
			H(t, i, 4 + i, false, r);
		}

		for (int i = 0; i < 2; i++)
		{
			B(t, 4 + (3 * i), 5 + i, 48 - (32 * i), true);
		}

		for (int i = 0; i < 2; i++)
		{
			for (int j = 0; j < 2; j++)
			{
				H(t, (4 * j) + i, 2 + (4 * j) + i, false, r);
			}
		}

		for (int i = 0; i < 2; i++)
		{
			B(t, 2 + (4 * i), 3 + (4 * i), 32, true);
		}

		AdstOutputPermutation(t, copyT, 3);
	}

	/// <summary>7.13.2.8 inverse ADST16 process.</summary>
	/// <param name="t">T.</param>
	/// <param name="copyT">The scratch of the permutations (copyT).</param>
	/// <param name="r">The intermediate clamping range.</param>
	private static void InverseAdst16(int[] t, int[] copyT, int r)
	{
		AdstInputPermutation(t, copyT, 4);
		for (int i = 0; i < 8; i++)
		{
			B(t, 2 * i, (2 * i) + 1, 62 - (8 * i), true);
		}

		for (int i = 0; i < 8; i++)
		{
			H(t, i, 8 + i, false, r);
		}

		for (int i = 0; i < 2; i++)
		{
			B(t, 8 + (2 * i), 9 + (2 * i), 56 - (32 * i), true);
			B(t, 13 + (2 * i), 12 + (2 * i), 8 + (32 * i), true);
		}

		for (int i = 0; i < 4; i++)
		{
			for (int j = 0; j < 2; j++)
			{
				H(t, (8 * j) + i, 4 + (8 * j) + i, false, r);
			}
		}

		for (int i = 0; i < 2; i++)
		{
			for (int j = 0; j < 2; j++)
			{
				B(t, 4 + (8 * j) + (3 * i), 5 + (8 * j) + i, 48 - (32 * i), true);
			}
		}

		for (int i = 0; i < 2; i++)
		{
			for (int j = 0; j < 4; j++)
			{
				H(t, (4 * j) + i, 2 + (4 * j) + i, false, r);
			}
		}

		for (int i = 0; i < 4; i++)
		{
			B(t, 2 + (4 * i), 3 + (4 * i), 32, true);
		}

		AdstOutputPermutation(t, copyT, 4);
	}

	/// <summary>7.13.2.9 inverse ADST process on T of length 2^n (2 &lt;= n &lt;= 4).</summary>
	/// <param name="t">T.</param>
	/// <param name="copyT">The scratch of the permutations (copyT).</param>
	/// <param name="n">The base 2 logarithm of the length.</param>
	/// <param name="r">The intermediate clamping range.</param>
	private static void InverseAdst(int[] t, int[] copyT, int n, int r)
	{
		if (n == 2)
		{
			InverseAdst4(t);
		}
		else if (n == 3)
		{
			InverseAdst8(t, copyT, r);
		}
		else
		{
			InverseAdst16(t, copyT, r);
		}
	}

	/// <summary>7.13.2.10 inverse Walsh-Hadamard transform process on T of length 4.</summary>
	/// <param name="t">T.</param>
	/// <param name="shift">The pre-scaling shift.</param>
	private static void InverseWht(int[] t, int shift)
	{
		int a = t[0] >> shift;
		int c = t[1] >> shift;
		int d = t[2] >> shift;
		int b = t[3] >> shift;
		a += c;
		d -= b;
		int e = (a - d) >> 1;
		b = e - b;
		c = e - c;
		a -= b;
		d += c;
		t[0] = a;
		t[1] = b;
		t[2] = c;
		t[3] = d;
	}

	/// <summary>7.13.2.11-15 inverse identity transform process on T of length 2^n (2 &lt;= n &lt;= 5).</summary>
	/// <param name="t">T.</param>
	/// <param name="n">The base 2 logarithm of the length.</param>
	private static void InverseIdentity(int[] t, int n)
	{
		switch (n)
		{
			case 2:
				// 7.13.2.11: T[ i ] = Round2( T[ i ] * 5793, 12 ).
				for (int i = 0; i < 4; i++)
				{
					t[i] = (int)Round2(t[i] * 5793L, 12);
				}

				break;
			case 3:
				// 7.13.2.12: T[ i ] = T[ i ] * 2.
				for (int i = 0; i < 8; i++)
				{
					t[i] *= 2;
				}

				break;
			case 4:
				// 7.13.2.13: T[ i ] = Round2( T[ i ] * 11586, 12 ).
				for (int i = 0; i < 16; i++)
				{
					t[i] = (int)Round2(t[i] * 11586L, 12);
				}

				break;
			default:
				// 7.13.2.14: T[ i ] = T[ i ] * 4.
				for (int i = 0; i < 32; i++)
				{
					t[i] *= 4;
				}

				break;
		}
	}

	/// <summary>The per-thread scratch arrays.</summary>
	private sealed class Scratch
	{
		/// <summary>Gets the array T of the 1D transforms.</summary>
		public int[] T { get; } = new int[64];

		/// <summary>Gets copyT of the permutations.</summary>
		public int[] CopyT { get; } = new int[64];
	}
}
