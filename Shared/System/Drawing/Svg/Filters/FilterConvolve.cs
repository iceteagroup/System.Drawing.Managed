// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;

namespace System.Drawing.Svg.Filters;

/// <summary>
/// feConvolveMatrix and feDisplacementMap.
/// </summary>
internal static class FilterConvolve
{
	/// <summary>
	/// feConvolveMatrix (Filter Effects 1 §9.9). The kernel is given row-major as written in kernelMatrix and is
	/// applied rotated by 180°.
	/// </summary>
	/// <param name="src">The input.</param>
	/// <param name="dst">The output (only <paramref name="rect"/> is written).</param>
	/// <param name="rect">The output rectangle.</param>
	/// <param name="extent">The input image extent (the edge modes extend it).</param>
	/// <param name="orderX">The number of kernel columns.</param>
	/// <param name="orderY">The number of kernel rows.</param>
	/// <param name="kernel">The kernel values (orderX × orderY, row-major).</param>
	/// <param name="divisor">The divisor (non-zero).</param>
	/// <param name="bias">The bias.</param>
	/// <param name="targetX">The target column.</param>
	/// <param name="targetY">The target row.</param>
	/// <param name="edgeMode">The edge mode.</param>
	/// <param name="preserveAlpha">True to convolve only the (unpremultiplied) colors and keep the alpha.</param>
	/// <param name="stepX">The distance in pixels between kernel columns (kernelUnitLength; 1 by default).</param>
	/// <param name="stepY">The distance in pixels between kernel rows.</param>
	public static void ConvolveMatrix(
		SvgPixelBuffer src,
		SvgPixelBuffer dst,
		Rectangle rect,
		Rectangle extent,
		int orderX,
		int orderY,
		float[] kernel,
		float divisor,
		float bias,
		int targetX,
		int targetY,
		FilterEdgeMode edgeMode,
		bool preserveAlpha,
		int stepX = 1,
		int stepY = 1)
	{
		stepX = Math.Max(1, stepX);
		stepY = Math.Max(1, stepY);
		int width = src.Width;
		float[] d = dst.Data;
		if (extent.Width <= 0 || extent.Height <= 0)
		{
			// Nothing to sample: every source value is transparent black.
			float a = preserveAlpha ? 0f : FilterOps.Clamp01(bias);
			float c = preserveAlpha ? 0f : Math.Max(0f, Math.Min(a, bias * a));
			FilterOps.Fill(dst, rect, c, c, c, a);
			return;
		}

		// Source values: premultiplied, or unpremultiplied colors for preserveAlpha.
		float[] s = src.Data;
		if (preserveAlpha)
		{
			var straight = new float[s.Length];
			for (int y = extent.Top; y < extent.Bottom; y++)
			{
				int o = ((y * width) + extent.Left) * 4;
				int end = o + (extent.Width * 4);
				for (; o < end; o += 4)
				{
					float a = s[o + 3];
					if (a > 0f)
					{
						float inv = 1f / a;
						straight[o] = s[o] * inv;
						straight[o + 1] = s[o + 1] * inv;
						straight[o + 2] = s[o + 2] * inv;
					}

					straight[o + 3] = a;
				}
			}

			s = straight;
		}

		// Flip the kernel so that weight[i, j] multiplies source(x - targetX + j, y - targetY + i).
		var weights = new float[orderX * orderY];
		for (int i = 0; i < orderY; i++)
		{
			for (int j = 0; j < orderX; j++)
			{
				weights[(i * orderX) + j] = kernel[((orderY - i - 1) * orderX) + (orderX - j - 1)];
			}
		}

		float invDivisor = 1f / divisor;
		float[] source = s;
		float[] original = src.Data;
		ParallelRows.For(rect.Top, rect.Bottom, (long)rect.Width * weights.Length, y =>
		{
			int o = ((y * width) + rect.Left) * 4;
			for (int x = rect.Left; x < rect.Right; x++, o += 4)
			{
				float r = 0f;
				float g = 0f;
				float b = 0f;
				float a = 0f;
				for (int i = 0; i < orderY; i++)
				{
					int sy = Map(y + ((i - targetY) * stepY), extent.Top, extent.Bottom, edgeMode);
					if (sy < 0)
					{
						continue;
					}

					int row = sy * width;
					int wi = i * orderX;
					for (int j = 0; j < orderX; j++)
					{
						int sx = Map(x + ((j - targetX) * stepX), extent.Left, extent.Right, edgeMode);
						if (sx < 0)
						{
							continue;
						}

						float w = weights[wi + j];
						int q = (row + sx) * 4;
						r += source[q] * w;
						g += source[q + 1] * w;
						b += source[q + 2] * w;
						a += source[q + 3] * w;
					}
				}

				if (preserveAlpha)
				{
					float alpha = FilterOps.Clamp01(original[o + 3]);
					d[o] = FilterOps.Clamp01((r * invDivisor) + bias) * alpha;
					d[o + 1] = FilterOps.Clamp01((g * invDivisor) + bias) * alpha;
					d[o + 2] = FilterOps.Clamp01((b * invDivisor) + bias) * alpha;
					d[o + 3] = alpha;
				}
				else
				{
					float alpha = FilterOps.Clamp01((a * invDivisor) + bias);
					d[o] = Clamp((r * invDivisor) + (bias * alpha), alpha);
					d[o + 1] = Clamp((g * invDivisor) + (bias * alpha), alpha);
					d[o + 2] = Clamp((b * invDivisor) + (bias * alpha), alpha);
					d[o + 3] = alpha;
				}
			}
		});
	}

	/// <summary>
	/// feDisplacementMap: P'(x, y) = P(x + sx · (XC(x, y) − 0.5), y + sy · (YC(x, y) − 0.5)), with XC/YC the
	/// unpremultiplied channels of <paramref name="map"/>. Sampling is nearest-neighbour.
	/// </summary>
	/// <param name="src">The image to displace (in).</param>
	/// <param name="map">The displacement map (in2).</param>
	/// <param name="dst">The output.</param>
	/// <param name="rect">The output rectangle.</param>
	/// <param name="scaleX">The horizontal scale in pixels.</param>
	/// <param name="scaleY">The vertical scale in pixels.</param>
	/// <param name="xChannel">The channel index (0 = R .. 3 = A) for x.</param>
	/// <param name="yChannel">The channel index for y.</param>
	public static void DisplacementMap(SvgPixelBuffer src, SvgPixelBuffer map, SvgPixelBuffer dst, Rectangle rect, float scaleX, float scaleY, int xChannel, int yChannel)
	{
		float[] s = src.Data;
		float[] m = map.Data;
		float[] d = dst.Data;
		int width = src.Width;
		int height = src.Height;
		ParallelRows.For(rect.Top, rect.Bottom, rect.Width, y =>
		{
			int o = ((y * width) + rect.Left) * 4;
			for (int x = rect.Left; x < rect.Right; x++, o += 4)
			{
				float ma = m[o + 3];
				float xc = xChannel == 3 ? ma : ma > 0f ? m[o + xChannel] / ma : 0f;
				float yc = yChannel == 3 ? ma : ma > 0f ? m[o + yChannel] / ma : 0f;
				int sx = (int)Math.Floor(x + 0.5f + (scaleX * (FilterOps.Clamp01(xc) - 0.5f)));
				int sy = (int)Math.Floor(y + 0.5f + (scaleY * (FilterOps.Clamp01(yc) - 0.5f)));
				if (sx < 0 || sy < 0 || sx >= width || sy >= height)
				{
					d[o] = d[o + 1] = d[o + 2] = d[o + 3] = 0f;
					continue;
				}

				int q = ((sy * width) + sx) * 4;
				d[o] = s[q];
				d[o + 1] = s[q + 1];
				d[o + 2] = s[q + 2];
				d[o + 3] = s[q + 3];
			}
		});
	}

	private static float Clamp(float v, float max) => v > 0f ? (v < max ? v : max) : 0f;

	private static int Map(int i, int from, int to, FilterEdgeMode mode)
	{
		if (i >= from && i < to)
		{
			return i;
		}

		return mode switch
		{
			FilterEdgeMode.Duplicate => i < from ? from : to - 1,
			FilterEdgeMode.Wrap => from + FilterOps.Mod(i - from, to - from),
			_ => -1,
		};
	}
}
