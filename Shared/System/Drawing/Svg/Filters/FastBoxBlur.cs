// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Runtime.InteropServices;

namespace System.Drawing.Svg.Filters;

/// <summary>
/// The box blurs of <see cref="FilterBlur.GaussianBlur"/> (Filter Effects 1 §9.14, three successive box blurs for a
/// deviation of 2 or more) for edgeMode none, with the same results as the reference passes: sliding sums in double
/// precision, transparent black outside the segment. Rows run on whole pixels (4 channels at a time) and the
/// vertical passes run row by row over all columns at once with SIMD vectors, so no pass walks a column with a
/// stride.
/// </summary>
internal static class FastBoxBlur
{
	/// <summary>
	/// Blurs <paramref name="src"/> into <paramref name="dst"/> inside <paramref name="rect"/>: horizontal boxes over
	/// columns [<paramref name="x0"/>, <paramref name="x1"/>) of rows [<paramref name="y0"/>, <paramref name="y1"/>),
	/// then vertical boxes over those rows; pixels outside the segment count as transparent black.
	/// </summary>
	public static void Blur(SvgPixelBuffer src, SvgPixelBuffer dst, Rectangle rect, (int Left, int Right)[] boxesX, (int Left, int Right)[] boxesY, int x0, int x1, int y0, int y1, bool alphaOnly)
	{
		// Measured: the integer passes win for the alpha plane and for wide boxes; for small boxes over four channels the
		// double-precision row passes are faster.
		if ((alphaOnly || MaxBox(boxesX, boxesY) >= 12) && IntegerBlur.TryBlur(src, dst, rect, boxesX, boxesY, x0, x1, y0, y1, alphaOnly ? 1 : 4))
		{
			return;
		}

		if (alphaOnly)
		{
			BlurAlpha(src, dst, rect, boxesX, boxesY, x0, x1, y0, y1);
			return;
		}

		int width = src.Width;
		int n = x1 - x0;
		int m = y1 - y0;

		// Horizontal passes into a compact buffer of the segment (or read the source directly when there are none).
		float[]? rentedH = null;
		float[] h = src.Data;
		int hOffset = (y0 * width * 4) + (rect.Left * 4);
		int hStride = width * 4;
		if (boxesX.Length > 0 && n > 0 && m > 0)
		{
			h = rentedH = SvgArrays.RentFloats(checked(n * m * 4));
			float[] s = src.Data;
			ParallelRows.For(y0, y1, n * 6, () => (new Vector4[n], new Vector4[n]), (y, scratch) =>
			{
				Span<Vector4> line = MemoryMarshal.Cast<float, Vector4>(s.AsSpan(((y * width) + x0) * 4, n * 4));
				Span<Vector4> a = scratch.Item1;
				Span<Vector4> b = scratch.Item2;
				line.CopyTo(a);
				foreach ((int left, int right) in boxesX)
				{
					BoxLine(a, b, n, left, right);
					Span<Vector4> t = a;
					a = b;
					b = t;
				}

				a.CopyTo(MemoryMarshal.Cast<float, Vector4>(h.AsSpan((y - y0) * n * 4, n * 4)));
			});
			hOffset = (rect.Left - x0) * 4;
			hStride = n * 4;
		}

		float[] d = dst.Data;
		int w4 = rect.Width * 4;
		if (boxesY.Length == 0 || m <= 0)
		{
			for (int y = rect.Top; y < rect.Bottom; y++)
			{
				Span<float> row = d.AsSpan(((y * width) + rect.Left) * 4, w4);
				if (y < y0 || y >= y1)
				{
					row.Clear();
				}
				else
				{
					h.AsSpan(hOffset + ((y - y0) * hStride), w4).CopyTo(row);
				}
			}

			if (rentedH != null)
			{
				SvgArrays.Return(rentedH);
			}

			return;
		}

		// Vertical passes: ping-pong between two compact buffers; the last pass writes the destination rows.
		float[] p = SvgArrays.RentFloats(checked(m * w4));
		float[] q = boxesY.Length > 1 ? SvgArrays.RentFloats(m * w4) : p;
		(float[] Data, int Offset, int Stride) input = (h, hOffset, hStride);
		for (int pass = 0; pass < boxesY.Length; pass++)
		{
			bool last = pass == boxesY.Length - 1;
			(float[] Data, int Offset, int Stride) output = last
				? (d, ((y0 * width) + rect.Left) * 4, width * 4)
				: ((pass & 1) == 0 ? p : q, 0, w4);
			(int left, int right) = boxesY[pass];
			if (last)
			{
				// Rows of the output rectangle outside the segment are transparent.
				for (int y = rect.Top; y < rect.Bottom; y++)
				{
					if (y < y0 || y >= y1)
					{
						d.AsSpan(((y * width) + rect.Left) * 4, w4).Clear();
					}
				}
			}

			BoxColumns(input, output, m, w4, left, right, last ? rect.Top - y0 : 0, last ? rect.Bottom - y0 : m);
			input = output;
		}

		SvgArrays.Return(p);
		if (!ReferenceEquals(q, p))
		{
			SvgArrays.Return(q);
		}

		if (rentedH != null)
		{
			SvgArrays.Return(rentedH);
		}
	}

	/// <summary>
	/// The blur of an image whose colour channels are all zero (SourceAlpha and what derives from it): only the alpha
	/// plane is blurred, the colour channels of the result stay zero.
	/// </summary>
	private static void BlurAlpha(SvgPixelBuffer src, SvgPixelBuffer dst, Rectangle rect, (int Left, int Right)[] boxesX, (int Left, int Right)[] boxesY, int x0, int x1, int y0, int y1)
	{
		int width = src.Width;
		int n = x1 - x0;
		int m = y1 - y0;
		float[] d = dst.Data;
		for (int y = rect.Top; y < rect.Bottom; y++)
		{
			d.AsSpan(((y * width) + rect.Left) * 4, rect.Width * 4).Clear();
		}

		if (n <= 0 || m <= 0)
		{
			return;
		}

		// The alpha plane of the segment, blurred horizontally.
		float[] h = SvgArrays.RentFloats(checked(n * m));
		float[] s = src.Data;
		ParallelRows.For(y0, y1, n * 2, () => (new float[n], new float[n]), (y, scratch) =>
		{
			float[] a = scratch.Item1;
			float[] b = scratch.Item2;
			int o = (((y * width) + x0) * 4) + 3;
			for (int x = 0; x < n; x++, o += 4)
			{
				a[x] = s[o];
			}

			foreach ((int left, int right) in boxesX)
			{
				BoxPlaneLine(a, b, n, left, right);
				(a, b) = (b, a);
			}

			a.AsSpan(0, n).CopyTo(h.AsSpan((y - y0) * n, n));
		});

		int w = rect.Width;
		float[] p = SvgArrays.RentFloats(checked(m * w));
		float[] q = SvgArrays.RentFloats(checked(m * w));
		(float[] Data, int Offset, int Stride) input = (h, rect.Left - x0, n);
		float[] result = h;
		int resultOffset = rect.Left - x0;
		int resultStride = n;
		for (int pass = 0; pass < boxesY.Length; pass++)
		{
			float[] target = (pass & 1) == 0 ? p : q;
			(int left, int right) = boxesY[pass];
			BoxColumns(input, (target, 0, w), m, w, left, right, 0, m);
			input = (target, 0, w);
			result = target;
			resultOffset = 0;
			resultStride = w;
		}

		for (int y = Math.Max(rect.Top, y0); y < Math.Min(rect.Bottom, y1); y++)
		{
			int o = (((y * width) + rect.Left) * 4) + 3;
			int r = resultOffset + ((y - y0) * resultStride);
			for (int x = 0; x < w; x++, o += 4)
			{
				d[o] = result[r + x];
			}
		}

		SvgArrays.Return(h);
		SvgArrays.Return(p);
		SvgArrays.Return(q);
	}

	/// <summary>One box blur of a line of single values (zero outside [0, n)).</summary>
	private static void BoxPlaneLine(float[] src, float[] dst, int n, int left, int right)
	{
		double inv = 1.0 / (left + right + 1);
		double sum = 0;
		for (int j = Math.Max(0, -left); j <= Math.Min(n - 1, right); j++)
		{
			sum += src[j];
		}

		for (int i = 0; i < n; i++)
		{
			dst[i] = (float)(sum * inv);
			int add = i + right + 1;
			if (add < n)
			{
				sum += src[add];
			}

			int sub = i - left;
			if (sub >= 0)
			{
				sum -= src[sub];
			}
		}
	}

	private static int MaxBox((int Left, int Right)[] a, (int Left, int Right)[] b)
	{
		int max = 0;
		foreach ((int l, int r) in a.Concat(b))
		{
			max = Math.Max(max, l + r + 1);
		}

		return max;
	}

	/// <summary>One box blur of a line of pixels (transparent outside [0, n)).</summary>
	private static void BoxLine(ReadOnlySpan<Vector4> src, Span<Vector4> dst, int n, int left, int right)
	{
		double inv = 1.0 / (left + right + 1);
		double s0 = 0, s1 = 0, s2 = 0, s3 = 0;
		for (int j = Math.Max(0, -left); j <= Math.Min(n - 1, right); j++)
		{
			Vector4 v = src[j];
			s0 += v.X;
			s1 += v.Y;
			s2 += v.Z;
			s3 += v.W;
		}

		for (int i = 0; i < n; i++)
		{
			dst[i] = new Vector4((float)(s0 * inv), (float)(s1 * inv), (float)(s2 * inv), (float)(s3 * inv));
			int add = i + right + 1;
			if (add < n)
			{
				Vector4 v = src[add];
				s0 += v.X;
				s1 += v.Y;
				s2 += v.Z;
				s3 += v.W;
			}

			int sub = i - left;
			if (sub >= 0)
			{
				Vector4 v = src[sub];
				s0 -= v.X;
				s1 -= v.Y;
				s2 -= v.Z;
				s3 -= v.W;
			}
		}
	}

	/// <summary>
	/// One vertical box blur of <paramref name="m"/> rows of <paramref name="w4"/> floats (transparent outside the rows);
	/// output rows [<paramref name="from"/>, <paramref name="to"/>) are written.
	/// </summary>
	private static void BoxColumns((float[] Data, int Offset, int Stride) input, (float[] Data, int Offset, int Stride) output, int m, int w4, int left, int right, int from, int to)
	{
		double inv = 1.0 / (left + right + 1);

		// Columns in chunks (a multiple of the vector width), so large images run in parallel.
		int chunk = Math.Max(Vector<float>.Count * 16, 256);
		int chunks = (w4 + chunk - 1) / chunk;
		ParallelRows.For(0, chunks, (long)m * chunk / 4, () => new double[chunk], (c, sum) =>
		{
			int c0 = c * chunk;
			int len = Math.Min(chunk, w4 - c0);
			Span<double> s = sum.AsSpan(0, len);
			s.Clear();
			for (int j = Math.Max(0, -left); j <= Math.Min(m - 1, right); j++)
			{
				Add(s, input.Data.AsSpan(input.Offset + (j * input.Stride) + c0, len));
			}

			for (int i = 0; i < m && i < to; i++)
			{
				if (i >= from)
				{
					Write(output.Data.AsSpan(output.Offset + (i * output.Stride) + c0, len), s, inv);
				}

				int add = i + right + 1;
				int sub = i - left;
				if (add < m && sub >= 0)
				{
					AddSub(s, input.Data.AsSpan(input.Offset + (add * input.Stride) + c0, len), input.Data.AsSpan(input.Offset + (sub * input.Stride) + c0, len));
				}
				else if (add < m)
				{
					Add(s, input.Data.AsSpan(input.Offset + (add * input.Stride) + c0, len));
				}
				else if (sub >= 0)
				{
					Sub(s, input.Data.AsSpan(input.Offset + (sub * input.Stride) + c0, len));
				}
			}
		});
	}

	private static void Add(Span<double> sum, ReadOnlySpan<float> row)
	{
		int i = 0;
		if (Vector.IsHardwareAccelerated)
		{
			Span<Vector<double>> sv = MemoryMarshal.Cast<double, Vector<double>>(sum);
			ReadOnlySpan<Vector<float>> rv = MemoryMarshal.Cast<float, Vector<float>>(row);
			for (int k = 0; k < rv.Length; k++)
			{
				Vector.Widen(rv[k], out Vector<double> lo, out Vector<double> hi);
				sv[2 * k] += lo;
				sv[(2 * k) + 1] += hi;
			}

			i = rv.Length * Vector<float>.Count;
		}

		for (; i < row.Length; i++)
		{
			sum[i] += row[i];
		}
	}

	private static void Sub(Span<double> sum, ReadOnlySpan<float> row)
	{
		int i = 0;
		if (Vector.IsHardwareAccelerated)
		{
			Span<Vector<double>> sv = MemoryMarshal.Cast<double, Vector<double>>(sum);
			ReadOnlySpan<Vector<float>> rv = MemoryMarshal.Cast<float, Vector<float>>(row);
			for (int k = 0; k < rv.Length; k++)
			{
				Vector.Widen(rv[k], out Vector<double> lo, out Vector<double> hi);
				sv[2 * k] -= lo;
				sv[(2 * k) + 1] -= hi;
			}

			i = rv.Length * Vector<float>.Count;
		}

		for (; i < row.Length; i++)
		{
			sum[i] -= row[i];
		}
	}

	private static void AddSub(Span<double> sum, ReadOnlySpan<float> add, ReadOnlySpan<float> sub)
	{
		int i = 0;
		if (Vector.IsHardwareAccelerated)
		{
			Span<Vector<double>> sv = MemoryMarshal.Cast<double, Vector<double>>(sum);
			ReadOnlySpan<Vector<float>> av = MemoryMarshal.Cast<float, Vector<float>>(add);
			ReadOnlySpan<Vector<float>> bv = MemoryMarshal.Cast<float, Vector<float>>(sub);
			for (int k = 0; k < av.Length; k++)
			{
				Vector.Widen(av[k], out Vector<double> alo, out Vector<double> ahi);
				Vector.Widen(bv[k], out Vector<double> blo, out Vector<double> bhi);
				sv[2 * k] += alo - blo;
				sv[(2 * k) + 1] += ahi - bhi;
			}

			i = av.Length * Vector<float>.Count;
		}

		for (; i < add.Length; i++)
		{
			sum[i] += (double)add[i] - sub[i];
		}
	}

	private static void Write(Span<float> row, ReadOnlySpan<double> sum, double inv)
	{
		int i = 0;
		if (Vector.IsHardwareAccelerated)
		{
			Span<Vector<float>> rv = MemoryMarshal.Cast<float, Vector<float>>(row);
			ReadOnlySpan<Vector<double>> sv = MemoryMarshal.Cast<double, Vector<double>>(sum);
			var k = new Vector<double>(inv);
			for (int j = 0; j < rv.Length; j++)
			{
				rv[j] = Vector.Narrow(sv[2 * j] * k, sv[(2 * j) + 1] * k);
			}

			i = rv.Length * Vector<float>.Count;
		}

		for (; i < row.Length; i++)
		{
			row[i] = (float)(sum[i] * inv);
		}
	}
}
