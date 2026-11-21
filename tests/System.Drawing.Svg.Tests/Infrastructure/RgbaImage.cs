// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace System.Drawing.Svg.Tests.Infrastructure;

/// <summary>
/// A simple, fully managed 32-bit ARGB image (straight alpha, one <c>0xAARRGGBB</c> value per pixel).
/// The metric and the report work on it, so their pixel loops never touch a <see cref="Bitmap"/>.
/// </summary>
internal sealed class RgbaImage
{
	/// <summary>
	/// Initializes a new instance of the <see cref="RgbaImage"/> class, filled with transparent black.
	/// </summary>
	/// <param name="width">The width in pixels.</param>
	/// <param name="height">The height in pixels.</param>
	public RgbaImage(int width, int height)
	{
		if (width <= 0 || height <= 0)
		{
			throw new ArgumentOutOfRangeException(nameof(width), "The image must not be empty.");
		}

		this.Width = width;
		this.Height = height;
		this.Pixels = new uint[width * height];
	}

	/// <summary>
	/// Gets the width in pixels.
	/// </summary>
	public int Width { get; }

	/// <summary>
	/// Gets the height in pixels.
	/// </summary>
	public int Height { get; }

	/// <summary>
	/// Gets the pixels, row by row, as <c>0xAARRGGBB</c> (straight alpha).
	/// </summary>
	public uint[] Pixels { get; }

	/// <summary>
	/// Gets or sets the pixel at the given position as <c>0xAARRGGBB</c>.
	/// </summary>
	/// <param name="x">The column.</param>
	/// <param name="y">The row.</param>
	public uint this[int x, int y]
	{
		get => this.Pixels[(y * this.Width) + x];
		set => this.Pixels[(y * this.Width) + x] = value;
	}

	/// <summary>
	/// Packs a color into the <c>0xAARRGGBB</c> layout.
	/// </summary>
	/// <param name="a">Alpha.</param>
	/// <param name="r">Red.</param>
	/// <param name="g">Green.</param>
	/// <param name="b">Blue.</param>
	/// <returns>The packed color.</returns>
	public static uint Pack(int a, int r, int g, int b)
		=> ((uint)a << 24) | ((uint)r << 16) | ((uint)g << 8) | (uint)b;

	/// <summary>
	/// Creates an image filled with one color.
	/// </summary>
	/// <param name="width">The width in pixels.</param>
	/// <param name="height">The height in pixels.</param>
	/// <param name="argb">The color as <c>0xAARRGGBB</c>.</param>
	/// <returns>The new image.</returns>
	public static RgbaImage Filled(int width, int height, uint argb)
	{
		var image = new RgbaImage(width, height);
		Array.Fill(image.Pixels, argb);
		return image;
	}

	/// <summary>
	/// Copies the pixels of a bitmap.
	/// </summary>
	/// <param name="bitmap">The bitmap to read.</param>
	/// <returns>The new image.</returns>
	public static RgbaImage FromBitmap(Bitmap bitmap)
	{
		var image = new RgbaImage(bitmap.Width, bitmap.Height);
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			var row = new int[image.Width];
			for (int y = 0; y < image.Height; y++)
			{
				Marshal.Copy(data.Scan0 + (y * data.Stride), row, 0, image.Width);
				Buffer.BlockCopy(row, 0, image.Pixels, y * image.Width * 4, image.Width * 4);
			}
		}
		finally
		{
			bitmap.UnlockBits(data);
		}

		return image;
	}

	/// <summary>
	/// Loads an image file (PNG, …) through System.Drawing.
	/// </summary>
	/// <param name="path">The file to read.</param>
	/// <returns>The new image.</returns>
	public static RgbaImage Load(string path)
	{
		using var stream = File.OpenRead(path);
		using var bitmap = new Bitmap(stream);
		return FromBitmap(bitmap);
	}

	/// <summary>
	/// Creates a 32-bit ARGB bitmap with the same pixels.
	/// </summary>
	/// <returns>The new bitmap; the caller disposes it.</returns>
	public Bitmap ToBitmap()
	{
		var bitmap = new Bitmap(this.Width, this.Height, PixelFormat.Format32bppArgb);
		BitmapData data = bitmap.LockBits(new Rectangle(0, 0, this.Width, this.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
		try
		{
			var row = new int[this.Width];
			for (int y = 0; y < this.Height; y++)
			{
				Buffer.BlockCopy(this.Pixels, y * this.Width * 4, row, 0, this.Width * 4);
				Marshal.Copy(row, 0, data.Scan0 + (y * data.Stride), this.Width);
			}
		}
		finally
		{
			bitmap.UnlockBits(data);
		}

		return bitmap;
	}

	/// <summary>
	/// Saves the image as PNG.
	/// </summary>
	/// <param name="path">The target file; its folder must exist.</param>
	public void SavePng(string path)
	{
		using Bitmap bitmap = this.ToBitmap();
		bitmap.Save(path, ImageFormat.Png);
	}
}
