// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Svg.Filters;

namespace System.Drawing.Svg.Rendering;

/// <summary>
/// An offscreen layer: an 8-bit premultiplied ARGB bitmap (<see cref="PixelFormat.Format32bppPArgb"/>) covering the
/// device bounds of its content. Group opacity, clip and mask coverage are applied in place on the premultiplied
/// bytes and the layer is composited with a whole-pixel DrawImage (a copy blend, no resampling). Only filters work in
/// float (<see cref="ToBuffer"/>, <see cref="FromBuffer"/>).
/// </summary>
internal sealed class SvgLayer : IDisposable
{
	/// <summary>
	/// The premultiplied linearRGB value of every premultiplied 8-bit (alpha, colour) pair, index alpha × 256 + colour,
	/// computed with the arithmetic of the filter's own conversion (FilterColorSpace.Convert of the float copy).
	/// </summary>
	private static readonly Lazy<float[]> LinearTable = new(BuildLinearTable, true);

	/// <summary>Initializes a new instance of the <see cref="SvgLayer"/> class (transparent).</summary>
	/// <param name="width">The width in pixels (at least 1).</param>
	/// <param name="height">The height in pixels (at least 1).</param>
	public SvgLayer(int width, int height)
	{
		this.Bitmap = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
	}

	/// <summary>Gets the pixels.</summary>
	public Bitmap Bitmap { get; }

	/// <summary>Gets the width in pixels.</summary>
	public int Width => this.Bitmap.Width;

	/// <summary>Gets the height in pixels.</summary>
	public int Height => this.Bitmap.Height;

	/// <summary>Creates a layer from a premultiplied float buffer (values clamped to 0..1, colour at most alpha).</summary>
	/// <param name="buffer">The buffer (at least 1×1).</param>
	/// <returns>The layer.</returns>
	public static unsafe SvgLayer FromBuffer(SvgPixelBuffer buffer)
	{
		var layer = new SvgLayer(Math.Max(1, buffer.Width), Math.Max(1, buffer.Height));
		if (buffer.Width == 0 || buffer.Height == 0)
		{
			return layer;
		}

		BitmapData data = layer.Lock(ImageLockMode.WriteOnly);
		try
		{
			float[] src = buffer.Data;
			int width = buffer.Width;
			bool linear = buffer.IsLinear;
			IntPtr scan0 = data.Scan0;
			int stride = data.Stride;
			global::System.Drawing.Engine.Pixels.ParallelRows.For(0, buffer.Height, width * 4, y =>
			{
				uint* row = (uint*)((byte*)scan0 + ((long)y * stride));
				int o = y * width * 4;
				for (int x = 0; x < width; x++, o += 4)
				{
					float fr = src[o];
					float fg = src[o + 1];
					float fb = src[o + 2];
					float fa = src[o + 3];
					if (linear)
					{
						// The filter's own linearRGB to sRGB conversion (FilterColorSpace.Convert), fused here.
						if (fa <= 0f)
						{
							row[x] = 0;
							continue;
						}

						if (fa > 1f)
						{
							fa = 1f;
						}

						float inv = 1f / fa;
						fr = FilterColorSpace.ToSrgb(fr * inv) * fa;
						fg = FilterColorSpace.ToSrgb(fg * inv) * fa;
						fb = FilterColorSpace.ToSrgb(fb * inv) * fa;
					}

					uint a = ToByte(fa);
					if (a == 0)
					{
						row[x] = 0;
						continue;
					}

					uint r = Math.Min(a, ToByte(fr));
					uint g = Math.Min(a, ToByte(fg));
					uint b = Math.Min(a, ToByte(fb));
					row[x] = (a << 24) | (r << 16) | (g << 8) | b;
				}
			});
		}
		finally
		{
			layer.Bitmap.UnlockBits(data);
		}

		return layer;
	}

	/// <summary>Returns the pixels as a premultiplied float buffer (for filters).</summary>
	/// <returns>The buffer.</returns>
	public unsafe SvgPixelBuffer ToBuffer()
	{
		var buffer = SvgPixelBuffer.Rent(this.Width, this.Height);
		BitmapData data = this.Lock(ImageLockMode.ReadOnly);
		try
		{
			float[] dst = buffer.Data;
			const float k = 1f / 255f;
			for (int y = 0; y < buffer.Height; y++)
			{
				uint* row = (uint*)((byte*)data.Scan0 + ((long)y * data.Stride));
				int o = y * buffer.Width * 4;
				for (int x = 0; x < buffer.Width; x++, o += 4)
				{
					uint c = row[x];
					if (c == 0)
					{
						continue;
					}

					dst[o] = ((c >> 16) & 0xFF) * k;
					dst[o + 1] = ((c >> 8) & 0xFF) * k;
					dst[o + 2] = (c & 0xFF) * k;
					dst[o + 3] = (c >> 24) * k;
				}
			}
		}
		finally
		{
			this.Bitmap.UnlockBits(data);
		}

		return buffer;
	}

	/// <summary>Writes every pixel as premultiplied floats (0..1) into <paramref name="dst"/> (width × height × 4 values).</summary>
	/// <param name="dst">The destination.</param>
	public unsafe void CopyTo(float[] dst)
	{
		BitmapData data = this.Lock(ImageLockMode.ReadOnly);
		try
		{
			const float k = 1f / 255f;
			int width = this.Width;
			IntPtr scan0 = data.Scan0;
			int stride = data.Stride;
			global::System.Drawing.Engine.Pixels.ParallelRows.For(0, this.Height, width, y =>
			{
				uint* row = (uint*)((byte*)scan0 + ((long)y * stride));
				int o = y * width * 4;
				for (int x = 0; x < width; x++, o += 4)
				{
					uint c = row[x];
					dst[o] = ((c >> 16) & 0xFF) * k;
					dst[o + 1] = ((c >> 8) & 0xFF) * k;
					dst[o + 2] = (c & 0xFF) * k;
					dst[o + 3] = (c >> 24) * k;
				}
			});
		}
		finally
		{
			this.Bitmap.UnlockBits(data);
		}
	}

	/// <summary>
	/// Returns the pixels inside <paramref name="rect"/> converted to linearRGB (premultiplied floats, transparent
	/// elsewhere), with the arithmetic of the filter's own conversion of <see cref="ToBuffer"/>'s result.
	/// </summary>
	/// <param name="rect">The pixels to convert.</param>
	/// <returns>The buffer (pooled).</returns>
	public unsafe SvgPixelBuffer ToLinearBuffer(Rectangle rect)
	{
		var buffer = SvgPixelBuffer.Rent(this.Width, this.Height);
		rect = Rectangle.Intersect(rect, new Rectangle(0, 0, this.Width, this.Height));
		if (rect.Width <= 0 || rect.Height <= 0)
		{
			return buffer;
		}

		float[] table = LinearTable.Value;
		BitmapData data = this.Lock(ImageLockMode.ReadOnly);
		try
		{
			float[] dst = buffer.Data;
			const float k = 1f / 255f;
			IntPtr scan0 = data.Scan0;
			int stride = data.Stride;
			global::System.Drawing.Engine.Pixels.ParallelRows.For(rect.Top, rect.Bottom, rect.Width * 4, y =>
			{
				uint* row = (uint*)((byte*)scan0 + ((long)y * stride));
				int o = ((y * buffer.Width) + rect.Left) * 4;
				for (int x = rect.Left; x < rect.Right; x++, o += 4)
				{
					uint c = row[x];
					if ((c >> 24) == 0)
					{
						continue;
					}

					int ai = (int)(c >> 24) << 8;
					dst[o] = table[ai | (int)((c >> 16) & 0xFF)];
					dst[o + 1] = table[ai | (int)((c >> 8) & 0xFF)];
					dst[o + 2] = table[ai | (int)(c & 0xFF)];
					dst[o + 3] = (c >> 24) * k;
				}
			});
		}
		finally
		{
			this.Bitmap.UnlockBits(data);
		}

		return buffer;
	}

	/// <summary>Returns black with the alpha of the pixels inside <paramref name="rect"/> (transparent elsewhere).</summary>
	/// <param name="rect">The pixels to convert.</param>
	/// <returns>The buffer (pooled).</returns>
	public unsafe SvgPixelBuffer ToAlphaBuffer(Rectangle rect)
	{
		var buffer = SvgPixelBuffer.Rent(this.Width, this.Height);
		rect = Rectangle.Intersect(rect, new Rectangle(0, 0, this.Width, this.Height));
		if (rect.Width <= 0 || rect.Height <= 0)
		{
			return buffer;
		}

		BitmapData data = this.Lock(ImageLockMode.ReadOnly);
		try
		{
			float[] dst = buffer.Data;
			const float k = 1f / 255f;
			for (int y = rect.Top; y < rect.Bottom; y++)
			{
				byte* row = (byte*)data.Scan0 + ((long)y * data.Stride);
				int o = (((y * buffer.Width) + rect.Left) * 4) + 3;
				for (int x = rect.Left; x < rect.Right; x++, o += 4)
				{
					dst[o] = row[(x * 4) + 3] * k;
				}
			}
		}
		finally
		{
			this.Bitmap.UnlockBits(data);
		}

		return buffer;
	}

	/// <summary>Multiplies every channel by a coverage (one value in 0..1 per pixel, row major).</summary>
	/// <param name="coverage">The coverage.</param>
	public unsafe void Multiply(float[] coverage)
	{
		BitmapData data = this.Lock(ImageLockMode.ReadWrite);
		try
		{
			int width = this.Width;
			int count = Math.Min(coverage.Length, width * this.Height);
			for (int y = 0; y < this.Height; y++)
			{
				uint* row = (uint*)((byte*)data.Scan0 + ((long)y * data.Stride));
				int o = y * width;
				int end = Math.Min(width, count - o);
				for (int x = 0; x < end; x++)
				{
					uint c = row[x];
					if (c == 0)
					{
						continue;
					}

					float f = coverage[o + x];
					if (f >= 1f)
					{
						continue;
					}

					row[x] = f > 0f ? Scale(c, (uint)(int)((f * 65536f) + 0.5f)) : 0u;
				}
			}
		}
		finally
		{
			this.Bitmap.UnlockBits(data);
		}
	}

	/// <summary>Multiplies every channel by a constant in 0..1 (group opacity).</summary>
	/// <param name="factor">The factor.</param>
	public unsafe void Multiply(float factor)
	{
		if (factor >= 1f)
		{
			return;
		}

		uint k = factor > 0f ? (uint)(int)((factor * 65536f) + 0.5f) : 0u;
		BitmapData data = this.Lock(ImageLockMode.ReadWrite);
		try
		{
			int width = this.Width;
			for (int y = 0; y < this.Height; y++)
			{
				uint* row = (uint*)((byte*)data.Scan0 + ((long)y * data.Stride));
				for (int x = 0; x < width; x++)
				{
					uint c = row[x];
					if (c != 0)
					{
						row[x] = Scale(c, k);
					}
				}
			}
		}
		finally
		{
			this.Bitmap.UnlockBits(data);
		}
	}

	/// <summary>Returns the alpha of every pixel in 0..1 (coverage of white content), row major.</summary>
	/// <returns>
	/// The alpha values, exactly <see cref="Width"/> × <see cref="Height"/> of them, in rented storage: give the array
	/// back with <see cref="SvgArrays.ReturnExact"/> once it is no longer used.
	/// </returns>
	public unsafe float[] ReadAlpha()
	{
		int width = this.Width, height = this.Height;
		float[] alpha = SvgArrays.RentExactFloats(width * height);
		BitmapData data = this.Lock(ImageLockMode.ReadOnly);
		try
		{
			for (int y = 0; y < height; y++)
			{
				uint* row = (uint*)((byte*)data.Scan0 + ((long)y * data.Stride));
				int o = y * width;
				for (int x = 0; x < width; x++)
				{
					uint a = row[x] >> 24;
					alpha[o + x] = a != 0 ? a / 255f : 0f;
				}
			}
		}
		finally
		{
			this.Bitmap.UnlockBits(data);
		}

		return alpha;
	}

	/// <summary>
	/// Turns mask region coverage into mask values: every value above zero is multiplied by the clamped luminance of
	/// the pixel (premultiplied, so luminance × alpha). The arithmetic is that of the layer's float copy
	/// (<see cref="ToBuffer"/>): each 8-bit channel times 1/255 in single precision, without the copy.
	/// </summary>
	/// <param name="values">The region coverage, <see cref="Width"/> × <see cref="Height"/> values, row major; replaced by the mask values.</param>
	/// <param name="linear">Whether the channels are linearized first (<c>color-interpolation: linearRGB</c>).</param>
	public unsafe void ApplyLuminance(float[] values, bool linear)
	{
		BitmapData data = this.Lock(ImageLockMode.ReadOnly);
		try
		{
			const float k = 1f / 255f;
			int width = this.Width;
			int count = Math.Min(values.Length, width * this.Height);
			for (int y = 0; y < this.Height; y++)
			{
				uint* row = (uint*)((byte*)data.Scan0 + ((long)y * data.Stride));
				int o = y * width;
				int end = Math.Min(width, count - o);
				for (int x = 0; x < end; x++)
				{
					float region01 = values[o + x];
					if (region01 <= 0f)
					{
						continue;
					}

					uint c = row[x];
					float a = (c >> 24) * k;
					float luminance;
					if (a <= 0f)
					{
						luminance = 0f;
					}
					else
					{
						float r = ((c >> 16) & 0xFF) * k;
						float g = ((c >> 8) & 0xFF) * k;
						float b = (c & 0xFF) * k;
						if (linear)
						{
							float inv = 1f / a;
							luminance = ((ClipMaskBuilder.LumR * ClipMaskBuilder.ToLinear(r * inv)) + (ClipMaskBuilder.LumG * ClipMaskBuilder.ToLinear(g * inv)) + (ClipMaskBuilder.LumB * ClipMaskBuilder.ToLinear(b * inv))) * a;
						}
						else
						{
							// Premultiplied: luminance(rgb) × alpha is the same linear combination of the premultiplied channels.
							luminance = (ClipMaskBuilder.LumR * r) + (ClipMaskBuilder.LumG * g) + (ClipMaskBuilder.LumB * b);
						}
					}

					values[o + x] = (luminance < 0f ? 0f : luminance > 1f ? 1f : luminance) * region01;
				}
			}
		}
		finally
		{
			this.Bitmap.UnlockBits(data);
		}
	}

	/// <summary>Draws the layer onto a surface at a pixel position (source-over, honouring the surface clip).</summary>
	/// <param name="surface">The surface.</param>
	/// <param name="at">The device position of the layer's top-left pixel.</param>
	public void Composite(RenderSurface surface, Rectangle at)
	{
		Graphics g = surface.Graphics;
		g.ResetTransform();
		g.CompositingMode = CompositingMode.SourceOver;
		g.InterpolationMode = InterpolationMode.NearestNeighbor;
		g.DrawImage(this.Bitmap, new Rectangle(at.X, at.Y, this.Width, this.Height), 0, 0, this.Width, this.Height, GraphicsUnit.Pixel);
	}

	/// <inheritdoc/>
	public void Dispose() => this.Bitmap.Dispose();

	private static float[] BuildLinearTable()
	{
		const float k = 1f / 255f;
		var table = new float[256 * 256];
		for (int alpha = 1; alpha < 256; alpha++)
		{
			float a = alpha * k;
			float inv = 1f / a;
			for (int c = 0; c < 256; c++)
			{
				table[(alpha << 8) | c] = FilterColorSpace.ToLinear(c * k * inv) * a;
			}
		}

		return table;
	}

	/// <summary>Scales the four channels of a premultiplied pixel by <paramref name="k"/>/65536 (k at most 65536).</summary>
	private static uint Scale(uint c, uint k)
	{
		uint a = (((c >> 24) * k) + 0x8000u) >> 16;
		uint r = ((((c >> 16) & 0xFFu) * k) + 0x8000u) >> 16;
		uint g = ((((c >> 8) & 0xFFu) * k) + 0x8000u) >> 16;
		uint b = (((c & 0xFFu) * k) + 0x8000u) >> 16;
		return (a << 24) | (r << 16) | (g << 8) | b;
	}

	private static uint ToByte(float v) => v <= 0f ? 0u : v >= 1f ? 255u : (uint)(int)((v * 255f) + 0.5f);

	private BitmapData Lock(ImageLockMode mode)
		=> this.Bitmap.LockBits(new Rectangle(0, 0, this.Width, this.Height), mode, PixelFormat.Format32bppPArgb);
}
