// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Raster;

/// <summary>
/// Glyph masks blended channel by channel: subpixel (ClearType) masks, the gamma of text blending and the enhanced
/// contrast of text (<see cref="Graphics.TextSubpixelOrder"/>, <see cref="Graphics.TextGamma"/>,
/// <see cref="Graphics.TextEnhancedContrast"/>).
/// </summary>
internal sealed partial class Compositor
{
	/// <summary>
	/// Blends the current solid source through a text mask whose top-left pixel lands on (<paramref name="x"/>,
	/// <paramref name="y"/>), through the clip: with <paramref name="channels"/> 3, each color channel of an opaque
	/// pixel through the coverage of its subpixel (red, green, blue from left to right, or blue first with
	/// <paramref name="bgr"/>); pixels that are not opaque through the grayscale coverage <paramref name="gray"/>. Each
	/// channel is blended with the <paramref name="gamma"/> of text (1: linear in the color values).
	/// </summary>
	/// <param name="x">The device x coordinate of the mask's left column.</param>
	/// <param name="y">The device y coordinate of the mask's top row.</param>
	/// <param name="coverage">The coverage, <paramref name="width"/> × <paramref name="channels"/> bytes per row.</param>
	/// <param name="channels">1 or 3 values per pixel.</param>
	/// <param name="gray">The grayscale coverage, <paramref name="width"/> bytes per row.</param>
	/// <param name="width">The mask width in pixels.</param>
	/// <param name="height">The mask height.</param>
	/// <param name="rowStart">The first non-zero column of every row.</param>
	/// <param name="rowEnd">The end of the non-zero columns of every row.</param>
	/// <param name="bgr">Whether the subpixels are blue, green, red from left to right.</param>
	/// <param name="gamma">The gamma of the blend (1 to 3).</param>
	/// <param name="contrast">The enhanced contrast of the coverage (<see cref="TextContrastTable"/>), or null.</param>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public void BlendTextMask(int x, int y, ReadOnlySpan<byte> coverage, int channels, ReadOnlySpan<byte> gray, int width, int height, ReadOnlySpan<short> rowStart, ReadOnlySpan<short> rowEnd, bool bgr, float gamma, byte[]? contrast = null)
	{
		this.Prepare();
		PixelLayout layout = this.target.Layout;
		if (this.paint != null || this.copy || layout is not (PixelLayout.Format32bppPArgb or PixelLayout.Format32bppArgb))
		{
			// Only a solid color over 32-bit pixels is blended by channel: the grayscale coverage, as before.
			this.BlendMask(x, y, gray, width, height, rowStart, rowEnd);
			return;
		}

		TextGammaTable? table = gamma > 1.0001F ? TextGammaTable.Get(gamma) : null;
		if (this.Canvas is { } any)
		{
			if (any is not PictureCanvas canvas || this.additive)
			{
				// Blurred and added glyphs have one coverage for all channels.
				this.CanvasMask(any, x, y, gray, width, height);
				return;
			}

			this.CanvasText(canvas, x, y, coverage, channels, gray, width, height, bgr, table, contrast);
			return;
		}

		uint source = this.solidStraight;
		int sa = (int)(source >> 24);
		RasterClip? clip = this.Clip;
		bool premultiplied = layout == PixelLayout.Format32bppPArgb;
		for (int row = 0; row < height; row++)
		{
			int py = y + row;
			int s = rowStart[row], e = rowEnd[row];
			if (e <= s || py < this.originY || py >= this.windowBottom)
			{
				continue;
			}

			int x0 = Math.Max(x + s, 0), x1 = Math.Min(x + e, this.target.Width);
			if (x0 >= x1)
			{
				continue;
			}

			Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(this.TargetRow(py));
			ReadOnlySpan<byte> cov = coverage.Slice(row * width * channels, width * channels);
			ReadOnlySpan<byte> grayRow = gray.Slice(row * width, width);
			if (clip == null)
			{
				BlendTextRun(pixels, x0, x1, x, cov, channels, grayRow, default, 0, source, sa, bgr, table, premultiplied, contrast);
				continue;
			}

			int band = clip.Region.FindBand(py, ref this.bandHint);
			if (band < 0)
			{
				continue;
			}

			ReadOnlySpan<int> intervals = clip.Region.Intervals(band);
			for (int i = 0; i < intervals.Length; i += 2)
			{
				if (intervals[i] >= x1)
				{
					break;
				}

				int a = Math.Max(x0, intervals[i]), b = Math.Min(x1, intervals[i + 1]);
				if (a >= b)
				{
					continue;
				}

				ReadOnlySpan<byte> mask = clip.Mask == null ? default : clip.Mask.Row(py, a, b - a);
				BlendTextRun(pixels, a, b, x, cov, channels, grayRow, mask, a, source, sa, bgr, table, premultiplied, contrast);
			}
		}
	}

	/// <summary>Blends the pixels <paramref name="from"/> to <paramref name="to"/> of a row.</summary>
	private static void BlendTextRun(Span<uint> pixels, int from, int to, int maskX, ReadOnlySpan<byte> cov, int channels, ReadOnlySpan<byte> gray, ReadOnlySpan<byte> clipMask, int clipX, uint source, int sa, bool bgr, TextGammaTable? table, bool premultiplied, byte[]? contrast)
	{
		int sr = (int)((source >> 16) & 0xFF), sg = (int)((source >> 8) & 0xFF), sb = (int)(source & 0xFF);
		for (int px = from; px < to; px++)
		{
			int m = px - maskX;
			int cr, cg, cb;
			if (channels == 3)
			{
				cr = cov[3 * m];
				cg = cov[(3 * m) + 1];
				cb = cov[(3 * m) + 2];
				if (bgr)
				{
					(cr, cb) = (cb, cr);
				}
			}
			else
			{
				cr = cg = cb = cov[m];
			}

			if (contrast is not null)
			{
				cr = contrast[cr];
				cg = contrast[cg];
				cb = contrast[cb];
			}

			if (!clipMask.IsEmpty)
			{
				int k = clipMask[px - clipX];
				cr = Mul(cr, k);
				cg = Mul(cg, k);
				cb = Mul(cb, k);
			}

			if ((cr | cg | cb) == 0)
			{
				continue;
			}

			uint d = pixels[px];
			int da = (int)(d >> 24);
			if (da != 255)
			{
				// Not opaque: no subpixels to blend into (as GDI's ClearType); the grayscale coverage, linearly.
				int c = channels == 3 ? gray[m] : cr;
				if (channels == 3 && contrast is not null)
				{
					c = contrast[c];
				}

				if (!clipMask.IsEmpty && channels == 3)
				{
					c = Mul(c, clipMask[px - clipX]);
				}

				if (c == 0)
				{
					continue;
				}

				uint scaled = PixelMath.Scale(PixelMath.Premultiply(source), (uint)c);
				pixels[px] = premultiplied ? scaled + PixelMath.Scale(d, 255 - (scaled >> 24)) : SolidOverStraight(d, scaled);
				continue;
			}

			int dr = (int)((d >> 16) & 0xFF), dg = (int)((d >> 8) & 0xFF), db = (int)(d & 0xFF);
			int r = Blend(dr, sr, Mul(cr, sa), table);
			int g = Blend(dg, sg, Mul(cg, sa), table);
			int b = Blend(db, sb, Mul(cb, sa), table);
			pixels[px] = 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | (uint)b;
		}
	}

	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int Mul(int a, int b) => ((a * b) + 127) / 255;

	/// <summary>Blends one channel: <paramref name="d"/> toward <paramref name="s"/> by <paramref name="a"/> / 255.</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static int Blend(int d, int s, int a, TextGammaTable? table)
	{
		if (a == 0)
		{
			return d;
		}

		if (table is null)
		{
			return d + ((((s - d) * a) + (s >= d ? 127 : -127)) / 255);
		}

		int encoded = ((table.Encode[d] * (255 - a)) + (table.Encode[s] * a) + 127) / 255;
		return table.Decode[encoded];
	}
}

/// <summary>
/// The coverage table of an enhanced contrast (<see cref="Graphics.TextEnhancedContrast"/>): <c>a (k + 1) / (a k + 1)</c>
/// with DirectWrite's reduction of <c>k</c> for light text colors.
/// </summary>
internal static class TextContrastTable
{
	private static ContrastTable? last;

	/// <summary>The effective contrast of <paramref name="contrast"/> for text of <paramref name="color"/>.</summary>
	/// <param name="contrast">The enhanced contrast (0 to 10).</param>
	/// <param name="color">The text color.</param>
	/// <returns>The contrast <c>k</c> applied to the coverage.</returns>
	public static float Effective(float contrast, Color color)
	{
		float luminance = ((0.30F * color.R) + (0.59F * color.G) + (0.11F * color.B)) / 255F;
		float c = Math.Min(Math.Max(4F * (0.75F - luminance), 0F), 1F);
		return contrast * c * c;
	}

	/// <summary>Returns the table of <paramref name="contrast"/> for <paramref name="color"/> (the last one is kept); null when it changes nothing.</summary>
	/// <param name="contrast">The enhanced contrast.</param>
	/// <param name="color">The text color.</param>
	/// <returns>The 256 boosted coverages, or null.</returns>
	public static byte[]? Get(float contrast, Color color)
	{
		float k = Effective(contrast, color);
		if (k <= 0.001F)
		{
			return null;
		}

		// One reference, read and written atomically: Graphics objects on other threads may replace it concurrently.
		ContrastTable? cached = Volatile.Read(ref last);
		if (cached is not null && cached.K == k)
		{
			return cached.Table;
		}

		byte[] table = new byte[256];
		for (int i = 0; i < 256; i++)
		{
			float a = i / 255F;
			table[i] = (byte)Math.Round(255F * a * (k + 1F) / ((a * k) + 1F));
		}

		Volatile.Write(ref last, new ContrastTable(k, table));
		return table;
	}

	private sealed record ContrastTable(float K, byte[] Table);
}

/// <summary>The tables of a text gamma: values to <c>v^(1/g)</c> (12 bits) and back.</summary>
internal sealed class TextGammaTable
{
	private const int Levels = 4096;
	private static TextGammaTable? last;

	private TextGammaTable(float gamma)
	{
		this.Gamma = gamma;
		this.Encode = new ushort[256];
		this.Decode = new byte[Levels];
		for (int i = 0; i < 256; i++)
		{
			this.Encode[i] = (ushort)Math.Round((Levels - 1) * Math.Pow(i / 255.0, 1.0 / gamma));
		}

		for (int i = 0; i < Levels; i++)
		{
			this.Decode[i] = (byte)Math.Round(255 * Math.Pow(i / (double)(Levels - 1), gamma));
		}
	}

	/// <summary>Gets the gamma.</summary>
	public float Gamma { get; }

	/// <summary>Gets the 12-bit encoded value of each 8-bit value.</summary>
	public ushort[] Encode { get; }

	/// <summary>Gets the 8-bit value of each 12-bit encoded value.</summary>
	public byte[] Decode { get; }

	/// <summary>Returns the tables of <paramref name="gamma"/> (the last one is kept).</summary>
	/// <param name="gamma">The gamma.</param>
	/// <returns>The tables.</returns>
	public static TextGammaTable Get(float gamma)
	{
		TextGammaTable? table = Volatile.Read(ref last);
		if (table is null || table.Gamma != gamma)
		{
			table = new TextGammaTable(gamma);
			Volatile.Write(ref last, table);
		}

		return table;
	}
}
