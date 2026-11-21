// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing.Engine.Codecs.WebP;
using System.Drawing.Engine.Pixels;

namespace System.Drawing.Engine.Tests.Codecs.WebP;

/// <summary>Synthetic test images and helpers for the WebP tests.</summary>
internal static class WebPTestImages
{
	/// <summary>A photo-like 32bpp ARGB image: smooth gradients, a few shapes and a little noise; optional alpha ramp.</summary>
	public static PixelBuffer Photo(int width, int height, bool alpha = false, int seed = 1, int noise = 6)
	{
		var buffer = new PixelBuffer(width, height, PixelLayout.Format32bppArgb);
		var random = new Random(seed);
		for (int y = 0; y < height; y++)
		{
			Span<byte> row = buffer.Row(y);
			for (int x = 0; x < width; x++)
			{
				double fx = x / 17.0;
				double fy = y / 23.0;
				int r = (int)(128 + (90 * Math.Sin(fx + (fy * 0.5)))) + random.Next(-noise, noise + 1);
				int g = (int)(128 + (80 * Math.Cos((fy * 0.7) - (fx * 0.3)))) + random.Next(-noise, noise + 1);
				int b = (int)(60 + (((x + y) * 3) % 140)) + random.Next(-noise, noise + 1);
				if (((x / 24) + (y / 24)) % 5 == 0)
				{
					r = 240;
					g = 30;
				}

				int a = alpha ? (x < width / 4 ? 0 : x > (3 * width) / 4 ? 255 : (int)(255.0 * (x - (width / 4)) / Math.Max(1, width / 2))) : 255;
				row[(x * 4) + 0] = (byte)Math.Clamp(b, 0, 255);
				row[(x * 4) + 1] = (byte)Math.Clamp(g, 0, 255);
				row[(x * 4) + 2] = (byte)Math.Clamp(r, 0, 255);
				row[(x * 4) + 3] = (byte)Math.Clamp(a, 0, 255);
			}
		}

		return buffer;
	}

	/// <summary>A 32bpp image using at most <paramref name="colors"/> colours (blocks and stripes), with some transparency.</summary>
	public static PixelBuffer Palette(int width, int height, int colors, int seed = 1)
	{
		var random = new Random(seed);
		uint[] palette = new uint[colors];
		for (int i = 0; i < colors; i++)
		{
			palette[i] = (uint)random.Next() | (i % 5 == 0 ? 0x40000000u : 0xFF000000u);
		}

		var buffer = new PixelBuffer(width, height, PixelLayout.Format32bppArgb);
		for (int y = 0; y < height; y++)
		{
			for (int x = 0; x < width; x++)
			{
				uint p = palette[((x / 3) + (y / 5) + ((x * y) % 7 == 0 ? 1 : 0)) % colors];
				BinaryPrimitives.WriteUInt32LittleEndian(buffer.Data.AsSpan((y * buffer.Stride) + (x * 4)), p);
			}
		}

		return buffer;
	}

	/// <summary>Uniformly random 32bpp ARGB pixels (incompressible).</summary>
	public static PixelBuffer Noise(int width, int height, int seed = 1)
	{
		var buffer = new PixelBuffer(width, height, PixelLayout.Format32bppArgb);
		new Random(seed).NextBytes(buffer.Span);
		return buffer;
	}

	/// <summary>Returns the pixels as ARGB values.</summary>
	public static uint[] Argb(PixelBuffer buffer) => WebPEncoder.ToArgb(buffer);

	/// <summary>Peak signal-to-noise ratio over the colour channels of two images (alpha ignored).</summary>
	public static double Psnr(PixelBuffer a, PixelBuffer b)
	{
		uint[] pa = Argb(a);
		uint[] pb = Argb(b);
		double se = 0;
		for (int i = 0; i < pa.Length; i++)
		{
			for (int s = 0; s < 24; s += 8)
			{
				int d = (int)((pa[i] >> s) & 0xFF) - (int)((pb[i] >> s) & 0xFF);
				se += d * d;
			}
		}

		return se == 0 ? 99 : 10 * Math.Log10(255.0 * 255.0 / (se / (pa.Length * 3.0)));
	}

	/// <summary>Peak signal-to-noise ratio of the BT.601 luma of two images (insensitive to chroma subsampling).</summary>
	public static double PsnrLuma(PixelBuffer a, PixelBuffer b)
	{
		uint[] pa = Argb(a);
		uint[] pb = Argb(b);
		double se = 0;
		for (int i = 0; i < pa.Length; i++)
		{
			double d = Luma(pa[i]) - Luma(pb[i]);
			se += d * d;
		}

		return se == 0 ? 99 : 10 * Math.Log10(255.0 * 255.0 / (se / pa.Length));
	}

	private static double Luma(uint p) => (0.299 * ((p >> 16) & 0xFF)) + (0.587 * ((p >> 8) & 0xFF)) + (0.114 * (p & 0xFF));

	/// <summary>Assembles a RIFF/WEBP file from chunks (FourCC, payload).</summary>
	public static byte[] Riff(params (string FourCC, byte[] Data)[] chunks)
	{
		using var stream = new MemoryStream();
		stream.Write("RIFF\0\0\0\0WEBP"u8);
		foreach ((string id, byte[] data) in chunks)
		{
			stream.Write(System.Text.Encoding.ASCII.GetBytes(id));
			byte[] size = new byte[4];
			BinaryPrimitives.WriteUInt32LittleEndian(size, (uint)data.Length);
			stream.Write(size);
			stream.Write(data);
			if ((data.Length & 1) != 0)
			{
				stream.WriteByte(0);
			}
		}

		byte[] file = stream.ToArray();
		BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), (uint)(file.Length - 8));
		return file;
	}

	/// <summary>Returns the payload of the first chunk with the FourCC <paramref name="id"/> of a simple or extended file.</summary>
	public static byte[] Chunk(byte[] file, string id)
	{
		int pos = 12;
		while (pos + 8 <= file.Length)
		{
			string fourcc = System.Text.Encoding.ASCII.GetString(file, pos, 4);
			int size = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(pos + 4));
			if (fourcc == id)
			{
				return file.AsSpan(pos + 8, size).ToArray();
			}

			pos += 8 + size + (size & 1);
		}

		throw new InvalidOperationException($"No {id} chunk.");
	}

	/// <summary>The VP8X payload for the given flags and canvas size.</summary>
	public static byte[] Vp8X(int flags, int width, int height)
	{
		byte[] data = new byte[10];
		data[0] = (byte)flags;
		data[4] = (byte)(width - 1);
		data[5] = (byte)((width - 1) >> 8);
		data[6] = (byte)((width - 1) >> 16);
		data[7] = (byte)(height - 1);
		data[8] = (byte)((height - 1) >> 8);
		data[9] = (byte)((height - 1) >> 16);
		return data;
	}
}
