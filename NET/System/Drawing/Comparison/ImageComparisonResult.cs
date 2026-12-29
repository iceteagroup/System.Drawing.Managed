// Copyright (c) Ice Tea Group LLC.

using System.Collections.Generic;
using System.Drawing.Engine.Pixels;
using System.Runtime.InteropServices;
using System.Text;

namespace System.Drawing.Comparison;

/// <summary>
/// What <see cref="ImageComparer.Compare(Image, Image, ImageComparerOptions?)"/> found.
/// </summary>
/// <remarks>
/// The result does not refer to the compared images, which can be changed or disposed. Color differences are those
/// that can be seen: a transparent pixel has no color, and a translucent one is judged on the background, black or
/// white, on which the images differ more.
/// </remarks>
public sealed class ImageComparisonResult
{
	/// <summary>The bit of a difference row for a pixel that counts as different; the low byte is the difference.</summary>
	internal const ushort Different = 0x200;

	/// <summary>The bit of a difference row for a pixel whose difference is harmless.</summary>
	internal const ushort Harmless = 0x100;

	private readonly ushort[]?[] rows;

	internal ImageComparisonResult(Size expectedSize, Size actualSize, ushort[]?[] rows, IReadOnlyList<ImageDifferenceRegion> regions)
	{
		this.ExpectedSize = expectedSize;
		this.ActualSize = actualSize;
		this.rows = rows;
		this.Regions = regions;
	}

	/// <summary>Gets the size of the expected image.</summary>
	public Size ExpectedSize { get; }

	/// <summary>Gets the size of the actual image.</summary>
	public Size ActualSize { get; }

	/// <summary>
	/// Gets a value indicating whether no pixel counts as different. Images of different sizes never match, unless
	/// <see cref="ImageComparerOptions.IgnoredAreas"/> covers what only one of them has.
	/// </summary>
	public bool IsMatch => this.DifferentPixels == 0;

	/// <summary>
	/// Gets the number of pixels compared: the area that at least one of the images covers, without the ignored areas.
	/// </summary>
	public long ComparedPixels { get; internal set; }

	/// <summary>
	/// Gets the number of pixels that count as different, including those that only one of the images has.
	/// </summary>
	public long DifferentPixels { get; internal set; }

	/// <summary>Gets <see cref="DifferentPixels"/> as a fraction of <see cref="ComparedPixels"/>, from 0 to 1.</summary>
	public double DifferentFraction => this.ComparedPixels == 0 ? 0 : (double)this.DifferentPixels / this.ComparedPixels;

	/// <summary>
	/// Gets the number of pixels that differ by more than <see cref="ImageComparerOptions.Tolerance"/> but do not count,
	/// because of <see cref="ImageComparerOptions.EdgeTolerance"/>.
	/// </summary>
	public long HarmlessPixels { get; internal set; }

	/// <summary>
	/// Gets the largest difference of a color channel of any pixel that both images have, from 0 to 255, tolerated and
	/// harmless differences included.
	/// </summary>
	public int MaxDifference { get; internal set; }

	/// <summary>
	/// Gets the mean difference of the color channels (red, green and blue) of the pixels that both images have, from 0 to
	/// 255, tolerated and harmless differences included.
	/// </summary>
	public double MeanDifference { get; internal set; }

	/// <summary>
	/// Gets the peak signal-to-noise ratio, in decibels, of the pixels that both images have:
	/// <see cref="double.PositiveInfinity"/> without a difference, over about 40 for differences that are hard to see.
	/// </summary>
	public double PeakSignalToNoiseRatio { get; internal set; }

	/// <summary>
	/// Gets the parts of the image that differ, the one with the most different pixels first. Different pixels within
	/// <see cref="ImageComparerOptions.RegionDistance"/> of each other are one region.
	/// </summary>
	public IReadOnlyList<ImageDifferenceRegion> Regions { get; }

	/// <summary>
	/// Creates a picture of the differences: the different pixels in red, the harmless ones in amber, and a blue frame
	/// around each region, so that a single pixel is easy to find.
	/// </summary>
	/// <param name="background">An image to show faded behind them, usually the expected one, or <see langword="null"/> for white.</param>
	/// <returns>A new bitmap, as large as both images together. The caller disposes it.</returns>
	public Bitmap CreateDifferenceImage(Image? background = null)
	{
		int width = Math.Max(this.ExpectedSize.Width, this.ActualSize.Width);
		int height = Math.Max(this.ExpectedSize.Height, this.ActualSize.Height);
		PixelBuffer? source = background?.Raster;
		PixelBuffer target = new(width, height, PixelLayout.Format32bppArgb);
		ParallelRows.For(0, height, width, y =>
		{
			Span<uint> row = MemoryMarshal.Cast<byte, uint>(target.Row(y)).Slice(0, width);
			row.Fill(0xFFFFFFFF);
			if (source != null && y < source.Height)
			{
				Span<uint> faded = row.Slice(0, Math.Min(width, source.Width));
				PixelConverter.ToPArgb(source.Layout, source.Row(y), 0, source.PaletteSpan, faded);
				for (int x = 0; x < faded.Length; x++)
				{
					// The pixel in gray on white, at a quarter of its strength.
					uint c = faded[x];
					uint gray = ((((c >> 16) & 0xFF) + ((c >> 8) & 0xFF) + (c & 0xFF)) / 3) + 255 - (c >> 24);
					uint light = 191 + (gray / 4);
					faded[x] = 0xFF000000 | (light << 16) | (light << 8) | light;
				}
			}

			if (this.rows[y] is { } marks)
			{
				for (int x = 0; x < marks.Length; x++)
				{
					if (marks[x] != 0)
					{
						row[x] = (marks[x] & Different) != 0 ? 0xFFFF0000 : 0xFFFFB000;
					}
				}
			}
		});

		foreach (ImageDifferenceRegion region in this.Regions)
		{
			DrawFrame(target, region.Bounds);
		}

		GC.KeepAlive(background);
		return new Bitmap(target);
	}

	/// <inheritdoc/>
	public override string ToString()
	{
		StringBuilder text = new();
		if (this.ExpectedSize != this.ActualSize)
		{
			text.Append(FormattableString.Invariant(
				$"The size is {this.ActualSize.Width} x {this.ActualSize.Height} instead of {this.ExpectedSize.Width} x {this.ExpectedSize.Height}. "));
		}

		if (this.IsMatch)
		{
			return text.Append("No pixel differs.").ToString();
		}

		text.Append(FormattableString.Invariant(
			$"{this.DifferentPixels} of {this.ComparedPixels} pixels differ ({this.DifferentFraction * 100:0.###} %)"));
		const int Listed = 5;
		for (int i = 0; i < this.Regions.Count && i < Listed; i++)
		{
			text.Append(i == 0 ? ": " : "; ").Append(this.Regions[i]);
		}

		if (this.Regions.Count > Listed)
		{
			text.Append(FormattableString.Invariant($"; and {this.Regions.Count - Listed} more regions"));
		}

		return text.Append('.').ToString();
	}

	/// <summary>Draws a frame of one pixel, three pixels away from <paramref name="bounds"/>, where the picture has room.</summary>
	private static void DrawFrame(PixelBuffer target, Rectangle bounds)
	{
		const uint Blue = 0xFF0060FF;
		int left = bounds.Left - 4, right = bounds.Right + 3, top = bounds.Top - 4, bottom = bounds.Bottom + 3;
		for (int y = Math.Max(top, 0); y <= Math.Min(bottom, target.Height - 1); y++)
		{
			Span<uint> row = MemoryMarshal.Cast<byte, uint>(target.Row(y));
			if (y == top || y == bottom)
			{
				int from = Math.Max(left, 0);
				row.Slice(from, Math.Min(right, target.Width - 1) - from + 1).Fill(Blue);
				continue;
			}

			if (left >= 0)
			{
				row[left] = Blue;
			}

			if (right < target.Width)
			{
				row[right] = Blue;
			}
		}
	}
}
