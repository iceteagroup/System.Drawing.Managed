// Copyright (c) Ice Tea Group LLC.

#if NET9_0_OR_GREATER
using System.Drawing.Engine.Pixels;
using System.Drawing.Imaging;

namespace System.Drawing;

/// <summary>
/// <see cref="ConvertFormat(PixelFormat)"/>: conversion of the pixels of a bitmap to another format, in place.
/// </summary>
public partial class Bitmap
{
	/// <summary>Converts this bitmap to another pixel format; the pixels are replaced.</summary>
	/// <param name="format">The new pixel format (not <see cref="PixelFormat.Format16bppGrayScale"/>).</param>
	/// <remarks>
	/// An indexed format gets an optimal palette of the bitmap's colors (<see cref="ColorPalette.CreateOptimalPalette"/>)
	/// and error diffusion, as System.Drawing.Common does.
	/// </remarks>
	public void ConvertFormat(PixelFormat format)
	{
		int targetSize = ((int)format >> 8) & 0xFF;
		int sourceSize = ((int)this.PixelFormat >> 8) & 0xFF;
		if ((format & PixelFormat.Indexed) == 0)
		{
			this.ConvertFormat(format, targetSize > sourceSize ? DitherType.None : DitherType.Solid);
			return;
		}

		int paletteSize = targetSize switch { 1 => 2, 4 => 16, _ => 256 };
		bool hasAlpha = (format & PixelFormat.Alpha) != 0;
		if (hasAlpha)
		{
			paletteSize++;
		}

		ColorPalette palette = ColorPalette.CreateOptimalPalette(paletteSize, hasAlpha, this);
		this.ConvertFormat(format, DitherType.ErrorDiffusion, PaletteType.Custom, palette, .25F);
	}

	/// <summary>Converts this bitmap to another pixel format, with a palette and a dithering for indexed formats.</summary>
	/// <param name="format">The new pixel format (not <see cref="PixelFormat.Format16bppGrayScale"/>).</param>
	/// <param name="ditherType">How the colors are mapped to the palette of an indexed format.</param>
	/// <param name="paletteType">The fixed palette of an indexed format when <paramref name="palette"/> is
	/// <see langword="null"/>.</param>
	/// <param name="palette">The palette of an indexed format; ignored for the other formats.</param>
	/// <param name="alphaThresholdPercent">0 to 100: pixels less opaque than this percentage map to the first transparent
	/// color of the palette (when it has one).</param>
	/// <exception cref="ArgumentException">The format is not valid, or an indexed format has no palette (a
	/// <see cref="PaletteType.Custom"/> or <see cref="PaletteType.Optimal"/> type without <paramref name="palette"/>) or a
	/// palette larger than the format holds.</exception>
	/// <remarks>
	/// <see cref="DitherType.None"/> and <see cref="DitherType.Solid"/> take the nearest color, the ordered and spiral
	/// types an ordered (Bayer) dither of their size, <see cref="DitherType.ErrorDiffusion"/> Floyd-Steinberg error
	/// diffusion.
	/// </remarks>
	// GDI+ parity: unverified (GDI+'s dithering matrices, the spiral patterns, the colour metric).
	public void ConvertFormat(PixelFormat format, DitherType ditherType, PaletteType paletteType = PaletteType.Custom, ColorPalette? palette = null, float alphaThresholdPercent = 0.0f)
	{
		if (!IsValidFormat(format) || format == PixelFormat.Format16bppGrayScale)
		{
			throw new ArgumentException("Parameter is not valid.", nameof(format));
		}

		PixelBuffer source = this.Raster;
		Rectangle all = new(0, 0, source.Width, source.Height);
		if ((format & PixelFormat.Indexed) == 0)
		{
			PixelBuffer converted = PixelOperations.Clone(source, all, (PixelLayout)format);
			this.ReplaceRaster(converted);
			return;
		}

		uint[] entries = palette is not null
			? Array.ConvertAll(palette.Entries, c => unchecked((uint)c.ToArgb()))
			: paletteType is PaletteType.Custom or PaletteType.Optimal
				? throw new ArgumentException("Parameter is not valid.", nameof(palette))
				: FixedPalettes.Create(paletteType, false, out _);
		int capacity = 1 << (((int)format >> 8) & 0xFF);
		if (entries.Length == 0 || entries.Length > capacity)
		{
			throw new ArgumentException("Parameter is not valid.", nameof(palette));
		}

		PixelBuffer argb = PixelOperations.Clone(source, all, PixelLayout.Format32bppArgb);
		try
		{
			PixelBuffer target = new(all.Width, all.Height, (PixelLayout)format)
			{
				Palette = entries,
				PaletteFlags = Palettes.DescribeFlags(entries),
				DpiX = source.DpiX,
				DpiY = source.DpiY,
			};
			Quantize(argb, target, entries, ditherType, alphaThresholdPercent);
			this.ReplaceRaster(target);
		}
		finally
		{
			argb.Release();
		}
	}

	private static void Quantize(PixelBuffer argb, PixelBuffer target, uint[] entries, DitherType dither, float alphaThresholdPercent)
	{
		int width = argb.Width;
		int height = argb.Height;
		int bits = ((int)target.Layout >> 8) & 0xFF;
		int transparent = Array.FindIndex(entries, e => (e >> 24) == 0);
		int threshold = (int)MathF.Round(MathCompat.Clamp(alphaThresholdPercent, 0F, 100F) * 255F / 100F);
		PaletteMapper mapper = new(Array.ConvertAll(entries, e => e | 0xFF000000u));
		int size = dither switch
		{
			DitherType.Ordered4x4 or DitherType.Spiral4x4 or DitherType.DualSpiral4x4 => 4,
			DitherType.Ordered8x8 or DitherType.Spiral8x8 or DitherType.DualSpiral8x8 => 8,
			DitherType.Ordered16x16 => 16,
			_ => 0,
		};

		// The spacing of the palette's levels: the amplitude of the ordered dither.
		float step = 255F / Math.Max(1F, MathF.Cbrt(entries.Length) - 1F);
		bool diffuse = dither == DitherType.ErrorDiffusion;
		float[] error = diffuse ? new float[(width + 2) * 3 * 2] : [];
		for (int y = 0; y < height; y++)
		{
			ReadOnlySpan<byte> row = argb.Row(y);
			Span<byte> output = target.Row(y);
			output.Clear();
			int current = (y & 1) * (width + 2) * 3;
			int next = ((y + 1) & 1) * (width + 2) * 3;
			if (diffuse)
			{
				error.AsSpan(next, (width + 2) * 3).Clear();
			}

			for (int x = 0; x < width; x++)
			{
				int i = x * 4;
				int index;
				if (row[i + 3] < threshold && transparent >= 0)
				{
					index = transparent;
				}
				else
				{
					float r = row[i + 2];
					float g = row[i + 1];
					float b = row[i];
					if (size > 0)
					{
						float offset = (((Bayer(x % size, y % size, size) + 0.5F) / (size * size)) - 0.5F) * step;
						r += offset;
						g += offset;
						b += offset;
					}
					else if (diffuse)
					{
						int e = current + ((x + 1) * 3);
						r += error[e + 2];
						g += error[e + 1];
						b += error[e];
					}

					uint color = 0xFF000000u | ((uint)ToByte(r) << 16) | ((uint)ToByte(g) << 8) | ToByte(b);
					index = mapper.Map(color);
					if (diffuse)
					{
						uint chosen = entries[index];
						Spread(error, current, next, x, b - (chosen & 0xFF), g - ((chosen >> 8) & 0xFF), r - ((chosen >> 16) & 0xFF));
					}
				}

				Write(output, x, bits, index);
			}
		}
	}

	private static void Spread(float[] error, int current, int next, int x, float eb, float eg, float er)
	{
		// Floyd-Steinberg: 7/16 right, 3/16 below left, 5/16 below, 1/16 below right (cells offset by one column).
		Add(error, current + ((x + 2) * 3), eb, eg, er, 7F / 16F);
		Add(error, next + (x * 3), eb, eg, er, 3F / 16F);
		Add(error, next + ((x + 1) * 3), eb, eg, er, 5F / 16F);
		Add(error, next + ((x + 2) * 3), eb, eg, er, 1F / 16F);
	}

	private static void Add(float[] error, int at, float eb, float eg, float er, float weight)
	{
		error[at] += eb * weight;
		error[at + 1] += eg * weight;
		error[at + 2] += er * weight;
	}

	private static byte ToByte(float value) => (byte)MathCompat.Clamp((int)MathF.Round(value), 0, 255);

	/// <summary>The value at (x, y) of the Bayer matrix of a power-of-two <paramref name="size"/> (0 to size² - 1).</summary>
	private static int Bayer(int x, int y, int size)
	{
		int value = 0;
		for (int bit = size >> 1; bit > 0; bit >>= 1)
		{
			int xb = (x & bit) != 0 ? 1 : 0;
			int yb = (y & bit) != 0 ? 1 : 0;
			value = (value << 2) | ((xb ^ yb) << 1) | yb;
		}

		return value;
	}

	private static void Write(Span<byte> row, int x, int bits, int index)
	{
		switch (bits)
		{
			case 1:
				row[x >> 3] |= (byte)((index & 1) << (7 - (x & 7)));
				break;
			case 4:
				row[x >> 1] |= (byte)((index & 0xF) << ((x & 1) == 0 ? 4 : 0));
				break;
			default:
				row[x] = (byte)index;
				break;
		}
	}
}
#endif
