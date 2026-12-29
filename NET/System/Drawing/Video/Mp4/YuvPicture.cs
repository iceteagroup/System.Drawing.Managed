// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;

namespace System.Drawing.Video.Mp4;

/// <summary>
/// Converts pictures to the colors that H.264 encoders take: ITU-R BT.709 luma and color differences with luma from 16 to 235
/// (BT.709, 3 and 4), one pair of color differences for four pixels.
/// </summary>
internal static unsafe class YuvPicture
{
	private const int Shift = 16;
	private const int LumaR = (int)((0.2126 * 219 / 255 * (1 << Shift)) + 0.5);
	private const int LumaB = (int)((0.0722 * 219 / 255 * (1 << Shift)) + 0.5);
	private const int LumaG = (int)((219.0 / 255 * (1 << Shift)) + 0.5) - LumaR - LumaB;
	private const int BlueR = (int)((0.2126 / 1.8556 * 224 / 255 * (1 << Shift)) + 0.5);
	private const int BlueB = (int)((0.5 * 224 / 255 * (1 << Shift)) + 0.5);
	private const int BlueG = BlueB - BlueR;
	private const int RedR = BlueB;
	private const int RedB = (int)((0.0722 / 1.5748 * 224 / 255 * (1 << Shift)) + 0.5);
	private const int RedG = RedR - RedB;

	/// <summary>Gets the number of bytes of a picture.</summary>
	/// <param name="width">The width, even.</param>
	/// <param name="height">The height, even.</param>
	/// <returns>The length.</returns>
	public static int Length(int width, int height) => checked(width * height / 2 * 3);

	/// <summary>Converts a picture.</summary>
	/// <param name="pixels">The pixels, of 24 or 32 bits. An alpha channel is ignored.</param>
	/// <param name="target">The picture: the luma, then the color differences.</param>
	/// <param name="interleaved">Whether the color differences are pairs (NV12) or two planes (I420).</param>
	public static void Convert(PixelBuffer pixels, byte[] target, bool interleaved)
	{
		int width = pixels.Width, height = pixels.Height;
		int step = PixelLayoutInfo.BitsPerPixel(pixels.Layout) / 8;
		int luma = width * height;
		int chroma = interleaved ? 2 : 1;
		fixed (byte* output = target)
		{
			for (int y = 0; y < height; y += 2)
			{
				fixed (byte* upper = pixels.Row(y), lower = pixels.Row(y + 1))
				{
					byte* a = upper, b = lower;
					byte* ya = output + (y * (long)width), yb = ya + width;
					byte* u = output + luma + (interleaved ? y / 2 * (long)width : y / 2 * (long)(width / 2));
					byte* v = interleaved ? u + 1 : u + (luma / 4);
					for (int x = 0; x < width; x += 2)
					{
						byte* a1 = a + step, b1 = b + step;
						*ya++ = Luma(a);
						*ya++ = Luma(a1);
						*yb++ = Luma(b);
						*yb++ = Luma(b1);
						int blue = a[0] + a1[0] + b[0] + b1[0];
						int green = a[1] + a1[1] + b[1] + b1[1];
						int red = a[2] + a1[2] + b[2] + b1[2];
						const int Half = (128 << (Shift + 2)) + (1 << (Shift + 1));
						*u = (byte)(((BlueB * blue) - (BlueG * green) - (BlueR * red) + Half) >> (Shift + 2));
						*v = (byte)(((RedR * red) - (RedG * green) - (RedB * blue) + Half) >> (Shift + 2));
						u += chroma;
						v += chroma;
						a = a1 + step;
						b = b1 + step;
					}
				}
			}
		}
	}

	private static byte Luma(byte* p) => (byte)(((LumaB * p[0]) + (LumaG * p[1]) + (LumaR * p[2]) + (16 << Shift) + (1 << (Shift - 1))) >> Shift);
}
