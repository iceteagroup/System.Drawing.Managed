// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;

namespace System.Drawing.Svg.Tests.Images;

/// <summary>Sample documents and pixel helpers for the <see cref="SvgImage"/> tests.</summary>
internal static class SvgImageTestData
{
	/// <summary>A 40 x 30 document with shapes, a gradient, a group with opacity (a layer) and text.</summary>
	public const string Scene = """
		<?xml version="1.0" encoding="UTF-8"?>
		<svg xmlns="http://www.w3.org/2000/svg" width="40" height="30" viewBox="0 0 80 60">
		  <defs>
		    <linearGradient id="g" x1="0" x2="1">
		      <stop offset="0" stop-color="#f00"/>
		      <stop offset="1" stop-color="#00f"/>
		    </linearGradient>
		  </defs>
		  <rect x="4" y="4" width="72" height="20" fill="url(#g)"/>
		  <g opacity="0.6">
		    <circle cx="20" cy="40" r="14" fill="green" stroke="black" stroke-width="3"/>
		    <circle cx="34" cy="40" r="14" fill="orange"/>
		  </g>
		  <path d="M50 30 L78 58 L50 58 Z" fill="none" stroke="purple" stroke-width="2"/>
		  <text x="44" y="46" font-family="Arial" font-size="12">Ab</text>
		</svg>
		""";

	/// <summary>The bytes of <see cref="Scene"/>.</summary>
	public static byte[] SceneBytes => Encoding.UTF8.GetBytes(Scene);

	/// <summary>Returns a document with the given root attributes and a red rectangle.</summary>
	public static string SvgText(string rootAttributes)
		=> $"<svg xmlns=\"http://www.w3.org/2000/svg\" {rootAttributes}><rect width=\"10\" height=\"10\" fill=\"red\"/></svg>";

	/// <summary>Compresses data with gzip (.svgz).</summary>
	public static byte[] Gzip(byte[] data)
	{
		using MemoryStream output = new();
		using (GZipStream gzip = new(output, CompressionLevel.Optimal, leaveOpen: true))
		{
			gzip.Write(data, 0, data.Length);
		}

		return output.ToArray();
	}

	/// <summary>Loads an image with <see cref="Drawing.Image.FromStream(Stream)"/>.</summary>
	public static Drawing.Image Load(byte[] data)
	{
		using MemoryStream stream = new(data);
		return Drawing.Image.FromStream(stream);
	}

	/// <summary>Creates a 32bpp ARGB bitmap, optionally filled.</summary>
	public static Bitmap Canvas(int width, int height, Color? fill = null)
	{
		Bitmap bitmap = new(width, height, PixelFormat.Format32bppArgb);
		if (fill is Color color)
		{
			using Graphics g = Graphics.FromImage(bitmap);
			g.Clear(color);
		}

		return bitmap;
	}

	/// <summary>Returns the pixels of a bitmap as ARGB values.</summary>
	public static int[] Pixels(Bitmap bitmap)
	{
		Rectangle r = new(0, 0, bitmap.Width, bitmap.Height);
		BitmapData data = bitmap.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			int[] pixels = new int[bitmap.Width * bitmap.Height];
			for (int y = 0; y < bitmap.Height; y++)
			{
				Marshal.Copy(data.Scan0 + (y * data.Stride), pixels, y * bitmap.Width, bitmap.Width);
			}

			return pixels;
		}
		finally
		{
			bitmap.UnlockBits(data);
		}
	}

	/// <summary>Returns the number of pixels that differ.</summary>
	public static int CountDifferences(int[] a, int[] b)
	{
		int count = 0;
		for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
		{
			if (a[i] != b[i])
			{
				count++;
			}
		}

		return count + Math.Abs(a.Length - b.Length);
	}

	/// <summary>Returns the pixels with every fully transparent pixel as 0 (its colour does not matter).</summary>
	public static int[] WithoutTransparentColor(int[] pixels)
		=> Array.ConvertAll(pixels, p => (p >>> 24) == 0 ? 0 : p);

	/// <summary>Returns the number of non-transparent pixels.</summary>
	public static int CountPainted(int[] pixels)
	{
		int count = 0;
		foreach (int p in pixels)
		{
			if ((p >>> 24) != 0)
			{
				count++;
			}
		}

		return count;
	}
}
