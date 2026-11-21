// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;

namespace System.Drawing.Svg.Filters;

/// <summary>
/// feGaussianBlur and feMorphology: separable passes over rows, then columns.
/// </summary>
/// <remarks>
/// <para>
/// Blur follows Filter Effects 1 §9.14: for a deviation s ≥ 2 it uses three box blurs of size
/// d = floor(s · 3 · sqrt(2π) / 4 + 0.5) (with the off-centre boxes for even d), computed with sliding sums;
/// below 2 it convolves with a true, normalized Gaussian kernel of radius ceil(3s).
/// </para>
/// <para>
/// Morphology uses the van Herk / Gil-Werman running min/max, so the cost does not depend on the radius.
/// Pixels outside the buffer are transparent black.
/// </para>
/// </remarks>
internal static class FilterBlur
{
	/// <summary>Blurs <paramref name="src"/> into <paramref name="dst"/> inside <paramref name="rect"/>.</summary>
	/// <param name="src">The input.</param>
	/// <param name="dst">The output (only <paramref name="rect"/> is written).</param>
	/// <param name="rect">The output rectangle (primitive subregion in pixels).</param>
	/// <param name="extent">The input image extent, used by the duplicate and wrap edge modes.</param>
	/// <param name="sdx">The horizontal standard deviation in pixels (0 = no horizontal blur).</param>
	/// <param name="sdy">The vertical standard deviation in pixels (0 = no vertical blur).</param>
	/// <param name="edgeMode">The edge mode (SVG 2); none is the default.</param>
	/// <param name="alphaOnly">Whether the colour channels of <paramref name="src"/> are all zero (only alpha is blurred).</param>
	public static void GaussianBlur(SvgPixelBuffer src, SvgPixelBuffer dst, Rectangle rect, Rectangle extent, float sdx, float sdy, FilterEdgeMode edgeMode, bool alphaOnly = false)
	{
		if (rect.Width <= 0 || rect.Height <= 0)
		{
			return;
		}

		int width = src.Width;
		int height = src.Height;
		if (edgeMode != FilterEdgeMode.None && (extent.Width <= 0 || extent.Height <= 0))
		{
			FilterOps.Fill(dst, rect, 0f, 0f, 0f, 0f);
			return;
		}

		BlurPlan px = BlurPlan.Create(sdx);
		BlurPlan py = BlurPlan.Create(sdy);

		// Segments the passes run over. With edgeMode none the image is the whole buffer (zero outside the input),
		// limited to what can reach the output rectangle.
		int x0;
		int x1;
		int y0;
		int y1;
		if (edgeMode == FilterEdgeMode.None)
		{
			x0 = Math.Max(0, rect.Left - px.Reach);
			x1 = Math.Min(width, rect.Right + px.Reach);
			y0 = Math.Max(0, rect.Top - py.Reach);
			y1 = Math.Min(height, rect.Bottom + py.Reach);
		}
		else
		{
			x0 = extent.Left;
			x1 = extent.Right;
			y0 = extent.Top;
			y1 = extent.Bottom;
		}

		if (edgeMode == FilterEdgeMode.None && px.IsBoxes && py.IsBoxes)
		{
			FastBoxBlur.Blur(src, dst, rect, px.Boxes, py.Boxes, x0, x1, y0, y1, alphaOnly);
			return;
		}

		int maxLine = Math.Max(width, height);
		SvgPixelBuffer horizontal = src;
		if (px.IsActive && x1 > x0)
		{
			horizontal = new SvgPixelBuffer(width, height);
			float[] s = src.Data;
			float[] h = horizontal.Data;
			int n = x1 - x0;
			ParallelRows.For(y0, y1, n * 6, () => new LineScratch(maxLine), (y, scratch) =>
			{
				int o = ((y * width) + x0) * 4;
				Array.Copy(s, o, scratch.A, 0, n * 4);
				px.Run(scratch, n, edgeMode);
				Array.Copy(scratch.A, 0, h, o, n * 4);
			});
		}

		float[] hd = horizontal.Data;
		float[] d = dst.Data;
		if (!py.IsActive || y1 <= y0)
		{
			FilterOps.Copy(horizontal, dst, rect);
			return;
		}

		int m = y1 - y0;
		ParallelRows.For(rect.Left, rect.Right, m * 6, () => new LineScratch(maxLine), (x, scratch) =>
		{
			float[] a = scratch.A;
			for (int y = y0, i = 0; y < y1; y++, i += 4)
			{
				int o = ((y * width) + x) * 4;
				a[i] = hd[o];
				a[i + 1] = hd[o + 1];
				a[i + 2] = hd[o + 2];
				a[i + 3] = hd[o + 3];
			}

			py.Run(scratch, m, edgeMode);
			for (int y = rect.Top; y < rect.Bottom; y++)
			{
				int o = ((y * width) + x) * 4;
				if (y < y0 || y >= y1)
				{
					d[o] = d[o + 1] = d[o + 2] = d[o + 3] = 0f;
					continue;
				}

				int i = (y - y0) * 4;
				d[o] = a[i];
				d[o + 1] = a[i + 1];
				d[o + 2] = a[i + 2];
				d[o + 3] = a[i + 3];
			}
		});
	}

	/// <summary>
	/// feMorphology: component-wise minimum (erode) or maximum (dilate) over a (2·rx+1) × (2·ry+1) window.
	/// </summary>
	public static void Morphology(SvgPixelBuffer src, SvgPixelBuffer dst, Rectangle rect, int rx, int ry, bool dilate)
	{
		if (rect.Width <= 0 || rect.Height <= 0)
		{
			return;
		}

		int width = src.Width;
		int height = src.Height;
		rx = Math.Max(0, Math.Min(rx, width));
		ry = Math.Max(0, Math.Min(ry, height));

		// Rows the vertical pass reads; columns the horizontal pass must produce.
		int y0 = Math.Max(0, rect.Top - ry);
		int y1 = Math.Min(height, rect.Bottom + ry);
		int maxLine = Math.Max(width, height) + (2 * Math.Max(rx, ry)) + 2;
		var horizontal = new SvgPixelBuffer(width, height);
		float[] s = src.Data;
		float[] h = horizontal.Data;
		ParallelRows.For(y0, y1, width, () => new LineScratch(maxLine), (y, scratch) =>
		{
			int o = y * width * 4;
			Array.Copy(s, o, scratch.A, 0, width * 4);
			RunMinMax(scratch, width, rx, dilate);
			int from = rect.Left * 4;
			Array.Copy(scratch.A, from, h, o + from, rect.Width * 4);
		});

		float[] d = dst.Data;
		ParallelRows.For(rect.Left, rect.Right, height, () => new LineScratch(maxLine), (x, scratch) =>
		{
			float[] a = scratch.A;
			for (int y = 0, i = 0; y < height; y++, i += 4)
			{
				if (y < y0 || y >= y1)
				{
					a[i] = a[i + 1] = a[i + 2] = a[i + 3] = 0f;
					continue;
				}

				int o = ((y * width) + x) * 4;
				a[i] = h[o];
				a[i + 1] = h[o + 1];
				a[i + 2] = h[o + 2];
				a[i + 3] = h[o + 3];
			}

			RunMinMax(scratch, height, ry, dilate);
			for (int y = rect.Top; y < rect.Bottom; y++)
			{
				int o = ((y * width) + x) * 4;
				int i = y * 4;
				d[o] = a[i];
				d[o + 1] = a[i + 1];
				d[o + 2] = a[i + 2];
				d[o + 3] = a[i + 3];
			}
		});
	}

	/// <summary>
	/// Running min/max over windows [i - r, i + r] of the first <paramref name="n"/> pixels of scratch.A (in place),
	/// with transparent black outside the line.
	/// </summary>
	private static void RunMinMax(LineScratch scratch, int n, int r, bool max)
	{
		if (r <= 0 || n <= 0)
		{
			return;
		}

		int k = (2 * r) + 1;
		int m = n + (2 * r);
		float[] a = scratch.A;
		float[] p = scratch.B;
		float[] g = scratch.C;
		float[] hh = scratch.D;

		// Padded line: r zero pixels on each side.
		Array.Clear(p, 0, r * 4);
		Array.Copy(a, 0, p, r * 4, n * 4);
		Array.Clear(p, (r + n) * 4, r * 4);

		// g: running op from each block start; hh: running op to each block end.
		for (int blockStart = 0; blockStart < m; blockStart += k)
		{
			int blockEnd = Math.Min(m, blockStart + k);
			int o = blockStart * 4;
			g[o] = p[o];
			g[o + 1] = p[o + 1];
			g[o + 2] = p[o + 2];
			g[o + 3] = p[o + 3];
			for (int j = blockStart + 1; j < blockEnd; j++)
			{
				int q = j * 4;
				for (int c = 0; c < 4; c++)
				{
					g[q + c] = max ? Math.Max(g[q - 4 + c], p[q + c]) : Math.Min(g[q - 4 + c], p[q + c]);
				}
			}

			o = (blockEnd - 1) * 4;
			hh[o] = p[o];
			hh[o + 1] = p[o + 1];
			hh[o + 2] = p[o + 2];
			hh[o + 3] = p[o + 3];
			for (int j = blockEnd - 2; j >= blockStart; j--)
			{
				int q = j * 4;
				for (int c = 0; c < 4; c++)
				{
					hh[q + c] = max ? Math.Max(hh[q + 4 + c], p[q + c]) : Math.Min(hh[q + 4 + c], p[q + c]);
				}
			}
		}

		// Window [i, i + k - 1] in padded coordinates = [i - r, i + r] in line coordinates.
		for (int i = 0; i < n; i++)
		{
			int left = i * 4;
			int right = (i + k - 1) * 4;
			for (int c = 0; c < 4; c++)
			{
				a[left + c] = max ? Math.Max(hh[left + c], g[right + c]) : Math.Min(hh[left + c], g[right + c]);
			}
		}
	}

	/// <summary>Per-thread line buffers.</summary>
	private sealed class LineScratch
	{
		public LineScratch(int pixels)
		{
			this.A = new float[pixels * 4];
			this.B = new float[pixels * 4];
			this.C = new float[pixels * 4];
			this.D = new float[pixels * 4];
		}

		public float[] A { get; }

		public float[] B { get; }

		public float[] C { get; }

		public float[] D { get; }
	}

	/// <summary>The passes that blur one line for a given deviation.</summary>
	private sealed class BlurPlan
	{
		private readonly float[]? kernel;
		private readonly (int Left, int Right)[] boxes;

		private BlurPlan(float[]? kernel, (int Left, int Right)[] boxes, int reach)
		{
			this.kernel = kernel;
			this.boxes = boxes;
			this.Reach = reach;
		}

		/// <summary>Gets how far (in pixels) an input pixel can influence the output.</summary>
		public int Reach { get; }

		/// <summary>Gets a value indicating whether the plan changes the line at all.</summary>
		public bool IsActive => this.kernel is not null || this.boxes.Length > 0;

		/// <summary>Gets a value indicating whether the plan is box blurs only (or nothing).</summary>
		public bool IsBoxes => this.kernel is null;

		/// <summary>Gets the box blurs (left and right extents), in order.</summary>
		public (int Left, int Right)[] Boxes => this.boxes;

		public static BlurPlan Create(float s)
		{
			if (!(s > 0f))
			{
				return new BlurPlan(null, Array.Empty<(int, int)>(), 0);
			}

			if (s < 2f)
			{
				int r = (int)Math.Ceiling(3f * s);
				var k = new float[(2 * r) + 1];
				double sum = 0;
				for (int i = -r; i <= r; i++)
				{
					double w = Math.Exp(-(i * i) / (2.0 * s * s));
					k[i + r] = (float)w;
					sum += w;
				}

				for (int i = 0; i < k.Length; i++)
				{
					k[i] = (float)(k[i] / sum);
				}

				return new BlurPlan(k, Array.Empty<(int, int)>(), r);
			}

			int d = (int)Math.Floor((s * 3.0 * Math.Sqrt(2.0 * Math.PI) / 4.0) + 0.5);
			(int, int)[] boxes;
			if ((d & 1) == 1)
			{
				int h = (d - 1) / 2;
				boxes = new[] { (h, h), (h, h), (h, h) };
			}
			else
			{
				int h = d / 2;
				boxes = new[] { (h, h - 1), (h - 1, h), (h, h) };
			}

			int reach = 0;
			foreach ((int l, int r) in boxes)
			{
				reach += Math.Max(l, r);
			}

			return new BlurPlan(null, boxes, reach + 1);
		}

		/// <summary>Blurs scratch.A[0..n) in place.</summary>
		public void Run(LineScratch scratch, int n, FilterEdgeMode mode)
		{
			if (this.kernel is { } k)
			{
				Array.Copy(scratch.A, 0, scratch.B, 0, n * 4);
				Convolve(scratch.B, scratch.A, n, k, mode);
				return;
			}

			float[] a = scratch.A;
			float[] b = scratch.B;
			foreach ((int left, int right) in this.boxes)
			{
				Box(a, b, n, left, right, mode);
				(a, b) = (b, a);
			}

			if (!ReferenceEquals(a, scratch.A))
			{
				Array.Copy(a, 0, scratch.A, 0, n * 4);
			}
		}

		private static int Map(int i, int n, FilterEdgeMode mode)
		{
			if (i >= 0 && i < n)
			{
				return i;
			}

			return mode switch
			{
				FilterEdgeMode.Duplicate => i < 0 ? 0 : n - 1,
				FilterEdgeMode.Wrap => FilterOps.Mod(i, n),
				_ => -1,
			};
		}

		private static void Convolve(float[] src, float[] dst, int n, float[] k, FilterEdgeMode mode)
		{
			int r = k.Length / 2;
			for (int i = 0; i < n; i++)
			{
				if (i >= r && i < n - r)
				{
					// Interior: every tap is inside the line.
					float t0 = 0f;
					float t1 = 0f;
					float t2 = 0f;
					float t3 = 0f;
					int q0 = (i - r) * 4;
					for (int j = 0; j < k.Length; j++, q0 += 4)
					{
						float w = k[j];
						t0 += src[q0] * w;
						t1 += src[q0 + 1] * w;
						t2 += src[q0 + 2] * w;
						t3 += src[q0 + 3] * w;
					}

					int oi = i * 4;
					dst[oi] = t0;
					dst[oi + 1] = t1;
					dst[oi + 2] = t2;
					dst[oi + 3] = t3;
					continue;
				}

				float s0 = 0f;
				float s1 = 0f;
				float s2 = 0f;
				float s3 = 0f;
				for (int j = -r; j <= r; j++)
				{
					int q = Map(i + j, n, mode);
					if (q < 0)
					{
						continue;
					}

					float w = k[j + r];
					q *= 4;
					s0 += src[q] * w;
					s1 += src[q + 1] * w;
					s2 += src[q + 2] * w;
					s3 += src[q + 3] * w;
				}

				int o = i * 4;
				dst[o] = s0;
				dst[o + 1] = s1;
				dst[o + 2] = s2;
				dst[o + 3] = s3;
			}
		}

		private static void Box(float[] src, float[] dst, int n, int left, int right, FilterEdgeMode mode)
		{
			int size = left + right + 1;
			double inv = 1.0 / size;
			double s0 = 0;
			double s1 = 0;
			double s2 = 0;
			double s3 = 0;
			for (int j = -left; j <= right; j++)
			{
				int q = Map(j, n, mode);
				if (q >= 0)
				{
					q *= 4;
					s0 += src[q];
					s1 += src[q + 1];
					s2 += src[q + 2];
					s3 += src[q + 3];
				}
			}

			for (int i = 0; i < n; i++)
			{
				int o = i * 4;
				dst[o] = (float)(s0 * inv);
				dst[o + 1] = (float)(s1 * inv);
				dst[o + 2] = (float)(s2 * inv);
				dst[o + 3] = (float)(s3 * inv);

				int add = Map(i + right + 1, n, mode);
				if (add >= 0)
				{
					add *= 4;
					s0 += src[add];
					s1 += src[add + 1];
					s2 += src[add + 2];
					s3 += src[add + 3];
				}

				int sub = Map(i - left, n, mode);
				if (sub >= 0)
				{
					sub *= 4;
					s0 -= src[sub];
					s1 -= src[sub + 1];
					s2 -= src[sub + 2];
					s3 -= src[sub + 3];
				}
			}
		}
	}
}
