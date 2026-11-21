// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Codecs.Jpeg;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Tests.Codecs.Jpeg;

/// <summary>Synthetic test images and comparison helpers for the JPEG tests.</summary>
internal static class JpegTestImages
{
	/// <summary>A smooth colour image with a sharp-edged rectangle and mild noise (24bpp).</summary>
	public static PixelBuffer Colour(int width, int height, int seed = 1)
	{
		var random = new Random(seed);
		var buffer = new PixelBuffer(width, height, PixelLayout.Format24bppRgb);
		for (int y = 0; y < height; y++)
		{
			Span<byte> row = buffer.Row(y);
			for (int x = 0; x < width; x++)
			{
				double r = 128 + (100 * Math.Sin(x / 9.0) * Math.Cos(y / 13.0));
				double g = x * 255.0 / width;
				double b = y * 255.0 / height;
				if (x > width / 4 && x < width / 2 && y > height / 3 && y < height / 2)
				{
					r = 250;
					g = 20;
					b = 30;
				}

				row[(x * 3) + 2] = Noise(r, random);
				row[(x * 3) + 1] = Noise(g, random);
				row[x * 3] = Noise(b, random);
			}
		}

		return buffer;
	}

	/// <summary>A grey image with an 8bpp grey palette.</summary>
	public static PixelBuffer Grey(int width, int height)
	{
		var buffer = new PixelBuffer(width, height, PixelLayout.Format8bppIndexed);
		for (int i = 0; i < 256; i++)
		{
			buffer.Palette![i] = 0xFF000000u | ((uint)i * 0x010101u);
		}

		for (int y = 0; y < height; y++)
		{
			Span<byte> row = buffer.Row(y);
			for (int x = 0; x < width; x++)
			{
				row[x] = (byte)Math.Clamp(128 + (90 * Math.Sin((x + y) / 7.0)) + ((x * 3) % 17), 0, 255);
			}
		}

		return buffer;
	}

	private static byte Noise(double value, Random random) => (byte)Math.Clamp(value + random.Next(-3, 4), 0, 255);

	/// <summary>The PSNR in dB over all channels of two buffers of the same layout and size.</summary>
	public static double Psnr(PixelBuffer a, PixelBuffer b)
	{
		int bytes = (a.Width * PixelLayoutInfo.BitsPerPixel(a.Layout)) / 8;
		double sum = 0;
		for (int y = 0; y < a.Height; y++)
		{
			ReadOnlySpan<byte> ra = a.Row(y);
			ReadOnlySpan<byte> rb = b.Row(y);
			for (int x = 0; x < bytes; x++)
			{
				double d = ra[x] - rb[x];
				sum += d * d;
			}
		}

		double mse = sum / ((double)bytes * a.Height);
		return mse == 0 ? 99 : 10 * Math.Log10(255.0 * 255.0 / mse);
	}

	/// <summary>The largest per-byte difference of two buffers.</summary>
	public static int MaxDifference(PixelBuffer a, PixelBuffer b)
	{
		int bytes = (a.Width * PixelLayoutInfo.BitsPerPixel(a.Layout)) / 8;
		int max = 0;
		for (int y = 0; y < a.Height; y++)
		{
			ReadOnlySpan<byte> ra = a.Row(y);
			ReadOnlySpan<byte> rb = b.Row(y);
			for (int x = 0; x < bytes; x++)
			{
				max = Math.Max(max, Math.Abs(ra[x] - rb[x]));
			}
		}

		return max;
	}

	/// <summary>Decodes and returns the single frame's pixels.</summary>
	public static PixelBuffer DecodePixels(byte[] file) => JpegDecoder.Decode(file).Frames[0].Pixels;
}
