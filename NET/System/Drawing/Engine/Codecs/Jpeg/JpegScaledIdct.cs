// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Numerics;
using System.Runtime.CompilerServices;
#if NET
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
#endif

namespace System.Drawing.Engine.Codecs.Jpeg;

/// <summary>
/// Reduced-size inverse DCT for decoding at 1/2, 1/4 and 1/8 scale: each output sample is the exact mean of a 2×2,
/// 4×4 or 8×8 (or, per axis, 2, 4 or 8) group of the samples the full 8×8 inverse DCT of T.81 A.3.3 produces, before
/// rounding and clamping.
/// </summary>
/// <remarks>
/// <para>
/// The inverse DCT is separable: s(x, y) = Σ_v Σ_u K(x, u) K(y, v) S(u, v) with K(x, u) = C(u)/2 · cos((2x + 1)uπ/16),
/// C(0) = 1/√2, C(u) = 1 otherwise. The mean over the samples x = s·i … s·i + s − 1 is therefore
/// Σ_v Σ_u M(i, u) M(j, v) S(u, v) with M(i, u) = (1/s) Σ_k K(s·i + k, u): an N × 8 matrix per axis (N = 8/s) that
/// uses every coefficient, so a sharp edge inside a block is averaged exactly instead of being lost with the high
/// frequencies. At 1/8 scale only the DC term remains (the cosines of u ≥ 1 sum to zero over a block): S(0, 0)/8.
/// </para>
/// <para>
/// Resampling such a reduced image with an area-averaging filter gives (nearly) the same result as averaging the full
/// decode, which is what makes the reduced decode an invisible optimization of <c>Graphics.DrawImage</c>.
/// </para>
/// </remarks>
internal static unsafe class JpegScaledIdct
{
	// Means and Full are process-wide tables read through pointers (MeanMatrix, FullMatrix): allocated once with
	// ArrayCompat.AllocatePinnedForever, they stay pinned for the life of the process (on .NET Framework with a handle
	// that is never freed, by design: three small arrays, not one per decode). Per-decode tables use ArrayPins.

	/// <summary>The matrices M for s = 2, 4, 8 (index log2 s − 1), N × 8 each, row-major.</summary>
	private static readonly float[][] Means = CreateMeans();

	/// <summary>The matrix K of the full 8-point inverse DCT, 8 × 8, row-major.</summary>
	private static readonly float[] Full = CreateFull();

	/// <summary>Returns the plain quantizers (natural order) as floats, for <see cref="Transform"/>.</summary>
	/// <param name="quantization">The 64 quantizers in natural order.</param>
	/// <param name="pins">The pins of the decode, which keep the table at its address.</param>
	/// <returns>A pinned array of 64 floats.</returns>
	public static float[] PrepareQuantizers(ReadOnlySpan<ushort> quantization, ArrayPins pins)
	{
		float[] result = pins.Allocate<float>(64);
		for (int i = 0; i < 64; i++)
		{
			result[i] = quantization[i];
		}

		return result;
	}

	/// <summary>
	/// Dequantizes one block and writes the means of its sample groups: (8 / <paramref name="scaleY"/>) rows of
	/// (8 / <paramref name="scaleX"/>) level-shifted, rounded and clamped samples.
	/// </summary>
	/// <param name="coefficients">The 64 quantized coefficients in natural order (row = vertical frequency).</param>
	/// <param name="quantizers">The table from <see cref="PrepareQuantizers"/>.</param>
	/// <param name="output">The first sample of the destination.</param>
	/// <param name="stride">The distance between destination rows.</param>
	/// <param name="scaleX">The horizontal reduction: 1, 2, 4 or 8.</param>
	/// <param name="scaleY">The vertical reduction: 1, 2, 4 or 8.</param>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static void Transform(short* coefficients, float* quantizers, byte* output, int stride, int scaleX, int scaleY)
	{
#if NET
		if (SimdMath.UseAvx2)
		{
			TransformAvx2(coefficients, quantizers, output, stride, scaleX, scaleY);
		}
		else if (SimdMath.UseVector128Basic)
		{
			TransformVector128(coefficients, quantizers, output, stride, scaleX, scaleY);
		}
		else
#endif
		{
			TransformScalar(coefficients, quantizers, output, stride, scaleX, scaleY);
		}
	}

	/// <summary>
	/// The scalar implementation of <see cref="Transform"/>: the operations of the vector kernels one lane at a time
	/// (vertical means first, then the horizontal dot products summed in pairs), so it gives the same samples.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static void TransformScalar(short* coefficients, float* quantizers, byte* output, int stride, int scaleX, int scaleY)
	{
		int nx = 8 / scaleX;
		int ny = 8 / scaleY;
		float* mx = scaleX == 1 ? FullMatrix() : MeanPointer(scaleX, out _);
		float* my = scaleY == 1 ? FullMatrix() : MeanPointer(scaleY, out _);
		float* rows = stackalloc float[64];
		float* u = stackalloc float[8];
		ulong* words = (ulong*)coefficients;
		int live = 0;
		for (int v = 0; v < 8; v++)
		{
			if ((words[2 * v] | words[(2 * v) + 1]) != 0)
			{
				for (int x = 0; x < 8; x++)
				{
					rows[(v * 8) + x] = coefficients[(v * 8) + x] * quantizers[(v * 8) + x];
				}

				live |= 1 << v;
			}
		}

		if (live == 0)
		{
			Fill(128, output, stride, nx, ny);
			return;
		}

		for (int j = 0; j < ny; j++)
		{
			// U = Σ_v M(j, v) row(v): the vertical mean of the coefficient rows.
			float* m = my + (j * 8);
			for (int x = 0; x < 8; x++)
			{
				u[x] = 0;
			}

			for (int bits = live; bits != 0; bits &= bits - 1)
			{
				int v = BitOperations.TrailingZeroCount(bits);
				float mv = m[v];
				float* row = rows + (v * 8);
				for (int x = 0; x < 8; x++)
				{
					u[x] += mv * row[x];
				}
			}

			byte* o = output + (j * stride);
			for (int i = 0; i < nx; i++)
			{
				float* k = mx + (i * 8);
				float sum = (((u[0] * k[0]) + (u[1] * k[1])) + ((u[2] * k[2]) + (u[3] * k[3])))
					+ (((u[4] * k[4]) + (u[5] * k[5])) + ((u[6] * k[6]) + (u[7] * k[7])));
				o[i] = Clamp(ScalarMath.RoundToEven(sum + 128f));
			}
		}
	}

#if NET
	/// <summary>
	/// The 128-bit implementation (ARM64 AdvSimd, x86 without AVX2, Mono's basic level): <see cref="TransformAvx2"/> on
	/// row halves, its horizontal sums taken in the same order.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void TransformVector128(short* c, float* q, byte* output, int stride, int scaleX, int scaleY)
	{
		int nx = 8 / scaleX;
		int ny = 8 / scaleY;
		float* mx = scaleX == 1 ? FullMatrix() : MeanPointer(scaleX, out _);
		float* my = scaleY == 1 ? FullMatrix() : MeanPointer(scaleY, out _);
		Vector128<float>* rows = stackalloc Vector128<float>[16];
		ulong* words = (ulong*)c;
		int live = 0;
		for (int v = 0; v < 8; v++)
		{
			if ((words[2 * v] | words[(2 * v) + 1]) != 0)
			{
				short* r = c + (v * 8);
				if (SimdMath.UseVector128)
				{
					Vector128<short> s = Vector128.Load(r);
					rows[2 * v] = Vector128.ConvertToSingle(Vector128.WidenLower(s)) * Vector128.Load(q + (v * 8));
					rows[(2 * v) + 1] = Vector128.ConvertToSingle(Vector128.WidenUpper(s)) * Vector128.Load(q + (v * 8) + 4);
				}
				else
				{
					// The basic level (Mono widens element by element): the coefficients converted one by one.
					rows[2 * v] = Vector128.Create((float)r[0], r[1], r[2], r[3]) * Vector128.Load(q + (v * 8));
					rows[(2 * v) + 1] = Vector128.Create((float)r[4], r[5], r[6], r[7]) * Vector128.Load(q + (v * 8) + 4);
				}

				live |= 1 << v;
			}
		}

		if (live == 0)
		{
			Fill(128, output, stride, nx, ny);
			return;
		}

		for (int j = 0; j < ny; j++)
		{
			float* m = my + (j * 8);
			Vector128<float> lo = Vector128<float>.Zero;
			Vector128<float> hi = Vector128<float>.Zero;
			for (int bits = live; bits != 0; bits &= bits - 1)
			{
				int v = BitOperations.TrailingZeroCount(bits);
				Vector128<float> mv = Vector128.Create(m[v]);
				lo += mv * rows[2 * v];
				hi += mv * rows[(2 * v) + 1];
			}

			byte* o = output + (j * stride);
			for (int i = 0; i < nx; i++)
			{
				float* k = mx + (i * 8);
				float sum = SimdMath.Sum(lo * Vector128.Load(k)) + SimdMath.Sum(hi * Vector128.Load(k + 4));
				o[i] = Clamp(ScalarMath.RoundToEven(sum + 128f));
			}
		}
	}

	/// <summary>
	/// The AVX2 implementation: the dequantized coefficient rows are 8-lane vectors (over the horizontal frequency); the
	/// vertical means are combinations of the rows, the horizontal ones dot products with the rows of M (summed by
	/// <see cref="Vector256.Sum{T}(Vector256{T})"/> as ((p0 + p1) + (p2 + p3)) + ((p4 + p5) + (p6 + p7)), checked by a test).
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void TransformAvx2(short* c, float* q, byte* output, int stride, int scaleX, int scaleY)
	{
		int nx = 8 / scaleX;
		int ny = 8 / scaleY;
		float* mx = scaleX == 1 ? FullMatrix() : MeanPointer(scaleX, out _);
		float* my = scaleY == 1 ? FullMatrix() : MeanPointer(scaleY, out _);
		Vector256<float>* rows = stackalloc Vector256<float>[8];
		ulong* words = (ulong*)c;
		int live = 0;
		for (int v = 0; v < 8; v++)
		{
			if ((words[2 * v] | words[(2 * v) + 1]) != 0)
			{
				rows[v] = Avx.ConvertToVector256Single(Avx2.ConvertToVector256Int32(c + (v * 8))) * Avx.LoadVector256(q + (v * 8));
				live |= 1 << v;
			}
		}

		if (live == 0)
		{
			Fill(128, output, stride, nx, ny);
			return;
		}

		for (int j = 0; j < ny; j++)
		{
			// U = Σ_v M(j, v) row(v): the vertical mean of the coefficient rows.
			float* m = my + (j * 8);
			Vector256<float> u = Vector256<float>.Zero;
			for (int bits = live; bits != 0; bits &= bits - 1)
			{
				int v = BitOperations.TrailingZeroCount(bits);
				u += Vector256.Create(m[v]) * rows[v];
			}

			byte* o = output + (j * stride);
			for (int i = 0; i < nx; i++)
			{
				o[i] = Clamp(ScalarMath.RoundToEven(Vector256.Sum(u * Avx.LoadVector256(mx + (i * 8))) + 128f));
			}
		}
	}
#endif

	/// <summary>Writes <paramref name="ny"/> rows of <paramref name="nx"/> copies of <paramref name="value"/>.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static void Fill(byte value, byte* output, int stride, int nx, int ny)
	{
		if (nx == 8)
		{
			ulong pattern = value * 0x0101010101010101UL;
			for (int y = 0; y < ny; y++)
			{
				*(ulong*)(output + (y * stride)) = pattern;
			}

			return;
		}

		for (int y = 0; y < ny; y++)
		{
			byte* o = output + (y * stride);
			for (int x = 0; x < nx; x++)
			{
				o[x] = value;
			}
		}
	}

	/// <summary>Returns the value of a block whose only nonzero coefficient is DC (also the 1/8-scale value of any block).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static byte DcValue(short dc, float quantizer) => Clamp(ScalarMath.RoundToEven((dc * quantizer * 0.125f) + 128f));

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static byte Clamp(float value) => value <= 0 ? (byte)0 : value >= 255 ? (byte)255 : (byte)value;

	private static float* MeanPointer(int scale, out bool identity)
	{
		identity = scale == 1;
		if (identity)
		{
			return null;
		}

		int index = scale == 2 ? 0 : scale == 4 ? 1 : 2;
		return (float*)Unsafe.AsPointer(ref Means[index][0]);
	}

	/// <summary>The full 8 × 8 matrix K (for an axis that is not reduced).</summary>
	private static float* FullMatrix() => (float*)Unsafe.AsPointer(ref Full[0]);

	private static float[] CreateFull()
	{
		float[] k = ArrayCompat.AllocatePinnedForever<float>(64);
		for (int x = 0; x < 8; x++)
		{
			for (int u = 0; u < 8; u++)
			{
				k[(x * 8) + u] = (float)Basis(x, u);
			}
		}

		return k;
	}

	private static double Basis(int x, int u) => (u == 0 ? 1 / Math.Sqrt(2) : 1) / 2 * Math.Cos(((2 * x) + 1) * u * Math.PI / 16);

	private static float[][] CreateMeans()
	{
		float[][] result = new float[3][];
		for (int index = 0; index < 3; index++)
		{
			int s = 2 << index;
			int n = 8 / s;
			float[] m = ArrayCompat.AllocatePinnedForever<float>(n * 8);
			for (int i = 0; i < n; i++)
			{
				for (int u = 0; u < 8; u++)
				{
					double sum = 0;
					for (int k = 0; k < s; k++)
					{
						sum += Basis((s * i) + k, u);
					}

					// Exact zeros (the odd symmetry of the cosines) stay zero.
					double mean = sum / s;
					m[(i * 8) + u] = Math.Abs(mean) < 1E-12 ? 0f : (float)mean;
				}
			}

			result[index] = m;
		}

		return result;
	}
}
