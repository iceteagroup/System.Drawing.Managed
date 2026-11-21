// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;
using System.Drawing.Engine.Memory;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Intrinsics;
#endif

namespace System.Drawing.Engine.Pixels;

/// <summary>
/// Gaussian blur of premultiplied 32-bit pixels in integer arithmetic, and the sliding-sum box passes it shares with the
/// SVG feGaussianBlur (<c>IntegerBlur</c>).
/// </summary>
/// <remarks>
/// <para>
/// The columns are blurred first, in chunks of 128 integers read straight from the pixel rows in 8.8 fixed point, and
/// kept in a 16-bit plane; then the rows, in blocks transposed so that a row of pixels becomes a column of 64 integers,
/// rounded back to bytes on the way out. Every pass runs down columns: a strip of one vector keeps its window sum in a
/// register while it slides over the rows (integer additions, and the division as a float multiplication, the same
/// operations on every path, Mono's basic level included). When the sums of the three boxes fit an int only the last
/// box divides (by the product of the sizes); for larger deviations each box divides by its size. Large areas run
/// their chunks and blocks in parallel (<see cref="ParallelRows"/>); every path and thread count gives the same bytes.
/// </para>
/// <para>
/// The passes are linear and monotonic, so premultiplied input stays valid (no colour channel above alpha), and
/// transparent stays exactly transparent.
/// </para>
/// </remarks>
internal static class GaussianBlur
{
	// Integers per column chunk of the vertical passes (32 pixels of 4 channels, or 128 of alpha).
	private const int Chunk = 128;

	// Integers per transposed row of the horizontal passes (16 rows of 4 channels, or 64 rows of alpha).
	private const int BlockRows = 64;

	/// <summary>
	/// Blurs the pixels of <paramref name="area"/> (32 bpp premultiplied ARGB rows, <paramref name="stride"/> bytes
	/// apart) in place, reading only that area.
	/// </summary>
	/// <param name="data">The pixel rows.</param>
	/// <param name="stride">The bytes from one row to the next.</param>
	/// <param name="area">The area to blur, in pixels of <paramref name="data"/>.</param>
	/// <param name="deviationX">The horizontal standard deviation in pixels (0: none).</param>
	/// <param name="deviationY">The vertical standard deviation in pixels (0: none).</param>
	/// <param name="edge">What the passes read outside the area.</param>
	public static void BlurPArgb(Span<byte> data, int stride, Rectangle area, float deviationX, float deviationY, BlurEdge edge)
	{
		BlurPlan px = BlurPlan.Create(deviationX);
		BlurPlan py = BlurPlan.Create(deviationY);
		if (area.Width <= 0 || area.Height <= 0 || (!px.IsActive && !py.IsActive))
		{
			return;
		}

		Blur(data, stride, area, px, py, edge, channels: 4, alphaOut: default);
	}

	/// <summary>
	/// Blurs the alpha channel of the pixels of <paramref name="area"/> (32 bpp rows) into <paramref name="alpha"/>
	/// (one byte per pixel of the area, rows <c>area.Width</c> bytes apart); the pixels are not changed.
	/// </summary>
	/// <param name="data">The pixel rows.</param>
	/// <param name="stride">The bytes from one row to the next.</param>
	/// <param name="area">The area to blur, in pixels of <paramref name="data"/>.</param>
	/// <param name="deviationX">The horizontal standard deviation in pixels (0: none).</param>
	/// <param name="deviationY">The vertical standard deviation in pixels (0: none).</param>
	/// <param name="edge">What the passes read outside the area.</param>
	/// <param name="alpha">The blurred alpha.</param>
	public static void BlurAlpha(Span<byte> data, int stride, Rectangle area, float deviationX, float deviationY, BlurEdge edge, Span<byte> alpha)
	{
		if (area.Width <= 0 || area.Height <= 0)
		{
			return;
		}

		if (alpha.Length < area.Width * area.Height)
		{
			throw new ArgumentException("The alpha buffer is too short.", nameof(alpha));
		}

		Blur(data, stride, area, BlurPlan.Create(deviationX), BlurPlan.Create(deviationY), edge, channels: 1, alphaOut: alpha);
	}

	/// <summary>
	/// One box over a line of <paramref name="n"/> pixels of <paramref name="channels"/> (4 or 1) integers:
	/// <c>dst[i] = sum of src[i - left .. i + right]</c>, then <c>(int)(sum × factor + 0.5f)</c> unless
	/// <paramref name="factor"/> is 0. <paramref name="edge"/> gives the values outside the line.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static void BoxLine(ReadOnlySpan<int> src, Span<int> dst, int n, int channels, int left, int right, float factor, BlurEdge edge)
	{
		if (n <= 0)
		{
			return;
		}

		bool dup = edge == BlurEdge.Duplicate;
		ref int s = ref MemoryMarshal.GetReference(src);
		ref int d = ref MemoryMarshal.GetReference(dst);
		if (channels == 1)
		{
			int sum = 0;
			for (int j = -left; j <= right; j++)
			{
				sum += (uint)j < (uint)n ? Unsafe.Add(ref s, j) : dup ? Unsafe.Add(ref s, j < 0 ? 0 : n - 1) : 0;
			}

			int first = dup ? Unsafe.Add(ref s, 0) : 0;
			int last = dup ? Unsafe.Add(ref s, n - 1) : 0;
			for (int i = 0; i < n; i++)
			{
				Unsafe.Add(ref d, i) = factor != 0 ? (int)((sum * factor) + 0.5f) : sum;
				int add = i + right + 1;
				int sub = i - left;
				sum += (add < n ? Unsafe.Add(ref s, add) : last) - (sub >= 0 ? Unsafe.Add(ref s, sub) : first);
			}

			return;
		}

#if NET
		if (SimdMath.UseVector128Basic)
		{
			// The four channels of a pixel as one vector: integer additions, and the division as a float
			// multiplication, the same operations as the scalar form.
			Vector128<int> sum = Vector128<int>.Zero;
			for (int j = -left; j <= right; j++)
			{
				int k = (uint)j < (uint)n ? j : dup ? (j < 0 ? 0 : n - 1) : -1;
				if (k >= 0)
				{
					sum += Vector128.LoadUnsafe(ref s, (nuint)(k * 4));
				}
			}

			Vector128<int> first = dup ? Vector128.LoadUnsafe(ref s) : Vector128<int>.Zero;
			Vector128<int> last = dup ? Vector128.LoadUnsafe(ref s, (nuint)((n - 1) * 4)) : Vector128<int>.Zero;
			Vector128<float> f = Vector128.Create(factor);
			Vector128<float> half = Vector128.Create(0.5f);
			bool divide = factor != 0;
			for (int i = 0; i < n; i++)
			{
				Vector128<int> o = divide ? Vector128.ConvertToInt32((Vector128.ConvertToSingle(sum) * f) + half) : sum;
				o.StoreUnsafe(ref d, (nuint)(i * 4));
				int add = i + right + 1;
				int sub = i - left;
				sum += (add < n ? Vector128.LoadUnsafe(ref s, (nuint)(add * 4)) : last) - (sub >= 0 ? Vector128.LoadUnsafe(ref s, (nuint)(sub * 4)) : first);
			}

			return;
		}
#endif

		{
			int s0 = 0, s1 = 0, s2 = 0, s3 = 0;
			for (int j = -left; j <= right; j++)
			{
				int k = (uint)j < (uint)n ? j : dup ? (j < 0 ? 0 : n - 1) : -1;
				if (k >= 0)
				{
					int o = k * 4;
					s0 += Unsafe.Add(ref s, o);
					s1 += Unsafe.Add(ref s, o + 1);
					s2 += Unsafe.Add(ref s, o + 2);
					s3 += Unsafe.Add(ref s, o + 3);
				}
			}

			int lastO = (n - 1) * 4;
			for (int i = 0; i < n; i++)
			{
				int o = i * 4;
				if (factor != 0)
				{
					Unsafe.Add(ref d, o) = (int)((s0 * factor) + 0.5f);
					Unsafe.Add(ref d, o + 1) = (int)((s1 * factor) + 0.5f);
					Unsafe.Add(ref d, o + 2) = (int)((s2 * factor) + 0.5f);
					Unsafe.Add(ref d, o + 3) = (int)((s3 * factor) + 0.5f);
				}
				else
				{
					Unsafe.Add(ref d, o) = s0;
					Unsafe.Add(ref d, o + 1) = s1;
					Unsafe.Add(ref d, o + 2) = s2;
					Unsafe.Add(ref d, o + 3) = s3;
				}

				int add = i + right + 1;
				int sub = i - left;
				int pa = add < n ? add * 4 : dup ? lastO : -1;
				int ps = sub >= 0 ? sub * 4 : dup ? 0 : -1;
				if (pa >= 0)
				{
					s0 += Unsafe.Add(ref s, pa);
					s1 += Unsafe.Add(ref s, pa + 1);
					s2 += Unsafe.Add(ref s, pa + 2);
					s3 += Unsafe.Add(ref s, pa + 3);
				}

				if (ps >= 0)
				{
					s0 -= Unsafe.Add(ref s, ps);
					s1 -= Unsafe.Add(ref s, ps + 1);
					s2 -= Unsafe.Add(ref s, ps + 2);
					s3 -= Unsafe.Add(ref s, ps + 3);
				}
			}
		}
	}

	/// <summary>
	/// One vertical box over <paramref name="m"/> rows of <paramref name="cols"/> integers (row i at
	/// <c>i × srcStride</c> in <paramref name="src"/>, <c>i × dstStride</c> in <paramref name="dst"/>, which must not
	/// overlap): the sums of rows i - left .. i + right,
	/// then <c>(int)(sum × factor + 0.5f)</c> unless <paramref name="factor"/> is 0.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public static void BoxColumns(ReadOnlySpan<int> src, int srcStride, Span<int> dst, int dstStride, int m, int cols, int left, int right, float factor, BlurEdge edge)
	{
		if (m <= 0 || cols <= 0)
		{
			return;
		}

		if (src.Length < ((m - 1) * srcStride) + cols || dst.Length < ((m - 1) * dstStride) + cols)
		{
			throw new ArgumentException("A buffer is too short.");
		}

		// Column strips of one vector, each run down all rows with its window sum in a register: per row, the sum is
		// written (divided) and the window slides by one row. The rows the window adds and drops are mapped once.
		bool dup = edge == BlurEdge.Duplicate;
		bool divide = factor != 0;
		ref int from = ref MemoryMarshal.GetReference(src);
		ref int to = ref MemoryMarshal.GetReference(dst);
		int c = 0;
#if NET
		if (Vector512.IsHardwareAccelerated && SimdMath.UseNative)
		{
			Vector512<float> f = Vector512.Create(factor);
			Vector512<float> h = Vector512.Create(0.5f);
			for (; c + 16 <= cols; c += 16)
			{
				Vector512<int> v = Vector512<int>.Zero;
				for (int j = -left; j <= right; j++)
				{
					int k = Map(j, m, dup);
					if (k >= 0)
					{
						v += Vector512.LoadUnsafe(ref from, (nuint)((k * srcStride) + c));
					}
				}

				int i = 0;
				for (; i < m; i++)
				{
					if (i >= left && i + right + 1 < m)
					{
						// The interior: both rows inside, no mapping.
						int end = m - right - 1;
						nuint o = (nuint)((i * dstStride) + c);
						nuint a = (nuint)(((i + right + 1) * srcStride) + c);
						nuint d = (nuint)(((i - left) * srcStride) + c);
						for (; i < end; i++, o += (nuint)dstStride, a += (nuint)srcStride, d += (nuint)srcStride)
						{
							(divide ? Vector512.ConvertToInt32((Vector512.ConvertToSingle(v) * f) + h) : v).StoreUnsafe(ref to, o);
							v += Vector512.LoadUnsafe(ref from, a) - Vector512.LoadUnsafe(ref from, d);
						}

						if (i >= m)
						{
							break;
						}
					}

					(divide ? Vector512.ConvertToInt32((Vector512.ConvertToSingle(v) * f) + h) : v).StoreUnsafe(ref to, (nuint)((i * dstStride) + c));
					int ka = Map(i + right + 1, m, dup);
					int ks = Map(i - left, m, dup);
					if (ka >= 0)
					{
						v += Vector512.LoadUnsafe(ref from, (nuint)((ka * srcStride) + c));
					}

					if (ks >= 0)
					{
						v -= Vector512.LoadUnsafe(ref from, (nuint)((ks * srcStride) + c));
					}
				}
			}
		}
#endif

		if (SimdMath.UseVectorBasic)
		{
			int vc = System.Numerics.Vector<int>.Count;
			var f = new System.Numerics.Vector<float>(factor);
			var h = new System.Numerics.Vector<float>(0.5f);
			for (; c + vc <= cols; c += vc)
			{
				System.Numerics.Vector<int> v = System.Numerics.Vector<int>.Zero;
				for (int j = -left; j <= right; j++)
				{
					int k = Map(j, m, dup);
					if (k >= 0)
					{
						v += Read(ref from, (k * srcStride) + c);
					}
				}

				int i = 0;
				for (; i < m; i++)
				{
					if (i >= left && i + right + 1 < m)
					{
						// The interior: both rows inside, no mapping.
						int end = m - right - 1;
						ref int po = ref Unsafe.Add(ref to, (i * dstStride) + c);
						ref int pa = ref Unsafe.Add(ref from, ((i + right + 1) * srcStride) + c);
						ref int pd = ref Unsafe.Add(ref from, ((i - left) * srcStride) + c);
						for (; i < end; i++)
						{
							System.Numerics.Vector<int> io = divide ? System.Numerics.Vector.ConvertToInt32((System.Numerics.Vector.ConvertToSingle(v) * f) + h) : v;
							Unsafe.WriteUnaligned(ref Unsafe.As<int, byte>(ref po), io);
							v += Read(ref pa, 0) - Read(ref pd, 0);
							po = ref Unsafe.Add(ref po, dstStride);
							pa = ref Unsafe.Add(ref pa, srcStride);
							pd = ref Unsafe.Add(ref pd, srcStride);
						}

						if (i >= m)
						{
							break;
						}
					}

					System.Numerics.Vector<int> o = divide ? System.Numerics.Vector.ConvertToInt32((System.Numerics.Vector.ConvertToSingle(v) * f) + h) : v;
					Unsafe.WriteUnaligned(ref Unsafe.As<int, byte>(ref Unsafe.Add(ref to, (i * dstStride) + c)), o);
					int ka = Map(i + right + 1, m, dup);
					int ks = Map(i - left, m, dup);
					if (ka >= 0)
					{
						v += Read(ref from, (ka * srcStride) + c);
					}

					if (ks >= 0)
					{
						v -= Read(ref from, (ks * srcStride) + c);
					}
				}
			}
		}

		for (; c < cols; c++)
		{
			int v = 0;
			for (int j = -left; j <= right; j++)
			{
				int k = Map(j, m, dup);
				if (k >= 0)
				{
					v += Unsafe.Add(ref from, (k * srcStride) + c);
				}
			}

			for (int i = 0; i < m; i++)
			{
				Unsafe.Add(ref to, (i * dstStride) + c) = divide ? (int)((v * factor) + 0.5f) : v;
				int ka = Map(i + right + 1, m, dup);
				int ks = Map(i - left, m, dup);
				if (ka >= 0)
				{
					v += Unsafe.Add(ref from, (ka * srcStride) + c);
				}

				if (ks >= 0)
				{
					v -= Unsafe.Add(ref from, (ks * srcStride) + c);
				}
			}
		}

		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		static System.Numerics.Vector<int> Read(ref int from, int offset)
			=> Unsafe.ReadUnaligned<System.Numerics.Vector<int>>(ref Unsafe.As<int, byte>(ref Unsafe.Add(ref from, offset)));
	}

	/// <summary>Maps a row (or pixel) index to one inside 0..n - 1, or -1 for transparent.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int Map(int i, int n, bool duplicate) => (uint)i < (uint)n ? i : !duplicate ? -1 : i < 0 ? 0 : n - 1;

	/// <summary>One vertical kernel pass over m rows of <paramref name="cols"/> integers (see <see cref="BoxColumns"/>).</summary>
	private static void KernelColumns(ReadOnlySpan<int> src, int srcStride, Span<int> dst, int dstStride, int m, int cols, int[] kernel, float factor, BlurEdge edge)
	{
		int r = kernel.Length / 2;
		bool dup = edge == BlurEdge.Duplicate;
		if (src.Length < ((m - 1) * srcStride) + cols || dst.Length < ((m - 1) * dstStride) + cols)
		{
			throw new ArgumentException("A buffer is too short.");
		}

		ref int from = ref MemoryMarshal.GetReference(src);
		ref int to = ref MemoryMarshal.GetReference(dst);
		Span<int> taps = stackalloc int[kernel.Length];
		Span<int> weights = stackalloc int[kernel.Length];
		for (int i = 0; i < m; i++)
		{
			// The rows under the kernel (edge rows repeated, or skipped as transparent).
			int count = 0;
			for (int t = -r; t <= r; t++)
			{
				int j = i + t;
				if ((uint)j >= (uint)m)
				{
					if (!dup)
					{
						continue;
					}

					j = j < 0 ? 0 : m - 1;
				}

				taps[count] = j * srcStride;
				weights[count++] = kernel[t + r];
			}

			ref int output = ref Unsafe.Add(ref to, i * dstStride);
			int c = 0;
#if NET
			// Integer multiplication: not one of the basic vector operations, so not on Mono's level.
			if (SimdMath.UseVector128)
			{
				Vector128<float> f = Vector128.Create(factor);
				Vector128<float> h = Vector128.Create(0.5f);
				for (; c + 4 <= cols; c += 4)
				{
					Vector128<int> acc = Vector128<int>.Zero;
					for (int k = 0; k < count; k++)
					{
						acc += Vector128.LoadUnsafe(ref from, (nuint)(taps[k] + c)) * weights[k];
					}

					Vector128.ConvertToInt32((Vector128.ConvertToSingle(acc) * f) + h).StoreUnsafe(ref output, (nuint)c);
				}
			}
#endif

			for (; c < cols; c++)
			{
				int acc = 0;
				for (int k = 0; k < count; k++)
				{
					acc += Unsafe.Add(ref from, taps[k] + c) * weights[k];
				}

				Unsafe.Add(ref output, c) = (int)((acc * factor) + 0.5f);
			}
		}
	}

	/// <summary>
	/// The blur of 32 bpp pixels (<paramref name="channels"/> 4) or of their alpha (1). The rows are read in 8.8 fixed
	/// point into an integer plane; the vertical passes run over column chunks of the plane; the horizontal passes run
	/// over blocks of rows transposed so that a row of pixels becomes a column (the same vector passes), and the result
	/// is rounded to bytes on the way back.
	/// </summary>
	private static unsafe void Blur(Span<byte> data, int stride, Rectangle area, BlurPlan px, BlurPlan py, BlurEdge edge, int channels, Span<byte> alphaOut)
	{
		if (area.Left < 0 || area.Top < 0 || stride < area.Right * 4 || ((long)(area.Bottom - 1) * stride) + ((long)area.Right * 4) > data.Length)
		{
			throw new ArgumentOutOfRangeException(nameof(area));
		}

		int w = area.Width;
		int h = area.Height;
		int rowInts = w * channels;
		int rows = BlockRows / channels;

		// The vertical result in 8.8 fixed point, 16 bits per value: the only full-size buffer between the passes.
		ushort[] plane = LargeArrayPool<ushort>.Rent(checked(rowInts * h));
		Scratch pool = new();
		try
		{
			fixed (byte* pixelsPtr = data)
			{
				fixed (byte* alphaPtr = alphaOut)
				{
					// The loop bodies may run on other threads: they get the addresses as integers.
					nint pixels = (nint)(pixelsPtr + ((long)area.Top * stride) + (area.Left * 4));
					nint alpha = (nint)alphaPtr;

					// Columns, in chunks: read the bytes, run the vertical passes, keep the result in the plane.
					int chunks = (rowInts + Chunk - 1) / Chunk;
					ParallelRows.For(0, chunks, (long)h * Chunk * 8, () => (pool.Rent(h * Chunk), pool.Rent(h * Chunk), pool.Rent(h * Chunk)), (c, scratch) =>
					{
						int c0 = c * Chunk;
						int len = Math.Min(Chunk, rowInts - c0);
						int[] a = scratch.Item1;
						for (int y = 0; y < h; y++)
						{
							byte* row = (byte*)pixels + ((long)y * stride);
							Load(row, c0, a.AsSpan(y * Chunk, len), channels);
						}

						if (py.IsActive)
						{
							Passes(a, Chunk, h, len, py, edge, 1f, scratch.Item2, scratch.Item3);
						}

						for (int y = 0; y < h; y++)
						{
							Store(a.AsSpan(y * Chunk, len), plane.AsSpan((y * rowInts) + c0, len));
						}
					});

					// Rows, in blocks transposed so that a row of pixels becomes a column: the horizontal passes, then bytes.
					int blocks = (h + rows - 1) / rows;
					ParallelRows.For(0, blocks, (long)w * BlockRows * 8, () => (pool.Rent(w * BlockRows), pool.Rent(w * BlockRows), pool.Rent(w * BlockRows)), (k, scratch) =>
					{
						int y0 = k * rows;
						int rb = Math.Min(rows, h - y0);
						int cols = rb * channels;
						int[] t = scratch.Item1;
						for (int r = 0; r < rb; r++)
						{
							ref ushort source = ref plane[(y0 + r) * rowInts];
							ref int target = ref t[r * channels];
							if (channels == 4)
							{
								for (int x = 0; x < w; x++)
								{
									ref ushort p = ref Unsafe.Add(ref source, x * 4);
									ref int q = ref Unsafe.Add(ref target, x * cols);
									q = p;
									Unsafe.Add(ref q, 1) = Unsafe.Add(ref p, 1);
									Unsafe.Add(ref q, 2) = Unsafe.Add(ref p, 2);
									Unsafe.Add(ref q, 3) = Unsafe.Add(ref p, 3);
								}
							}
							else
							{
								for (int x = 0; x < w; x++)
								{
									Unsafe.Add(ref target, x * cols) = Unsafe.Add(ref source, x);
								}
							}
						}

						Passes(t, cols, w, cols, px, edge, 1f / 256, scratch.Item2, scratch.Item3);
						for (int r = 0; r < rb; r++)
						{
							if (channels == 4)
							{
								Scatter(t, r * 4, cols, w, (byte*)pixels + ((long)(y0 + r) * stride));
							}
							else
							{
								byte* row = (byte*)alpha + ((long)(y0 + r) * w);
								for (int x = 0; x < w; x++)
								{
									row[x] = (byte)t[(x * cols) + r];
								}
							}
						}
					});
				}
			}
		}
		finally
		{
			LargeArrayPool<ushort>.Return(plane);
			pool.ReturnAll();
		}
	}

	/// <summary>
	/// Reads <paramref name="line"/>.Length values of a row of 32 bpp pixels from value <paramref name="from"/> (all
	/// channels: byte index; alpha only: pixel index) in 8.8 fixed point.
	/// </summary>
	private static unsafe void Load(byte* row, int from, Span<int> line, int channels)
	{
		int i = 0;
		if (channels == 4)
		{
			byte* b = row + from;
#if NET
			if (SimdMath.UseVector128)
			{
				ref int d = ref MemoryMarshal.GetReference(line);
				for (; i + 16 <= line.Length; i += 16)
				{
					(Vector128<ushort> lo, Vector128<ushort> hi) = Vector128.Widen(Vector128.Load(b + i));
					(Vector128<uint> a0, Vector128<uint> a1) = Vector128.Widen(lo);
					(Vector128<uint> a2, Vector128<uint> a3) = Vector128.Widen(hi);
					Vector128.ShiftLeft(a0, 8).AsInt32().StoreUnsafe(ref d, (nuint)i);
					Vector128.ShiftLeft(a1, 8).AsInt32().StoreUnsafe(ref d, (nuint)(i + 4));
					Vector128.ShiftLeft(a2, 8).AsInt32().StoreUnsafe(ref d, (nuint)(i + 8));
					Vector128.ShiftLeft(a3, 8).AsInt32().StoreUnsafe(ref d, (nuint)(i + 12));
				}
			}
#endif

			for (; i < line.Length; i++)
			{
				line[i] = b[i] << 8;
			}
		}
		else
		{
			byte* b = row + (from * 4) + 3;
			for (; i < line.Length; i++)
			{
				line[i] = b[i * 4] << 8;
			}
		}
	}

	/// <summary>Stores 8.8 values (0..65280) in 16 bits.</summary>
	private static void Store(ReadOnlySpan<int> values, Span<ushort> plane)
	{
		int i = 0;
#if NET
		if (SimdMath.UseVector128)
		{
			ref int s = ref MemoryMarshal.GetReference(values);
			ref ushort d = ref MemoryMarshal.GetReference(plane);
			for (; i + 8 <= values.Length; i += 8)
			{
				Vector128.Narrow(Vector128.LoadUnsafe(ref s, (nuint)i).AsUInt32(), Vector128.LoadUnsafe(ref s, (nuint)(i + 4)).AsUInt32()).StoreUnsafe(ref d, (nuint)i);
			}
		}
#endif

		for (; i < values.Length; i++)
		{
			plane[i] = (ushort)values[i];
		}
	}

	/// <summary>
	/// Writes row <paramref name="first"/> / 4 of a transposed block (pixel x at <c>x × cols + first</c>, values
	/// 0..255) as 32 bpp pixels.
	/// </summary>
	private static unsafe void Scatter(int[] t, int first, int cols, int w, byte* row)
	{
		int x = 0;
		ref int tr = ref t[first];
#if NET
		if (SimdMath.UseVector128)
		{
			// Four pixels: four vectors narrowed to 16 bytes.
			for (; x + 4 <= w; x += 4)
			{
				Vector128<short> p01 = Vector128.Narrow(Vector128.LoadUnsafe(ref tr, (nuint)(x * cols)), Vector128.LoadUnsafe(ref tr, (nuint)((x + 1) * cols)));
				Vector128<short> p23 = Vector128.Narrow(Vector128.LoadUnsafe(ref tr, (nuint)((x + 2) * cols)), Vector128.LoadUnsafe(ref tr, (nuint)((x + 3) * cols)));
				Vector128.Narrow(p01.AsUInt16(), p23.AsUInt16()).Store(row + (x * 4));
			}
		}
#endif

		for (; x < w; x++)
		{
			ref int p = ref Unsafe.Add(ref tr, x * cols);
			row[(x * 4) + 0] = (byte)p;
			row[(x * 4) + 1] = (byte)Unsafe.Add(ref p, 1);
			row[(x * 4) + 2] = (byte)Unsafe.Add(ref p, 2);
			row[(x * 4) + 3] = (byte)Unsafe.Add(ref p, 3);
		}
	}

	/// <summary>
	/// Runs the passes of <paramref name="plan"/> down the columns of <paramref name="m"/> rows of
	/// <paramref name="cols"/> integers, <paramref name="stride"/> apart, in place: each box divides by its size, the
	/// last also multiplies by <paramref name="scale"/> (1/256 rounds 8.8 to bytes). <paramref name="a"/> and
	/// <paramref name="b"/> are scratch space of m × cols integers, other than the data.
	/// </summary>
	private static void Passes(Span<int> data, int stride, int m, int cols, BlurPlan plan, BlurEdge edge, float scale, int[] a, int[] b)
	{
		if (plan.Kernel is { } kernel)
		{
			KernelColumns(data, stride, a, cols, m, cols, kernel, scale / BlurPlan.KernelOne, edge);
			CopyRows(a, cols, data, stride, m, cols);
			return;
		}

		(int Left, int Right)[] boxes = plan.Boxes;
		if (boxes.Length == 0)
		{
			if (scale != 1f)
			{
				for (int i = 0; i < m; i++)
				{
					Span<int> row = data.Slice(i * stride, cols);
					Divide(row, row, scale);
				}
			}

			return;
		}

		// When the sums of all the boxes fit an int (8.8 values: box sizes up to 32, deviations up to about 17), only the
		// last box divides, by the product of the sizes; otherwise each box divides by its own size.
		long product = 1;
		foreach ((int l, int r) in boxes)
		{
			product *= l + r + 1;
		}

		bool once = product * 65280 <= int.MaxValue;

		// data → a → b → data for three boxes.
		for (int i = 0; i < boxes.Length; i++)
		{
			float factor = once ? 0f : 1f / (boxes[i].Left + boxes[i].Right + 1);
			if (i == boxes.Length - 1)
			{
				factor = once ? scale / product : factor * scale;
			}

			bool first = i == 0;
			bool last = i == boxes.Length - 1;
			ReadOnlySpan<int> from = first ? data : (i % 2 == 1 ? a : b);
			Span<int> to = last ? data : (i % 2 == 0 ? a : b);
			BoxColumns(from, first ? stride : cols, to, last ? stride : cols, m, cols, boxes[i].Left, boxes[i].Right, factor, edge);
		}
	}

	private static void CopyRows(ReadOnlySpan<int> src, int srcStride, Span<int> dst, int dstStride, int m, int cols)
	{
		for (int i = 0; i < m; i++)
		{
			src.Slice(i * srcStride, cols).CopyTo(dst.Slice(i * dstStride, cols));
		}
	}

	/// <summary><c>row[i] = (int)(sum[i] × factor + 0.5f)</c>, in single precision on every path.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static void Divide(Span<int> row, ReadOnlySpan<int> sum, float factor)
	{
		int i = 0;
		if (SimdMath.UseVectorBasic)
		{
			Span<System.Numerics.Vector<int>> rv = MemoryMarshal.Cast<int, System.Numerics.Vector<int>>(row);
			ReadOnlySpan<System.Numerics.Vector<int>> sv = MemoryMarshal.Cast<int, System.Numerics.Vector<int>>(sum);
			var k = new System.Numerics.Vector<float>(factor);
			var half = new System.Numerics.Vector<float>(0.5f);
			for (int j = 0; j < rv.Length; j++)
			{
				rv[j] = System.Numerics.Vector.ConvertToInt32((System.Numerics.Vector.ConvertToSingle(sv[j]) * k) + half);
			}

			i = rv.Length * System.Numerics.Vector<int>.Count;
		}

		for (; i < row.Length; i++)
		{
			row[i] = (int)((sum[i] * factor) + 0.5f);
		}
	}

	/// <summary>The pooled scratch arrays of the loop workers, given back when the blur ends.</summary>
	private sealed class Scratch
	{
		private readonly List<int[]> arrays = new();

		public int[] Rent(int length)
		{
			int[] a = LargeArrayPool<int>.Rent(length);
			lock (this.arrays)
			{
				this.arrays.Add(a);
			}

			return a;
		}

		public void ReturnAll()
		{
			foreach (int[] a in this.arrays)
			{
				LargeArrayPool<int>.Return(a);
			}

			this.arrays.Clear();
		}
	}
}
