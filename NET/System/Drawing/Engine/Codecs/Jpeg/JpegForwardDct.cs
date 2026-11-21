// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
#endif

namespace System.Drawing.Engine.Codecs.Jpeg;

/// <summary>
/// The forward DCT of T.81 A.3.3 computed as two 8×8 matrix products F = M f Mᵀ with
/// M[u, x] = C(u) / 2 · cos((2x + 1) u π / 16), followed by quantization (T.81 A.3.4, rounding half away from zero).
/// With AVX2 each block stays in eight registers: a column pass, a transpose, a row pass and a transpose back. The
/// 128-bit path (ARM64) holds each row in two halves, and the scalar one follows the same order of operations, so the
/// three give the same coefficients.
/// </summary>
internal static class JpegForwardDct
{
	private static readonly float[] Matrix = CreateMatrix();

#if NET
	/// <summary>M[v, y] broadcast to a vector, for the register-resident passes.</summary>
	private static readonly Vector256<float>[] Broadcast = CreateBroadcast();

	/// <summary>M[v, y] broadcast to a 128-bit vector.</summary>
	private static readonly Vector128<float>[] Broadcast128 = CreateBroadcast128();
#endif

	private static float[] CreateMatrix()
	{
		float[] m = new float[64];
		for (int u = 0; u < 8; u++)
		{
			double cu = u == 0 ? 1 / Math.Sqrt(2) : 1;
			for (int x = 0; x < 8; x++)
			{
				m[(u * 8) + x] = (float)(cu / 2 * Math.Cos(((2 * x) + 1) * u * Math.PI / 16));
			}
		}

		return m;
	}

#if NET
	private static Vector256<float>[] CreateBroadcast()
	{
		float[] m = CreateMatrix();
		var result = new Vector256<float>[64];
		for (int i = 0; i < 64; i++)
		{
			result[i] = Vector256.Create(m[i]);
		}

		return result;
	}

	private static Vector128<float>[] CreateBroadcast128()
	{
		float[] m = CreateMatrix();
		var result = new Vector128<float>[64];
		for (int i = 0; i < 64; i++)
		{
			result[i] = Vector128.Create(m[i]);
		}

		return result;
	}
#endif

	/// <summary>Transforms and quantizes the blocks of a band into the component's block rows from <paramref name="firstBlockRow"/>.</summary>
	/// <param name="plane">The level-shifted samples of the band (8 × block rows high, 8 × blocks per line wide).</param>
	/// <param name="quantization">The quantizers in natural order.</param>
	/// <param name="component">The component receiving the coefficients.</param>
	/// <param name="firstBlockRow">The first block row of the band.</param>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static unsafe void TransformBand(JpegEncoder.Plane plane, ReadOnlySpan<ushort> quantization, JpegEncoder.EncoderComponent component, int firstBlockRow)
	{
		float* reciprocal = stackalloc float[64];
		for (int i = 0; i < 64; i++)
		{
			reciprocal[i] = 1f / quantization[i];
		}

		int width = plane.Width;
		int bandRows = plane.Height / 8;
#if NET
		int path = SimdMath.UseAvx2 ? 2 : SimdMath.UseVector128Basic ? 1 : 0;
#endif
		fixed (float* samples = plane.Data)
		{
			fixed (short* coefficients = component.Coefficients)
			{
				for (int by = 0; by < bandRows; by++)
				{
					for (int bx = 0; bx < component.BlocksPerLine; bx++)
					{
						float* block = samples + (by * 8 * width) + (bx * 8);
						short* output = coefficients + ((((long)(firstBlockRow + by) * component.BlocksPerLine) + bx) * 64);
#if NET
						if (path == 2)
						{
							TransformAvx2(block, width, reciprocal, output);
						}
						else if (path == 1)
						{
							TransformVector128(block, width, reciprocal, output);
						}
						else
#endif
						{
							TransformScalar(block, width, reciprocal, output);
						}
					}
				}
			}
		}
	}

	/// <summary>F = M f Mᵀ for one level-shifted block (natural order in and out), unquantized.</summary>
	public static unsafe void Transform(ReadOnlySpan<float> block, Span<float> result)
	{
		float* work = stackalloc float[64];
		float[] m = Matrix;
		for (int y = 0; y < 8; y++)
		{
			for (int u = 0; u < 8; u++)
			{
				float sum = 0;
				for (int x = 0; x < 8; x++)
				{
					sum += block[(y * 8) + x] * m[(u * 8) + x];
				}

				work[(y * 8) + u] = sum;
			}
		}

		for (int v = 0; v < 8; v++)
		{
			for (int u = 0; u < 8; u++)
			{
				float sum = 0;
				for (int y = 0; y < 8; y++)
				{
					sum += m[(v * 8) + y] * work[(y * 8) + u];
				}

				result[(v * 8) + u] = sum;
			}
		}
	}

	/// <summary>
	/// The scalar kernel: the operations of <c>TransformAvx2</c> one lane at a time (a vertical pass, then a
	/// horizontal one, each sum in the same pairs), so its coefficients are the same.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static unsafe void TransformScalar(float* block, int stride, float* reciprocal, short* output)
	{
		float* work = stackalloc float[64];
		fixed (float* m = Matrix)
		{
			// work[v, x] = Σy M[v, y] f[y, x].
			for (int v = 0; v < 8; v++)
			{
				for (int x = 0; x < 8; x++)
				{
					work[(v * 8) + x] = Dot(m + (v * 8), block + x, stride);
				}
			}

			// F[v, u] = Σx M[u, x] work[v, x].
			for (int v = 0; v < 8; v++)
			{
				for (int u = 0; u < 8; u++)
				{
					int i = (v * 8) + u;
					output[i] = Quantize(Dot(m + (u * 8), work + (v * 8), 1) * reciprocal[i], i == 0 ? 2047 : 1023);
				}
			}
		}
	}

	/// <summary>Σk m[k] · p[k × step], summed in the pairs of the vector passes.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static unsafe float Dot(float* m, float* p, int step)
	{
		float a = (m[0] * p[0]) + (m[1] * p[step]);
		float b = (m[2] * p[2 * step]) + (m[3] * p[3 * step]);
		float c = (m[4] * p[4 * step]) + (m[5] * p[5 * step]);
		float d = (m[6] * p[6 * step]) + (m[7] * p[7 * step]);
		return (a + b) + (c + d);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static short Quantize(float value, int limit)
	{
		int q = (int)(value + (value >= 0 ? 0.5f : -0.5f));
		return (short)MathCompat.Clamp(q, -limit, limit);
	}

#if NET
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static unsafe void TransformAvx2(float* block, int stride, float* reciprocal, short* output)
	{
		Vector256<float> r0 = Avx.LoadVector256(block);
		Vector256<float> r1 = Avx.LoadVector256(block + stride);
		Vector256<float> r2 = Avx.LoadVector256(block + (2 * stride));
		Vector256<float> r3 = Avx.LoadVector256(block + (3 * stride));
		Vector256<float> r4 = Avx.LoadVector256(block + (4 * stride));
		Vector256<float> r5 = Avx.LoadVector256(block + (5 * stride));
		Vector256<float> r6 = Avx.LoadVector256(block + (6 * stride));
		Vector256<float> r7 = Avx.LoadVector256(block + (7 * stride));

		ref Vector256<float> m = ref ArrayCompat.GetDataReference(Broadcast);
		Pass(ref m, ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
		JpegIdct.Transpose(ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
		Pass(ref m, ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
		JpegIdct.Transpose(ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);

		// The DC coefficient may reach ±2047 (category 11), the AC ones ±1023.
		Vector256<int> limit = Vector256.Create(1023);
		Vector256<int> firstLimit = Vector256.Create(2047, 1023, 1023, 1023, 1023, 1023, 1023, 1023);
		Store(r0, reciprocal, firstLimit, output);
		Store(r1, reciprocal + 8, limit, output + 8);
		Store(r2, reciprocal + 16, limit, output + 16);
		Store(r3, reciprocal + 24, limit, output + 24);
		Store(r4, reciprocal + 32, limit, output + 32);
		Store(r5, reciprocal + 40, limit, output + 40);
		Store(r6, reciprocal + 48, limit, output + 48);
		Store(r7, reciprocal + 56, limit, output + 56);
	}

	/// <summary>One 1-D pass over the rows held in the vectors: out[v] = Σy M[v, y] · in[y], all 8 lanes at once.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void Pass(
		ref Vector256<float> m,
		ref Vector256<float> r0,
		ref Vector256<float> r1,
		ref Vector256<float> r2,
		ref Vector256<float> r3,
		ref Vector256<float> r4,
		ref Vector256<float> r5,
		ref Vector256<float> r6,
		ref Vector256<float> r7)
	{
		Vector256<float> i0 = r0, i1 = r1, i2 = r2, i3 = r3, i4 = r4, i5 = r5, i6 = r6, i7 = r7;
		r0 = Row(ref m, 0, i0, i1, i2, i3, i4, i5, i6, i7);
		r1 = Row(ref m, 1, i0, i1, i2, i3, i4, i5, i6, i7);
		r2 = Row(ref m, 2, i0, i1, i2, i3, i4, i5, i6, i7);
		r3 = Row(ref m, 3, i0, i1, i2, i3, i4, i5, i6, i7);
		r4 = Row(ref m, 4, i0, i1, i2, i3, i4, i5, i6, i7);
		r5 = Row(ref m, 5, i0, i1, i2, i3, i4, i5, i6, i7);
		r6 = Row(ref m, 6, i0, i1, i2, i3, i4, i5, i6, i7);
		r7 = Row(ref m, 7, i0, i1, i2, i3, i4, i5, i6, i7);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector256<float> Row(
		ref Vector256<float> m,
		int v,
		Vector256<float> i0,
		Vector256<float> i1,
		Vector256<float> i2,
		Vector256<float> i3,
		Vector256<float> i4,
		Vector256<float> i5,
		Vector256<float> i6,
		Vector256<float> i7)
	{
		ref Vector256<float> row = ref Unsafe.Add(ref m, v * 8);
		Vector256<float> a = (row * i0) + (Unsafe.Add(ref row, 1) * i1);
		Vector256<float> b = (Unsafe.Add(ref row, 2) * i2) + (Unsafe.Add(ref row, 3) * i3);
		Vector256<float> c = (Unsafe.Add(ref row, 4) * i4) + (Unsafe.Add(ref row, 5) * i5);
		Vector256<float> d = (Unsafe.Add(ref row, 6) * i6) + (Unsafe.Add(ref row, 7) * i7);
		return (a + b) + (c + d);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static unsafe void Store(Vector256<float> row, float* reciprocal, Vector256<int> limit, short* output)
	{
		// Round half away from zero: add ±0.5, then truncate.
		Vector256<float> q = row * Avx.LoadVector256(reciprocal);
		Vector256<float> half = Avx.Or(Avx.And(q, Vector256.Create(-0f)), Vector256.Create(0.5f));
		Vector256<int> i = Avx.ConvertToVector256Int32WithTruncation(q + half);
		i = Avx2.Min(Avx2.Max(i, Vector256<int>.Zero - limit), limit);
		Vector128<short> packed = Sse2.PackSignedSaturate(i.GetLower(), i.GetUpper());
		Sse2.Store(output, packed);
	}

	/// <summary>
	/// The 128-bit kernel (ARM64 AdvSimd, x86 without AVX2): each row in two halves (columns 0-3 in l, 4-7 in r), the
	/// operations of <see cref="TransformAvx2"/> lane for lane.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static unsafe void TransformVector128(float* block, int stride, float* reciprocal, short* output)
	{
		Vector128<float> l0 = Vector128.Load(block), r0 = Vector128.Load(block + 4);
		Vector128<float> l1 = Vector128.Load(block + stride), r1 = Vector128.Load(block + stride + 4);
		Vector128<float> l2 = Vector128.Load(block + (2 * stride)), r2 = Vector128.Load(block + (2 * stride) + 4);
		Vector128<float> l3 = Vector128.Load(block + (3 * stride)), r3 = Vector128.Load(block + (3 * stride) + 4);
		Vector128<float> l4 = Vector128.Load(block + (4 * stride)), r4 = Vector128.Load(block + (4 * stride) + 4);
		Vector128<float> l5 = Vector128.Load(block + (5 * stride)), r5 = Vector128.Load(block + (5 * stride) + 4);
		Vector128<float> l6 = Vector128.Load(block + (6 * stride)), r6 = Vector128.Load(block + (6 * stride) + 4);
		Vector128<float> l7 = Vector128.Load(block + (7 * stride)), r7 = Vector128.Load(block + (7 * stride) + 4);

		ref Vector128<float> m = ref ArrayCompat.GetDataReference(Broadcast128);
		Pass(ref m, ref l0, ref l1, ref l2, ref l3, ref l4, ref l5, ref l6, ref l7);
		Pass(ref m, ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
		Transpose(ref l0, ref l1, ref l2, ref l3, ref l4, ref l5, ref l6, ref l7, ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
		Pass(ref m, ref l0, ref l1, ref l2, ref l3, ref l4, ref l5, ref l6, ref l7);
		Pass(ref m, ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);
		Transpose(ref l0, ref l1, ref l2, ref l3, ref l4, ref l5, ref l6, ref l7, ref r0, ref r1, ref r2, ref r3, ref r4, ref r5, ref r6, ref r7);

		Vector128<int> limit = Vector128.Create(1023);
		Vector128<int> firstLimit = Vector128.Create(2047, 1023, 1023, 1023);
		Store(l0, r0, reciprocal, firstLimit, limit, output);
		Store(l1, r1, reciprocal + 8, limit, limit, output + 8);
		Store(l2, r2, reciprocal + 16, limit, limit, output + 16);
		Store(l3, r3, reciprocal + 24, limit, limit, output + 24);
		Store(l4, r4, reciprocal + 32, limit, limit, output + 32);
		Store(l5, r5, reciprocal + 40, limit, limit, output + 40);
		Store(l6, r6, reciprocal + 48, limit, limit, output + 48);
		Store(l7, r7, reciprocal + 56, limit, limit, output + 56);
	}

	/// <summary>
	/// Transposes an 8 × 8 matrix held as left (columns 0-3) and right (columns 4-7) row halves: the four 4 × 4 blocks
	/// are transposed and the two off-diagonal ones exchanged.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	internal static void Transpose(
		ref Vector128<float> l0,
		ref Vector128<float> l1,
		ref Vector128<float> l2,
		ref Vector128<float> l3,
		ref Vector128<float> l4,
		ref Vector128<float> l5,
		ref Vector128<float> l6,
		ref Vector128<float> l7,
		ref Vector128<float> r0,
		ref Vector128<float> r1,
		ref Vector128<float> r2,
		ref Vector128<float> r3,
		ref Vector128<float> r4,
		ref Vector128<float> r5,
		ref Vector128<float> r6,
		ref Vector128<float> r7)
	{
		SimdMath.Transpose(ref l0, ref l1, ref l2, ref l3);
		SimdMath.Transpose(ref l4, ref l5, ref l6, ref l7);
		SimdMath.Transpose(ref r0, ref r1, ref r2, ref r3);
		SimdMath.Transpose(ref r4, ref r5, ref r6, ref r7);
		(l4, r0) = (r0, l4);
		(l5, r1) = (r1, l5);
		(l6, r2) = (r2, l6);
		(l7, r3) = (r3, l7);
	}

	/// <summary>One 1-D pass over 4 lanes (see the 256-bit overload).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void Pass(
		ref Vector128<float> m,
		ref Vector128<float> r0,
		ref Vector128<float> r1,
		ref Vector128<float> r2,
		ref Vector128<float> r3,
		ref Vector128<float> r4,
		ref Vector128<float> r5,
		ref Vector128<float> r6,
		ref Vector128<float> r7)
	{
		Vector128<float> i0 = r0, i1 = r1, i2 = r2, i3 = r3, i4 = r4, i5 = r5, i6 = r6, i7 = r7;
		r0 = Row(ref m, 0, i0, i1, i2, i3, i4, i5, i6, i7);
		r1 = Row(ref m, 1, i0, i1, i2, i3, i4, i5, i6, i7);
		r2 = Row(ref m, 2, i0, i1, i2, i3, i4, i5, i6, i7);
		r3 = Row(ref m, 3, i0, i1, i2, i3, i4, i5, i6, i7);
		r4 = Row(ref m, 4, i0, i1, i2, i3, i4, i5, i6, i7);
		r5 = Row(ref m, 5, i0, i1, i2, i3, i4, i5, i6, i7);
		r6 = Row(ref m, 6, i0, i1, i2, i3, i4, i5, i6, i7);
		r7 = Row(ref m, 7, i0, i1, i2, i3, i4, i5, i6, i7);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector128<float> Row(
		ref Vector128<float> m,
		int v,
		Vector128<float> i0,
		Vector128<float> i1,
		Vector128<float> i2,
		Vector128<float> i3,
		Vector128<float> i4,
		Vector128<float> i5,
		Vector128<float> i6,
		Vector128<float> i7)
	{
		ref Vector128<float> row = ref Unsafe.Add(ref m, v * 8);
		Vector128<float> a = (row * i0) + (Unsafe.Add(ref row, 1) * i1);
		Vector128<float> b = (Unsafe.Add(ref row, 2) * i2) + (Unsafe.Add(ref row, 3) * i3);
		Vector128<float> c = (Unsafe.Add(ref row, 4) * i4) + (Unsafe.Add(ref row, 5) * i5);
		Vector128<float> d = (Unsafe.Add(ref row, 6) * i6) + (Unsafe.Add(ref row, 7) * i7);
		return (a + b) + (c + d);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static unsafe void Store(Vector128<float> left, Vector128<float> right, float* reciprocal, Vector128<int> leftLimit, Vector128<int> limit, short* output)
	{
		Vector128<int> a = Quantize(left * Vector128.Load(reciprocal), leftLimit);
		Vector128<int> b = Quantize(right * Vector128.Load(reciprocal + 4), limit);
		if (!SimdMath.UseVector128)
		{
			// The basic level (Mono narrows element by element): the eight values one by one.
			output[0] = (short)a.GetElement(0);
			output[1] = (short)a.GetElement(1);
			output[2] = (short)a.GetElement(2);
			output[3] = (short)a.GetElement(3);
			output[4] = (short)b.GetElement(0);
			output[5] = (short)b.GetElement(1);
			output[6] = (short)b.GetElement(2);
			output[7] = (short)b.GetElement(3);
			return;
		}

		Vector128.Narrow(a, b).Store(output);
	}

	/// <summary>Rounds half away from zero (add ±0.5, truncate) and clamps to ±limit.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector128<int> Quantize(Vector128<float> q, Vector128<int> limit)
	{
		Vector128<float> half = (q & Vector128.Create(-0f)) | Vector128.Create(0.5f);
		Vector128<int> i = Vector128.ConvertToInt32(q + half);
		return Vector128.Min(Vector128.Max(i, Vector128<int>.Zero - limit), limit);
	}
#endif
}
