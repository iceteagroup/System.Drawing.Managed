// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Intrinsics;
#endif

namespace System.Drawing.Engine.Raster;

/// <summary>
/// 8-bit premultiplied ARGB arithmetic (pixels as 0xAARRGGBB). Every product is rounded to nearest:
/// <c>Mul255(a, b) = round(a × b / 255)</c>, computed exactly with <c>t = a·b + 128; (t + (t &gt;&gt; 8)) &gt;&gt; 8</c>.
/// </summary>
/// <remarks>
/// GDI+ parity: unverified (GDI+'s exact rounding in its premultiplied blend; we round every product to nearest,
/// which is exact for opaque and fully transparent operands).
/// </remarks>
internal static class PixelMath
{
	private static readonly byte[] UnpremultiplyTable = CreateUnpremultiplyTable();

	/// <summary>Gets round(<paramref name="a"/> × <paramref name="b"/> / 255) for a, b in 0..255.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint Mul255(uint a, uint b)
	{
		uint t = (a * b) + 128;
		return (t + (t >> 8)) >> 8;
	}

	/// <summary>Multiplies every channel (alpha included) of <paramref name="pixel"/> by <paramref name="factor"/>/255,
	/// rounded to nearest.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint Scale(uint pixel, uint factor)
	{
		// Two channels per 32-bit lane: each 16-bit lane holds at most 255·255 + 128 + 254 < 65536, so no carries.
		uint rb = ((pixel & 0x00FF00FFu) * factor) + 0x00800080u;
		rb = ((rb + ((rb >> 8) & 0x00FF00FFu)) >> 8) & 0x00FF00FFu;
		uint ag = (((pixel >> 8) & 0x00FF00FFu) * factor) + 0x00800080u;
		ag = (ag + ((ag >> 8) & 0x00FF00FFu)) & 0xFF00FF00u;
		return rb | ag;
	}

	/// <summary>
	/// <see cref="Scale"/> of the two pixels packed in <paramref name="pair"/> (the 64-bit form of the same lane
	/// arithmetic: no lane carries into the next, so the result is the two 32-bit results side by side).
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static ulong Scale2(ulong pair, uint factor)
	{
		const ulong Mask = 0x00FF00FF00FF00FFUL;
		const ulong Half = 0x0080008000800080UL;
		ulong rb = ((pair & Mask) * factor) + Half;
		rb = ((rb + ((rb >> 8) & Mask)) >> 8) & Mask;
		ulong ag = (((pair >> 8) & Mask) * factor) + Half;
		ag = (ag + ((ag >> 8) & Mask)) & ~Mask;
		return rb | ag;
	}

	/// <summary>Source over: <c>s + d × (255 - sa) / 255</c> (premultiplied). The source must be valid
	/// premultiplied (no channel above alpha); the destination may be anything.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint Over(uint destination, uint source) => source + Scale(destination, 255 - (source >> 24));

	/// <summary>Linear interpolation: <c>s × c / 255 + d × (255 - c) / 255</c> per channel.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint Lerp(uint destination, uint source, uint coverage) => Scale(source, coverage) + Scale(destination, 255 - coverage);

	/// <summary>Converts straight ARGB to premultiplied ARGB (channels rounded to nearest).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint Premultiply(uint argb)
	{
		uint a = argb >> 24;
		if (a == 255)
		{
			return argb;
		}

		if (a == 0)
		{
			return 0;
		}

		return Scale(argb | 0xFF000000u, a);
	}

	/// <summary>Converts premultiplied ARGB to straight ARGB (channels round(c × 255 / a), clamped to 255);
	/// alpha 0 gives 0.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	public static uint Unpremultiply(uint pargb)
	{
		uint a = pargb >> 24;
		if (a == 255)
		{
			return pargb;
		}

		if (a == 0)
		{
			return 0;
		}

		ref byte table = ref ArrayCompat.GetDataReference(UnpremultiplyTable);
		nuint row = a << 8;
		uint r = Unsafe.Add(ref table, row + ((pargb >> 16) & 0xFF));
		uint g = Unsafe.Add(ref table, row + ((pargb >> 8) & 0xFF));
		uint b = Unsafe.Add(ref table, row + (pargb & 0xFF));
		return (a << 24) | (r << 16) | (g << 8) | b;
	}

	/// <summary>Computes <c>d[i] = add + Scale(d[i], factor)</c> (vectorized). Every channel of the sum must fit in a
	/// byte (true for source over, where factor = 255 - alpha(add), and for lerps).</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static void AddScaled(Span<uint> destination, uint add, uint factor)
	{
		int i = 0;
#if NET
		if (SimdMath.UseVector256 && destination.Length >= 8)
		{
			ref byte d = ref Unsafe.As<uint, byte>(ref MemoryMarshal.GetReference(destination));
			Vector256<ushort> f = Vector256.Create((ushort)factor);
			Vector256<byte> a = Vector256.Create(add).AsByte();
			for (; i <= destination.Length - 8; i += 8)
			{
				nuint offset = (nuint)i * 4;
				Vector256<byte> v = Vector256.LoadUnsafe(ref d, offset);
				(ScaleVector(v, f, f) + a).StoreUnsafe(ref d, offset);
			}
		}

		if (SimdMath.UseVector128 && destination.Length - i >= 4)
		{
			ref byte d = ref Unsafe.As<uint, byte>(ref MemoryMarshal.GetReference(destination));
			Vector128<ushort> f = Vector128.Create((ushort)factor);
			Vector128<byte> a = Vector128.Create(add).AsByte();
			for (; i <= destination.Length - 4; i += 4)
			{
				nuint offset = (nuint)i * 4;
				Vector128<byte> v = Vector128.LoadUnsafe(ref d, offset);
				(ScaleVector(v, f, f) + a).StoreUnsafe(ref d, offset);
			}
		}
#endif

		// Two pixels per 64-bit word (the scalar path of runtimes without fast vectors, Mono).
		ref uint di = ref MemoryMarshal.GetReference(destination);
		ulong add2 = add | ((ulong)add << 32);
		for (; i <= destination.Length - 2; i += 2)
		{
			ref byte p = ref Unsafe.As<uint, byte>(ref Unsafe.Add(ref di, i));
			Unsafe.WriteUnaligned(ref p, add2 + Scale2(Unsafe.ReadUnaligned<ulong>(ref p), factor));
		}

		if (i < destination.Length)
		{
			ref uint last = ref Unsafe.Add(ref di, i);
			last = add + Scale(last, factor);
		}
	}

	/// <summary>Computes <c>d[i] = s[i] + Scale(d[i], factor)</c> (vectorized). Every channel of the sum must fit in a
	/// byte (true for lerps, where s was scaled by 255 - factor).</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static void AddScaled(Span<uint> destination, ReadOnlySpan<uint> source, uint factor)
	{
		int n = Math.Min(destination.Length, source.Length);
		int i = 0;
#if NET
		if (SimdMath.UseVector256 && n >= 8)
		{
			ref byte d = ref Unsafe.As<uint, byte>(ref MemoryMarshal.GetReference(destination));
			ref byte s = ref Unsafe.As<uint, byte>(ref MemoryMarshal.GetReference(source));
			Vector256<ushort> f = Vector256.Create((ushort)factor);
			for (; i <= n - 8; i += 8)
			{
				nuint offset = (nuint)i * 4;
				Vector256<byte> v = Vector256.LoadUnsafe(ref d, offset);
				(ScaleVector(v, f, f) + Vector256.LoadUnsafe(ref s, offset)).StoreUnsafe(ref d, offset);
			}
		}

		if (SimdMath.UseVector128 && n - i >= 4)
		{
			ref byte d = ref Unsafe.As<uint, byte>(ref MemoryMarshal.GetReference(destination));
			ref byte s = ref Unsafe.As<uint, byte>(ref MemoryMarshal.GetReference(source));
			Vector128<ushort> f = Vector128.Create((ushort)factor);
			for (; i <= n - 4; i += 4)
			{
				nuint offset = (nuint)i * 4;
				Vector128<byte> v = Vector128.LoadUnsafe(ref d, offset);
				(ScaleVector(v, f, f) + Vector128.LoadUnsafe(ref s, offset)).StoreUnsafe(ref d, offset);
			}
		}
#endif

		ref uint dr = ref MemoryMarshal.GetReference(destination);
		ref uint sr = ref MemoryMarshal.GetReference(source);
		for (; i <= n - 2; i += 2)
		{
			ref byte p = ref Unsafe.As<uint, byte>(ref Unsafe.Add(ref dr, i));
			ulong sum = Unsafe.ReadUnaligned<ulong>(ref Unsafe.As<uint, byte>(ref Unsafe.Add(ref sr, i))) + Scale2(Unsafe.ReadUnaligned<ulong>(ref p), factor);
			Unsafe.WriteUnaligned(ref p, sum);
		}

		if (i < n)
		{
			ref uint last = ref Unsafe.Add(ref dr, i);
			last = Unsafe.Add(ref sr, i) + Scale(last, factor);
		}
	}

	/// <summary>Computes <c>v[i] = Scale(v[i], factor)</c> (vectorized).</summary>
	public static void ScaleInPlace(Span<uint> values, uint factor)
	{
		if (factor == 255)
		{
			return;
		}

		if (factor == 0)
		{
			values.Clear();
			return;
		}

		AddScaled(values, 0, factor);
	}

	/// <summary>
	/// An opacity mask: <c>d[i] = Scale(d[i], alpha(mask[i]))</c>, every channel of the premultiplied pixels multiplied
	/// by the mask's alpha (vectorized, the same bytes on every path).
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static void MultiplyByAlpha(Span<uint> destination, ReadOnlySpan<uint> mask)
	{
		int n = Math.Min(destination.Length, mask.Length);
		int i = 0;
		ref uint d = ref MemoryMarshal.GetReference(destination);
		ref uint s = ref MemoryMarshal.GetReference(mask);
#if NET
		// Scale's lane arithmetic on 16-bit lanes (see Over): red and blue, then alpha and green.
		if (Vector512.IsHardwareAccelerated && SimdMath.UseNative)
		{
			Vector512<uint> lanes = Vector512.Create(0x00FF00FFu);
			Vector512<ushort> half = Vector512.Create((ushort)128);
			Vector512<ushort> high = Vector512.Create((ushort)0xFF00);
			for (; i <= n - 16; i += 16)
			{
				Vector512<uint> dv = Vector512.LoadUnsafe(ref d, (nuint)i);
				Vector512<ushort> f = (Vector512.ShiftRightLogical(Vector512.LoadUnsafe(ref s, (nuint)i), 24) * Vector512.Create(0x00010001u)).AsUInt16();
				Vector512<ushort> rb = ((dv & lanes).AsUInt16() * f) + half;
				rb = Vector512.ShiftRightLogical(rb + Vector512.ShiftRightLogical(rb, 8), 8);
				Vector512<ushort> ag = ((Vector512.ShiftRightLogical(dv, 8) & lanes).AsUInt16() * f) + half;
				ag = (ag + Vector512.ShiftRightLogical(ag, 8)) & high;
				(rb.AsUInt32() | ag.AsUInt32()).StoreUnsafe(ref d, (nuint)i);
			}
		}

		if (SimdMath.UseVector256)
		{
			Vector256<uint> lanes = Vector256.Create(0x00FF00FFu);
			Vector256<ushort> half = Vector256.Create((ushort)128);
			Vector256<ushort> high = Vector256.Create((ushort)0xFF00);
			for (; i <= n - 8; i += 8)
			{
				Vector256<uint> dv = Vector256.LoadUnsafe(ref d, (nuint)i);
				Vector256<ushort> f = (Vector256.ShiftRightLogical(Vector256.LoadUnsafe(ref s, (nuint)i), 24) * Vector256.Create(0x00010001u)).AsUInt16();
				Vector256<ushort> rb = ((dv & lanes).AsUInt16() * f) + half;
				rb = Vector256.ShiftRightLogical(rb + Vector256.ShiftRightLogical(rb, 8), 8);
				Vector256<ushort> ag = ((Vector256.ShiftRightLogical(dv, 8) & lanes).AsUInt16() * f) + half;
				ag = (ag + Vector256.ShiftRightLogical(ag, 8)) & high;
				(rb.AsUInt32() | ag.AsUInt32()).StoreUnsafe(ref d, (nuint)i);
			}
		}

		if (SimdMath.UseVector128)
		{
			Vector128<uint> lanes = Vector128.Create(0x00FF00FFu);
			Vector128<ushort> half = Vector128.Create((ushort)128);
			Vector128<ushort> high = Vector128.Create((ushort)0xFF00);
			for (; i <= n - 4; i += 4)
			{
				Vector128<uint> dv = Vector128.LoadUnsafe(ref d, (nuint)i);
				Vector128<ushort> f = (Vector128.ShiftRightLogical(Vector128.LoadUnsafe(ref s, (nuint)i), 24) * Vector128.Create(0x00010001u)).AsUInt16();
				Vector128<ushort> rb = ((dv & lanes).AsUInt16() * f) + half;
				rb = Vector128.ShiftRightLogical(rb + Vector128.ShiftRightLogical(rb, 8), 8);
				Vector128<ushort> ag = ((Vector128.ShiftRightLogical(dv, 8) & lanes).AsUInt16() * f) + half;
				ag = (ag + Vector128.ShiftRightLogical(ag, 8)) & high;
				(rb.AsUInt32() | ag.AsUInt32()).StoreUnsafe(ref d, (nuint)i);
			}
		}
#endif

		for (; i < n; i++)
		{
			uint a = Unsafe.Add(ref s, i) >> 24;
			ref uint p = ref Unsafe.Add(ref d, i);
			p = a == 255 ? p : Scale(p, a);
		}
	}

	/// <summary>Source over for a span: <c>d[i] = s[i] + Scale(d[i], 255 - alpha(s[i]))</c> (vectorized).</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static void Over(Span<uint> destination, ReadOnlySpan<uint> source)
	{
		int n = Math.Min(destination.Length, source.Length);
		int i = 0;
#if NET
		if (Vector512.IsHardwareAccelerated && SimdMath.UseNative && n >= 16)
		{
			// The lane arithmetic of Scale on 16-bit lanes (red and blue, then alpha and green, one byte per lane):
			// x × f + 128 + ((x × f + 128) >> 8) stays below 65536, so the result is Scale's, without widening.
			ref uint d = ref MemoryMarshal.GetReference(destination);
			ref uint s = ref MemoryMarshal.GetReference(source);
			Vector512<uint> mask = Vector512.Create(0x00FF00FFu);
			Vector512<ushort> half = Vector512.Create((ushort)128);
			Vector512<uint> ones = Vector512.Create(0x00FF00FFu);
			for (; i <= n - 16; i += 16)
			{
				Vector512<uint> sv = Vector512.LoadUnsafe(ref s, (nuint)i);
				Vector512<uint> dv = Vector512.LoadUnsafe(ref d, (nuint)i);

				// 255 - alpha in both 16-bit halves of each pixel.
				Vector512<ushort> f = (ones - (Vector512.ShiftRightLogical(sv, 24) * Vector512.Create(0x00010001u))).AsUInt16();
				Vector512<ushort> rb = ((dv & mask).AsUInt16() * f) + half;
				rb = Vector512.ShiftRightLogical(rb + Vector512.ShiftRightLogical(rb, 8), 8);
				Vector512<ushort> ag = ((Vector512.ShiftRightLogical(dv, 8) & mask).AsUInt16() * f) + half;
				ag = (ag + Vector512.ShiftRightLogical(ag, 8)) & Vector512.Create((ushort)0xFF00);
				(sv + (rb.AsUInt32() | ag.AsUInt32())).StoreUnsafe(ref d, (nuint)i);
			}
		}

		if (SimdMath.UseVector256 && n - i >= 8)
		{
			ref byte d = ref Unsafe.As<uint, byte>(ref MemoryMarshal.GetReference(destination));
			ref byte s = ref Unsafe.As<uint, byte>(ref MemoryMarshal.GetReference(source));
			Vector256<uint> spread = Vector256.Create(0x01010101u);
			for (; i <= n - 8; i += 8)
			{
				nuint offset = (nuint)i * 4;
				Vector256<byte> sv = Vector256.LoadUnsafe(ref s, offset);
				Vector256<byte> inv = ~(Vector256.ShiftRightLogical(sv.AsUInt32(), 24) * spread).AsByte();
				(Vector256<ushort> flo, Vector256<ushort> fhi) = Vector256.Widen(inv);
				Vector256<byte> dv = Vector256.LoadUnsafe(ref d, offset);
				(ScaleVector(dv, flo, fhi) + sv).StoreUnsafe(ref d, offset);
			}
		}

		if (SimdMath.UseVector128 && n - i >= 4)
		{
			ref byte d = ref Unsafe.As<uint, byte>(ref MemoryMarshal.GetReference(destination));
			ref byte s = ref Unsafe.As<uint, byte>(ref MemoryMarshal.GetReference(source));
			Vector128<uint> spread = Vector128.Create(0x01010101u);
			for (; i <= n - 4; i += 4)
			{
				nuint offset = (nuint)i * 4;
				Vector128<byte> sv = Vector128.LoadUnsafe(ref s, offset);

				// 255 - alpha, broadcast to the four bytes of each pixel.
				Vector128<byte> inv = ~(Vector128.ShiftRightLogical(sv.AsUInt32(), 24) * spread).AsByte();
				(Vector128<ushort> flo, Vector128<ushort> fhi) = Vector128.Widen(inv);
				Vector128<byte> dv = Vector128.LoadUnsafe(ref d, offset);
				(ScaleVector(dv, flo, fhi) + sv).StoreUnsafe(ref d, offset);
			}
		}
#endif

		ref uint dr = ref MemoryMarshal.GetReference(destination);
		ref uint sr = ref MemoryMarshal.GetReference(source);
		for (; i < n; i++)
		{
			uint sp = Unsafe.Add(ref sr, i);
			ref uint dp = ref Unsafe.Add(ref dr, i);
			if (sp >= 0xFF000000u)
			{
				// An opaque source replaces the pixel: Over(d, s) = s + Scale(d, 0) = s.
				dp = sp;
			}
			else if (sp != 0)
			{
				dp = Over(dp, sp);
			}
		}
	}

	/// <summary>
	/// Blends a source through per-pixel coverage: <c>d[i] = Over(d[i], Scale(s, c[i]))</c>, or with
	/// <paramref name="copy"/> the lerp <c>Scale(s, c[i]) + Scale(d[i], 255 - c[i])</c> (vectorized). The source is
	/// <paramref name="source"/> when it is not empty, else <paramref name="solid"/>; it must be valid premultiplied.
	/// Pixels with coverage 0 are unchanged.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static void BlendCoverage(Span<uint> destination, ReadOnlySpan<uint> source, uint solid, ReadOnlySpan<byte> coverage, bool copy)
	{
		int n = Math.Min(destination.Length, coverage.Length);
		bool hasSource = !source.IsEmpty;
		if (hasSource)
		{
			n = Math.Min(n, source.Length);
		}
		else if (!copy)
		{
			ref uint first = ref MemoryMarshal.GetReference(destination);
			SolidOverCoverage(ref first, ref MemoryMarshal.GetReference(coverage), n, solid);
			return;
		}

		int i = 0;
		ref byte d = ref Unsafe.As<uint, byte>(ref MemoryMarshal.GetReference(destination));
		ref byte s = ref Unsafe.As<uint, byte>(ref MemoryMarshal.GetReference(source));
		ref byte c = ref MemoryMarshal.GetReference(coverage);
#if NET
		if (SimdMath.UseVector256 && n >= 8)
		{
			Vector256<byte> solidV = Vector256.Create(solid).AsByte();
			Vector256<uint> spread = Vector256.Create(0x01010101u);
			for (; i <= n - 8; i += 8)
			{
				ulong cover = Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref c, i));
				if (cover == 0)
				{
					continue;
				}

				nuint offset = (nuint)i * 4;
				Vector256<byte> sv = hasSource ? Vector256.LoadUnsafe(ref s, offset) : solidV;
				(Vector128<uint> c0, Vector128<uint> c1) = Vector128.Widen(Vector128.WidenLower(Vector128.CreateScalar(cover).AsByte()));
				Vector256<byte> factor = (Vector256.Create(c0, c1) * spread).AsByte();
				(Vector256<ushort> flo, Vector256<ushort> fhi) = Vector256.Widen(factor);
				Vector256<byte> scaled = ScaleVector(sv, flo, fhi);
				Vector256<byte> inv = copy ? ~factor : ~(Vector256.ShiftRightLogical(scaled.AsUInt32(), 24) * spread).AsByte();
				(flo, fhi) = Vector256.Widen(inv);
				(ScaleVector(Vector256.LoadUnsafe(ref d, offset), flo, fhi) + scaled).StoreUnsafe(ref d, offset);
			}
		}

		if (SimdMath.UseVector128 && n - i >= 4)
		{
			Vector128<byte> solidV = Vector128.Create(solid).AsByte();
			Vector128<uint> spread = Vector128.Create(0x01010101u);
			for (; i <= n - 4; i += 4)
			{
				uint cover = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref c, i));
				if (cover == 0)
				{
					continue;
				}

				nuint offset = (nuint)i * 4;
				Vector128<byte> sv = hasSource ? Vector128.LoadUnsafe(ref s, offset) : solidV;
				Vector128<uint> c32 = Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalar(cover).AsByte()));
				Vector128<byte> factor = (c32 * spread).AsByte();
				(Vector128<ushort> flo, Vector128<ushort> fhi) = Vector128.Widen(factor);
				Vector128<byte> scaled = ScaleVector(sv, flo, fhi);
				Vector128<byte> inv = copy ? ~factor : ~(Vector128.ShiftRightLogical(scaled.AsUInt32(), 24) * spread).AsByte();
				(flo, fhi) = Vector128.Widen(inv);
				(ScaleVector(Vector128.LoadUnsafe(ref d, offset), flo, fhi) + scaled).StoreUnsafe(ref d, offset);
			}
		}
#endif

		ref uint dr = ref Unsafe.As<byte, uint>(ref d);
		ref uint sr = ref Unsafe.As<byte, uint>(ref s);
		for (; i < n; i++)
		{
			uint cv = Unsafe.Add(ref c, i);
			if (cv == 0)
			{
				continue;
			}

			uint sp = hasSource ? Unsafe.Add(ref sr, i) : solid;
			ref uint dp = ref Unsafe.Add(ref dr, i);
			dp = copy ? (cv == 255 ? sp : Lerp(dp, sp, cv)) : Over(dp, Scale(sp, cv));
		}
	}

	/// <summary>
	/// Widens the columns <paramref name="start"/> to <paramref name="end"/> to a multiple of four inside the mask
	/// (to the right first), so a row blends in whole vectors of four pixels: the added pixels have coverage 0.
	/// </summary>
	/// <param name="start">The first column.</param>
	/// <param name="end">The end column (exclusive).</param>
	/// <param name="width">The mask width.</param>
	/// <returns>The widened columns.</returns>
	public static (short Start, short End) WidenToVectors(int start, int end, int width)
	{
		int pad = (-(end - start)) & 3;
		int right = Math.Min(width - end, pad);
		return ((short)Math.Max(0, start - (pad - right)), (short)(end + right));
	}

	/// <summary>
	/// Blends a solid colour over the rows of a coverage mask: for each row r, the pixels from
	/// <paramref name="rowStart"/>[r] to <paramref name="rowEnd"/>[r] of the destination row at
	/// <paramref name="destination"/> + r · <paramref name="stride"/> bytes get <see cref="BlendCoverage"/> (source
	/// over) with the mask row at <paramref name="coverage"/> + r · <paramref name="width"/>.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static void SolidOverMask(Span<byte> destination, int stride, ReadOnlySpan<byte> coverage, int width, ReadOnlySpan<short> rowStart, ReadOnlySpan<short> rowEnd, uint solid)
	{
		int height = Math.Min(rowStart.Length, rowEnd.Length);
		if (height == 0)
		{
			return;
		}

		ref byte d0 = ref MemoryMarshal.GetReference(destination);
		ref byte c0 = ref MemoryMarshal.GetReference(coverage);
		for (int row = 0; row < height; row++)
		{
			int s = rowStart[row], e = rowEnd[row];
			if (e <= s)
			{
				continue;
			}

			// The bounds of the row, checked once.
			_ = destination.Slice((row * stride) + (s * 4), (e - s) * 4);
			_ = coverage.Slice((row * width) + s, e - s);
			SolidOverCoverage(ref Unsafe.As<byte, uint>(ref Unsafe.Add(ref d0, (row * stride) + (s * 4))), ref Unsafe.Add(ref c0, (row * width) + s), e - s, solid);
		}
	}

	/// <summary>
	/// <c>d[i] = Over(d[i], Scale(solid, c[i]))</c> for <paramref name="n"/> pixels (coverage 0 leaves a pixel as it is):
	/// the solid colour widened once, the coverage spread to the four bytes of its pixel with one shuffle where there is
	/// one, and for an opaque colour 255 - alpha taken from the coverage itself (Scale(255, c) = c).
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void SolidOverCoverage(ref uint d, ref byte c, int n, uint solid)
	{
		int i = 0;
		bool opaque = solid >= 0xFF000000u;
#if NET
		if (SimdMath.UseVector256 && n >= 8)
		{
			(Vector256<ushort> sl, Vector256<ushort> sh) = Vector256.Widen(Vector256.Create(solid).AsByte());
			Vector256<uint> spread = Vector256.Create(0x01010101u);
			for (; i <= n - 8; i += 8)
			{
				ulong cover = Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref c, i));
				if (cover == 0)
				{
					continue;
				}

				(Vector128<uint> a, Vector128<uint> b) = Vector128.Widen(Vector128.WidenLower(Vector128.CreateScalar(cover).AsByte()));
				Vector256<byte> factor = (Vector256.Create(a, b) * spread).AsByte();
				(Vector256<ushort> flo, Vector256<ushort> fhi) = Vector256.Widen(factor);
				Vector256<byte> scaled = Vector256.Narrow(Scale16(sl, flo), Scale16(sh, fhi));
				Vector256<byte> inv = opaque ? ~factor : ~(Vector256.ShiftRightLogical(scaled.AsUInt32(), 24) * spread).AsByte();
				(flo, fhi) = Vector256.Widen(inv);
				ref uint di = ref Unsafe.Add(ref d, i);
				(ScaleVector(Vector256.LoadUnsafe(ref di).AsByte(), flo, fhi) + scaled).AsUInt32().StoreUnsafe(ref di);
			}
		}

		if (SimdMath.UseVector128 && n - i >= 4)
		{
			(Vector128<ushort> sl, Vector128<ushort> sh) = Vector128.Widen(Vector128.Create(solid).AsByte());
			Vector128<uint> spread = Vector128.Create(0x01010101u);
			Vector128<byte> spreadIndices = Vector128.Create((byte)0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3);
			bool shuffle = SimdMath.HasShuffle;
			for (; i <= n - 4; i += 4)
			{
				uint cover = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref c, i));
				if (cover == 0)
				{
					continue;
				}

				Vector128<byte> factor = shuffle
					? SimdMath.Shuffle(Vector128.CreateScalar(cover).AsByte(), spreadIndices)
					: (Vector128.WidenLower(Vector128.WidenLower(Vector128.CreateScalar(cover).AsByte())) * spread).AsByte();
				(Vector128<ushort> flo, Vector128<ushort> fhi) = Vector128.Widen(factor);
				Vector128<byte> scaled = Vector128.Narrow(Scale16(sl, flo), Scale16(sh, fhi));
				Vector128<byte> inv = opaque ? ~factor : ~(Vector128.ShiftRightLogical(scaled.AsUInt32(), 24) * spread).AsByte();
				(flo, fhi) = Vector128.Widen(inv);
				ref uint di = ref Unsafe.Add(ref d, i);
				(ScaleVector(Vector128.LoadUnsafe(ref di).AsByte(), flo, fhi) + scaled).AsUInt32().StoreUnsafe(ref di);
			}
		}
#endif

		for (; i < n; i++)
		{
			uint cv = Unsafe.Add(ref c, i);
			if (cv != 0)
			{
				ref uint di = ref Unsafe.Add(ref d, i);

				// Full coverage of an opaque colour replaces the pixel (Scale(solid, 255) = solid, Scale(d, 0) = 0).
				di = opaque && cv == 255 ? solid : Over(di, Scale(solid, cv));
			}
		}
	}

#if NET
	/// <summary>round(v · f / 255) per 16-bit lane (v, f in 0..255), as <see cref="Mul255"/>.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector128<ushort> Scale16(Vector128<ushort> v, Vector128<ushort> f)
	{
		Vector128<ushort> t = (v * f) + Vector128.Create((ushort)128);
		return Vector128.ShiftRightLogical(t + Vector128.ShiftRightLogical(t, 8), 8);
	}

	/// <summary>round(v · f / 255) per 16-bit lane (v, f in 0..255), as <see cref="Mul255"/>.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector256<ushort> Scale16(Vector256<ushort> v, Vector256<ushort> f)
	{
		Vector256<ushort> t = (v * f) + Vector256.Create((ushort)128);
		return Vector256.ShiftRightLogical(t + Vector256.ShiftRightLogical(t, 8), 8);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector128<byte> ScaleVector(Vector128<byte> v, Vector128<ushort> factorLow, Vector128<ushort> factorHigh)
	{
		Vector128<ushort> half = Vector128.Create((ushort)128);
		(Vector128<ushort> lo, Vector128<ushort> hi) = Vector128.Widen(v);
		lo = (lo * factorLow) + half;
		hi = (hi * factorHigh) + half;
		lo = Vector128.ShiftRightLogical(lo + Vector128.ShiftRightLogical(lo, 8), 8);
		hi = Vector128.ShiftRightLogical(hi + Vector128.ShiftRightLogical(hi, 8), 8);
		return Vector128.Narrow(lo, hi);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector256<byte> ScaleVector(Vector256<byte> v, Vector256<ushort> factorLow, Vector256<ushort> factorHigh)
	{
		Vector256<ushort> half = Vector256.Create((ushort)128);
		(Vector256<ushort> lo, Vector256<ushort> hi) = Vector256.Widen(v);
		lo = (lo * factorLow) + half;
		hi = (hi * factorHigh) + half;
		lo = Vector256.ShiftRightLogical(lo + Vector256.ShiftRightLogical(lo, 8), 8);
		hi = Vector256.ShiftRightLogical(hi + Vector256.ShiftRightLogical(hi, 8), 8);
		return Vector256.Narrow(lo, hi);
	}
#endif

	private static byte[] CreateUnpremultiplyTable()
	{
		var table = new byte[256 * 256];
		for (int a = 1; a < 256; a++)
		{
			for (int c = 0; c < 256; c++)
			{
				table[(a << 8) | c] = (byte)Math.Min(255, ((c * 255) + (a / 2)) / a);
			}
		}

		return table;
	}
}
