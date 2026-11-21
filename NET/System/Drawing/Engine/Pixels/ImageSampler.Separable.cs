// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Memory;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Intrinsics;
#endif

namespace System.Drawing.Engine.Pixels;

/// <summary>
/// The separable resampler of the kernel filters (bicubic, high-quality bilinear and bicubic) for axis-aligned draws.
/// </summary>
/// <remarks>
/// <para>Each destination row is computed in two passes: the source rows under the vertical kernel are blended into
/// one floating-point row (vectorized over the columns the span needs), then every destination pixel applies its
/// precomputed horizontal taps to that row. Prepared source rows (converted to floating point, or box-averaged) are
/// kept in a direct-mapped ring as tall as the vertical support, so with destination rows requested in order every
/// source row is read and converted once.</para>
/// <para>Large reductions (prefilter scale of at least 2 × <see cref="BoxDivisor"/>) first average boxes of
/// <c>floor(scale / BoxDivisor)</c> texels per axis (area averaging). The kernel weights are the same as without the
/// boxes, evaluated per texel; the weights of the texels of one box are summed and applied to the box average, so
/// the only approximation is replacing each texel by the mean of its box, which the much wider prefilter kernel
/// barely sees (wrap modes, the border colour, partial boxes at the edges and the normalization are unchanged).</para>
/// <para>Sources that are not premultiplied 32bpp, and colour-adjusted ones, are converted row by row as the rows are
/// needed instead of being copied whole, unless the sampler takes a snapshot (a draw of an image onto itself).</para>
/// </remarks>
internal sealed partial class ImageSampler
{
	/// <summary>The box of the area-averaging pre-reduction is the prefilter scale divided by this value.</summary>
	internal const float BoxDivisor = 4f;

	private readonly bool separable;
	private readonly PixelBuffer? lazySource;
	private readonly ColorTransform? lazyAdjust;
	private readonly int boxX = 1;
	private readonly int boxY = 1;
	private readonly int prepW;
	private readonly int prepH;
	private readonly int ringCap;

	private int[] ringKeys = Array.Empty<int>();
	private float[] ring = Array.Empty<float>();
	private float[] vline = Array.Empty<float>();
	private uint[] convRow = Array.Empty<uint>();
	private ushort[] boxAcc = Array.Empty<ushort>();
	private int sepLo;
	private int sepHi;

	/// <summary>Gets the horizontal and vertical box sizes of the pre-reduction (1 = none); for tests.</summary>
	internal (int X, int Y) BoxSize => (this.boxX, this.boxY);

	/// <summary>
	/// Gets the distance in floats between the slots of the ring: a row and 16 floats (one cache line), so the rows the
	/// vertical pass reads together do not all fall on the same cache sets (rows a power of two apart would).
	/// </summary>
	private int RingStride => (this.prepW * 4) + 16;

	/// <summary>
	/// Returns the factor (1, 2, 4 or 8) by which a source may be reduced before this resampling without a visible
	/// change: a high-quality filter that reduces it at least <see cref="BoxDivisor"/> times that factor along both
	/// axes already averages boxes of at least that many texels (<see cref="BoxSize"/>), so averaging them beforehand
	/// (a JPEG decoded at 1/2, 1/4 or 1/8 scale, see <c>JpegScaledIdct</c>) gives nearly the same result.
	/// </summary>
	/// <param name="deviceToSource">The transform from device pixels to source texels.</param>
	/// <param name="interpolation">The interpolation mode.</param>
	/// <returns>The reduction factor; 1 when the source is to be used at full size.</returns>
	internal static int ReducedSourceScale(Matrix3x2 deviceToSource, InterpolationKind interpolation)
	{
		if (interpolation is not (InterpolationKind.HighQuality or InterpolationKind.HighQualityBicubic or InterpolationKind.HighQualityBilinear)
			|| deviceToSource.M12 != 0 || deviceToSource.M21 != 0 || !IsFinite(deviceToSource))
		{
			return 1;
		}

		// Texels per device pixel; beyond MaxPrefilterScale the filter no longer widens, so a reduced source would
		// average more than the full one does.
		float scale = Math.Min(Math.Abs(deviceToSource.M11), Math.Abs(deviceToSource.M22));
		if (Math.Max(Math.Abs(deviceToSource.M11), Math.Abs(deviceToSource.M22)) > MaxPrefilterScale)
		{
			return 1;
		}

		int factor = 8;
		while (factor > 1 && factor * BoxDivisor > scale)
		{
			factor >>= 1;
		}

		return factor;
	}

	/// <summary>
	/// Returns the transform from texel coordinates of a full-size source to texel coordinates of the same source
	/// reduced by <paramref name="factor"/> (texel j of the reduced source is the mean of texels factor·j … factor·j +
	/// factor − 1), in the sampling convention of this class (texel centres at i + 0.5 with
	/// <paramref name="halfPixelOffset"/>, at i otherwise).
	/// </summary>
	/// <param name="factor">The reduction factor.</param>
	/// <param name="halfPixelOffset">The convention passed to the constructor.</param>
	/// <returns>The transform, to append to a device-to-source transform.</returns>
	internal static Matrix3x2 ReducedSourceTransform(int factor, bool halfPixelOffset)
	{
		float o = halfPixelOffset ? 0.5f : 0f;
		float shift = o - ((o + ((factor - 1) / 2f)) / factor);
		return new Matrix3x2(1f / factor, 0, 0, 1f / factor, shift, shift);
	}

	/// <summary>Builds the column taps of a span in prepared-row columns (prepW = the border slot).</summary>
	private void EnsureSeparableColumns(int x0, double u, double du, int n)
	{
		if (this.cacheValid && this.cachedX0 == x0 && this.cachedCount == n)
		{
			return;
		}

		List<int> idx = this.tapIdx;
		List<float> wts = this.tapWts;
		idx.Clear();
		wts.Clear();
		Grow(ref this.colStart, n + 1);
		int[] start = this.colStart;
		int lo = int.MaxValue;
		int hi = -1;
		double uu = u;
		for (int k = 0; k < n; k++)
		{
			int s = idx.Count;
			start[k] = s;
			this.BuildTaps(uu, this.scaleX, true, idx, wts);
			int end = Compress(idx, wts, s, this.boxX, this.prepW);
			for (int c = s; c < end; c++)
			{
				int p = idx[c];
				if (p != this.prepW)
				{
					lo = Math.Min(lo, p);
					hi = Math.Max(hi, p);
				}
			}

			uu += du;
		}

		start[n] = idx.Count;
		Grow(ref this.colIndex, idx.Count);
		Grow(ref this.colWeight, wts.Count);
		idx.CopyTo(this.colIndex);
		wts.CopyTo(this.colWeight);
		this.sepLo = lo;
		this.sepHi = hi;
		this.cachedX0 = x0;
		this.cachedCount = n;
		this.cacheValid = true;
	}

	/// <summary>
	/// Maps the taps from <paramref name="start"/> on to box indices (texel / box; -1, the border, to
	/// <paramref name="border"/>) and merges consecutive taps of the same box; returns the new end of the list.
	/// </summary>
	private static int Compress(List<int> idx, List<float> wts, int start, int box, int border)
	{
		int count = idx.Count;
		int w = start;
		for (int r = start; r < count; r++)
		{
			int i = idx[r];
			int p = i < 0 ? border : box == 1 ? i : i / box;
			if (w > start && idx[w - 1] == p)
			{
				wts[w - 1] += wts[r];
			}
			else
			{
				idx[w] = p;
				wts[w] = wts[r];
				w++;
			}
		}

		idx.RemoveRange(w, count - w);
		wts.RemoveRange(w, count - w);
		return w;
	}

	/// <summary>The axis-aligned kernel filters: vertical blend into a floating-point row, then the column taps.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void SampleKernelAxisAligned(int x0, double u, double v, double du, Span<uint> destination)
	{
		int n = destination.Length;
		this.EnsureSeparableColumns(x0, u, du, n);

		// Vertical taps in prepared rows (-1 = border).
		this.rowIdx.Clear();
		this.rowWts.Clear();
		this.BuildTaps(v, this.scaleY, false, this.rowIdx, this.rowWts);
		Compress(this.rowIdx, this.rowWts, 0, this.boxY, -1);
		ReadOnlySpan<int> ri = CollectionsMarshal.AsSpan(this.rowIdx);
		ReadOnlySpan<float> rw = CollectionsMarshal.AsSpan(this.rowWts);

		int pw = this.prepW;
		Grow(ref this.vline, (pw + 1) * 4);
		Span<float> line = this.vline.AsSpan(0, (pw + 1) * 4);
		Vector4 borderV = Unpack(this.border);
		float total = 0;
		float borderWeight = 0;
		int lo = this.sepLo;
		int hi = this.sepHi;
		bool any = hi >= lo;
		Span<float> range = any ? line.Slice(lo * 4, (hi - lo + 1) * 4) : Span<float>.Empty;
		range.Clear();
		if (!any || !this.BlendPreparedRows(ri, rw, lo * 4, range))
		{
			for (int r = 0; r < ri.Length; r++)
			{
				if (ri[r] >= 0 && any)
				{
					ReadOnlySpan<float> row = this.PreparedRow(ri[r]);
					AddScaled(row.Slice(lo * 4, range.Length), rw[r], range);
				}
			}
		}

		for (int r = 0; r < ri.Length; r++)
		{
			float w = rw[r];
			total += w;
			if (ri[r] < 0)
			{
				borderWeight += w;
			}
		}

		Span<Vector4> line4 = MemoryMarshal.Cast<float, Vector4>(line);
		if (borderWeight != 0 && any)
		{
			Vector4 b = borderV * borderWeight;
			for (int c = lo; c <= hi; c++)
			{
				line4[c] += b;
			}
		}

		line4[pw] = borderV * total;

		// Horizontal taps.
		ref Vector4 l = ref MemoryMarshal.GetReference(line4);
		int[] cs = this.colStart;
		int[] ci = this.colIndex;
		float[] cw = this.colWeight;
		int k = 0;

		// Four pixels with as many taps at once: four independent sums (each in its own order) instead of one
		// latency-bound chain.
		for (; k + 4 <= n; k += 4)
		{
			int c0 = cs[k], c1 = cs[k + 1], c2 = cs[k + 2], c3 = cs[k + 3], c4 = cs[k + 4];
			int taps = c1 - c0;
			if (c2 - c1 != taps || c3 - c2 != taps || c4 - c3 != taps)
			{
				for (int j = k; j < k + 4; j++)
				{
					destination[j] = Pack(Taps(ref l, ci, cw, cs[j], cs[j + 1]));
				}

				continue;
			}

			Vector4 a0 = Vector4.Zero, a1 = Vector4.Zero, a2 = Vector4.Zero, a3 = Vector4.Zero;
			ref int i0 = ref ci[c0];
			ref float w0 = ref cw[c0];
			for (int t = 0; t < taps; t++)
			{
				a0 += Unsafe.Add(ref l, Unsafe.Add(ref i0, t)) * Unsafe.Add(ref w0, t);
				a1 += Unsafe.Add(ref l, Unsafe.Add(ref i0, t + taps)) * Unsafe.Add(ref w0, t + taps);
				a2 += Unsafe.Add(ref l, Unsafe.Add(ref i0, t + (2 * taps))) * Unsafe.Add(ref w0, t + (2 * taps));
				a3 += Unsafe.Add(ref l, Unsafe.Add(ref i0, t + (3 * taps))) * Unsafe.Add(ref w0, t + (3 * taps));
			}

			destination[k] = Pack(a0);
			destination[k + 1] = Pack(a1);
			destination[k + 2] = Pack(a2);
			destination[k + 3] = Pack(a3);
		}

		for (; k < n; k++)
		{
			destination[k] = Pack(Taps(ref l, ci, cw, cs[k], cs[k + 1]));
		}
	}

	/// <summary>Sums the taps <paramref name="start"/> to <paramref name="end"/> of a line of colours.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static Vector4 Taps(ref Vector4 line, int[] index, float[] weight, int start, int end)
	{
		Vector4 acc = Vector4.Zero;
		for (int c = start; c < end; c++)
		{
			acc += Unsafe.Add(ref line, index[c]) * weight[c];
		}

		return acc;
	}

	/// <summary>
	/// The vertical pass in one sweep: <c>destination[i] = 0 + row₀[i]·w₀ + row₁[i]·w₁ + …</c> (in that order, so the
	/// same floats as one <see cref="AddScaled"/> per row) over the prepared rows of the taps, summed in registers a few
	/// vectors of columns at a time instead of reading and writing the destination once per row. Returns false (nothing
	/// done) when two of the rows share a slot of the ring, which only wrapped taps at the edges can cause.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private bool BlendPreparedRows(ReadOnlySpan<int> rows, ReadOnlySpan<float> weights, int offset, Span<float> destination)
	{
		Span<int> starts = rows.Length <= 64 ? stackalloc int[rows.Length] : new int[rows.Length];
		Span<float> ws = rows.Length <= 64 ? stackalloc float[rows.Length] : new float[rows.Length];
		int count = 0;
		for (int r = 0; r < rows.Length; r++)
		{
			if (rows[r] >= 0)
			{
				this.PreparedRow(rows[r]);
				ws[count] = weights[r];
				starts[count++] = ((rows[r] % this.ringCap) * this.RingStride) + offset;
			}
		}

		// Every row must still be in its slot (the ring holds the whole vertical support unless taps wrapped).
		for (int r = 0; r < rows.Length; r++)
		{
			if (rows[r] >= 0 && this.ringKeys[rows[r] % this.ringCap] != rows[r])
			{
				return false;
			}
		}

		// Four rows at a time: d = (((d + a·wa) + b·wb) + c·wc) + e·we, the per-row order of the single-row passes.
		ref float ring = ref ArrayCompat.GetDataReference(this.ring);
		int r0 = 0;
		for (; r0 + 4 <= count; r0 += 4)
		{
			AddScaled4(
				ref Unsafe.Add(ref ring, starts[r0]),
				ref Unsafe.Add(ref ring, starts[r0 + 1]),
				ref Unsafe.Add(ref ring, starts[r0 + 2]),
				ref Unsafe.Add(ref ring, starts[r0 + 3]),
				ws.Slice(r0, 4),
				destination);
		}

		for (; r0 < count; r0++)
		{
			AddScaled(this.ring.AsSpan(starts[r0], destination.Length), ws[r0], destination);
		}

		return true;
	}

	/// <summary>destination = (((destination + a × w₀) + b × w₁) + c × w₂) + e × w₃, element by element.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void AddScaled4(ref float a, ref float b, ref float c, ref float e, ReadOnlySpan<float> weights, Span<float> destination)
	{
		float w0 = weights[0], w1 = weights[1], w2 = weights[2], w3 = weights[3];
		int n = destination.Length;
		int i = 0;
		ref float d = ref MemoryMarshal.GetReference(destination);
		if (SimdMath.UseVectorBasic && n >= Vector<float>.Count)
		{
			Vector<float> v0 = new Vector<float>(w0), v1 = new Vector<float>(w1), v2 = new Vector<float>(w2), v3 = new Vector<float>(w3);
			int last = n - Vector<float>.Count;
			for (; i <= last; i += Vector<float>.Count)
			{
				ref byte di = ref Unsafe.As<float, byte>(ref Unsafe.Add(ref d, i));
				Vector<float> acc = Unsafe.ReadUnaligned<Vector<float>>(ref di);
				acc += Unsafe.ReadUnaligned<Vector<float>>(ref Unsafe.As<float, byte>(ref Unsafe.Add(ref a, i))) * v0;
				acc += Unsafe.ReadUnaligned<Vector<float>>(ref Unsafe.As<float, byte>(ref Unsafe.Add(ref b, i))) * v1;
				acc += Unsafe.ReadUnaligned<Vector<float>>(ref Unsafe.As<float, byte>(ref Unsafe.Add(ref c, i))) * v2;
				acc += Unsafe.ReadUnaligned<Vector<float>>(ref Unsafe.As<float, byte>(ref Unsafe.Add(ref e, i))) * v3;
				Unsafe.WriteUnaligned(ref di, acc);
			}
		}

		for (; i < n; i++)
		{
			float acc = Unsafe.Add(ref d, i);
			acc += Unsafe.Add(ref a, i) * w0;
			acc += Unsafe.Add(ref b, i) * w1;
			acc += Unsafe.Add(ref c, i) * w2;
			acc += Unsafe.Add(ref e, i) * w3;
			Unsafe.Add(ref d, i) = acc;
		}
	}

	/// <summary>destination += source × weight.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void AddScaled(ReadOnlySpan<float> source, float weight, Span<float> destination)
	{
		int n = destination.Length;
		int i = 0;
		ref float s = ref MemoryMarshal.GetReference(source);
		ref float d = ref MemoryMarshal.GetReference(destination);
		if (SimdMath.UseVectorBasic && n >= Vector<float>.Count)
		{
			Vector<float> w = new Vector<float>(weight);
			int last = n - Vector<float>.Count;
			for (; i <= last; i += Vector<float>.Count)
			{
				ref float di = ref Unsafe.Add(ref d, i);
				Unsafe.WriteUnaligned(ref Unsafe.As<float, byte>(ref di), Unsafe.ReadUnaligned<Vector<float>>(ref Unsafe.As<float, byte>(ref di)) + (Unsafe.ReadUnaligned<Vector<float>>(ref Unsafe.As<float, byte>(ref Unsafe.Add(ref s, i))) * w));
			}
		}

		for (; i < n; i++)
		{
			Unsafe.Add(ref d, i) += Unsafe.Add(ref s, i) * weight;
		}
	}

	/// <summary>Returns prepared row <paramref name="pj"/>: four floats (B, G, R, A premultiplied) per prepared column.</summary>
	private ReadOnlySpan<float> PreparedRow(int pj)
	{
		int width = this.prepW * 4;
		if (this.ringKeys.Length == 0)
		{
			this.ringKeys = LargeArrayPool<int>.Rent(this.ringCap);
			this.ringKeys.AsSpan().Fill(-1);
			this.ring = LargeArrayPool<float>.Rent(checked(this.ringCap * this.RingStride));
		}

		int slot = pj % this.ringCap;
		Span<float> row = this.ring.AsSpan(slot * this.RingStride, width);
		if (this.ringKeys[slot] == pj)
		{
			return row;
		}

		this.ringKeys[slot] = pj;
		if (this.boxX == 1 && this.boxY == 1)
		{
			BytesToFloats(MemoryMarshal.AsBytes(this.SourceRow(pj)), row);
		}
		else
		{
			this.BoxRow(pj, row);
		}

		return row;
	}

	/// <summary>Gets texel row <paramref name="j"/> as premultiplied ARGB (converted on demand for lazy sources).</summary>
	private ReadOnlySpan<uint> SourceRow(int j)
	{
		if (this.lazySource is not PixelBuffer source)
		{
			return MemoryMarshal.Cast<byte, uint>(this.texData.AsSpan()).Slice(this.texOrigin + (j * this.texPitch), this.texWidth);
		}

		Grow(ref this.convRow, this.texWidth);
		Span<uint> row = this.convRow.AsSpan(0, this.texWidth);
		ConvertRow(source, this.lazyAdjust, this.originY + j, this.originX, row);
		return row;
	}

	/// <summary>Averages the boxes of prepared row <paramref name="pj"/> into <paramref name="destination"/>.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private void BoxRow(int pj, Span<float> destination)
	{
		int w = this.texWidth;
		int y0 = pj * this.boxY;
		int y1 = Math.Min(this.texHeight, y0 + this.boxY);
		Grow(ref this.boxAcc, w * 4);
		Span<ushort> acc = this.boxAcc.AsSpan(0, w * 4);
		acc.Clear();
		for (int y = y0; y < y1; y++)
		{
			AccumulateBytes(MemoryMarshal.AsBytes(this.SourceRow(y)), acc);
		}

		int bx = this.boxX;
		int rows = y1 - y0;
		ref ushort a = ref MemoryMarshal.GetReference(acc);
		ref float d = ref MemoryMarshal.GetReference(destination);
		for (int p = 0, x0 = 0; p < this.prepW; p++, x0 += bx)
		{
			int x1 = Math.Min(w, x0 + bx);
			uint s0 = 0, s1 = 0, s2 = 0, s3 = 0;
			for (int x = x0 * 4, e = x1 * 4; x < e; x += 4)
			{
				s0 += Unsafe.Add(ref a, x);
				s1 += Unsafe.Add(ref a, x + 1);
				s2 += Unsafe.Add(ref a, x + 2);
				s3 += Unsafe.Add(ref a, x + 3);
			}

			float scale = 1f / (rows * (x1 - x0));
			ref float o = ref Unsafe.Add(ref d, p * 4);
			o = (int)s0 * scale;
			Unsafe.Add(ref o, 1) = (int)s1 * scale;
			Unsafe.Add(ref o, 2) = (int)s2 * scale;
			Unsafe.Add(ref o, 3) = (int)s3 * scale;
		}
	}

	/// <summary>accumulator[i] += bytes[i] (the box height is at most 256 rows, so the sums fit).</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void AccumulateBytes(ReadOnlySpan<byte> bytes, Span<ushort> accumulator)
	{
		int n = bytes.Length;
		int i = 0;
		ref byte s = ref MemoryMarshal.GetReference(bytes);
		ref ushort d = ref MemoryMarshal.GetReference(accumulator);
		if (SimdMath.UseVector && n >= Vector<byte>.Count)
		{
			int last = n - Vector<byte>.Count;
			int half = Vector<ushort>.Count;
			for (; i <= last; i += Vector<byte>.Count)
			{
				Vector.Widen(Unsafe.ReadUnaligned<Vector<byte>>(ref Unsafe.Add(ref s, i)), out Vector<ushort> l, out Vector<ushort> h);
				ref byte dl = ref Unsafe.As<ushort, byte>(ref Unsafe.Add(ref d, i));
				ref byte dh = ref Unsafe.As<ushort, byte>(ref Unsafe.Add(ref d, i + half));
				Unsafe.WriteUnaligned(ref dl, Unsafe.ReadUnaligned<Vector<ushort>>(ref dl) + l);
				Unsafe.WriteUnaligned(ref dh, Unsafe.ReadUnaligned<Vector<ushort>>(ref dh) + h);
			}
		}

		for (; i < n; i++)
		{
			Unsafe.Add(ref d, i) += Unsafe.Add(ref s, i);
		}
	}

	/// <summary>destination[i] = bytes[i] as float.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void BytesToFloats(ReadOnlySpan<byte> bytes, Span<float> destination)
	{
		int n = bytes.Length;
		int i = 0;
		ref byte s = ref MemoryMarshal.GetReference(bytes);
		ref float d = ref MemoryMarshal.GetReference(destination);
		if (SimdMath.UseVector && n >= Vector<byte>.Count)
		{
			int last = n - Vector<byte>.Count;
			int q = Vector<int>.Count;
			for (; i <= last; i += Vector<byte>.Count)
			{
				Vector.Widen(Unsafe.ReadUnaligned<Vector<byte>>(ref Unsafe.Add(ref s, i)), out Vector<ushort> l, out Vector<ushort> h);
				Vector.Widen(l, out Vector<uint> a, out Vector<uint> b);
				Vector.Widen(h, out Vector<uint> c, out Vector<uint> e);
				ref byte o = ref Unsafe.As<float, byte>(ref Unsafe.Add(ref d, i));
				int step = q * 4;
				Unsafe.WriteUnaligned(ref o, Vector.ConvertToSingle(Vector.AsVectorInt32(a)));
				Unsafe.WriteUnaligned(ref Unsafe.Add(ref o, step), Vector.ConvertToSingle(Vector.AsVectorInt32(b)));
				Unsafe.WriteUnaligned(ref Unsafe.Add(ref o, 2 * step), Vector.ConvertToSingle(Vector.AsVectorInt32(c)));
				Unsafe.WriteUnaligned(ref Unsafe.Add(ref o, 3 * step), Vector.ConvertToSingle(Vector.AsVectorInt32(e)));
			}
		}

		// The basic level (Mono): four bytes built into a vector and converted at once (2.7 times the scalar loop's speed
		// on the Mono JIT).
#if NET
		if (SimdMath.UseVector128Basic)
		{
			for (; i <= n - 4; i += 4)
			{
				Vector128<int> four = Vector128.Create((int)Unsafe.Add(ref s, i), Unsafe.Add(ref s, i + 1), Unsafe.Add(ref s, i + 2), Unsafe.Add(ref s, i + 3));
				Vector128.ConvertToSingle(four).StoreUnsafe(ref d, (nuint)i);
			}
		}
#endif

		// Through int: a byte converted directly goes through the unsigned conversion, which Mono and CoreCLR compile
		// to several instructions (Mono's LLVM to a call).
		for (; i < n; i++)
		{
			Unsafe.Add(ref d, i) = (int)Unsafe.Add(ref s, i);
		}
	}

	/// <summary>Returns the separable path's pooled buffers.</summary>
	private void DisposeSeparable()
	{
		ReturnTo(ref this.ringKeys);
		ReturnTo(ref this.ring);
		ReturnTo(ref this.vline);
		ReturnTo(ref this.convRow);
		ReturnTo(ref this.boxAcc);
	}
}
