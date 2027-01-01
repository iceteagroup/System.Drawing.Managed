// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Memory;
using System.Drawing.Engine.Raster;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Pixels;

/// <summary>Draws glass (<see cref="Imaging.ImageEffects.DrawGlass"/>) on the CPU. All pixels are premultiplied.</summary>
internal static unsafe class GlassRenderer
{
	/// <summary>Writes the glass into a layer of the size of its bounds.</summary>
	/// <param name="source">The first pixel of <see cref="GlassJob.Area"/>.</param>
	/// <param name="sourceStride">The bytes between two rows.</param>
	/// <param name="target">The layer.</param>
	/// <param name="targetStride">The bytes between two rows of the layer.</param>
	/// <param name="job">The glass.</param>
	public static void Render(byte* source, int sourceStride, byte* target, int targetStride, GlassJob job)
	{
		// Nobody sees a blur of a reduced picture, and it takes a fraction of the time.
		int shift = job.Deviation >= 12F ? 2 : job.Deviation >= 4F ? 1 : 0;
		int width = (job.Area.Width + (1 << shift) - 1) >> shift, height = (job.Area.Height + (1 << shift) - 1) >> shift;
		uint[] pixels = ArrayBuffers<uint>.Rent(checked(width * height));
		try
		{
			fixed (uint* reduced = pixels)
			{
				Reduce(source, sourceStride, job.Area.Size, reduced, width, height, shift);
				GaussianBlur.BlurPArgb(new Span<byte>(reduced, width * height * 4), width * 4, new Rectangle(0, 0, width, height), job.Deviation / (1 << shift), job.Deviation / (1 << shift), BlurEdge.Duplicate);
				Colour(new Span<uint>(reduced, width * height), job);
				Picture picture = new() { Pixels = (nint)reduced, Width = width, Height = height, Shift = shift };
				GlassLens lens = GlassLens.Get(job);
				nint to = (nint)target;
				ParallelRows.For(0, job.Bounds.Height, job.Bounds.Width * 4L, y => Row(picture, lens, job, y, (uint*)((byte*)to + ((long)y * targetStride))));
			}
		}
		finally
		{
			ArrayBuffers<uint>.Return(pixels);
		}
	}

	private static void Reduce(byte* source, int stride, Size size, uint* target, int width, int height, int shift)
	{
		if (shift == 0)
		{
			for (int y = 0; y < height; y++)
			{
				Buffer.MemoryCopy(source + ((long)y * stride), target + ((long)y * width), width * 4L, width * 4L);
			}

			return;
		}

		int step = 1 << shift;
		for (int y = 0; y < height; y++)
		{
			uint* to = target + ((long)y * width);
			for (int x = 0; x < width; x++)
			{
				// The pixels beyond the edge are those at the edge. Two channels of 16 pixels fit a word.
				uint low = 0, high = 0;
				for (int j = 0; j < step; j++)
				{
					uint* from = (uint*)(source + ((long)Math.Min((y << shift) + j, size.Height - 1) * stride));
					for (int i = 0; i < step; i++)
					{
						uint c = from[Math.Min((x << shift) + i, size.Width - 1)];
						low += c & 0x00FF00FFu;
						high += (c >> 8) & 0x00FF00FFu;
					}
				}

				uint half = 0x00010001u << ((2 * shift) - 1);
				to[x] = (((low + half) >> (2 * shift)) & 0x00FF00FFu) | ((((high + half) >> (2 * shift)) & 0x00FF00FFu) << 8);
			}
		}
	}

	/// <summary>Saturates and tints the pixels.</summary>
	private static void Colour(Span<uint> pixels, in GlassJob job)
	{
		int saturation = (int)MathF.Round(Math.Min(job.Saturation, 16F) * 256F);
		uint strength = job.Tint >> 24;
		strength += strength >> 7;
		uint tint = job.Tint | 0xFF000000u;
		for (int i = 0; i < pixels.Length; i++)
		{
			uint c = pixels[i];
			int a = (int)(c >> 24), r = (int)((c >> 16) & 0xFF), g = (int)((c >> 8) & 0xFF), b = (int)(c & 0xFF);
			int gray = ((r * 54) + (g * 183) + (b * 19) + 128) >> 8;
			r = Clamp(gray + ((((r - gray) * saturation) + 128) >> 8), a);
			g = Clamp(gray + ((((g - gray) * saturation) + 128) >> 8), a);
			b = Clamp(gray + ((((b - gray) * saturation) + 128) >> 8), a);
			pixels[i] = Mix(((uint)a << 24) | ((uint)r << 16) | ((uint)g << 8) | (uint)b, tint, strength);
		}

		static int Clamp(int value, int alpha) => value < 0 ? 0 : value > alpha ? alpha : value;
	}

	private static void Row(in Picture picture, GlassLens lens, in GlassJob job, int y, uint* target)
	{
		int width = job.Bounds.Width, stored = lens.Width, corner = stored / 2;
		int row = GlassLens.Stored(y, job.Bounds.Height, lens.Height) * stored;
		int left = job.Bounds.X - job.Area.X, top = job.Bounds.Y - job.Area.Y + y;
		if (width == stored)
		{
			Corner(picture, lens, row, left, top, width, target);
			return;
		}

		// Between the corners everything is the same but the picture.
		int rest = stored - corner - 1, middle = width - stored + 1;
		Corner(picture, lens, row, left, top, corner, target);
		Corner(picture, lens, row + corner + 1, left + width - rest, top, rest, target + width - rest);
		Span<uint> flat = new(target + corner, middle);
		row += corner;
		byte coverage = lens.Coverage[row];
		if (coverage == 0)
		{
			flat.Clear();
			return;
		}

		picture.Read(left + corner, top, lens.ShiftY[row], flat);
		uint shade = lens.Shade[row], light = lens.Light[row];
		if ((shade | light) != 0 || coverage != 255)
		{
			for (int x = 0; x < flat.Length; x++)
			{
				flat[x] = Lit(flat[x], shade, light, coverage);
			}
		}
	}

	private static void Corner(in Picture picture, GlassLens lens, int first, int left, int top, int width, uint* target)
	{
		for (int x = 0; x < width; x++)
		{
			int i = first + x;
			byte coverage = lens.Coverage[i];
			target[x] = coverage == 0 ? 0 : Lit(picture.Read(left + x, top, lens.ShiftX[i], lens.ShiftY[i]), lens.Shade[i], lens.Light[i], coverage);
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static uint Lit(uint c, uint shade, uint light, byte coverage)
	{
		if ((shade | light) != 0)
		{
			c = Mix(c, c & 0xFF000000u, shade + (shade >> 7));
			c = Mix(c, 0xFFFFFFFFu, light + (light >> 7));
		}

		return coverage == 255 ? c : PixelMath.Scale(c, coverage);
	}

	/// <summary>Returns a colour between two, channel by channel; <paramref name="part"/> is from 0 to 256.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static uint Mix(uint a, uint b, uint part)
	{
		uint rest = 256 - part;
		uint low = (((a & 0x00FF00FFu) * rest) + ((b & 0x00FF00FFu) * part) + 0x00800080u) >> 8;
		uint high = (((a >> 8) & 0x00FF00FFu) * rest) + (((b >> 8) & 0x00FF00FFu) * part) + 0x00800080u;
		return (low & 0x00FF00FFu) | (high & 0xFF00FF00u);
	}

	/// <summary>The blurred picture.</summary>
	private readonly struct Picture
	{
		public nint Pixels { get; init; }

		public int Width { get; init; }

		public int Height { get; init; }

		public int Shift { get; init; }

		/// <summary>Returns the colour at the centre of a pixel of the area, moved by a shift of the lens.</summary>
		[MethodImpl(MethodImplOptions.AggressiveInlining)]
		public uint Read(int x, int y, int shiftX, int shiftY)
		{
			// In 1/256 of a texel, from the centre of the first one.
			const int More = 8 - GlassLens.ShiftBits;
			int u = (((x << 8) + 128 + (shiftX << More)) >> this.Shift) - 128, v = (((y << 8) + 128 + (shiftY << More)) >> this.Shift) - 128;
			u = Math.Min(Math.Max(u, 0), (this.Width - 1) << 8);
			v = Math.Min(Math.Max(v, 0), (this.Height - 1) << 8);
			uint* p = (uint*)this.Pixels + ((long)(v >> 8) * this.Width) + (u >> 8);
			uint right = (uint)u & 255, down = (uint)v & 255;
			uint c = right == 0 ? p[0] : Mix(p[0], p[1], right);
			if (down != 0)
			{
				p += this.Width;
				c = Mix(c, right == 0 ? p[0] : Mix(p[0], p[1], right), down);
			}

			return c;
		}

		/// <summary>Reads pixels side by side that are moved down only.</summary>
		public void Read(int x, int y, int shiftY, Span<uint> result)
		{
			const int More = 8 - GlassLens.ShiftBits;
			int v = Math.Min(Math.Max((((y << 8) + 128 + (shiftY << More)) >> this.Shift) - 128, 0), (this.Height - 1) << 8);
			uint* p = (uint*)this.Pixels + ((long)(v >> 8) * this.Width);
			uint down = (uint)v & 255;
			uint* q = down == 0 ? p : p + this.Width;
			int u = (((x << 8) + 128) >> this.Shift) - 128, step = 256 >> this.Shift, last = this.Width - 1;
			int texel = -1;
			uint near = 0, far = 0;
			for (int i = 0; i < result.Length; i++, u += step)
			{
				int at = Math.Max(u, 0);
				if (at >> 8 != texel)
				{
					near = at >> 8 == texel + 1 && texel >= 0 ? far : Mix(p[at >> 8], q[at >> 8], down);
					texel = at >> 8;
					int next = Math.Min(texel + 1, last);
					far = Mix(p[next], q[next], down);
				}

				uint right = (uint)at & 255;
				result[i] = right == 0 ? near : Mix(near, far, right);
			}
		}
	}
}
