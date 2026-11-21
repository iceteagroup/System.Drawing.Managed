// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Text.Layout;

/// <summary>
/// Resamples the premultiplied ARGB image of a color bitmap glyph to the device pixel grid: a box filter (the area
/// each device pixel covers) when shrinking, bilinear interpolation (edge pixels extended) when enlarging, separably;
/// outside the image is transparent, so fractional edges are antialiased.
/// </summary>
/// <remarks>
/// Like the renderers built on FreeType (Chromium among them), a bitmap glyph is drawn from the nearest strike scaled
/// to the font size with a smooth filter.
/// </remarks>
internal static class ColorGlyphScaler
{
	/// <summary>
	/// Resamples <paramref name="pixels"/> (<paramref name="sourceWidth"/> x <paramref name="sourceHeight"/>, premultiplied
	/// ARGB) so that source pixel (u, v) covers the device area from (<paramref name="offsetX"/> + u *
	/// <paramref name="scaleX"/>, <paramref name="offsetY"/> + v * <paramref name="scaleY"/>).
	/// </summary>
	/// <param name="pixels">The source pixels, row-major.</param>
	/// <param name="sourceWidth">The source width.</param>
	/// <param name="sourceHeight">The source height.</param>
	/// <param name="scaleX">The horizontal scale (device pixels per source pixel), positive.</param>
	/// <param name="scaleY">The vertical scale, positive.</param>
	/// <param name="offsetX">The device x of the left edge of the image.</param>
	/// <param name="offsetY">The device y of the top edge of the image.</param>
	/// <param name="maxSide">The largest result side; larger results are not made.</param>
	/// <param name="left">The device x of the result's first column.</param>
	/// <param name="top">The device y of the result's first row.</param>
	/// <param name="width">The result width.</param>
	/// <param name="height">The result height.</param>
	/// <returns>The premultiplied ARGB result, or null when it would be empty or larger than <paramref name="maxSide"/>.</returns>
	public static uint[]? Scale(
		uint[] pixels,
		int sourceWidth,
		int sourceHeight,
		float scaleX,
		float scaleY,
		float offsetX,
		float offsetY,
		int maxSide,
		out int left,
		out int top,
		out int width,
		out int height)
	{
		left = top = width = height = 0;
		if (sourceWidth <= 0 || sourceHeight <= 0 || !(scaleX > 0) || !(scaleY > 0)
			|| !MathCompat.IsFinite(scaleX * sourceWidth) || !MathCompat.IsFinite(scaleY * sourceHeight)
			|| !MathCompat.IsFinite(offsetX) || !MathCompat.IsFinite(offsetY))
		{
			return null;
		}

		double right = offsetX + ((double)sourceWidth * scaleX);
		double bottom = offsetY + ((double)sourceHeight * scaleY);
		left = (int)Math.Floor(offsetX);
		top = (int)Math.Floor(offsetY);
		width = (int)Math.Ceiling(right) - left;
		height = (int)Math.Ceiling(bottom) - top;
		if (width <= 0 || height <= 0 || width > maxSide || height > maxSide)
		{
			return null;
		}

		Filter columns = Filter.Create(width, sourceWidth, scaleX, offsetX - left);
		Filter rows = Filter.Create(height, sourceHeight, scaleY, offsetY - top);

		// Horizontal pass: every source row to the result width (four premultiplied channels as floats).
		float[] wide = new float[sourceHeight * width * 4];
		for (int v = 0; v < sourceHeight; v++)
		{
			int rowStart = v * sourceWidth;
			int outRow = v * width * 4;
			for (int i = 0; i < width; i++)
			{
				float a = 0, r = 0, g = 0, b = 0;
				int first = columns.First[i];
				int start = columns.Start[i], end = columns.Start[i + 1];
				for (int k = start; k < end; k++)
				{
					uint c = pixels[rowStart + first + k - start];
					float w = columns.Weights[k];
					a += w * (c >> 24);
					r += w * ((c >> 16) & 0xFF);
					g += w * ((c >> 8) & 0xFF);
					b += w * (c & 0xFF);
				}

				int o = outRow + (i * 4);
				wide[o] = a;
				wide[o + 1] = r;
				wide[o + 2] = g;
				wide[o + 3] = b;
			}
		}

		// Vertical pass.
		uint[] result = new uint[width * height];
		for (int j = 0; j < height; j++)
		{
			int first = rows.First[j];
			int start = rows.Start[j], end = rows.Start[j + 1];
			for (int i = 0; i < width; i++)
			{
				float a = 0, r = 0, g = 0, b = 0;
				for (int k = start; k < end; k++)
				{
					int o = (((first + k - start) * width) + i) * 4;
					float w = rows.Weights[k];
					a += w * wide[o];
					r += w * wide[o + 1];
					g += w * wide[o + 2];
					b += w * wide[o + 3];
				}

				uint ai = ToByte(a);
				uint ri = Math.Min(ToByte(r), ai), gi = Math.Min(ToByte(g), ai), bi = Math.Min(ToByte(b), ai);
				result[(j * width) + i] = (ai << 24) | (ri << 16) | (gi << 8) | bi;
			}
		}

		return result;
	}

	private static uint ToByte(float v) => v <= 0 ? 0u : v >= 255 ? 255u : (uint)(v + 0.5F);

	/// <summary>The source taps and weights of every result pixel along one axis.</summary>
	private sealed class Filter
	{
		private Filter(int[] first, int[] start, float[] weights)
		{
			this.First = first;
			this.Start = start;
			this.Weights = weights;
		}

		/// <summary>Gets the first source index of every result pixel.</summary>
		public int[] First { get; }

		/// <summary>Gets where the weights of every result pixel start (one more entry: the end of the last).</summary>
		public int[] Start { get; }

		/// <summary>Gets the weights, consecutive source pixels from <see cref="First"/>.</summary>
		public float[] Weights { get; }

		/// <summary>
		/// Builds the filter of an axis: result pixel i covers [i, i + 1), source pixel k covers [offset + k * scale,
		/// offset + (k + 1) * scale) in result coordinates.
		/// </summary>
		public static Filter Create(int count, int sourceCount, float scale, float offset)
		{
			int[] first = new int[count];
			int[] start = new int[count + 1];
			var weights = new List<float>(count * (scale < 1 ? (int)Math.Ceiling(1 / scale) + 2 : 2));
			for (int i = 0; i < count; i++)
			{
				start[i] = weights.Count;
				if (scale < 1)
				{
					// Box: the part of each source pixel inside the result pixel, as a fraction of the result pixel's
					// footprint in the source.
					double u0 = (i - offset) / (double)scale, u1 = (i + 1 - offset) / (double)scale;
					int k0 = Math.Max(0, (int)Math.Floor(u0)), k1 = Math.Min(sourceCount - 1, (int)Math.Ceiling(u1) - 1);
					first[i] = k0;
					double norm = u1 - u0;
					for (int k = k0; k <= k1; k++)
					{
						double overlap = Math.Min(u1, k + 1) - Math.Max(u0, k);
						weights.Add(overlap > 0 ? (float)(overlap / norm) : 0F);
					}
				}
				else
				{
					// Bilinear between the two source pixel centres around the result pixel centre, the edge pixels
					// extended (clamped), times the part of the result pixel the image covers (antialiased edges).
					double u = ((i + 0.5 - offset) / scale) - 0.5;
					int k0 = (int)Math.Floor(u);
					float t = (float)(u - k0);
					double covered = Math.Min(i + 1, offset + (sourceCount * (double)scale)) - Math.Max(i, offset);
					float c = covered <= 0 ? 0F : covered >= 1 ? 1F : (float)covered;
					int lo = MathCompat.Clamp(k0, 0, sourceCount - 1), hi = MathCompat.Clamp(k0 + 1, 0, sourceCount - 1);
					first[i] = lo;
					if (lo == hi)
					{
						weights.Add(c);
					}
					else
					{
						weights.Add((1 - t) * c);
						weights.Add(t * c);
					}
				}

				if (weights.Count == start[i])
				{
					first[i] = 0;
				}
			}

			start[count] = weights.Count;
			return new Filter(first, start, weights.ToArray());
		}
	}
}
