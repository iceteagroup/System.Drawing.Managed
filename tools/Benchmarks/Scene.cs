// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SystemDrawingManaged.Benchmarks;

/// <summary>Deterministic inputs shared by the benchmarks.</summary>
internal static class Scene
{
	/// <summary>A photo-like image: gradient, shapes and a little noise, so codecs have something to compress.</summary>
	public static Bitmap CreateImage(int width, int height)
	{
		var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using var background = new LinearGradientBrush(new Rectangle(0, 0, width, height), Color.FromArgb(255, 20, 60, 140), Color.FromArgb(255, 240, 180, 60), 35f);
			g.FillRectangle(background, 0, 0, width, height);
			var random = new Random(7);
			for (int i = 0; i < 60; i++)
			{
				using var brush = new SolidBrush(Color.FromArgb(160, random.Next(256), random.Next(256), random.Next(256)));
				int size = random.Next(width / 30, width / 5);
				g.FillEllipse(brush, random.Next(width), random.Next(height), size, size);
			}
		}

		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
		try
		{
			var noise = new Random(11);
			var row = new byte[width * 4];
			for (int y = 0; y < height; y++)
			{
				IntPtr line = data.Scan0 + (y * data.Stride);
				Marshal.Copy(line, row, 0, row.Length);
				for (int x = 0; x < width; x++)
				{
					int n = noise.Next(-6, 7);
					for (int c = 0; c < 3; c++)
					{
						row[(x * 4) + c] = (byte)Math.Clamp(row[(x * 4) + c] + n, 0, 255);
					}
				}

				Marshal.Copy(row, 0, line, row.Length);
			}
		}
		finally
		{
			bitmap.UnlockBits(data);
		}

		return bitmap;
	}

	public static byte[] Encode(Image image, ImageFormat format)
	{
		using var stream = new MemoryStream();
		image.Save(stream, format);
		return stream.ToArray();
	}

	public static PointF[] RandomPoints(int count, int seed, int width, int height)
	{
		var random = new Random(seed);
		var points = new PointF[count];
		for (int i = 0; i < count; i++)
		{
			points[i] = new PointF(random.Next(0, width), random.Next(0, height));
		}

		return points;
	}

	/// <summary>A smooth curve of <paramref name="count"/> points (short segments).</summary>
	public static PointF[] Curve(int count, int width, int height)
	{
		var points = new PointF[count];
		for (int i = 0; i < count; i++)
		{
			double t = i / (double)count;
			points[i] = new PointF((float)((width / 2.0) + (width * 0.44 * Math.Sin(t * 40))), (float)((height / 2.0) + (height * 0.42 * Math.Cos(t * 31))));
		}

		return points;
	}
}
