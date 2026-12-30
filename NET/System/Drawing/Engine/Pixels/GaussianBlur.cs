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
/// The columns are blurred first, in strips of 64 values read straight from the pixel rows in 8.8 fixed point, and
/// kept in a 16-bit plane; then the rows, in blocks transposed so that a row of pixels becomes a column of 64 values,
/// rounded back to bytes on the way out. Every strip and block is one sweep down its lines (<see cref="BlurSweep"/>).
/// Large areas run their strips and blocks in parallel (<see cref="ParallelRows"/>); every path and thread count gives
/// the same bytes.
/// </para>
/// <para>
/// The passes are linear and monotonic, so premultiplied input stays valid (no colour channel above alpha), and
/// transparent stays exactly transparent.
/// </para>
/// </remarks>
internal static class GaussianBlur
{
	/// <summary>
	/// The values blurred side by side: 16 pixels of 4 channels or 64 of alpha in the vertical passes, as many rows in
	/// the horizontal ones.
	/// </summary>
	internal const int Lanes = 64;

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
	/// Blurs a coverage, one byte per pixel, as <see cref="BlurAlpha"/> blurs alpha: zero outside <paramref name="area"/>.
	/// </summary>
	/// <param name="coverage">The rows.</param>
	/// <param name="stride">The bytes from one row to the next.</param>
	/// <param name="area">The area to blur.</param>
	/// <param name="deviation">The standard deviation in pixels.</param>
	/// <param name="result">The blurred coverage, in rows <c>area.Width</c> bytes apart.</param>
	public static void BlurCoverage(Span<byte> coverage, int stride, Rectangle area, float deviation, Span<byte> result)
	{
		if (result.Length < area.Width * area.Height)
		{
			throw new ArgumentException("The buffer is too short.", nameof(result));
		}

		BlurPlan plan = BlurPlan.Create(deviation);
		Blur(coverage, stride, area, plan, plan, BlurEdge.Transparent, channels: 1, alphaOut: result, pixelBytes: 1);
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
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	internal static void KernelColumns(ReadOnlySpan<int> src, int srcStride, Span<int> dst, int dstStride, int m, int cols, int[] kernel, float factor, BlurEdge edge)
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
	/// The blur of 32 bpp pixels (<paramref name="channels"/> 4) or of their alpha (1). The columns are blurred in
	/// strips of <see cref="Lanes"/> values, read from the pixel rows in 8.8 fixed point into a plane that keeps every
	/// strip together; the rows are blurred in blocks transposed so that a row of pixels becomes a column (the same
	/// vector passes), and the result is rounded to bytes on the way back.
	/// </summary>
	private static unsafe void Blur(Span<byte> data, int stride, Rectangle area, BlurPlan px, BlurPlan py, BlurEdge edge, int channels, Span<byte> alphaOut, int pixelBytes = 4)
	{
		if (area.Left < 0 || area.Top < 0 || stride < area.Right * pixelBytes || ((long)(area.Bottom - 1) * stride) + ((long)area.Right * pixelBytes) > data.Length)
		{
			throw new ArgumentOutOfRangeException(nameof(area));
		}

		int w = area.Width;
		int h = area.Height;
		int rowInts = w * channels;
		int rows = Lanes / channels;
		int strips = (rowInts + Lanes - 1) / Lanes;
		bool duplicate = edge == BlurEdge.Duplicate;

		// The vertical result in 8.8 fixed point, 16 bits per value: the only full-size buffer between the passes.
		// Row y of strip c is at (c × h + y) × Lanes.
		ushort[] plane = ArrayBuffers<ushort>.Rent(checked(strips * h * Lanes));
		Scratch pool = new();
		try
		{
			fixed (byte* pixelsPtr = data)
			{
				fixed (byte* alphaPtr = alphaOut)
				{
					fixed (ushort* planePtr = plane)
					{
						// The loop bodies may run on other threads: they get the addresses as integers.
						nint pixels = (nint)(pixelsPtr + ((long)area.Top * stride) + (area.Left * pixelBytes));
						nint alpha = (nint)alphaPtr;
						nint middle = (nint)planePtr;

						ParallelRows.For(0, strips, (long)h * Lanes * 3, () => pool.Rent(BlurSweep.ScratchLength(py, h)), (c, scratch) =>
						{
							fixed (int* work = scratch)
							{
								int c0 = c * Lanes;
								var reader = new BlurSweep.PixelRows((byte*)pixels, stride, c0, Math.Min(Lanes, rowInts - c0), channels, pixelBytes);
								var writer = new BlurSweep.PlaneRows((ushort*)middle + ((long)c * h * Lanes));
								BlurSweep.Run(reader, writer, h, py, duplicate, 1f, work);
							}
						});

						int blocks = (h + rows - 1) / rows;
						ParallelRows.For(0, blocks, (long)w * Lanes * 3, () => pool.Rent(BlurSweep.ScratchLength(px, w)), (k, scratch) =>
						{
							fixed (int* work = scratch)
							{
								int y0 = k * rows;
								int count = Math.Min(rows, h - y0);
								ushort* tile = stackalloc ushort[Lanes * rows];
								byte* bytes = stackalloc byte[Lanes * rows];
								var reader = new BlurSweep.PlaneColumns((ushort*)middle + ((long)y0 * Lanes), (long)h * Lanes, w, count, channels, tile);
								byte* target = channels == 4 ? (byte*)pixels + ((long)y0 * stride) : (byte*)alpha + ((long)y0 * w);
								var writer = new BlurSweep.PixelColumns(target, channels == 4 ? stride : w, w, count, channels, bytes);
								BlurSweep.Run(reader, writer, w, px, duplicate, 1f / 256, work);
							}
						});
					}
				}
			}
		}
		finally
		{
			ArrayBuffers<ushort>.Return(plane);
			pool.ReturnAll();
		}
	}

	/// <summary><c>row[i] = (int)(sum[i] × factor + 0.5f)</c>, in single precision on every path.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	internal static void Divide(Span<int> row, ReadOnlySpan<int> sum, float factor)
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
			int[] a = ArrayBuffers<int>.Rent(length);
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
				ArrayBuffers<int>.Return(a);
			}

			this.arrays.Clear();
		}
	}
}
