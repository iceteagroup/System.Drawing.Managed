// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Runtime.CompilerServices;
#if NET
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
#endif

namespace System.Drawing.Engine.Codecs.Jpeg;

/// <summary>
/// Vectorized row kernels of the encoder: RGB to level-shifted YCbCr and chroma box filters, with AVX2 or 128-bit
/// vectors (ARM64), the same results as the scalar code of the encoder.
/// </summary>
internal static class JpegEncoderKernels
{
	// Deinterleave masks: [step - 3][input vector k][channel c] picks byte step × i + c of pixel i from vector k.
#if NET
	private static readonly Vector128<byte>[][][] Masks = { CreateMasks(3), CreateMasks(4) };

	/// <summary>
	/// Converts a row of B, G, R (step 3) or B, G, R, X (step 4) bytes to level-shifted Y, Cb, Cr floats (JFIF 1.02).
	/// </summary>
	/// <returns>The number of pixels converted (the vector part); the caller converts the rest.</returns>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static unsafe int BgrToYCbCr(ReadOnlySpan<byte> row, int step, Span<float> y, Span<float> cb, Span<float> cr)
	{
		int n = Math.Min(y.Length, row.Length / step);
		bool avx2 = SimdMath.UseAvx2;
		if (!(avx2 || (SimdMath.UseVector128 && SimdMath.HasShuffle)))
		{
			return SimdMath.UseVector128Basic && n >= 4 && cb.Length >= n && cr.Length >= n ? BgrToYCbCrBasic(row, step, n, y, cb, cr) : 0;
		}

		if (n < 16 || cb.Length < n || cr.Length < n)
		{
			return 0;
		}

		Vector128<byte>[][] masks = Masks[step - 3];
		int x = 0;
		fixed (byte* source = row)
		{
			fixed (float* py = y, pcb = cb, pcr = cr)
			{
				if (!avx2)
				{
					for (; x + 16 <= n; x += 16)
					{
						byte* p = source + (x * step);
						Vector128<byte> v0 = Vector128.Load(p);
						Vector128<byte> v1 = Vector128.Load(p + 16);
						Vector128<byte> v2 = Vector128.Load(p + 32);
						Vector128<byte> v3 = step == 4 ? Vector128.Load(p + 48) : default;
						Vector128<byte> b = Channel(masks, 0, v0, v1, v2, v3, step);
						Vector128<byte> g = Channel(masks, 1, v0, v1, v2, v3, step);
						Vector128<byte> r = Channel(masks, 2, v0, v1, v2, v3, step);
						(Vector128<ushort> b0, Vector128<ushort> b1) = Vector128.Widen(b);
						(Vector128<ushort> g0, Vector128<ushort> g1) = Vector128.Widen(g);
						(Vector128<ushort> r0, Vector128<ushort> r1) = Vector128.Widen(r);
						Convert4(Vector128.WidenLower(b0), Vector128.WidenLower(g0), Vector128.WidenLower(r0), py + x, pcb + x, pcr + x);
						Convert4(Vector128.WidenUpper(b0), Vector128.WidenUpper(g0), Vector128.WidenUpper(r0), py + x + 4, pcb + x + 4, pcr + x + 4);
						Convert4(Vector128.WidenLower(b1), Vector128.WidenLower(g1), Vector128.WidenLower(r1), py + x + 8, pcb + x + 8, pcr + x + 8);
						Convert4(Vector128.WidenUpper(b1), Vector128.WidenUpper(g1), Vector128.WidenUpper(r1), py + x + 12, pcb + x + 12, pcr + x + 12);
					}

					return x;
				}

				for (; x + 16 <= n; x += 16)
				{
					byte* p = source + (x * step);
					Vector128<byte> v0 = Sse2.LoadVector128(p);
					Vector128<byte> v1 = Sse2.LoadVector128(p + 16);
					Vector128<byte> v2 = Sse2.LoadVector128(p + 32);
					Vector128<byte> v3 = step == 4 ? Sse2.LoadVector128(p + 48) : default;
					Vector128<byte> b = Channel(masks, 0, v0, v1, v2, v3, step);
					Vector128<byte> g = Channel(masks, 1, v0, v1, v2, v3, step);
					Vector128<byte> r = Channel(masks, 2, v0, v1, v2, v3, step);
					Convert8(b, g, r, py + x, pcb + x, pcr + x);
					Convert8(Sse2.ShiftRightLogical128BitLane(b, 8), Sse2.ShiftRightLogical128BitLane(g, 8), Sse2.ShiftRightLogical128BitLane(r, 8), py + x + 8, pcb + x + 8, pcr + x + 8);
				}
			}
		}

		return x;
	}
#endif

	/// <summary>Box-filters two rows horizontally by 2: o[i] = (a[2i] + a[2i + 1] + b[2i] + b[2i + 1]) × scale.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static unsafe void Downsample2(ReadOnlySpan<float> a, ReadOnlySpan<float> b, Span<float> o, float scale)
	{
		int n = o.Length;
		int x = 0;
#if NET
		if (SimdMath.UseAvx2 && a.Length >= 2 * n && b.Length >= 2 * n)
		{
			fixed (float* pa = a, pb = b, po = o)
			{
				Vector256<float> s = Vector256.Create(scale);
				for (; x + 8 <= n; x += 8)
				{
					Vector256<float> lo = Avx.LoadVector256(pa + (2 * x)) + Avx.LoadVector256(pb + (2 * x));
					Vector256<float> hi = Avx.LoadVector256(pa + (2 * x) + 8) + Avx.LoadVector256(pb + (2 * x) + 8);

					// HorizontalAdd works per 128-bit lane: reorder the 64-bit pairs afterwards.
					Vector256<float> sums = Avx.HorizontalAdd(lo, hi);
					sums = Avx2.Permute4x64(sums.AsDouble(), 0b11_01_10_00).AsSingle();
					Avx.Store(po + x, sums * s);
				}
			}
		}
		else if (SimdMath.UseVector128Basic && a.Length >= 2 * n && b.Length >= 2 * n)
		{
			fixed (float* pa = a, pb = b, po = o)
			{
				Vector128<float> s = Vector128.Create(scale);
				for (; x + 4 <= n; x += 4)
				{
					Vector128<float> lo = Vector128.Load(pa + (2 * x)) + Vector128.Load(pb + (2 * x));
					Vector128<float> hi = Vector128.Load(pa + (2 * x) + 4) + Vector128.Load(pb + (2 * x) + 4);
					(SimdMath.AddPairwise(lo, hi) * s).Store(po + x);
				}
			}
		}
#endif

		// The vector order: the two rows first, then the pair.
		for (; x < n; x++)
		{
			o[x] = ((a[2 * x] + b[2 * x]) + (a[(2 * x) + 1] + b[(2 * x) + 1])) * scale;
		}
	}

#if NET
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector128<byte> Channel(Vector128<byte>[][] masks, int channel, Vector128<byte> v0, Vector128<byte> v1, Vector128<byte> v2, Vector128<byte> v3, int step)
	{
		Vector128<byte> result = SimdMath.Shuffle(v0, masks[0][channel]) | SimdMath.Shuffle(v1, masks[1][channel]) | SimdMath.Shuffle(v2, masks[2][channel]);
		return step == 4 ? result | SimdMath.Shuffle(v3, masks[3][channel]) : result;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static unsafe void Convert8(Vector128<byte> b8, Vector128<byte> g8, Vector128<byte> r8, float* y, float* cb, float* cr)
	{
		Vector256<float> b = Avx.ConvertToVector256Single(Avx2.ConvertToVector256Int32(b8));
		Vector256<float> g = Avx.ConvertToVector256Single(Avx2.ConvertToVector256Int32(g8));
		Vector256<float> r = Avx.ConvertToVector256Single(Avx2.ConvertToVector256Int32(r8));
		Avx.Store(y, (Vector256.Create(0.299f) * r) + (Vector256.Create(0.587f) * g) + (Vector256.Create(0.114f) * b) - Vector256.Create(128f));
		Avx.Store(cb, (Vector256.Create(-0.168736f) * r) - (Vector256.Create(0.331264f) * g) + (Vector256.Create(0.5f) * b));
		Avx.Store(cr, (Vector256.Create(0.5f) * r) - (Vector256.Create(0.418688f) * g) - (Vector256.Create(0.081312f) * b));
	}

	/// <summary>
	/// <see cref="BgrToYCbCr"/> at the basic level (Mono, which has no byte shuffle and widens element by element): the
	/// channels of four pixels gathered into float vectors one by one, then the arithmetic of the vector kernels.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static unsafe int BgrToYCbCrBasic(ReadOnlySpan<byte> row, int step, int n, Span<float> y, Span<float> cb, Span<float> cr)
	{
		int x = 0;
		fixed (byte* source = row)
		{
			fixed (float* py = y, pcb = cb, pcr = cr)
			{
				for (; x + 4 <= n; x += 4)
				{
					byte* p = source + (x * step);

					// Each byte through int (a direct byte to float conversion is the slower unsigned one).
					Vector128<float> b = Vector128.Create((float)(int)p[0], (int)p[step], (int)p[2 * step], (int)p[3 * step]);
					Vector128<float> g = Vector128.Create((float)(int)p[1], (int)p[step + 1], (int)p[(2 * step) + 1], (int)p[(3 * step) + 1]);
					Vector128<float> r = Vector128.Create((float)(int)p[2], (int)p[step + 2], (int)p[(2 * step) + 2], (int)p[(3 * step) + 2]);
					Convert4(b, g, r, py + x, pcb + x, pcr + x);
				}
			}
		}

		return x;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static unsafe void Convert4(Vector128<uint> b4, Vector128<uint> g4, Vector128<uint> r4, float* y, float* cb, float* cr) =>
		Convert4(SimdMath.ToSingle(b4), SimdMath.ToSingle(g4), SimdMath.ToSingle(r4), y, cb, cr);

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static unsafe void Convert4(Vector128<float> b, Vector128<float> g, Vector128<float> r, float* y, float* cb, float* cr)
	{
		((Vector128.Create(0.299f) * r) + (Vector128.Create(0.587f) * g) + (Vector128.Create(0.114f) * b) - Vector128.Create(128f)).Store(y);
		((Vector128.Create(-0.168736f) * r) - (Vector128.Create(0.331264f) * g) + (Vector128.Create(0.5f) * b)).Store(cb);
		((Vector128.Create(0.5f) * r) - (Vector128.Create(0.418688f) * g) - (Vector128.Create(0.081312f) * b)).Store(cr);
	}

	private static Vector128<byte>[][] CreateMasks(int step)
	{
		var result = new Vector128<byte>[step][];
		Span<byte> m = stackalloc byte[16];
		for (int k = 0; k < step; k++)
		{
			result[k] = new Vector128<byte>[3];
			for (int c = 0; c < 3; c++)
			{
				for (int i = 0; i < 16; i++)
				{
					int source = (step * i) + c - (16 * k);
					m[i] = source is >= 0 and < 16 ? (byte)source : (byte)0x80;
				}

				result[k][c] = Vector128.Create((ReadOnlySpan<byte>)m);
			}
		}

		return result;
	}
#endif

	/// <summary>Gets the byte step of a layout the vector kernel reads directly (3 or 4), or 0.</summary>
	public static int DirectStep(PixelLayout layout) => layout switch
	{
		PixelLayout.Format24bppRgb => 3,
		PixelLayout.Format32bppRgb or PixelLayout.Format32bppArgb => 4,
		_ => 0,
	};
}
