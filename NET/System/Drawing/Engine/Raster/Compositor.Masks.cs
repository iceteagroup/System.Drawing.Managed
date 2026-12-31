// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace System.Drawing.Engine.Raster;

/// <summary>Coverage masks (cached glyphs) blended in one call instead of one span per row.</summary>
internal sealed partial class Compositor
{
	private short[] maskRangeScratch = Array.Empty<short>();

	/// <summary>
	/// Blends the current source through a coverage mask whose top-left pixel lands on (<paramref name="x"/>,
	/// <paramref name="y"/>), through the clip: the same pixels as <see cref="BlendSpan"/> for every row.
	/// </summary>
	/// <param name="x">The device x coordinate of the mask's left column.</param>
	/// <param name="y">The device y coordinate of the mask's top row.</param>
	/// <param name="coverage">The coverage, <paramref name="width"/> bytes per row.</param>
	/// <param name="width">The mask width.</param>
	/// <param name="height">The mask height.</param>
	/// <param name="rowStart">The first non-zero column of every row.</param>
	/// <param name="rowEnd">The end of the non-zero columns of every row.</param>
	/// <param name="vectorStart">
	/// Optionally, the columns of every row widened to whole vectors of four pixels inside the mask (the added pixels
	/// have coverage 0), with <paramref name="vectorEnd"/>; computed here when empty.
	/// </param>
	/// <param name="vectorEnd">The ends of <paramref name="vectorStart"/>.</param>
	[MethodImpl(MethodImplOptions.AggressiveOptimization)]
	public void BlendMask(int x, int y, ReadOnlySpan<byte> coverage, int width, int height, ReadOnlySpan<short> rowStart, ReadOnlySpan<short> rowEnd, ReadOnlySpan<short> vectorStart = default, ReadOnlySpan<short> vectorEnd = default)
	{
		this.Prepare();
		if (this.Canvas is { } canvas)
		{
			this.CanvasMask(canvas, x, y, coverage, width, height);
			return;
		}

		PixelLayout layout = this.target.Layout;
		bool inside = x >= 0 && y >= this.originY && (long)x + width <= this.target.Width && (long)y + height <= this.windowBottom;
		if (inside && this.Clip != null)
		{
			// A glyph inside a rectangular clip is drawn as without a clip.
			inside = this.ClipIsBounds && this.Clip.Bounds.Contains(new Rectangle(x, y, width, height));
		}

		if (!inside || this.paint != null || this.gamma || this.copy
			|| layout is not (PixelLayout.Format32bppPArgb or PixelLayout.Format32bppArgb))
		{
			for (int row = 0; row < height; row++)
			{
				int s = rowStart[row], e = rowEnd[row];
				if (e > s)
				{
					this.ClipSpan(y + row, x + s, coverage.Slice((row * width) + s, e - s));
				}
			}

			return;
		}

		// A solid colour blended over premultiplied or straight pixels, as SpanCore does for one span.
		uint solid = this.solid;
		if (layout == PixelLayout.Format32bppPArgb)
		{
			int stride = this.target.Stride;
			Span<byte> pixels = this.target.Span.Slice(((y - this.originY) * stride) + (x * 4));
#if NET
			if (SimdMath.UseVector128)
			{
				// Rows widened to whole vectors of four pixels inside the mask: pixels of coverage 0 are left as
				// they are, and the vector loop leaves no scalar tail.
				if (vectorStart.Length < height || vectorEnd.Length < height)
				{
					// Tall masks use a grow-only instance scratch (start and end side by side) instead of two arrays per call.
					if (height > 256 && this.maskRangeScratch.Length < height * 2)
					{
						this.maskRangeScratch = new short[Math.Max(height * 2, this.maskRangeScratch.Length * 2)];
					}

					Span<short> start = height <= 256 ? stackalloc short[height] : this.maskRangeScratch.AsSpan(0, height);
					Span<short> end = height <= 256 ? stackalloc short[height] : this.maskRangeScratch.AsSpan(height, height);
					for (int row = 0; row < height; row++)
					{
						int s = rowStart[row], e = rowEnd[row];
						(start[row], end[row]) = e > s ? PixelMath.WidenToVectors(s, e, width) : ((short)0, (short)0);
					}

					PixelMath.SolidOverMask(pixels, stride, coverage, width, start, end, solid);
				}
				else
				{
					PixelMath.SolidOverMask(pixels, stride, coverage, width, vectorStart.Slice(0, height), vectorEnd.Slice(0, height), solid);
				}
			}
			else
#endif
			{
				PixelMath.SolidOverMask(pixels, stride, coverage, width, rowStart.Slice(0, height), rowEnd.Slice(0, height), solid);
			}

			return;
		}

		for (int row = 0; row < height; row++)
		{
			int s = rowStart[row], e = rowEnd[row];
			if (e <= s)
			{
				continue;
			}

			Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(this.TargetRow(y + row)).Slice(x + s, e - s);
			ReadOnlySpan<byte> c = coverage.Slice((row * width) + s, e - s);
			for (int i = 0; i < pixels.Length; i++)
			{
				uint v = c[i];
				if (v != 0)
				{
					pixels[i] = SolidOverStraight(pixels[i], v == 255 ? solid : PixelMath.Scale(solid, v));
				}
			}
		}
	}
}
