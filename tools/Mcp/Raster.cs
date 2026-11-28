// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace SystemDrawing.Mcp;

/// <summary>
/// Bitmap helpers.
/// </summary>
internal static class Raster
{
	/// <summary>
	/// Copies a bitmap into a new 32bpp ARGB bitmap with the same resolution.
	/// </summary>
	/// <param name="source">The bitmap.</param>
	/// <returns>The copy.</returns>
	public static Bitmap ToArgb(Image source)
	{
		Bitmap copy = new(source.Width, source.Height, PixelFormat.Format32bppArgb);
		copy.SetResolution(source.HorizontalResolution, source.VerticalResolution);
		using Graphics g = Graphics.FromImage(copy);
		g.CompositingMode = CompositingMode.SourceCopy;
		g.InterpolationMode = InterpolationMode.NearestNeighbor;
		g.PixelOffsetMode = PixelOffsetMode.Half;
		g.DrawImage(source, new Rectangle(0, 0, source.Width, source.Height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel);
		return copy;
	}

	/// <summary>
	/// Scales a bitmap into a new 32bpp ARGB bitmap.
	/// </summary>
	/// <param name="source">The bitmap.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="mode">The interpolation.</param>
	/// <returns>The scaled copy.</returns>
	public static Bitmap Scale(Image source, int width, int height, InterpolationMode mode)
	{
		Bitmap scaled = new(width, height, PixelFormat.Format32bppArgb);
		scaled.SetResolution(source.HorizontalResolution, source.VerticalResolution);
		using Graphics g = Graphics.FromImage(scaled);
		g.CompositingMode = CompositingMode.SourceCopy;
		g.InterpolationMode = mode;
		g.PixelOffsetMode = PixelOffsetMode.Half;
		using ImageAttributes attributes = new();
		attributes.SetWrapMode(WrapMode.TileFlipXY);
		g.DrawImage(source, new Rectangle(0, 0, width, height), 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
		return scaled;
	}

	/// <summary>
	/// Fits a size into a box, keeping the aspect ratio; never enlarges.
	/// </summary>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <param name="max">The largest width and height.</param>
	/// <returns>The fitted size.</returns>
	public static Size Fit(int width, int height, int max)
	{
		if (width <= max && height <= max)
		{
			return new Size(Math.Max(1, width), Math.Max(1, height));
		}

		double s = Math.Min((double)max / width, (double)max / height);
		return new Size(Math.Max(1, (int)Math.Round(width * s)), Math.Max(1, (int)Math.Round(height * s)));
	}

	/// <summary>
	/// Draws a bitmap on a checkerboard (or a color) so that transparency is visible in a preview.
	/// </summary>
	/// <param name="image">The image (32bpp ARGB).</param>
	/// <param name="background">'checker', 'none' or a color.</param>
	/// <returns>The composed bitmap (the image itself for 'none').</returns>
	public static Bitmap Compose(Bitmap image, string background)
	{
		if (string.Equals(background, "none", StringComparison.OrdinalIgnoreCase))
		{
			return image;
		}

		Bitmap result = new(image.Width, image.Height, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(result))
		{
			if (string.Equals(background, "checker", StringComparison.OrdinalIgnoreCase))
			{
				g.Clear(Color.White);
				using SolidBrush gray = new(Color.FromArgb(0xCC, 0xCC, 0xCC));
				const int cell = 8;
				for (int y = 0; y < image.Height; y += cell)
				{
					for (int x = (y / cell) % 2 == 0 ? cell : 0; x < image.Width; x += 2 * cell)
					{
						g.FillRectangle(gray, x, y, cell, cell);
					}
				}
			}
			else
			{
				g.Clear(Parse.Color(background));
			}

			g.DrawImageUnscaled(image, 0, 0);
		}

		image.Dispose();
		return result;
	}

	/// <summary>
	/// Encodes a bitmap as PNG.
	/// </summary>
	/// <param name="image">The image.</param>
	/// <returns>The PNG bytes.</returns>
	public static byte[] Png(Image image)
	{
		using MemoryStream stream = new();
		image.Save(stream, ImageFormat.Png);
		return stream.ToArray();
	}

	/// <summary>
	/// Reads the pixels of a 32bpp ARGB bitmap.
	/// </summary>
	/// <param name="bitmap">The bitmap.</param>
	/// <returns>The pixels, row after row, as ARGB values.</returns>
	public static int[] ReadArgb(Bitmap bitmap)
	{
		Bitmap source = bitmap.PixelFormat == PixelFormat.Format32bppArgb ? bitmap : ToArgb(bitmap);
		try
		{
			BitmapData data = source.LockBits(new Rectangle(0, 0, source.Width, source.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
			try
			{
				int[] pixels = new int[source.Width * source.Height];
				for (int y = 0; y < source.Height; y++)
				{
					System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + (y * data.Stride), pixels, y * source.Width, source.Width);
				}

				return pixels;
			}
			finally
			{
				source.UnlockBits(data);
			}
		}
		finally
		{
			if (!ReferenceEquals(source, bitmap))
			{
				source.Dispose();
			}
		}
	}

	/// <summary>
	/// A preview of frames: up to <paramref name="max"/> of them, evenly sampled, in a grid of cells at most
	/// <paramref name="cell"/> pixels, on a checkerboard.
	/// </summary>
	public static byte[] Sheet(List<Bitmap> frames, int max, int cell)
	{
		List<int> picks = frames.Count <= max
			? Enumerable.Range(0, frames.Count).ToList()
			: Enumerable.Range(0, max).Select(i => i * frames.Count / max).ToList();
		int cols = Math.Min(4, picks.Count);
		int rows = (picks.Count + cols - 1) / cols;
		Size s = Fit(frames[0].Width, frames[0].Height, cell);
		const int gap = 4;
		Bitmap sheet = new((cols * (s.Width + gap)) + gap, (rows * (s.Height + gap)) + gap, PixelFormat.Format32bppArgb);
		using (Graphics g = Graphics.FromImage(sheet))
		{
			g.InterpolationMode = InterpolationMode.HighQualityBicubic;
			g.PixelOffsetMode = PixelOffsetMode.Half;
			for (int k = 0; k < picks.Count; k++)
			{
				g.DrawImage(frames[picks[k]], new Rectangle(gap + (k % cols * (s.Width + gap)), gap + (k / cols * (s.Height + gap)), s.Width, s.Height));
			}
		}

		using Bitmap composed = Compose(sheet, "checker");
		return Png(composed);
	}
}
