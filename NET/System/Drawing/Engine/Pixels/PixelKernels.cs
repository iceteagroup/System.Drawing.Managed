// Copyright (c) Ice Tea Group LLC.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.Arm;
using System.Runtime.Intrinsics.X86;
#endif

namespace System.Drawing.Engine.Pixels;

/// <summary>The vectorized inner loops of <see cref="PixelConverter"/>; each matches its scalar reference exactly.</summary>
internal static partial class PixelConverter
{
	/// <summary>
	/// Premultiplies straight ARGB colours from <paramref name="source"/> into <paramref name="destination"/> (the spans
	/// may be the same memory). Same rounding as <see cref="ColorMath.Premultiply"/>: round(c × a / 255).
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static void Premultiply(ReadOnlySpan<uint> source, Span<uint> destination)
	{
		int n = source.Length;
		if (destination.Length < n)
		{
			throw new ArgumentException("The destination is too short.", nameof(destination));
		}

		ref uint s = ref MemoryMarshal.GetReference(source);
		ref uint d = ref MemoryMarshal.GetReference(destination);
		int i = 0;

		// SWAR in 32-bit lanes: R and B share one multiply (16-bit halves), G another; exact round(c·a/255).
#if NET
		if (Vector512.IsHardwareAccelerated && SimdMath.UseNative)
		{
			Vector512<uint> maskRb = Vector512.Create(0x00FF00FFu);
			Vector512<uint> maskG = Vector512.Create(0xFFu);
			Vector512<uint> halfRb = Vector512.Create(0x00800080u);
			Vector512<uint> halfG = Vector512.Create(0x80u);
			Vector512<uint> opaque = Vector512.Create(0xFF000000u);
			for (; i + 16 <= n; i += 16)
			{
				Vector512<uint> c = Vector512.LoadUnsafe(ref s, (nuint)i);
				if (!Vector512.EqualsAll(c & opaque, opaque))
				{
					Vector512<uint> a = Vector512.ShiftRightLogical(c, 24);
					Vector512<uint> rb = ((c & maskRb) * a) + halfRb;
					rb = Vector512.ShiftRightLogical(rb + (Vector512.ShiftRightLogical(rb, 8) & maskRb), 8) & maskRb;
					Vector512<uint> g = ((Vector512.ShiftRightLogical(c, 8) & maskG) * a) + halfG;
					g = Vector512.ShiftRightLogical(g + Vector512.ShiftRightLogical(g, 8), 8);
					c = Vector512.ShiftLeft(a, 24) | Vector512.ShiftLeft(g, 8) | rb;
				}

				c.StoreUnsafe(ref d, (nuint)i);
			}
		}

		if (SimdMath.UseVector256)
		{
			Vector256<uint> maskRb = Vector256.Create(0x00FF00FFu);
			Vector256<uint> maskG = Vector256.Create(0xFFu);
			Vector256<uint> halfRb = Vector256.Create(0x00800080u);
			Vector256<uint> halfG = Vector256.Create(0x80u);
			Vector256<uint> opaque = Vector256.Create(0xFF000000u);
			for (; i + 8 <= n; i += 8)
			{
				Vector256<uint> c = Vector256.LoadUnsafe(ref s, (nuint)i);
				if (!Vector256.EqualsAll(c & opaque, opaque))
				{
					Vector256<uint> a = Vector256.ShiftRightLogical(c, 24);
					Vector256<uint> rb = ((c & maskRb) * a) + halfRb;
					rb = Vector256.ShiftRightLogical(rb + (Vector256.ShiftRightLogical(rb, 8) & maskRb), 8) & maskRb;
					Vector256<uint> g = ((Vector256.ShiftRightLogical(c, 8) & maskG) * a) + halfG;
					g = Vector256.ShiftRightLogical(g + Vector256.ShiftRightLogical(g, 8), 8);
					c = Vector256.ShiftLeft(a, 24) | Vector256.ShiftLeft(g, 8) | rb;
				}

				c.StoreUnsafe(ref d, (nuint)i);
			}
		}

		if (SimdMath.UseVector128 && AdvSimd.Arm64.IsSupported)
		{
			// ARM64: alpha broadcast to the bytes of its pixel with one table lookup, every byte scaled by it with
			// PixelMath.Scale8 (round(c · a / 255), the same rounding), and the alpha byte put back.
			Vector128<byte> alphaIndices = Vector128.Create((byte)3, 3, 3, 3, 7, 7, 7, 7, 11, 11, 11, 11, 15, 15, 15, 15);
			Vector128<uint> opaque = Vector128.Create(0xFF000000u);
			for (; i + 4 <= n; i += 4)
			{
				Vector128<uint> c = Vector128.LoadUnsafe(ref s, (nuint)i);
				if (!Vector128.EqualsAll(c & opaque, opaque))
				{
					Vector128<byte> a = AdvSimd.Arm64.VectorTableLookup(c.AsByte(), alphaIndices);
					c = Vector128.ConditionalSelect(opaque, c, Raster.PixelMath.Scale8(c.AsByte(), a).AsUInt32());
				}

				c.StoreUnsafe(ref d, (nuint)i);
			}
		}

		if (SimdMath.UseVector128)
		{
			Vector128<uint> maskRb = Vector128.Create(0x00FF00FFu);
			Vector128<uint> maskG = Vector128.Create(0xFFu);
			Vector128<uint> halfRb = Vector128.Create(0x00800080u);
			Vector128<uint> halfG = Vector128.Create(0x80u);
			Vector128<uint> opaque = Vector128.Create(0xFF000000u);
			for (; i + 4 <= n; i += 4)
			{
				Vector128<uint> c = Vector128.LoadUnsafe(ref s, (nuint)i);
				if (!Vector128.EqualsAll(c & opaque, opaque))
				{
					Vector128<uint> a = Vector128.ShiftRightLogical(c, 24);
					Vector128<uint> rb = ((c & maskRb) * a) + halfRb;
					rb = Vector128.ShiftRightLogical(rb + (Vector128.ShiftRightLogical(rb, 8) & maskRb), 8) & maskRb;
					Vector128<uint> g = ((Vector128.ShiftRightLogical(c, 8) & maskG) * a) + halfG;
					g = Vector128.ShiftRightLogical(g + Vector128.ShiftRightLogical(g, 8), 8);
					c = Vector128.ShiftLeft(a, 24) | Vector128.ShiftLeft(g, 8) | rb;
				}

				c.StoreUnsafe(ref d, (nuint)i);
			}
		}
#endif

		for (; i < n; i++)
		{
			Unsafe.Add(ref d, i) = ColorMath.Premultiply(Unsafe.Add(ref s, i));
		}
	}

	/// <summary>
	/// Converts premultiplied ARGB colours from <paramref name="source"/> to straight alpha in
	/// <paramref name="destination"/> (the spans may be the same memory). Same result as
	/// <see cref="ColorMath.Unpremultiply"/>: floor(c × 255 / a) clamped to 255, 0 for alpha 0 (GDI+ truncates).
	/// </summary>
	/// <remarks>
	/// The vector path computes c × (255 / a) in single precision plus 0.001 and truncates. Exact: the true quotient is
	/// at most 255 (larger values clamp), so the float error is below 4e-5, and a non-integer quotient lies at least
	/// 1 / a ≥ 0.0039 below the next integer, more than the 0.001 bias plus the error (verified for all pairs by a test).
	/// </remarks>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static void Unpremultiply(ReadOnlySpan<uint> source, Span<uint> destination)
	{
		int n = source.Length;
		if (destination.Length < n)
		{
			throw new ArgumentException("The destination is too short.", nameof(destination));
		}

		ref uint s = ref MemoryMarshal.GetReference(source);
		ref uint d = ref MemoryMarshal.GetReference(destination);
		int i = 0;
#if NET
		if (Vector512.IsHardwareAccelerated && SimdMath.UseNative)
		{
			Vector512<uint> opaque = Vector512.Create(0xFF000000u);
			Vector512<uint> mask = Vector512.Create(0xFFu);
			Vector512<float> scale = Vector512.Create(255f);
			Vector512<float> bias = Vector512.Create(0.001f);
			Vector512<float> max = Vector512.Create(255f);
			for (; i + 16 <= n; i += 16)
			{
				Vector512<uint> c = Vector512.LoadUnsafe(ref s, (nuint)i);
				if (!Vector512.EqualsAll(c & opaque, opaque))
				{
					Vector512<uint> a = Vector512.ShiftRightLogical(c, 24);
					Vector512<float> f = scale / SimdMath.ToSingle(a);
					Vector512<uint> r = SimdMath.ToUInt32Truncate(Vector512.Min((SimdMath.ToSingle(Vector512.ShiftRightLogical(c, 16) & mask) * f) + bias, max));
					Vector512<uint> g = SimdMath.ToUInt32Truncate(Vector512.Min((SimdMath.ToSingle(Vector512.ShiftRightLogical(c, 8) & mask) * f) + bias, max));
					Vector512<uint> b = SimdMath.ToUInt32Truncate(Vector512.Min((SimdMath.ToSingle(c & mask) * f) + bias, max));
					Vector512<uint> p = Vector512.ShiftLeft(a, 24) | Vector512.ShiftLeft(r, 16) | Vector512.ShiftLeft(g, 8) | b;
					c = Vector512.ConditionalSelect(Vector512.Equals(a, Vector512<uint>.Zero), Vector512<uint>.Zero, p);
				}

				c.StoreUnsafe(ref d, (nuint)i);
			}
		}

		if (SimdMath.UseVector256)
		{
			Vector256<uint> opaque = Vector256.Create(0xFF000000u);
			Vector256<uint> mask = Vector256.Create(0xFFu);
			Vector256<float> scale = Vector256.Create(255f);
			Vector256<float> bias = Vector256.Create(0.001f);
			Vector256<float> max = Vector256.Create(255f);
			for (; i + 8 <= n; i += 8)
			{
				Vector256<uint> c = Vector256.LoadUnsafe(ref s, (nuint)i);
				if (!Vector256.EqualsAll(c & opaque, opaque))
				{
					Vector256<uint> a = Vector256.ShiftRightLogical(c, 24);
					Vector256<float> f = scale / SimdMath.ToSingle(a);
					Vector256<uint> r = Channel(Vector256.ShiftRightLogical(c, 16) & mask, f, bias, max);
					Vector256<uint> g = Channel(Vector256.ShiftRightLogical(c, 8) & mask, f, bias, max);
					Vector256<uint> b = Channel(c & mask, f, bias, max);
					Vector256<uint> p = Vector256.ShiftLeft(a, 24) | Vector256.ShiftLeft(r, 16) | Vector256.ShiftLeft(g, 8) | b;
					c = Vector256.ConditionalSelect(Vector256.Equals(a, Vector256<uint>.Zero), Vector256<uint>.Zero, p);
				}

				c.StoreUnsafe(ref d, (nuint)i);
			}
		}

		if (SimdMath.UseVector128)
		{
			Vector128<uint> opaque = Vector128.Create(0xFF000000u);
			Vector128<uint> mask = Vector128.Create(0xFFu);
			Vector128<float> scale = Vector128.Create(255f);
			Vector128<float> bias = Vector128.Create(0.001f);
			Vector128<float> max = Vector128.Create(255f);
			for (; i + 4 <= n; i += 4)
			{
				Vector128<uint> c = Vector128.LoadUnsafe(ref s, (nuint)i);
				if (!Vector128.EqualsAll(c & opaque, opaque))
				{
					Vector128<uint> a = Vector128.ShiftRightLogical(c, 24);
					Vector128<float> f = scale / SimdMath.ToSingle(a);
					Vector128<uint> r = Channel128(Vector128.ShiftRightLogical(c, 16) & mask, f, bias, max);
					Vector128<uint> g = Channel128(Vector128.ShiftRightLogical(c, 8) & mask, f, bias, max);
					Vector128<uint> b = Channel128(c & mask, f, bias, max);
					Vector128<uint> p = Vector128.ShiftLeft(a, 24) | Vector128.ShiftLeft(r, 16) | Vector128.ShiftLeft(g, 8) | b;
					c = Vector128.ConditionalSelect(Vector128.Equals(a, Vector128<uint>.Zero), Vector128<uint>.Zero, p);
				}

				c.StoreUnsafe(ref d, (nuint)i);
			}
		}
#endif

		for (; i < n; i++)
		{
			Unsafe.Add(ref d, i) = ColorMath.Unpremultiply(Unsafe.Add(ref s, i));
		}

#if NET
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static Vector128<uint> Channel128(Vector128<uint> c, Vector128<float> f, Vector128<float> bias, Vector128<float> max)
		{
			// Alpha 0 divides by zero: the infinite or NaN lanes are replaced by the select above.
			Vector128<float> v = Vector128.Min((SimdMath.ToSingle(c) * f) + bias, max);
			return SimdMath.ToUInt32Truncate(v);
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static Vector256<uint> Channel(Vector256<uint> c, Vector256<float> f, Vector256<float> bias, Vector256<float> max)
		{
			Vector256<float> v = Vector256.Min((SimdMath.ToSingle(c) * f) + bias, max);
			return SimdMath.ToUInt32Truncate(v);
		}
#endif
	}

	/// <summary>Expands 24bpp B, G, R triples to opaque 0xFFRRGGBB.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void Read24(ReadOnlySpan<byte> src, Span<uint> destination)
	{
		int n = destination.Length;
		int i = 0;
		ref byte s = ref MemoryMarshal.GetReference(src);
		ref uint d = ref MemoryMarshal.GetReference(destination);
#if NET
		if (SimdMath.UseAvx2)
		{
			// Eight pixels: two overlapping 16-byte loads (bytes 0-15 and 12-27), one in-lane shuffle.
			Vector256<byte> shuffle = Vector256.Create((byte)0, 1, 2, 0x80, 3, 4, 5, 0x80, 6, 7, 8, 0x80, 9, 10, 11, 0x80, 0, 1, 2, 0x80, 3, 4, 5, 0x80, 6, 7, 8, 0x80, 9, 10, 11, 0x80);
			Vector256<uint> alpha = Vector256.Create(0xFF000000u);
			for (; i + 8 <= n && (i * 3) + 28 <= src.Length; i += 8)
			{
				Vector256<byte> v = Vector256.Create(Vector128.LoadUnsafe(ref s, (nuint)(i * 3)), Vector128.LoadUnsafe(ref s, (nuint)((i * 3) + 12)));
				(Avx2.Shuffle(v, shuffle).AsUInt32() | alpha).StoreUnsafe(ref d, (nuint)i);
			}
		}

		if (SimdMath.UseVector128 && SimdMath.HasShuffle)
		{
			Vector128<byte> shuffle = Vector128.Create((byte)0, 1, 2, 0x80, 3, 4, 5, 0x80, 6, 7, 8, 0x80, 9, 10, 11, 0x80);
			Vector128<uint> alpha = Vector128.Create(0xFF000000u);
			for (; i + 4 <= n && (i * 3) + 16 <= src.Length; i += 4)
			{
				Vector128<byte> v = Vector128.LoadUnsafe(ref s, (nuint)(i * 3));
				(SimdMath.Shuffle(v, shuffle).AsUInt32() | alpha).StoreUnsafe(ref d, (nuint)i);
			}
		}
#endif

		// The scalar path (Mono): four pixels from three 32-bit reads (little-endian), then one at a time.
		if (BitConverter.IsLittleEndian && src.Length >= n * 3)
		{
			for (; i + 4 <= n; i += 4)
			{
				ref byte p = ref Unsafe.Add(ref s, i * 3);
				uint w0 = Unsafe.ReadUnaligned<uint>(ref p);
				uint w1 = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref p, 4));
				uint w2 = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref p, 8));
				ref uint o = ref Unsafe.Add(ref d, i);
				o = 0xFF000000u | w0;
				Unsafe.Add(ref o, 1) = 0xFF000000u | (w0 >> 24) | (w1 << 8);
				Unsafe.Add(ref o, 2) = 0xFF000000u | (w1 >> 16) | (w2 << 16);
				Unsafe.Add(ref o, 3) = 0xFF000000u | (w2 >> 8);
			}
		}

		for (; i < n; i++)
		{
			int o = i * 3;
			Unsafe.Add(ref d, i) = 0xFF000000u | ((uint)src[o + 2] << 16) | ((uint)src[o + 1] << 8) | src[o];
		}
	}

	/// <summary>Packs colours to 24bpp B, G, R triples (alpha dropped).</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void Write24(ReadOnlySpan<uint> source, Span<byte> dst)
	{
		int n = source.Length;
		int i = 0;
		ref uint s = ref MemoryMarshal.GetReference(source);
		ref byte d = ref MemoryMarshal.GetReference(dst);

		// The 16-byte stores write 4 junk bytes past each group of 12; the next group (or the scalar tail) overwrites
		// them, and the loops stop while a store still fits in the span.
#if NET
		if (SimdMath.UseAvx2)
		{
			Vector256<byte> shuffle = Vector256.Create((byte)0, 1, 2, 4, 5, 6, 8, 9, 10, 12, 13, 14, 0x80, 0x80, 0x80, 0x80, 0, 1, 2, 4, 5, 6, 8, 9, 10, 12, 13, 14, 0x80, 0x80, 0x80, 0x80);
			for (; i + 8 <= n && (i * 3) + 28 <= dst.Length; i += 8)
			{
				Vector256<byte> v = Avx2.Shuffle(Vector256.LoadUnsafe(ref s, (nuint)i).AsByte(), shuffle);
				v.GetLower().StoreUnsafe(ref d, (nuint)(i * 3));
				v.GetUpper().StoreUnsafe(ref d, (nuint)((i * 3) + 12));
			}
		}

		if (SimdMath.UseVector128 && SimdMath.HasShuffle)
		{
			Vector128<byte> shuffle = Vector128.Create((byte)0, 1, 2, 4, 5, 6, 8, 9, 10, 12, 13, 14, 0x80, 0x80, 0x80, 0x80);
			for (; i + 4 <= n && (i * 3) + 16 <= dst.Length; i += 4)
			{
				SimdMath.Shuffle(Vector128.LoadUnsafe(ref s, (nuint)i).AsByte(), shuffle).StoreUnsafe(ref d, (nuint)(i * 3));
			}
		}
#endif

		for (; i < n; i++)
		{
			uint c = Unsafe.Add(ref s, i);
			int o = i * 3;
			ref byte b = ref Unsafe.Add(ref d, o);
			_ = dst[o + 2];
			b = (byte)c;
			Unsafe.Add(ref b, 1) = (byte)(c >> 8);
			Unsafe.Add(ref b, 2) = (byte)(c >> 16);
		}
	}

	/// <summary>Copies colours with the alpha byte forced to 0xFF.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void OrAlpha(ReadOnlySpan<uint> source, Span<uint> destination)
	{
		int n = source.Length;
		int i = 0;
		ref uint s = ref MemoryMarshal.GetReference(source);
		ref uint d = ref MemoryMarshal.GetReference(destination);
#if NET
		if (SimdMath.UseVector256)
		{
			Vector256<uint> alpha = Vector256.Create(0xFF000000u);
			for (; i + 8 <= n; i += 8)
			{
				(Vector256.LoadUnsafe(ref s, (nuint)i) | alpha).StoreUnsafe(ref d, (nuint)i);
			}
		}

		if (SimdMath.UseVector128Basic)
		{
			Vector128<uint> alpha = Vector128.Create(0xFF000000u);
			for (; i + 4 <= n; i += 4)
			{
				(Vector128.LoadUnsafe(ref s, (nuint)i) | alpha).StoreUnsafe(ref d, (nuint)i);
			}
		}
#endif

		for (; i < n; i++)
		{
			Unsafe.Add(ref d, i) = Unsafe.Add(ref s, i) | 0xFF000000u;
		}
	}
}
