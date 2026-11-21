// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Runtime.CompilerServices;

namespace System.Drawing.Engine.Codecs.WebP;

/// <summary>
/// Colour conversion between the Y'CbCr 4:2:0 planes of VP8 and 8-bit BGR(A) pixels: ITU-R BT.601 with studio range
/// (RFC 9649 section 2.5), chroma sited between the luma samples and upsampled bilinearly (weights 9/16, 3/16, 3/16,
/// 1/16 of the four nearest chroma samples, edges replicated).
/// </summary>
[SkipLocalsInit]
internal static class WebPYuv
{
	// 14-bit fixed point. VP8 uses Y'CbCr per ITU-R BT.601 (RFC 6386 section 2, RFC 9649 section 2.5): Kr = 0.299,
	// Kb = 0.114, Kg = 1 - Kr - Kb = 0.587, studio range Y' 16..235 (219 steps) and Cb/Cr 16..240 (224 steps)
	// centred on 128. Each constant is round(coefficient x 16384):
	//   YScale = 255/219                              = 1.164384 -> 19077.26 -> 19077
	//   VToR   = 2(1 - Kr) x 255/224                  = 1.596027 -> 26149.30 -> 26149
	//   UToG   = 2Kb(1 - Kb)/Kg x 255/224             = 0.391762 ->  6418.63 ->  6419
	//   VToG   = 2Kr(1 - Kr)/Kg x 255/224             = 0.812968 -> 13319.66 -> 13320
	//   UToB   = 2(1 - Kb) x 255/224                  = 2.017232 -> 33050.33 -> 33050
	// Half rounds the final shift by 14 to nearest.
	private const int YScale = 19077;
	private const int VToR = 26149;
	private const int UToG = 6419;
	private const int VToG = 13320;
	private const int UToB = 33050;
	private const int Half = 1 << 13;

	/// <summary>
	/// Converts a frame to <paramref name="destination"/> (24bpp RGB or 32bpp ARGB). The alpha of a 32bpp destination
	/// comes from <paramref name="alpha"/> (width × height bytes) or is opaque.
	/// </summary>
	/// <param name="frame">The decoded frame.</param>
	/// <param name="alpha">The alpha plane, or <c>null</c>.</param>
	/// <param name="destination">The destination buffer, the size of the frame.</param>
	public static void ToPixels(Vp8Frame frame, byte[]? alpha, PixelBuffer destination)
	{
		int width = frame.Width;
		int height = frame.Height;
		int chromaWidth = (width + 1) >> 1;
		int chromaHeight = (height + 1) >> 1;
		int[] tu = new int[chromaWidth + 2];
		int[] tv = new int[chromaWidth + 2];
		int[] uRow = new int[width + 1];
		int[] vRow = new int[width + 1];
		byte[] yPlane = frame.Y;
		byte[] uPlane = frame.U;
		byte[] vPlane = frame.V;
		bool four = PixelLayoutInfo.BitsPerPixel(destination.Layout) == 32;
		int bpp = four ? 4 : 3;
		byte[] output = destination.Data;
		for (int y = 0; y < height; y++)
		{
			// Vertical pass (3 near + 1 far) into tu/tv[1..chromaWidth] with the edges replicated into [0] and [chromaWidth + 1].
			int near = y >> 1;
			int far = (y & 1) == 0 ? Math.Max(near - 1, 0) : Math.Min(near + 1, chromaHeight - 1);
			int nearRow = frame.UVOrigin + (near * frame.UVStride);
			int farRow = frame.UVOrigin + (far * frame.UVStride);
			for (int j = 0; j < chromaWidth; j++)
			{
				tu[j + 1] = (3 * uPlane[nearRow + j]) + uPlane[farRow + j];
				tv[j + 1] = (3 * vPlane[nearRow + j]) + vPlane[farRow + j];
			}

			tu[0] = tu[1];
			tv[0] = tv[1];
			tu[chromaWidth + 1] = tu[chromaWidth];
			tv[chromaWidth + 1] = tv[chromaWidth];

			// Horizontal pass: even x uses the chroma sample to the left as the far one, odd x the one to the right.
			for (int j = 0; j < chromaWidth; j++)
			{
				int cu = 3 * tu[j + 1];
				int cv = 3 * tv[j + 1];
				uRow[2 * j] = (cu + tu[j] + 8) >> 4;
				vRow[2 * j] = (cv + tv[j] + 8) >> 4;
				uRow[(2 * j) + 1] = (cu + tu[j + 2] + 8) >> 4;
				vRow[(2 * j) + 1] = (cv + tv[j + 2] + 8) >> 4;
			}

			int yRow = frame.YOrigin + (y * frame.YStride);
			int o = y * destination.Stride;
			int a = y * width;
			for (int x = 0; x < width; x++, o += bpp)
			{
				int du = uRow[x] - 128;
				int dv = vRow[x] - 128;
				int yy = (YScale * (yPlane[yRow + x] - 16)) + Half;
				output[o] = Clamp((yy + (UToB * du)) >> 14);
				output[o + 1] = Clamp((yy - (UToG * du) - (VToG * dv)) >> 14);
				output[o + 2] = Clamp((yy + (VToR * dv)) >> 14);
				if (four)
				{
					output[o + 3] = alpha != null ? alpha[a + x] : (byte)255;
				}
			}
		}
	}

	/// <summary>
	/// Converts ARGB pixels (0xAARRGGBB, row by row) to the planes of <paramref name="frame"/>, replicating the last
	/// column and row into the macroblock padding. Chroma is the conversion of the 2×2 average.
	/// </summary>
	/// <param name="pixels">The pixels.</param>
	/// <param name="frame">The frame to fill.</param>
	public static void FromArgb(ReadOnlySpan<uint> pixels, Vp8Frame frame)
	{
		int width = frame.Width;
		int height = frame.Height;
		int paddedWidth = frame.MacroblocksWide * 16;
		int paddedHeight = frame.MacroblocksHigh * 16;
		byte[] yPlane = frame.Y;
		for (int y = 0; y < paddedHeight; y++)
		{
			int sy = Math.Min(y, height - 1);
			ReadOnlySpan<uint> row = pixels.Slice(sy * width, width);
			int o = frame.YOrigin + (y * frame.YStride);
			for (int x = 0; x < paddedWidth; x++)
			{
				uint p = row[Math.Min(x, width - 1)];
				int r = (int)((p >> 16) & 0xFF);
				int g = (int)((p >> 8) & 0xFF);
				int b = (int)(p & 0xFF);
				yPlane[o + x] = (byte)(((16829 * r) + (33039 * g) + (6416 * b) + (16 << 16) + 32768) >> 16);
			}
		}

		int chromaWidth = paddedWidth >> 1;
		int chromaHeight = paddedHeight >> 1;
		for (int cy = 0; cy < chromaHeight; cy++)
		{
			int y0 = Math.Min(2 * cy, height - 1);
			int y1 = Math.Min((2 * cy) + 1, height - 1);
			int o = frame.UVOrigin + (cy * frame.UVStride);
			for (int cx = 0; cx < chromaWidth; cx++)
			{
				int x0 = Math.Min(2 * cx, width - 1);
				int x1 = Math.Min((2 * cx) + 1, width - 1);
				uint p0 = pixels[(y0 * width) + x0];
				uint p1 = pixels[(y0 * width) + x1];
				uint p2 = pixels[(y1 * width) + x0];
				uint p3 = pixels[(y1 * width) + x1];
				int r = (int)(((p0 >> 16) & 0xFF) + ((p1 >> 16) & 0xFF) + ((p2 >> 16) & 0xFF) + ((p3 >> 16) & 0xFF));
				int g = (int)(((p0 >> 8) & 0xFF) + ((p1 >> 8) & 0xFF) + ((p2 >> 8) & 0xFF) + ((p3 >> 8) & 0xFF));
				int b = (int)((p0 & 0xFF) + (p1 & 0xFF) + (p2 & 0xFF) + (p3 & 0xFF));
				frame.U[o + cx] = Clamp(((-9714 * r) - (19070 * g) + (28784 * b) + (128 << 18) + (1 << 17)) >> 18);
				frame.V[o + cx] = Clamp(((28784 * r) - (24103 * g) - (4681 * b) + (128 << 18) + (1 << 17)) >> 18);
			}
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static byte Clamp(int v) => (uint)v <= 255 ? (byte)v : v < 0 ? (byte)0 : (byte)255;
}
