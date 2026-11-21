// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>
/// The VP8 inverse transforms (RFC 6386 section 14: 4×4 inverse DCT and inverse Walsh-Hadamard transform, bit exact)
/// and the matching forward transforms used by the encoder.
/// </summary>
[SkipLocalsInit]
internal static class Vp8Transforms
{
	private const int CosPi8Sqrt2Minus1 = 20091;
	private const int SinPi8Sqrt2 = 35468;

	/// <summary>
	/// Inverse DCT of one block of 16 dequantized coefficients (raster order) added to the 4×4 prediction at
	/// <paramref name="offset"/> with saturation (RFC 6386 sections 14.4 and 14.5).
	/// </summary>
	/// <param name="coefficients">The 16 coefficients.</param>
	/// <param name="pixels">The plane.</param>
	/// <param name="offset">The offset of the block's top-left pixel.</param>
	/// <param name="stride">The plane stride.</param>
	public static void InverseDctAdd(ReadOnlySpan<short> coefficients, byte[] pixels, int offset, int stride)
	{
		Span<short> temp = stackalloc short[16];

		// Vertical pass (columns), then horizontal pass (rows); intermediates are 16-bit like the reference.
		for (int i = 0; i < 4; i++)
		{
			int i0 = coefficients[i];
			int i4 = coefficients[4 + i];
			int i8 = coefficients[8 + i];
			int i12 = coefficients[12 + i];
			int a1 = i0 + i8;
			int b1 = i0 - i8;
			int c1 = ((i4 * SinPi8Sqrt2) >> 16) - (i12 + ((i12 * CosPi8Sqrt2Minus1) >> 16));
			int d1 = i4 + ((i4 * CosPi8Sqrt2Minus1) >> 16) + ((i12 * SinPi8Sqrt2) >> 16);
			temp[i] = (short)(a1 + d1);
			temp[12 + i] = (short)(a1 - d1);
			temp[4 + i] = (short)(b1 + c1);
			temp[8 + i] = (short)(b1 - c1);
		}

		for (int r = 0; r < 4; r++)
		{
			int t0 = temp[r * 4];
			int t1 = temp[(r * 4) + 1];
			int t2 = temp[(r * 4) + 2];
			int t3 = temp[(r * 4) + 3];
			int a1 = t0 + t2;
			int b1 = t0 - t2;
			int c1 = ((t1 * SinPi8Sqrt2) >> 16) - (t3 + ((t3 * CosPi8Sqrt2Minus1) >> 16));
			int d1 = t1 + ((t1 * CosPi8Sqrt2Minus1) >> 16) + ((t3 * SinPi8Sqrt2) >> 16);
			int p = offset + (r * stride);
			pixels[p] = Clamp255(pixels[p] + (short)((a1 + d1 + 4) >> 3));
			pixels[p + 3] = Clamp255(pixels[p + 3] + (short)((a1 - d1 + 4) >> 3));
			pixels[p + 1] = Clamp255(pixels[p + 1] + (short)((b1 + c1 + 4) >> 3));
			pixels[p + 2] = Clamp255(pixels[p + 2] + (short)((b1 - c1 + 4) >> 3));
		}
	}

	/// <summary>Adds the inverse DCT of a block whose only non-zero coefficient is the DC.</summary>
	/// <param name="dc">The dequantized DC coefficient.</param>
	/// <param name="pixels">The plane.</param>
	/// <param name="offset">The offset of the block's top-left pixel.</param>
	/// <param name="stride">The plane stride.</param>
	public static void InverseDcAdd(int dc, byte[] pixels, int offset, int stride)
	{
		int add = (short)((dc + 4) >> 3);
		for (int r = 0; r < 4; r++)
		{
			int p = offset + (r * stride);
			pixels[p] = Clamp255(pixels[p] + add);
			pixels[p + 1] = Clamp255(pixels[p + 1] + add);
			pixels[p + 2] = Clamp255(pixels[p + 2] + add);
			pixels[p + 3] = Clamp255(pixels[p + 3] + add);
		}
	}

	/// <summary>
	/// Inverse Walsh-Hadamard transform of the Y2 block (RFC 6386 section 14.3); output <c>n</c> becomes the DC
	/// coefficient of luma block <c>n</c>.
	/// </summary>
	/// <param name="input">The 16 dequantized Y2 coefficients.</param>
	/// <param name="output">The 16 DC values.</param>
	public static void InverseWalsh(ReadOnlySpan<short> input, Span<short> output)
	{
		Span<int> temp = stackalloc int[16];
		for (int i = 0; i < 4; i++)
		{
			int a1 = input[i] + input[12 + i];
			int b1 = input[4 + i] + input[8 + i];
			int c1 = input[4 + i] - input[8 + i];
			int d1 = input[i] - input[12 + i];
			temp[i] = (short)(a1 + b1);
			temp[4 + i] = (short)(c1 + d1);
			temp[8 + i] = (short)(a1 - b1);
			temp[12 + i] = (short)(d1 - c1);
		}

		for (int i = 0; i < 4; i++)
		{
			int a1 = temp[(4 * i) + 0] + temp[(4 * i) + 3];
			int b1 = temp[(4 * i) + 1] + temp[(4 * i) + 2];
			int c1 = temp[(4 * i) + 1] - temp[(4 * i) + 2];
			int d1 = temp[(4 * i) + 0] - temp[(4 * i) + 3];
			output[(4 * i) + 0] = (short)((a1 + b1 + 3) >> 3);
			output[(4 * i) + 1] = (short)((c1 + d1 + 3) >> 3);
			output[(4 * i) + 2] = (short)((a1 - b1 + 3) >> 3);
			output[(4 * i) + 3] = (short)((d1 - c1 + 3) >> 3);
		}
	}

	/// <summary>
	/// Forward 4×4 DCT of the difference between a source block and its prediction, scaled to match
	/// <see cref="InverseDctAdd"/> (twice the orthonormal DCT-II): coefficients in raster order.
	/// </summary>
	/// <param name="source">The source plane.</param>
	/// <param name="sourceOffset">The offset of the source block.</param>
	/// <param name="sourceStride">The source stride.</param>
	/// <param name="prediction">The prediction plane.</param>
	/// <param name="predictionOffset">The offset of the prediction block.</param>
	/// <param name="predictionStride">The prediction stride.</param>
	/// <param name="output">The 16 coefficients.</param>
	public static void ForwardDct(byte[] source, int sourceOffset, int sourceStride, byte[] prediction, int predictionOffset, int predictionStride, Span<int> output)
	{
		// Orthonormal 1-D DCT-II: X(k) = c(k) * sum x(n) cos((2n+1)k pi / 8), c(0) = 1/2, c(k) = 1/sqrt(2), with the
		// factors c(k) cos(...) in 1/4096 units. Two passes give the orthonormal 2-D DCT times 2^24; VP8 coefficients
		// are twice the orthonormal ones, hence the final shift by 23.
		const int C0 = 2048;  // 0.5 * 4096
		const int C1 = 2676;  // cos(pi/8) / sqrt(2) * 4096
		const int C2 = 2048;  // cos(2pi/8) / sqrt(2) * 4096
		const int C3 = 1108;  // cos(3pi/8) / sqrt(2) * 4096
		Span<int> temp = stackalloc int[16];
		for (int r = 0; r < 4; r++)
		{
			int s = sourceOffset + (r * sourceStride);
			int p = predictionOffset + (r * predictionStride);
			int x0 = source[s] - prediction[p];
			int x1 = source[s + 1] - prediction[p + 1];
			int x2 = source[s + 2] - prediction[p + 2];
			int x3 = source[s + 3] - prediction[p + 3];
			int a = x0 + x3;
			int b = x1 + x2;
			int c = x1 - x2;
			int d = x0 - x3;
			temp[(r * 4) + 0] = (a + b) * C0;
			temp[(r * 4) + 2] = (a - b) * C2;
			temp[(r * 4) + 1] = (d * C1) + (c * C3);
			temp[(r * 4) + 3] = (d * C3) - (c * C1);
		}

		for (int i = 0; i < 4; i++)
		{
			long a = (long)temp[i] + temp[12 + i];
			long b = (long)temp[4 + i] + temp[8 + i];
			long c = (long)temp[4 + i] - temp[8 + i];
			long d = (long)temp[i] - temp[12 + i];

			output[i] = Round((a + b) * C0, 23);
			output[8 + i] = Round((a - b) * C2, 23);
			output[4 + i] = Round((d * C1) + (c * C3), 23);
			output[12 + i] = Round((d * C3) - (c * C1), 23);
		}
	}

	/// <summary>Forward Walsh-Hadamard transform of the 16 luma DC coefficients, the inverse of <see cref="InverseWalsh"/>.</summary>
	/// <param name="input">The 16 DC coefficients (block order).</param>
	/// <param name="output">The 16 Y2 coefficients (raster order).</param>
	public static void ForwardWalsh(ReadOnlySpan<int> input, Span<int> output)
	{
		Span<int> temp = stackalloc int[16];
		for (int r = 0; r < 4; r++)
		{
			int i0 = input[(r * 4) + 0];
			int i1 = input[(r * 4) + 1];
			int i2 = input[(r * 4) + 2];
			int i3 = input[(r * 4) + 3];

			// Rows of the matrix used by the inverse: (+ + + +), (+ + - -), (+ - - +), (+ - + -); transposed here.
			temp[(r * 4) + 0] = i0 + i1 + i2 + i3;
			temp[(r * 4) + 1] = i0 + i1 - i2 - i3;
			temp[(r * 4) + 2] = i0 - i1 - i2 + i3;
			temp[(r * 4) + 3] = i0 - i1 + i2 - i3;
		}

		for (int c = 0; c < 4; c++)
		{
			int t0 = temp[c];
			int t1 = temp[4 + c];
			int t2 = temp[8 + c];
			int t3 = temp[12 + c];
			output[c] = Half(t0 + t1 + t2 + t3);
			output[4 + c] = Half(t0 + t1 - t2 - t3);
			output[8 + c] = Half(t0 - t1 - t2 + t3);
			output[12 + c] = Half(t0 - t1 + t2 - t3);
		}
	}

	/// <summary>Saturates to 0-255.</summary>
	/// <param name="v">The value.</param>
	/// <returns>The byte.</returns>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static byte Clamp255(int v) => (uint)v <= 255 ? (byte)v : v < 0 ? (byte)0 : (byte)255;

	private static int Half(int v) => v >= 0 ? (v + 1) >> 1 : -((-v + 1) >> 1);

	private static int Round(long v, int shift)
	{
		long half = 1L << (shift - 1);
		return (int)(v >= 0 ? (v + half) >> shift : -((-v + half) >> shift));
	}
}
