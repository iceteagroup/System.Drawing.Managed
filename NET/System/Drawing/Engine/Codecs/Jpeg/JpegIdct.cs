// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Runtime.CompilerServices;
#if NET
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
#endif

namespace System.Drawing.Engine.Codecs.Jpeg;

/// <summary>
/// The 8×8 inverse DCT of T.81 A.3.3, computed with the Arai-Agui-Nakajima factorization (Pennebaker and Mitchell,
/// "JPEG Still Image Data Compression Standard", section 4.3.5) in single precision. The AAN output scale factors are
/// folded into the dequantization table (<see cref="PrepareDequantization"/>), so a block costs 5 multiplications
/// and 29 additions per 1-D pass. With AVX2 the 8 columns (then rows) are transformed at once; the 128-bit path
/// (ARM64) does the same on row halves. All paths give the same samples.
/// </summary>
internal static class JpegIdct
{
	private const float C2x = 1.414213562f;   // 2 cos(pi/4)
	private const float C6x = 1.847759065f;   // 2 cos(pi/8)
	private const float C26 = 1.082392200f;   // 2 (cos(pi/8) - cos(3pi/8))
	private const float C62 = 2.613125930f;   // 2 (cos(pi/8) + cos(3pi/8))

	/// <summary>
	/// Returns the dequantization table for <see cref="Transform"/>: each quantizer multiplied by the AAN scale factors
	/// s(u) s(v) / 8, with s(0) = 1 and s(k) = √2 cos(kπ/16). The array is pinned, so callers may keep a pointer to it.
	/// </summary>
	/// <param name="quantization">The 64 quantizers in natural order.</param>
	/// <param name="pins">The pins of the decode, which keep the table at its address.</param>
	/// <returns>A pinned array of 64 floats.</returns>
	public static float[] PrepareDequantization(ReadOnlySpan<ushort> quantization, ArrayPins pins)
	{
		Span<double> scale = stackalloc double[8];
		scale[0] = 1;
		for (int k = 1; k < 8; k++)
		{
			scale[k] = Math.Sqrt(2) * Math.Cos(k * Math.PI / 16);
		}

		float[] result = pins.Allocate<float>(64);
		for (int u = 0; u < 8; u++)
		{
			for (int v = 0; v < 8; v++)
			{
				result[(u * 8) + v] = (float)(quantization[(u * 8) + v] * scale[u] * scale[v] / 8);
			}
		}

		return result;
	}

	/// <summary>Dequantizes and inverse-transforms one block, writing level-shifted, clamped samples.</summary>
	/// <param name="coefficients">The 64 quantized coefficients in natural order.</param>
	/// <param name="dequantization">The table from <see cref="PrepareDequantization"/>.</param>
	/// <param name="output">The first sample of the 8×8 destination.</param>
	/// <param name="stride">The distance between destination rows.</param>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static unsafe void Transform(short* coefficients, float* dequantization, byte* output, int stride)
	{
#if NET
		if (SimdMath.UseAvx2)
		{
			TransformAvx2(coefficients, dequantization, output, stride);
		}
		else if (SimdMath.UseVector128Basic)
		{
			TransformVector128(coefficients, dequantization, output, stride);
		}
		else
#endif
		{
			TransformScalar(coefficients, dequantization, output, stride);
		}
	}

	/// <summary>Writes a flat block for a block whose only nonzero coefficient is the DC one.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static unsafe void TransformDcOnly(short dc, float dequantization, byte* output, int stride)
	{
		byte value = Clamp(ScalarMath.RoundToEven((dc * dequantization) + 128f));
		ulong pattern = value * 0x0101010101010101UL;
		for (int y = 0; y < 8; y++)
		{
			*(ulong*)(output + (y * stride)) = pattern;
		}
	}

	/// <summary>The portable implementation (also the reference for the vector one).</summary>
	/// <remarks>
	/// Each 1-D pass reads its eight inputs into locals and writes its eight outputs once, so that the compilers keep
	/// the values in registers (Mono does not when the pass works through references into the block).
	/// </remarks>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	[SkipLocalsInit]
	public static unsafe void TransformScalar(short* coefficients, float* dequantization, byte* output, int stride)
	{
		float* work = stackalloc float[64];

		// Columns, dequantized on the way in.
		for (int x = 0; x < 8; x++)
		{
			short* c = coefficients + x;
			float* q = dequantization + x;
			Idct1D(
				c[0] * q[0],
				c[8] * q[8],
				c[16] * q[16],
				c[24] * q[24],
				c[32] * q[32],
				c[40] * q[40],
				c[48] * q[48],
				c[56] * q[56],
				work + x,
				8);
		}

		// Rows.
		for (int y = 0; y < 8; y++)
		{
			float* p = work + (y * 8);
			Idct1D(p[0], p[1], p[2], p[3], p[4], p[5], p[6], p[7], p, 1);
			byte* o = output + (y * stride);
			for (int x = 0; x < 8; x++)
			{
				o[x] = Clamp(ScalarMath.RoundToEven(p[x] + 128f));
			}
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static byte Clamp(float value) => value <= 0 ? (byte)0 : value >= 255 ? (byte)255 : (byte)value;

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static unsafe void Idct1D(float d0, float d1, float d2, float d3, float d4, float d5, float d6, float d7, float* output, int step)
	{
		// Even part.
		float t10 = d0 + d4;
		float t11 = d0 - d4;
		float t13 = d2 + d6;
		float t12 = ((d2 - d6) * C2x) - t13;
		float e0 = t10 + t13;
		float e3 = t10 - t13;
		float e1 = t11 + t12;
		float e2 = t11 - t12;

		// Odd part.
		float z13 = d5 + d3;
		float z10 = d5 - d3;
		float z11 = d1 + d7;
		float z12 = d1 - d7;
		float o7 = z11 + z13;
		float s11 = (z11 - z13) * C2x;
		float z5 = (z10 + z12) * C6x;
		float s10 = (z12 * C26) - z5;
		float s12 = z5 - (z10 * C62);
		float o6 = s12 - o7;
		float o5 = s11 - o6;
		float o4 = s10 + o5;

		output[0] = e0 + o7;
		output[7 * step] = e0 - o7;
		output[step] = e1 + o6;
		output[6 * step] = e1 - o6;
		output[2 * step] = e2 + o5;
		output[5 * step] = e2 - o5;
		output[4 * step] = e3 + o4;
		output[3 * step] = e3 - o4;
	}

#if NET
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void Idct1D(
		ref Vector256<float> d0,
		ref Vector256<float> d1,
		ref Vector256<float> d2,
		ref Vector256<float> d3,
		ref Vector256<float> d4,
		ref Vector256<float> d5,
		ref Vector256<float> d6,
		ref Vector256<float> d7)
	{
		Vector256<float> c2x = Vector256.Create(C2x);

		Vector256<float> t10 = d0 + d4;
		Vector256<float> t11 = d0 - d4;
		Vector256<float> t13 = d2 + d6;
		Vector256<float> t12 = ((d2 - d6) * c2x) - t13;
		Vector256<float> e0 = t10 + t13;
		Vector256<float> e3 = t10 - t13;
		Vector256<float> e1 = t11 + t12;
		Vector256<float> e2 = t11 - t12;

		Vector256<float> z13 = d5 + d3;
		Vector256<float> z10 = d5 - d3;
		Vector256<float> z11 = d1 + d7;
		Vector256<float> z12 = d1 - d7;
		Vector256<float> o7 = z11 + z13;
		Vector256<float> s11 = (z11 - z13) * c2x;
		Vector256<float> z5 = (z10 + z12) * Vector256.Create(C6x);
		Vector256<float> s10 = (z12 * Vector256.Create(C26)) - z5;
		Vector256<float> s12 = z5 - (z10 * Vector256.Create(C62));
		Vector256<float> o6 = s12 - o7;
		Vector256<float> o5 = s11 - o6;
		Vector256<float> o4 = s10 + o5;

		d0 = e0 + o7;
		d7 = e0 - o7;
		d1 = e1 + o6;
		d6 = e1 - o6;
		d2 = e2 + o5;
		d5 = e2 - o5;
		d4 = e3 + o4;
		d3 = e3 - o4;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void Idct1D(
		ref Vector128<float> d0,
		ref Vector128<float> d1,
		ref Vector128<float> d2,
		ref Vector128<float> d3,
		ref Vector128<float> d4,
		ref Vector128<float> d5,
		ref Vector128<float> d6,
		ref Vector128<float> d7)
	{
		Vector128<float> c2x = Vector128.Create(C2x);

		Vector128<float> t10 = d0 + d4;
		Vector128<float> t11 = d0 - d4;
		Vector128<float> t13 = d2 + d6;
		Vector128<float> t12 = ((d2 - d6) * c2x) - t13;
		Vector128<float> e0 = t10 + t13;
		Vector128<float> e3 = t10 - t13;
		Vector128<float> e1 = t11 + t12;
		Vector128<float> e2 = t11 - t12;

		Vector128<float> z13 = d5 + d3;
		Vector128<float> z10 = d5 - d3;
		Vector128<float> z11 = d1 + d7;
		Vector128<float> z12 = d1 - d7;
		Vector128<float> o7 = z11 + z13;
		Vector128<float> s11 = (z11 - z13) * c2x;
		Vector128<float> z5 = (z10 + z12) * Vector128.Create(C6x);
		Vector128<float> s10 = (z12 * Vector128.Create(C26)) - z5;
		Vector128<float> s12 = z5 - (z10 * Vector128.Create(C62));
		Vector128<float> o6 = s12 - o7;
		Vector128<float> o5 = s11 - o6;
		Vector128<float> o4 = s10 + o5;

		d0 = e0 + o7;
		d7 = e0 - o7;
		d1 = e1 + o6;
		d6 = e1 - o6;
		d2 = e2 + o5;
		d5 = e2 - o5;
		d4 = e3 + o4;
		d3 = e3 - o4;
	}

	/// <summary>
	/// The 128-bit kernel (ARM64 AdvSimd, x86 without AVX2, and Mono's basic level): rows in two halves, columns 0-3 in
	/// l, 4-7 in r.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static unsafe void TransformVector128(short* c, float* q, byte* output, int stride)
	{
		Vector128<float> l0 = Load(c, q), r0 = Load(c + 4, q + 4);
		Vector128<float> l1 = Load(c + 8, q + 8), r1 = Load(c + 12, q + 12);
		Vector128<float> l2 = Load(c + 16, q + 16), r2 = Load(c + 20, q + 20);
		Vector128<float> l3 = Load(c + 24, q + 24), r3 = Load(c + 28, q + 28);
		Vector128<float> l4 = Load(c + 32, q + 32), r4 = Load(c + 36, q + 36);
		Vector128<float> l5 = Load(c + 40, q + 40), r5 = Load(c + 44, q + 44);
		Vector128<float> l6 = Load(c + 48, q + 48), r6 = Load(c + 52, q + 52);
		Vector128<float> l7 = Load(c + 56, q + 56), r7 = Load(c + 60, q + 60);

		Idct1D(ref l0, ref l1, ref l2, ref l3, ref l4, ref l5, ref l6, ref l7);
		Idct1D(ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
		JpegForwardDct.Transpose(ref l0, ref l1, ref l2, ref l3, ref l4, ref l5, ref l6, ref l7, ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
		Idct1D(ref l0, ref l1, ref l2, ref l3, ref l4, ref l5, ref l6, ref l7);
		Idct1D(ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
		JpegForwardDct.Transpose(ref l0, ref l1, ref l2, ref l3, ref l4, ref l5, ref l6, ref l7, ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);

		StoreRow(l0, r0, output);
		StoreRow(l1, r1, output + stride);
		StoreRow(l2, r2, output + (2 * stride));
		StoreRow(l3, r3, output + (3 * stride));
		StoreRow(l4, r4, output + (4 * stride));
		StoreRow(l5, r5, output + (5 * stride));
		StoreRow(l6, r6, output + (6 * stride));
		StoreRow(l7, r7, output + (7 * stride));
	}

	/// <summary>
	/// Loads 4 coefficients as floats, dequantized: widened in the vector, or (the basic level, Mono, which widens
	/// element by element) converted one by one.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static unsafe Vector128<float> Load(short* c, float* q) =>
		(SimdMath.UseVector128
			? Vector128.ConvertToSingle(Vector128.WidenLower(Vector128.CreateScalar(*(long*)c).AsInt16()))
			: Vector128.Create((float)c[0], c[1], c[2], c[3])) * Vector128.Load(q);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static unsafe void StoreRow(Vector128<float> left, Vector128<float> right, byte* destination)
	{
		// Level shift, clamp, round to nearest (even): the same bytes as rounding first and saturating after.
		Vector128<float> bias = Vector128.Create(128f);
		Vector128<float> max = Vector128.Create(255f);
		Vector128<int> a = SimdMath.RoundToInt32(Vector128.Min(Vector128.Max(left + bias, Vector128<float>.Zero), max));
		Vector128<int> b = SimdMath.RoundToInt32(Vector128.Min(Vector128.Max(right + bias, Vector128<float>.Zero), max));
		if (!SimdMath.UseVector128)
		{
			// The basic level (Mono narrows element by element): the eight bytes one by one.
			destination[0] = (byte)a.GetElement(0);
			destination[1] = (byte)a.GetElement(1);
			destination[2] = (byte)a.GetElement(2);
			destination[3] = (byte)a.GetElement(3);
			destination[4] = (byte)b.GetElement(0);
			destination[5] = (byte)b.GetElement(1);
			destination[6] = (byte)b.GetElement(2);
			destination[7] = (byte)b.GetElement(3);
			return;
		}

		Vector128<ushort> s = Vector128.Narrow(a, b).AsUInt16();
		*(ulong*)destination = Vector128.Narrow(s, s).AsUInt64().ToScalar();
	}

	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static unsafe void TransformAvx2(short* c, float* q, byte* output, int stride)
	{
		Vector256<float> r0 = Avx.ConvertToVector256Single(Avx2.ConvertToVector256Int32(c)) * Avx.LoadVector256(q);
		Vector256<float> r1 = Avx.ConvertToVector256Single(Avx2.ConvertToVector256Int32(c + 8)) * Avx.LoadVector256(q + 8);
		Vector256<float> r2 = Avx.ConvertToVector256Single(Avx2.ConvertToVector256Int32(c + 16)) * Avx.LoadVector256(q + 16);
		Vector256<float> r3 = Avx.ConvertToVector256Single(Avx2.ConvertToVector256Int32(c + 24)) * Avx.LoadVector256(q + 24);
		Vector256<float> r4 = Avx.ConvertToVector256Single(Avx2.ConvertToVector256Int32(c + 32)) * Avx.LoadVector256(q + 32);
		Vector256<float> r5 = Avx.ConvertToVector256Single(Avx2.ConvertToVector256Int32(c + 40)) * Avx.LoadVector256(q + 40);
		Vector256<float> r6 = Avx.ConvertToVector256Single(Avx2.ConvertToVector256Int32(c + 48)) * Avx.LoadVector256(q + 48);
		Vector256<float> r7 = Avx.ConvertToVector256Single(Avx2.ConvertToVector256Int32(c + 56)) * Avx.LoadVector256(q + 56);

		// Columns (every lane is one column), then transpose, rows, transpose back.
		Idct1D(ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
		Transpose(ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
		Idct1D(ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
		Transpose(ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);

		Vector256<float> bias = Vector256.Create(128f);
		StoreRow(r0 + bias, output);
		StoreRow(r1 + bias, output + stride);
		StoreRow(r2 + bias, output + (2 * stride));
		StoreRow(r3 + bias, output + (3 * stride));
		StoreRow(r4 + bias, output + (4 * stride));
		StoreRow(r5 + bias, output + (5 * stride));
		StoreRow(r6 + bias, output + (6 * stride));
		StoreRow(r7 + bias, output + (7 * stride));
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static unsafe void StoreRow(Vector256<float> row, byte* destination)
	{
		// Round to nearest (even), saturate to 16 then to unsigned 8 bits.
		Vector256<int> i = Avx.ConvertToVector256Int32(row);
		Vector128<short> s = Sse2.PackSignedSaturate(i.GetLower(), i.GetUpper());
		Vector128<byte> b = Sse2.PackUnsignedSaturate(s, s);
		*(ulong*)destination = b.AsUInt64().ToScalar();
	}

	/// <summary>Transposes an 8×8 matrix held as 8 row vectors.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal static void Transpose(
		ref Vector256<float> r0,
		ref Vector256<float> r1,
		ref Vector256<float> r2,
		ref Vector256<float> r3,
		ref Vector256<float> r4,
		ref Vector256<float> r5,
		ref Vector256<float> r6,
		ref Vector256<float> r7)
	{
		Vector256<float> t0 = Avx.UnpackLow(r0, r1);
		Vector256<float> t1 = Avx.UnpackHigh(r0, r1);
		Vector256<float> t2 = Avx.UnpackLow(r2, r3);
		Vector256<float> t3 = Avx.UnpackHigh(r2, r3);
		Vector256<float> t4 = Avx.UnpackLow(r4, r5);
		Vector256<float> t5 = Avx.UnpackHigh(r4, r5);
		Vector256<float> t6 = Avx.UnpackLow(r6, r7);
		Vector256<float> t7 = Avx.UnpackHigh(r6, r7);

		Vector256<float> u0 = Avx.Shuffle(t0, t2, 0x44);
		Vector256<float> u1 = Avx.Shuffle(t0, t2, 0xEE);
		Vector256<float> u2 = Avx.Shuffle(t1, t3, 0x44);
		Vector256<float> u3 = Avx.Shuffle(t1, t3, 0xEE);
		Vector256<float> u4 = Avx.Shuffle(t4, t6, 0x44);
		Vector256<float> u5 = Avx.Shuffle(t4, t6, 0xEE);
		Vector256<float> u6 = Avx.Shuffle(t5, t7, 0x44);
		Vector256<float> u7 = Avx.Shuffle(t5, t7, 0xEE);

		r0 = Avx.Permute2x128(u0, u4, 0x20);
		r1 = Avx.Permute2x128(u1, u5, 0x20);
		r2 = Avx.Permute2x128(u2, u6, 0x20);
		r3 = Avx.Permute2x128(u3, u7, 0x20);
		r4 = Avx.Permute2x128(u0, u4, 0x31);
		r5 = Avx.Permute2x128(u1, u5, 0x31);
		r6 = Avx.Permute2x128(u2, u6, 0x31);
		r7 = Avx.Permute2x128(u3, u7, 0x31);
	}
#endif
}
