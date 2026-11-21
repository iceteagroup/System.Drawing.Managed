// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Drawing.Svg.Filters;

/// <summary>
/// The box blurs of <see cref="FastBoxBlur"/> in 16-bit fixed point (values × 65535) with exact integer sliding
/// sums: no drift, transparent stays exactly transparent; the horizontal passes run on each row while it is in the
/// cache (one independent chain per channel) and the vertical passes add whole rows of integers with SIMD vectors. Within a direction the boxes keep unnormalized sums and only the last one divides (by the product of
/// the box sizes, rounding to the nearest step), so the scale is at most 65535 and small enough for the sums to fit an
/// int (at least 4095, far above the 8-bit output precision). Used for values in 0..1; otherwise
/// <see cref="TryBlur"/> returns false and the double-precision passes run.
/// </summary>
internal static class IntegerBlur
{
	private const int MaxBox = 256;

	/// <summary>Blurs with <paramref name="channels"/> = 4 (premultiplied RGBA) or 1 (alpha only, colour stays zero).</summary>
	public static bool TryBlur(SvgPixelBuffer src, SvgPixelBuffer dst, Rectangle rect, (int Left, int Right)[] boxesX, (int Left, int Right)[] boxesY, int x0, int x1, int y0, int y1, int channels)
	{
		foreach ((int l, int r) in boxesX)
		{
			if (l + r + 1 > MaxBox)
			{
				return false;
			}
		}

		foreach ((int l, int r) in boxesY)
		{
			if (l + r + 1 > MaxBox)
			{
				return false;
			}
		}

		// Only the last box of each direction divides (by the product of the box sizes of that direction), so the
		// quantization scale keeps every unnormalized sum inside an int.
		long productX = 1;
		foreach ((int l, int r) in boxesX)
		{
			productX *= l + r + 1;
		}

		long productY = 1;
		foreach ((int l, int r) in boxesY)
		{
			productY *= l + r + 1;
		}

		long limit = int.MaxValue / Math.Max(productX, productY);
		if (limit < 4095)
		{
			return false;
		}

		int scaleInt = (int)Math.Min(65535, limit);
		float scale = scaleInt;

		int width = src.Width;
		int n = x1 - x0;
		int m = y1 - y0;
		int w = rect.Width;
		float[] d = dst.Data;
		if (n <= 0 || m <= 0)
		{
			for (int y = rect.Top; y < rect.Bottom; y++)
			{
				d.AsSpan(((y * width) + rect.Left) * 4, w * 4).Clear();
			}

			return true;
		}

		// Quantize the segment (n × m) row by row and run the horizontal boxes on each row while it is in the cache
		// (integer sliding sums: one independent chain per channel), then the vertical boxes on whole rows.
		int rowInts = n * channels;
		int[] q = SvgArrays.RentInts(checked(m * rowInts));
		int outOfRange = 0;
		float[] s = src.Data;
		ParallelRows.For(0, m, n * 4, () => (new int[rowInts], new int[rowInts]), BlurRow);

		[MethodImpl(MethodImplOptions.AggressiveOptimization)]
		void BlurRow(int y, (int[], int[]) scratch)
		{
			ReadOnlySpan<float> row = s.AsSpan((((y0 + y) * width) + x0) * 4, n * 4);
			int[] line = boxesX.Length > 0 ? scratch.Item1 : q;
			int lineOffset = boxesX.Length > 0 ? 0 : y * rowInts;
			if (!Quantize(row, line.AsSpan(lineOffset, rowInts), channels, scale, scaleInt))
			{
				outOfRange = 1;
				return;
			}

			if (boxesX.Length > 0)
			{
				int[] from = scratch.Item1;
				int[] to = scratch.Item2;
				for (int i = 0; i < boxesX.Length; i++)
				{
					bool last = i == boxesX.Length - 1;
					int[] target = last ? q : to;
					int targetOffset = last ? y * rowInts : 0;
					BoxLine(from, target.AsSpan(targetOffset, rowInts), n, channels, boxesX[i].Left, boxesX[i].Right, last ? productX : 0);
					(from, to) = (to, from);
				}
			}
		}

		if (outOfRange != 0)
		{
			SvgArrays.Return(q);
			return false;
		}

		int[] tmp = SvgArrays.RentInts(m * rowInts);
		for (int i = 0; i < boxesY.Length; i++)
		{
			BoxColumns(q, tmp, m, rowInts, boxesY[i].Left, boxesY[i].Right, i == boxesY.Length - 1 ? productY : 0);
			(q, tmp) = (tmp, q);
		}

		SvgArrays.Return(tmp);
		int[] a = q;
		int cols;

		// a: m rows of n pixels; the output rectangle starts at column rect.Left - x0.
		int colOffset = (rect.Left - x0) * channels;
		cols = rowInts;

		// Back to float pixels.
		float inv = 1f / scale;
		for (int y = rect.Top; y < rect.Bottom; y++)
		{
			Span<float> row = d.AsSpan(((y * width) + rect.Left) * 4, w * 4);
			if (y < y0 || y >= y1)
			{
				row.Clear();
				continue;
			}

			ReadOnlySpan<int> ar = a.AsSpan(((y - y0) * cols) + colOffset, w * channels);
			if (channels == 4)
			{
				for (int i = 0; i < ar.Length; i++)
				{
					row[i] = ar[i] * inv;
				}
			}
			else
			{
				for (int i = 0; i < w; i++)
				{
					int o = i * 4;
					row[o] = 0f;
					row[o + 1] = 0f;
					row[o + 2] = 0f;
					row[o + 3] = ar[i] * inv;
				}
			}
		}

		SvgArrays.Return(a);
		return true;
	}

	/// <summary>Quantizes a row of pixels (all channels, or alpha only); false when a value is outside 0..1.</summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	private static bool Quantize(ReadOnlySpan<float> row, Span<int> dst, int channels, float scale, int scaleInt)
	{
		if (channels == 4)
		{
			for (int i = 0; i < dst.Length; i++)
			{
				float v = row[i];
				if (!(v >= -1e-6f && v <= 1.000001f))
				{
					return false;
				}

				dst[i] = v <= 0f ? 0 : v >= 1f ? scaleInt : (int)((v * scale) + 0.5f);
			}

			return true;
		}

		for (int i = 0; i < dst.Length; i++)
		{
			float v = row[(i * 4) + 3];
			if (!(v >= -1e-6f && v <= 1.000001f))
			{
				return false;
			}

			dst[i] = v <= 0f ? 0 : v >= 1f ? scaleInt : (int)((v * scale) + 0.5f);
		}

		return true;
	}

	/// <summary>
	/// One box blur of a line of n pixels of <paramref name="channels"/> integers (zero outside): the window sums,
	/// divided by <paramref name="divisor"/> with rounding when it is not 0 (the engine's vectorized pass).
	/// </summary>
	private static void BoxLine(int[] src, Span<int> dst, int n, int channels, int left, int right, long divisor)
		=> GaussianBlur.BoxLine(src, dst, n, channels, left, right, divisor > 0 ? 1f / divisor : 0f, BlurEdge.Transparent);

	/// <summary>
	/// One vertical box blur of m rows of <paramref name="cols"/> integers (zero outside the rows): the window sums,
	/// divided by <paramref name="divisor"/> with rounding when it is not 0, in column chunks (in parallel for large
	/// planes) with the engine's vectorized pass.
	/// </summary>
	private static void BoxColumns(int[] src, int[] dst, int m, int cols, int left, int right, long divisor)
	{
		float inv = divisor > 0 ? 1f / divisor : 0f;
		int chunk = Math.Max(Vector<int>.Count * 32, 512);
		int chunks = (cols + chunk - 1) / chunk;
		ParallelRows.For(0, chunks, (long)m * chunk / 4, c =>
		{
			int c0 = c * chunk;
			int len = Math.Min(chunk, cols - c0);
			GaussianBlur.BoxColumns(src.AsSpan(c0), cols, dst.AsSpan(c0), cols, m, len, left, right, inv, BlurEdge.Transparent);
		});
	}
}
