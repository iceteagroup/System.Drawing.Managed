// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Intrinsics;
#endif

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>The VP8 loop filters (RFC 6386 section 15): the normal macroblock/subblock filters and the simple filter.</summary>
/// <remarks>
/// <see cref="Edge"/> filters eight segments at a time with 16-bit vector lanes when <c>SimdMath.UseVector128</c>
/// (bit-exact with the scalar definitions, which remain the fallback).
/// </remarks>
[SkipLocalsInit]
internal static class Vp8LoopFilter
{
	/// <summary>Filter kind: the normal inter-macroblock filter.</summary>
	public const int KindMacroblock = 0;

	/// <summary>Filter kind: the normal inter-subblock filter.</summary>
	public const int KindSubblock = 1;

	/// <summary>Filter kind: the simple filter.</summary>
	public const int KindSimple = 2;

	/// <summary>Filters <paramref name="count"/> (a multiple of 8) segments across one edge.</summary>
	/// <param name="p">The plane.</param>
	/// <param name="offset">The offset of q0 of the first segment.</param>
	/// <param name="step">1 for a vertical edge, the stride for a horizontal edge.</param>
	/// <param name="advance">The distance between two segments (the stride for a vertical edge, 1 for a horizontal edge).</param>
	/// <param name="count">The number of segments.</param>
	/// <param name="kind">The filter kind.</param>
	/// <param name="edgeLimit">The edge limit.</param>
	/// <param name="interiorLimit">The interior limit (normal filters).</param>
	/// <param name="hevThreshold">The high edge variance threshold (normal filters).</param>
	public static void Edge(byte[] p, int offset, int step, int advance, int count, int kind, int edgeLimit, int interiorLimit, int hevThreshold)
	{
#if NET
		if (!SimdMath.UseVector128)
#endif
		{
			switch (kind)
			{
				case KindMacroblock:
					MacroblockEdge(p, offset, step, advance, count, edgeLimit, interiorLimit, hevThreshold);
					break;
				case KindSubblock:
					SubblockEdge(p, offset, step, advance, count, edgeLimit, interiorLimit, hevThreshold);
					break;
				default:
					SimpleEdge(p, offset, step, advance, count, edgeLimit);
					break;
			}

			return;
		}

#if NET
		Span<ulong> rows = stackalloc ulong[8];
		for (int g = 0; g < count; g += 8, offset += 8 * advance)
		{
			Vector128<short> p3, p2, p1, p0, q0, q1, q2, q3;
			if (step == 1)
			{
				// Vertical edge: each segment is 8 bytes of one row; transpose the 8×8 bytes so each vector holds one position.
				for (int r = 0; r < 8; r++)
				{
					rows[r] = MemoryMarshal.Read<ulong>(p.AsSpan(offset + (r * advance) - 4, 8));
				}

				Transpose(rows);
				p3 = Widen(rows[0]);
				p2 = Widen(rows[1]);
				p1 = Widen(rows[2]);
				p0 = Widen(rows[3]);
				q0 = Widen(rows[4]);
				q1 = Widen(rows[5]);
				q2 = Widen(rows[6]);
				q3 = Widen(rows[7]);
			}
			else
			{
				p3 = LoadRow(p, offset - (4 * step));
				p2 = LoadRow(p, offset - (3 * step));
				p1 = LoadRow(p, offset - (2 * step));
				p0 = LoadRow(p, offset - step);
				q0 = LoadRow(p, offset);
				q1 = LoadRow(p, offset + step);
				q2 = LoadRow(p, offset + (2 * step));
				q3 = LoadRow(p, offset + (3 * step));
			}

			FilterLanes(kind, edgeLimit, interiorLimit, hevThreshold, p3, ref p2, ref p1, ref p0, ref q0, ref q1, ref q2, q3);

			if (step == 1)
			{
				rows[1] = Narrow(p2);
				rows[2] = Narrow(p1);
				rows[3] = Narrow(p0);
				rows[4] = Narrow(q0);
				rows[5] = Narrow(q1);
				rows[6] = Narrow(q2);
				Transpose(rows);
				for (int r = 0; r < 8; r++)
				{
					MemoryMarshal.Write(p.AsSpan(offset + (r * advance) - 4, 8), in rows[r]);
				}
			}
			else
			{
				StoreRow(p, offset - (3 * step), p2);
				StoreRow(p, offset - (2 * step), p1);
				StoreRow(p, offset - step, p0);
				StoreRow(p, offset, q0);
				StoreRow(p, offset + step, q1);
				StoreRow(p, offset + (2 * step), q2);
			}
		}
#endif
	}

#if NET
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector128<short> LoadRow(byte[] p, int offset) => Widen(MemoryMarshal.Read<ulong>(p.AsSpan(offset, 8)));

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void StoreRow(byte[] p, int offset, Vector128<short> v)
	{
		ulong bytes = Narrow(v);
		MemoryMarshal.Write(p.AsSpan(offset, 8), in bytes);
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector128<short> Widen(ulong bytes) => Vector128.WidenLower(Vector128.CreateScalarUnsafe(bytes).AsByte()).AsInt16();

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static ulong Narrow(Vector128<short> v) => Vector128.Narrow(v.AsUInt16(), v.AsUInt16()).AsUInt64().ToScalar();
#endif

	/// <summary>Transposes an 8×8 byte matrix held as eight little-endian rows (swapping row/column bits 2, 1, 0).</summary>
	private static void Transpose(Span<ulong> r)
	{
		for (int i = 0; i < 4; i++)
		{
			ulong a = r[i], b = r[i + 4];
			r[i] = (a & 0x00000000FFFFFFFFUL) | (b << 32);
			r[i + 4] = (a >> 32) | (b & 0xFFFFFFFF00000000UL);
		}

		for (int i = 0; i < 8; i += 4)
		{
			for (int j = i; j < i + 2; j++)
			{
				ulong a = r[j], b = r[j + 2];
				r[j] = (a & 0x0000FFFF0000FFFFUL) | ((b & 0x0000FFFF0000FFFFUL) << 16);
				r[j + 2] = ((a >> 16) & 0x0000FFFF0000FFFFUL) | (b & 0xFFFF0000FFFF0000UL);
			}
		}

		for (int j = 0; j < 8; j += 2)
		{
			ulong a = r[j], b = r[j + 1];
			r[j] = (a & 0x00FF00FF00FF00FFUL) | ((b & 0x00FF00FF00FF00FFUL) << 8);
			r[j + 1] = ((a >> 8) & 0x00FF00FF00FF00FFUL) | (b & 0xFF00FF00FF00FF00UL);
		}
	}

#if NET
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector128<short> Clamp8(Vector128<short> v) => Vector128.Min(Vector128.Max(v, Vector128.Create((short)-128)), Vector128.Create((short)127));

	private static void FilterLanes(
		int kind,
		int edgeLimit,
		int interiorLimit,
		int hevThreshold,
		Vector128<short> p3,
		ref Vector128<short> p2,
		ref Vector128<short> p1,
		ref Vector128<short> p0,
		ref Vector128<short> q0,
		ref Vector128<short> q1,
		ref Vector128<short> q2,
		Vector128<short> q3)
	{
		Vector128<short> e = Vector128.Create((short)edgeLimit);
		Vector128<short> mask = Vector128.LessThanOrEqual(
			(Vector128.Abs(p0 - q0) * Vector128.Create((short)2)) + Vector128.ShiftRightArithmetic(Vector128.Abs(p1 - q1), 1), e);
		Vector128<short> hev = Vector128<short>.Zero;
		if (kind != KindSimple)
		{
			Vector128<short> i = Vector128.Create((short)interiorLimit);
			mask &= Vector128.LessThanOrEqual(Vector128.Abs(p3 - p2), i) & Vector128.LessThanOrEqual(Vector128.Abs(p2 - p1), i)
				& Vector128.LessThanOrEqual(Vector128.Abs(p1 - p0), i) & Vector128.LessThanOrEqual(Vector128.Abs(q3 - q2), i)
				& Vector128.LessThanOrEqual(Vector128.Abs(q2 - q1), i) & Vector128.LessThanOrEqual(Vector128.Abs(q1 - q0), i);
			Vector128<short> t = Vector128.Create((short)hevThreshold);
			hev = Vector128.GreaterThan(Vector128.Abs(p1 - p0), t) | Vector128.GreaterThan(Vector128.Abs(q1 - q0), t);
		}

		if (mask == Vector128<short>.Zero)
		{
			return;
		}

		Vector128<short> bias = Vector128.Create((short)128);
		Vector128<short> sp2 = p2 - bias, sp1 = p1 - bias, sp0 = p0 - bias, sq0 = q0 - bias, sq1 = q1 - bias, sq2 = q2 - bias;
		Vector128<short> three = Vector128.Create((short)3);
		Vector128<short> outer = Clamp8(sp1 - sq1);
		Vector128<short> useOuter = kind == KindSubblock ? hev : Vector128<short>.AllBitsSet;
		Vector128<short> a = Clamp8((outer & useOuter) + (three * (sq0 - sp0)));
		Vector128<short> f1 = Vector128.ShiftRightArithmetic(Clamp8(a + Vector128.Create((short)4)), 3);
		Vector128<short> f2 = Vector128.ShiftRightArithmetic(Clamp8(a + three), 3);
		Vector128<short> nq0 = Clamp8(sq0 - f1) + bias;
		Vector128<short> np0 = Clamp8(sp0 + f2) + bias;
		if (kind == KindSimple)
		{
			q0 = Vector128.ConditionalSelect(mask, nq0, q0);
			p0 = Vector128.ConditionalSelect(mask, np0, p0);
			return;
		}

		if (kind == KindSubblock)
		{
			Vector128<short> a2 = Vector128.ShiftRightArithmetic(f1 + Vector128.Create((short)1), 1);
			Vector128<short> inner = mask & ~hev;
			q1 = Vector128.ConditionalSelect(inner, Clamp8(sq1 - a2) + bias, q1);
			p1 = Vector128.ConditionalSelect(inner, Clamp8(sp1 + a2) + bias, p1);
			q0 = Vector128.ConditionalSelect(mask, nq0, q0);
			p0 = Vector128.ConditionalSelect(mask, np0, p0);
			return;
		}

		// Macroblock edge: hev lanes use the common adjustment (a is w here); the others spread 27/18/9 sevenths.
		Vector128<short> round = Vector128.Create((short)63);
		Vector128<short> a27 = Clamp8(Vector128.ShiftRightArithmetic((Vector128.Create((short)27) * a) + round, 7));
		Vector128<short> a18 = Clamp8(Vector128.ShiftRightArithmetic((Vector128.Create((short)18) * a) + round, 7));
		Vector128<short> a9 = Clamp8(Vector128.ShiftRightArithmetic((Vector128.Create((short)9) * a) + round, 7));
		Vector128<short> wide = mask & ~hev;
		Vector128<short> narrow = mask & hev;
		q0 = Vector128.ConditionalSelect(wide, Clamp8(sq0 - a27) + bias, Vector128.ConditionalSelect(narrow, nq0, q0));
		p0 = Vector128.ConditionalSelect(wide, Clamp8(sp0 + a27) + bias, Vector128.ConditionalSelect(narrow, np0, p0));
		q1 = Vector128.ConditionalSelect(wide, Clamp8(sq1 - a18) + bias, q1);
		p1 = Vector128.ConditionalSelect(wide, Clamp8(sp1 + a18) + bias, p1);
		q2 = Vector128.ConditionalSelect(wide, Clamp8(sq2 - a9) + bias, q2);
		p2 = Vector128.ConditionalSelect(wide, Clamp8(sp2 + a9) + bias, p2);
	}
#endif

	/// <summary>Computes the interior limit for a filter level and sharpness (RFC 6386 section 15.4).</summary>
	/// <param name="level">The loop filter level (1-63).</param>
	/// <param name="sharpness">The sharpness (0-7).</param>
	/// <returns>The interior limit.</returns>
	public static int InteriorLimit(int level, int sharpness)
	{
		int limit = level;
		if (sharpness != 0)
		{
			limit >>= sharpness > 4 ? 2 : 1;
			if (limit > 9 - sharpness)
			{
				limit = 9 - sharpness;
			}
		}

		return limit == 0 ? 1 : limit;
	}

	/// <summary>Computes the high edge variance threshold of a key frame (RFC 6386 section 15.4).</summary>
	/// <param name="level">The loop filter level.</param>
	/// <returns>The threshold.</returns>
	public static int HevThreshold(int level) => level >= 40 ? 2 : level >= 15 ? 1 : 0;

	/// <summary>
	/// Filters <paramref name="count"/> segments across an edge with the normal macroblock-edge filter.
	/// </summary>
	/// <param name="p">The plane.</param>
	/// <param name="offset">The offset of the first pixel after the edge (q0) of the first segment.</param>
	/// <param name="step">The distance between the pixels of one segment (1 for a vertical edge, the stride for a horizontal edge).</param>
	/// <param name="advance">The distance between two segments.</param>
	/// <param name="count">The number of segments.</param>
	/// <param name="edgeLimit">The edge limit.</param>
	/// <param name="interiorLimit">The interior limit.</param>
	/// <param name="hevThreshold">The high edge variance threshold.</param>
	public static void MacroblockEdge(byte[] p, int offset, int step, int advance, int count, int edgeLimit, int interiorLimit, int hevThreshold)
	{
		for (int i = 0; i < count; i++, offset += advance)
		{
			int p3 = p[offset - (4 * step)], p2 = p[offset - (3 * step)], p1 = p[offset - (2 * step)], p0 = p[offset - step];
			int q0 = p[offset], q1 = p[offset + step], q2 = p[offset + (2 * step)], q3 = p[offset + (3 * step)];
			if (!FilterYes(interiorLimit, edgeLimit, p3, p2, p1, p0, q0, q1, q2, q3))
			{
				continue;
			}

			int sp1 = p1 - 128, sp0 = p0 - 128, sq0 = q0 - 128, sq1 = q1 - 128;
			if (Hev(hevThreshold, p1, p0, q0, q1))
			{
				CommonAdjust(true, p, offset, step, sp1, sp0, sq0, sq1);
				continue;
			}

			int sp2 = p2 - 128, sq2 = q2 - 128;
			int w = C(C(sp1 - sq1) + (3 * (sq0 - sp0)));
			int a = C(((27 * w) + 63) >> 7);
			p[offset] = S2U(sq0 - a);
			p[offset - step] = S2U(sp0 + a);
			a = C(((18 * w) + 63) >> 7);
			p[offset + step] = S2U(sq1 - a);
			p[offset - (2 * step)] = S2U(sp1 + a);
			a = C(((9 * w) + 63) >> 7);
			p[offset + (2 * step)] = S2U(sq2 - a);
			p[offset - (3 * step)] = S2U(sp2 + a);
		}
	}

	/// <summary>Filters <paramref name="count"/> segments across an edge with the normal subblock-edge filter.</summary>
	/// <param name="p">The plane.</param>
	/// <param name="offset">The offset of q0 of the first segment.</param>
	/// <param name="step">The distance between the pixels of one segment.</param>
	/// <param name="advance">The distance between two segments.</param>
	/// <param name="count">The number of segments.</param>
	/// <param name="edgeLimit">The edge limit.</param>
	/// <param name="interiorLimit">The interior limit.</param>
	/// <param name="hevThreshold">The high edge variance threshold.</param>
	public static void SubblockEdge(byte[] p, int offset, int step, int advance, int count, int edgeLimit, int interiorLimit, int hevThreshold)
	{
		for (int i = 0; i < count; i++, offset += advance)
		{
			int p3 = p[offset - (4 * step)], p2 = p[offset - (3 * step)], p1 = p[offset - (2 * step)], p0 = p[offset - step];
			int q0 = p[offset], q1 = p[offset + step], q2 = p[offset + (2 * step)], q3 = p[offset + (3 * step)];
			if (!FilterYes(interiorLimit, edgeLimit, p3, p2, p1, p0, q0, q1, q2, q3))
			{
				continue;
			}

			int sp1 = p1 - 128, sp0 = p0 - 128, sq0 = q0 - 128, sq1 = q1 - 128;
			bool hev = Hev(hevThreshold, p1, p0, q0, q1);
			int a = (CommonAdjust(hev, p, offset, step, sp1, sp0, sq0, sq1) + 1) >> 1;
			if (!hev)
			{
				p[offset + step] = S2U(sq1 - a);
				p[offset - (2 * step)] = S2U(sp1 + a);
			}
		}
	}

	/// <summary>Filters <paramref name="count"/> segments across an edge with the simple filter (luma only).</summary>
	/// <param name="p">The plane.</param>
	/// <param name="offset">The offset of q0 of the first segment.</param>
	/// <param name="step">The distance between the pixels of one segment.</param>
	/// <param name="advance">The distance between two segments.</param>
	/// <param name="count">The number of segments.</param>
	/// <param name="edgeLimit">The edge limit.</param>
	public static void SimpleEdge(byte[] p, int offset, int step, int advance, int count, int edgeLimit)
	{
		for (int i = 0; i < count; i++, offset += advance)
		{
			int p1 = p[offset - (2 * step)], p0 = p[offset - step], q0 = p[offset], q1 = p[offset + step];
			if ((Math.Abs(p0 - q0) * 2) + (Math.Abs(p1 - q1) >> 1) <= edgeLimit)
			{
				CommonAdjust(true, p, offset, step, p1 - 128, p0 - 128, q0 - 128, q1 - 128);
			}
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static bool FilterYes(int interior, int edge, int p3, int p2, int p1, int p0, int q0, int q1, int q2, int q3) =>
		(Math.Abs(p0 - q0) * 2) + (Math.Abs(p1 - q1) >> 1) <= edge
		&& Math.Abs(p3 - p2) <= interior && Math.Abs(p2 - p1) <= interior && Math.Abs(p1 - p0) <= interior
		&& Math.Abs(q3 - q2) <= interior && Math.Abs(q2 - q1) <= interior && Math.Abs(q1 - q0) <= interior;

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static bool Hev(int threshold, int p1, int p0, int q0, int q1) => Math.Abs(p1 - p0) > threshold || Math.Abs(q1 - q0) > threshold;

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int CommonAdjust(bool useOuterTaps, byte[] p, int offset, int step, int p1, int p0, int q0, int q1)
	{
		int a = C((useOuterTaps ? C(p1 - q1) : 0) + (3 * (q0 - p0)));
		int b = C(a + 3) >> 3;
		a = C(a + 4) >> 3;
		p[offset] = S2U(q0 - a);
		p[offset - step] = S2U(p0 + b);
		return a;
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int C(int v) => v < -128 ? -128 : v > 127 ? 127 : v;

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static byte S2U(int v) => (byte)(C(v) + 128);
}
