// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Intrinsics;
#endif

namespace System.Drawing.Engine.Codecs.Png;

/// <summary>
/// The PNG scanline filters of filter method 0 (W3C PNG 3rd edition, section 9): None, Sub, Up, Average, Paeth.
/// </summary>
internal static class PngFilters
{
	/// <summary>The number of zero bytes that precede the scanlines passed to <see cref="FilterAll"/>.</summary>
	public const int Padding = 8;

	/// <summary>Filter type None.</summary>
	public const int None = 0;

	/// <summary>Filter type Sub.</summary>
	public const int Sub = 1;

	/// <summary>Filter type Up.</summary>
	public const int Up = 2;

	/// <summary>Filter type Average.</summary>
	public const int Average = 3;

	/// <summary>Filter type Paeth.</summary>
	public const int Paeth = 4;

	/// <summary>Reverses a filter in place (section 9.2).</summary>
	/// <param name="filter">The filter type byte of the scanline.</param>
	/// <param name="row">The filtered scanline, without the filter byte; replaced by the reconstructed bytes.</param>
	/// <param name="previous">The reconstructed previous scanline of the same pass (zeros for the first), at least as
	/// long as <paramref name="row"/>.</param>
	/// <param name="bpp">The bytes per complete pixel, rounded up to 1 (at most 8).</param>
	public static void Unfilter(int filter, Span<byte> row, ReadOnlySpan<byte> previous, int bpp)
	{
		int n = row.Length;
		if (previous.Length < n || bpp < 1 || bpp > 8)
		{
			throw new ArgumentException("Invalid scanline buffers.");
		}

		// bounds are checked above: the loops index with refs.
		ref byte r = ref MemoryMarshal.GetReference(row);
		ref byte p = ref MemoryMarshal.GetReference(previous);
		int first = Math.Min(bpp, n);
		switch (filter)
		{
			case None:
				break;

			case Sub:
			{
				int i = bpp;
#if NET
				if (SimdMath.UseVector128 && SimdMath.HasShuffle && bpp is 3 or 4 && n >= 32)
				{
					// prefix sums of 4 pixels per vector (SSSE3, ARM64).
					i = UnfilterSubVector(ref r, n, bpp);
				}
				else
#endif
				if (bpp is 4 or 8 && n >= 2 * bpp)
				{
					// byte-wise addition within a word (SWAR), carrying the left pixel in a register.
					i = UnfilterSubWords(ref r, n, bpp);
				}

				for (; i < n; i++)
				{
					Unsafe.Add(ref r, i) += Unsafe.Add(ref r, i - bpp);
				}

				break;
			}

			case Up:
			{
				int i = 0;
#if NET
				if (SimdMath.UseVector128)
				{
					for (; i + 16 <= n; i += 16)
					{
						(Vector128.LoadUnsafe(ref r, (nuint)i) + Vector128.LoadUnsafe(ref p, (nuint)i)).StoreUnsafe(ref r, (nuint)i);
					}
				}
#endif

				for (; i < n; i++)
				{
					Unsafe.Add(ref r, i) += Unsafe.Add(ref p, i);
				}

				break;
			}

			case Average:
			{
				for (int i = 0; i < first; i++)
				{
					Unsafe.Add(ref r, i) += (byte)(Unsafe.Add(ref p, i) >> 1);
				}

				int start = bpp;
#if NET
				if (SimdMath.UseVector128 && bpp is 3 or 4 && n >= 8)
				{
					start = UnfilterAveragePixels(ref r, ref p, n, bpp);
				}
#endif

				for (int i = start; i < n; i++)
				{
					Unsafe.Add(ref r, i) += (byte)((Unsafe.Add(ref r, i - bpp) + Unsafe.Add(ref p, i)) >> 1);
				}

				break;
			}

			case Paeth:
			{
				for (int i = 0; i < first; i++)
				{
					// a = c = 0, so the predictor is b.
					Unsafe.Add(ref r, i) += Unsafe.Add(ref p, i);
				}

				int start = bpp;
#if NET
				if (SimdMath.UseVector128 && bpp is 3 or 4 && n >= 8)
				{
					start = UnfilterPaethPixels(ref r, ref p, n, bpp);
				}
#endif

				for (int i = start; i < n; i++)
				{
					// branch free: the choice is unpredictable on noisy images.
					int a = Unsafe.Add(ref r, i - bpp), b = Unsafe.Add(ref p, i), c = Unsafe.Add(ref p, i - bpp);
					int pa = b - c, pb = a - c, pc = pa + pb;
					pa = (pa ^ (pa >> 31)) - (pa >> 31);
					pb = (pb ^ (pb >> 31)) - (pb >> 31);
					pc = (pc ^ (pc >> 31)) - (pc >> 31);
					int useA = ((pa - pb - 1) & (pa - pc - 1)) >> 31;
					int useB = (pb - pc - 1) >> 31;
					int predictor = (a & useA) | (~useA & ((b & useB) | (c & ~useB)));
					Unsafe.Add(ref r, i) += (byte)predictor;
				}

				break;
			}

			default:
				throw new InvalidDataException("Unknown PNG filter type.");
		}
	}

	/// <summary>
	/// Applies the four predicting filters to a scanline at once and returns the heuristic score of all five
	/// (section 12.8: the sum of the filtered bytes taken as signed values), vectorized with <see cref="T:System.Runtime.Intrinsics.Vector128"/>.
	/// </summary>
	/// <param name="row">The raw scanline, preceded by <see cref="Padding"/> zero bytes.</param>
	/// <param name="previous">The raw previous scanline (zeros for the first), preceded by <see cref="Padding"/> zero bytes.</param>
	/// <param name="bpp">The bytes per complete pixel, rounded up to 1 (at most <see cref="Padding"/>).</param>
	/// <param name="outputs">Four buffers of the scanline length receiving Sub, Up, Average and Paeth.</param>
	/// <param name="sums">Five scores, for None, Sub, Up, Average and Paeth.</param>
	public static void FilterAll(ReadOnlySpan<byte> row, ReadOnlySpan<byte> previous, int bpp, Span<byte> outputs, Span<long> sums)
	{
		int n = row.Length - Padding;
		if (n < 0 || previous.Length != row.Length || outputs.Length < 4 * n || sums.Length < 5 || bpp < 1 || bpp > Padding)
		{
			throw new ArgumentException("Invalid scanline buffers.");
		}

		ref byte x0 = ref Unsafe.Add(ref MemoryMarshal.GetReference(row), Padding);
		ref byte b0 = ref Unsafe.Add(ref MemoryMarshal.GetReference(previous), Padding);
		ref byte a0 = ref Unsafe.Subtract(ref x0, bpp);
		ref byte c0 = ref Unsafe.Subtract(ref b0, bpp);
		ref byte o0 = ref MemoryMarshal.GetReference(outputs);
		sums.Slice(0, 5).Clear();
		int i = 0;
#if NET
		if (SimdMath.UseVector128)
		{
			Vector128<uint> s0 = default, s1 = default, s2 = default, s3 = default, s4 = default;
			for (; i + 16 <= n; i += 16)
			{
				Vector128<byte> x = Vector128.LoadUnsafe(ref x0, (nuint)i);
				Vector128<byte> a = Vector128.LoadUnsafe(ref a0, (nuint)i);
				Vector128<byte> b = Vector128.LoadUnsafe(ref b0, (nuint)i);
				Vector128<byte> c = Vector128.LoadUnsafe(ref c0, (nuint)i);
				Vector128<byte> sub = x - a;
				Vector128<byte> up = x - b;
				Vector128<byte> avg = x - ((a & b) + Vector128.ShiftRightLogical(a ^ b, 1));
				Vector128<byte> paeth = x - Vector128.Narrow(
					PaethPredictor(Vector128.WidenLower(a).AsInt16(), Vector128.WidenLower(b).AsInt16(), Vector128.WidenLower(c).AsInt16()).AsUInt16(),
					PaethPredictor(Vector128.WidenUpper(a).AsInt16(), Vector128.WidenUpper(b).AsInt16(), Vector128.WidenUpper(c).AsInt16()).AsUInt16());
				sub.StoreUnsafe(ref o0, (nuint)i);
				up.StoreUnsafe(ref o0, (nuint)(n + i));
				avg.StoreUnsafe(ref o0, (nuint)((2 * n) + i));
				paeth.StoreUnsafe(ref o0, (nuint)((3 * n) + i));
				s0 += SumAbs(x);
				s1 += SumAbs(sub);
				s2 += SumAbs(up);
				s3 += SumAbs(avg);
				s4 += SumAbs(paeth);
			}

			sums[0] = Vector128.Sum(s0);
			sums[1] = Vector128.Sum(s1);
			sums[2] = Vector128.Sum(s2);
			sums[3] = Vector128.Sum(s3);
			sums[4] = Vector128.Sum(s4);
		}
#endif

		for (; i < n; i++)
		{
			byte x = Unsafe.Add(ref x0, i), a = Unsafe.Add(ref a0, i), b = Unsafe.Add(ref b0, i), c = Unsafe.Add(ref c0, i);
			byte sub = (byte)(x - a), up = (byte)(x - b), avg = (byte)(x - ((a + b) >> 1)), paeth = (byte)(x - PaethPredictor(a, b, c));
			Unsafe.Add(ref o0, i) = sub;
			Unsafe.Add(ref o0, n + i) = up;
			Unsafe.Add(ref o0, (2 * n) + i) = avg;
			Unsafe.Add(ref o0, (3 * n) + i) = paeth;
			sums[0] += Abs(x);
			sums[1] += Abs(sub);
			sums[2] += Abs(up);
			sums[3] += Abs(avg);
			sums[4] += Abs(paeth);
		}
	}

	/// <summary>Filters a scanline with a given filter (section 9.2).</summary>
	/// <param name="filter">The filter type.</param>
	/// <param name="row">The raw scanline.</param>
	/// <param name="previous">The raw previous scanline (zeros for the first).</param>
	/// <param name="bpp">The bytes per complete pixel, rounded up to 1.</param>
	/// <param name="output">The filtered bytes, same length as <paramref name="row"/>.</param>
	public static void Filter(int filter, ReadOnlySpan<byte> row, ReadOnlySpan<byte> previous, int bpp, Span<byte> output)
	{
		int n = row.Length;
		switch (filter)
		{
			case None:
				row.CopyTo(output);
				break;

			case Sub:
				for (int i = 0; i < n; i++)
				{
					output[i] = (byte)(row[i] - (i >= bpp ? row[i - bpp] : 0));
				}

				break;

			case Up:
			{
				int i = 0;
#if NET
				if (SimdMath.UseVector && SimdMath.UseVector128)
				{
					for (; i + Vector<byte>.Count <= n; i += Vector<byte>.Count)
					{
						(new Vector<byte>(row.Slice(i)) - new Vector<byte>(previous.Slice(i))).CopyTo(output.Slice(i));
					}
				}
#endif

				for (; i < n; i++)
				{
					output[i] = (byte)(row[i] - previous[i]);
				}

				break;
			}

			case Average:
				for (int i = 0; i < n; i++)
				{
					int a = i >= bpp ? row[i - bpp] : 0;
					output[i] = (byte)(row[i] - ((a + previous[i]) >> 1));
				}

				break;

			case Paeth:
				for (int i = 0; i < n; i++)
				{
					byte a = i >= bpp ? row[i - bpp] : (byte)0;
					byte c = i >= bpp ? previous[i - bpp] : (byte)0;
					output[i] = (byte)(row[i] - PaethPredictor(a, previous[i], c));
				}

				break;

			default:
				throw new ArgumentOutOfRangeException(nameof(filter));
		}
	}

	/// <summary>Returns the sum of the filtered bytes taken as signed values (the heuristic of section 12.8).</summary>
	/// <param name="filtered">The filtered scanline.</param>
	/// <returns>The sum of absolute values.</returns>
	public static long SumOfAbsoluteValues(ReadOnlySpan<byte> filtered)
	{
		long sum = 0;
		foreach (byte b in filtered)
		{
			sum += b < 128 ? b : 256 - b;
		}

		return sum;
	}

	/// <summary>The Paeth predictor (section 9.4).</summary>
	/// <param name="a">The byte to the left.</param>
	/// <param name="b">The byte above.</param>
	/// <param name="c">The byte above and to the left.</param>
	/// <returns>The predicted byte.</returns>
	public static byte PaethPredictor(byte a, byte b, byte c)
	{
		int p = a + b - c;
		int pa = Math.Abs(p - a);
		int pb = Math.Abs(p - b);
		int pc = Math.Abs(p - c);
		if (pa <= pb && pa <= pc)
		{
			return a;
		}

		return pb <= pc ? b : c;
	}

	// Paeth reconstruction one 3- or 4-byte pixel at a time in vector lanes, keeping the left (a) and upper-left (c)
	// pixels in registers. Returns the first byte index left for the scalar loop.
#if NET
	private static int UnfilterPaethPixels(ref byte r, ref byte p, int n, int bpp)
	{
		Vector128<short> a = Widen(Unsafe.ReadUnaligned<uint>(ref r) & (bpp == 4 ? 0xFFFFFFFFu : 0xFFFFFFu));
		Vector128<short> c = Widen(Unsafe.ReadUnaligned<uint>(ref p));
		int i = bpp;

		// 4-byte loads: the last pixel of a 3-byte row is left to the scalar loop.
		for (; i + 4 <= n; i += bpp)
		{
			Vector128<short> b = Widen(Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref p, i)));
			Vector128<short> x = Widen(Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref r, i)));
			Vector128<short> result = (x + PaethPredictor(a, b, c)) & Vector128.Create((short)0xFF);
			uint packed = Vector128.Narrow(result.AsUInt16(), result.AsUInt16()).AsUInt32().ToScalar();
			if (bpp == 4)
			{
				Unsafe.WriteUnaligned(ref Unsafe.Add(ref r, i), packed);
			}
			else
			{
				Unsafe.WriteUnaligned(ref Unsafe.Add(ref r, i), (ushort)packed);
				Unsafe.Add(ref r, i + 2) = (byte)(packed >> 16);
			}

			a = result;
			c = b;
		}

		return i;
	}
#endif

	// Average reconstruction one 3- or 4-byte pixel at a time in vector lanes (see UnfilterPaethPixels).
#if NET
	private static int UnfilterAveragePixels(ref byte r, ref byte p, int n, int bpp)
	{
		Vector128<short> a = Widen(Unsafe.ReadUnaligned<uint>(ref r) & (bpp == 4 ? 0xFFFFFFFFu : 0xFFFFFFu));
		int i = bpp;
		for (; i + 4 <= n; i += bpp)
		{
			Vector128<short> b = Widen(Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref p, i)));
			Vector128<short> x = Widen(Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref r, i)));
			Vector128<short> result = (x + Vector128.ShiftRightLogical(a + b, 1)) & Vector128.Create((short)0xFF);
			uint packed = Vector128.Narrow(result.AsUInt16(), result.AsUInt16()).AsUInt32().ToScalar();
			if (bpp == 4)
			{
				Unsafe.WriteUnaligned(ref Unsafe.Add(ref r, i), packed);
			}
			else
			{
				Unsafe.WriteUnaligned(ref Unsafe.Add(ref r, i), (ushort)packed);
				Unsafe.Add(ref r, i + 2) = (byte)(packed >> 16);
			}

			a = result;
		}

		return i;
	}
#endif

	// Sub reconstruction 4 pixels (12 or 16 bytes) at a time: an in-vector prefix sum of the pixels (shift by one and
	// two pixels and add), plus the last reconstructed pixel broadcast to all four.
#if NET
	private static int UnfilterSubVector(ref byte r, int n, int bpp)
	{
		int step = 4 * bpp;
		Vector128<byte> broadcast = bpp == 4
			? Vector128.Create((byte)12, 13, 14, 15, 12, 13, 14, 15, 12, 13, 14, 15, 12, 13, 14, 15)
			: Vector128.Create((byte)9, 10, 11, 9, 10, 11, 9, 10, 11, 9, 10, 11, 0x80, 0x80, 0x80, 0x80);

		// the left pixel, positioned as the last pixel of a vector so the broadcast mask applies.
		Vector128<byte> first = Vector128.CreateScalar(Unsafe.ReadUnaligned<uint>(ref r)).AsByte();
		Vector128<byte> left = bpp == 4 ? SimdMath.ShiftBytesUp(first, 12) : SimdMath.ShiftBytesUp(first, 9);
		int i = bpp;

		// 16-byte loads; the next vector is loaded before the current one is stored, so a 16-byte store of 3-byte
		// pixels may overwrite the 4 raw bytes that follow (already in a register). The last vector stores 12 bytes.
		if (i + 16 > n)
		{
			return i;
		}

		Vector128<byte> x = Vector128.LoadUnsafe(ref r, (nuint)i);
		while (true)
		{
			if (bpp == 4)
			{
				x += SimdMath.ShiftBytesUp(x, 4);
				x += SimdMath.ShiftBytesUp(x, 8);
			}
			else
			{
				x += SimdMath.ShiftBytesUp(x, 3);
				x += SimdMath.ShiftBytesUp(x, 6);
			}

			x += SimdMath.Shuffle(left, broadcast);
			left = x;
			int next = i + step;
			if (next + 16 <= n)
			{
				Vector128<byte> following = Vector128.LoadUnsafe(ref r, (nuint)next);
				x.StoreUnsafe(ref r, (nuint)i);
				x = following;
				i = next;
				continue;
			}

			if (bpp == 4)
			{
				x.StoreUnsafe(ref r, (nuint)i);
			}
			else
			{
				Unsafe.WriteUnaligned(ref Unsafe.Add(ref r, i), x.AsUInt64().ToScalar());
				Unsafe.WriteUnaligned(ref Unsafe.Add(ref r, i + 8), x.AsUInt32().GetElement(2));
			}

			return next;
		}
	}
#endif

	// Sub reconstruction of 4- or 8-byte pixels as words: byte lanes added without carries between them.
	private static int UnfilterSubWords(ref byte r, int n, int bpp)
	{
		const ulong Low = 0x7F7F7F7F7F7F7F7Ful, High = 0x8080808080808080ul;
		const uint Low32 = 0x7F7F7F7Fu, High32 = 0x80808080u;
		int i = bpp;
		if (bpp == 4)
		{
			uint a = Unsafe.ReadUnaligned<uint>(ref r);
			for (; i + 4 <= n; i += 4)
			{
				uint x = Unsafe.ReadUnaligned<uint>(ref Unsafe.Add(ref r, i));
				a = ((x & Low32) + (a & Low32)) ^ ((x ^ a) & High32);
				Unsafe.WriteUnaligned(ref Unsafe.Add(ref r, i), a);
			}
		}
		else
		{
			ulong a = Unsafe.ReadUnaligned<ulong>(ref r);
			for (; i + 8 <= n; i += 8)
			{
				ulong x = Unsafe.ReadUnaligned<ulong>(ref Unsafe.Add(ref r, i));
				a = ((x & Low) + (a & Low)) ^ ((x ^ a) & High);
				Unsafe.WriteUnaligned(ref Unsafe.Add(ref r, i), a);
			}
		}

		return i;
	}

#if NET
	private static Vector128<short> Widen(uint value) => Vector128.WidenLower(Vector128.CreateScalar(value).AsByte()).AsInt16();
#endif

	private static int Abs(byte filtered) => filtered < 128 ? filtered : 256 - filtered;

	// the sum of absolute values of 16 filtered bytes taken as signed, widened to 32-bit lanes.
#if NET
	private static Vector128<uint> SumAbs(Vector128<byte> v)
	{
		Vector128<byte> abs = Vector128.Abs(v.AsSByte()).AsByte();
		Vector128<ushort> pairs = Vector128.WidenLower(abs) + Vector128.WidenUpper(abs);
		return Vector128.WidenLower(pairs) + Vector128.WidenUpper(pairs);
	}
#endif

	// the Paeth predictor on 8 lanes of 16 bits (section 9.4), branch free.
#if NET
	private static Vector128<short> PaethPredictor(Vector128<short> a, Vector128<short> b, Vector128<short> c)
	{
		Vector128<short> pa = Vector128.Abs(b - c);
		Vector128<short> pb = Vector128.Abs(a - c);
		Vector128<short> pc = Vector128.Abs(a + b - c - c);
		Vector128<short> useA = Vector128.LessThanOrEqual(pa, pb) & Vector128.LessThanOrEqual(pa, pc);
		Vector128<short> useB = Vector128.LessThanOrEqual(pb, pc);
		return Vector128.ConditionalSelect(useA, a, Vector128.ConditionalSelect(useB, b, c));
	}
#endif
}
