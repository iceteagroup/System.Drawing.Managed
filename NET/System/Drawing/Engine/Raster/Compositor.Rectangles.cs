// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NET
using System.Runtime.Intrinsics;
#endif

namespace System.Drawing.Engine.Raster;

/// <summary>
/// Axis-aligned rectangles straight to runs: the coverage the fill rasterizers would give the same rectangle as a
/// polygon, without building, sorting or sweeping edges.
/// </summary>
internal sealed partial class Compositor
{
	/// <summary>
	/// Fills the axis-aligned device rectangle with corners (<paramref name="x0"/>, <paramref name="y0"/>) and
	/// (<paramref name="x1"/>, <paramref name="y1"/>) (any order) with the current source, through the clip, exactly as
	/// <see cref="FillFigures"/> fills the rectangle's four corners (same coverage, same runs and spans).
	/// </summary>
	/// <param name="x0">The x coordinate of one corner.</param>
	/// <param name="y0">The y coordinate of one corner.</param>
	/// <param name="x1">The x coordinate of the opposite corner.</param>
	/// <param name="y1">The y coordinate of the opposite corner.</param>
	/// <param name="antialias">Whether to antialias (box filter or exact area, see <see cref="BoxFilter"/>).</param>
	/// <param name="pixelCenter">0 or 0.5, see <see cref="RasterSettings.PixelCenter"/>.</param>
	/// <returns>
	/// False when the rectangle is not handled here (non-finite corners, or exact-area antialiasing with edges off the
	/// pixel grid): nothing was drawn and the caller fills it as a polygon.
	/// </returns>
	public bool FillAxisRectangle(double x0, double y0, double x1, double y1, bool antialias, float pixelCenter)
	{
		if (!MathCompat.IsFinite(x0) || !MathCompat.IsFinite(y0) || !MathCompat.IsFinite(x1) || !MathCompat.IsFinite(y1))
		{
			return false;
		}

		double left = Math.Min(x0, x1), right = Math.Max(x0, x1), top = Math.Min(y0, y1), bottom = Math.Max(y0, y1);
		if (antialias && !this.BoxFilter)
		{
			// Exact area: only rectangles on the pixel grid (coverage 0 or 1) are handled here.
			double shift = 0.5 - pixelCenter;
			left += shift;
			right += shift;
			top += shift;
			bottom += shift;
			if (left != Math.Floor(left) || right != Math.Floor(right) || top != Math.Floor(top) || bottom != Math.Floor(bottom))
			{
				return false;
			}
		}

		this.Prepare();
		if (left == right || top == bottom)
		{
			return true;
		}

		// The raster bounds of the rasterizers: the target and the clip bounds, limited to the coordinate range.
		Rectangle d = this.DrawBounds();
		long bl = Math.Max(d.Left, -Rasterizer.MaxCoordinate), bt = Math.Max(d.Top, -Rasterizer.MaxCoordinate);
		long br = Math.Min((long)d.Left + d.Width, Rasterizer.MaxCoordinate), bb = Math.Min((long)d.Top + d.Height, Rasterizer.MaxCoordinate);
		if (d.Width <= 0 || d.Height <= 0 || bl >= br || bt >= bb)
		{
			return true;
		}

		if (antialias && this.BoxFilter)
		{
			this.FillBoxRectangle(left, top, right, bottom, (int)bl, (int)bt, (int)br, (int)bb, pixelCenter);
			return true;
		}

		// Aliased: pixels whose centre (x + c, y + c) lies in [left, right) × [top, bottom); exact area on the grid:
		// pixels [left, right) × [top, bottom) after the shift. Both are full runs of coverage 255.
		double c = antialias ? 0 : pixelCenter;
		long cl = Math.Max(bl, (long)MathCompat.Clamp(Math.Ceiling(left - c), long.MinValue / 2, long.MaxValue / 2));
		long cr = Math.Min(br, (long)MathCompat.Clamp(Math.Ceiling(right - c), long.MinValue / 2, long.MaxValue / 2));
		long rt = Math.Max(bt, (long)MathCompat.Clamp(Math.Ceiling(top - c), long.MinValue / 2, long.MaxValue / 2));
		long rb = Math.Min(bb, (long)MathCompat.Clamp(Math.Ceiling(bottom - c), long.MinValue / 2, long.MaxValue / 2));
		if (rt < rb && cl < cr)
		{
			if (this.Canvas is { } canvas)
			{
				this.FillCanvas(canvas, (int)cl, (int)rt, (int)(cr - cl), (int)(rb - rt));
				return true;
			}

			this.RunRows((int)rt, (int)rb, (int)cl, (int)(cr - cl), 255);
		}

		return true;
	}

	/// <summary>
	/// The 8 × 4 box filter of <see cref="SupersampleRasterizer"/> for a rectangle: the samples inside are the product
	/// of the sub-rows and sub-columns inside, and the runs and spans are those its row emitter produces.
	/// </summary>
	private void FillBoxRectangle(double left, double top, double right, double bottom, int bl, int bt, int br, int bb, float pixelCenter)
	{
		const int SubColumns = SupersampleRasterizer.SubColumns;
		const int SubRows = SupersampleRasterizer.SubRows;

		// Sub-columns relative to the bounds (as the rasterizer computes them): g inside when left <= sample < right.
		double origin = bl + (double)pixelCenter - 0.5;
		long limit = (long)(br - bl) * SubColumns;
		long ga = (long)MathCompat.Clamp(Math.Ceiling((left - origin) * SubColumns), -1, limit + 1);
		long gb = (long)MathCompat.Clamp(Math.Ceiling((right - origin) * SubColumns), -1, limit + 1);
		ga = Math.Max(ga, 0);
		gb = Math.Min(gb, limit);
		if (ga >= gb)
		{
			return;
		}

		int pa = (int)(ga / SubColumns), pb = (int)((gb - 1) / SubColumns);
		int countA = pa == pb ? (int)(gb - ga) : (int)(((long)(pa + 1) * SubColumns) - ga);
		int countB = (int)(gb - ((long)pb * SubColumns));

		// Rows that can hold samples inside, as in the rasterizer's sweep.
		long firstRow = Math.Max(bt, (long)MathCompat.Clamp(Math.Floor(top - pixelCenter + 0.5), long.MinValue / 2, long.MaxValue / 2) - 1);
		long lastRow = Math.Min(bb - 1, (long)MathCompat.Clamp(Math.Ceiling(bottom - pixelCenter + 0.5), long.MinValue / 2, long.MaxValue / 2) + 1);
		Span<byte> pair = stackalloc byte[3];

		// An opaque solid source at full coverage gives the same pixels through spans and runs (in every layout and
		// compositing mode; a translucent SourceCopy does not: runs write it straight), so rows whose edge
		// pixels are fully covered too are one run.
		bool wholeRows = countA == SubColumns && countB == SubColumns && this.paint == null && this.opaque;
		int fullStart = -1;
		int fullEnd = -1;

		// The sample rows rise with the row, so the rows with all four sub-rows inside are one range: found from both
		// ends, it is not tested sub-row by sub-row.
		long fullFirst = firstRow, fullLast = lastRow;
		while (fullFirst <= lastRow && SubRowsInside(fullFirst, top, bottom, pixelCenter) != SubRows)
		{
			fullFirst++;
		}

		while (fullLast >= fullFirst && SubRowsInside(fullLast, top, bottom, pixelCenter) != SubRows)
		{
			fullLast--;
		}

		if (this.Canvas is { } canvas)
		{
			this.FillCanvasBox(canvas, bl + pa, bl + pb, countA, countB, (int)fullFirst, (int)fullLast, firstRow, lastRow, top, bottom, pixelCenter);
			return;
		}

		for (long row = firstRow; row <= lastRow; row++)
		{
			int rows = row >= fullFirst && row <= fullLast ? SubRows : SubRowsInside(row, top, bottom, pixelCenter);
			if (rows == 0)
			{
				continue;
			}

			if (row == fullFirst && wholeRows && pb > pa + 2)
			{
				// Every full row is one run of the whole width: written together below.
				fullStart = (int)fullFirst;
				fullEnd = (int)fullLast + 1;
				row = fullLast;
				continue;
			}

			int y = (int)row;
			if (pa == pb)
			{
				this.ClipRun(y, bl + pa, 1, BoxCoverage(rows * countA));
				continue;
			}

			byte va = BoxCoverage(rows * countA), vb = BoxCoverage(rows * countB), vf = BoxCoverage(rows * SubColumns);
			if (pb == pa + 1)
			{
				pair[0] = va;
				pair[1] = vb;
				this.ClipSpan(y, bl + pa, pair.Slice(0, 2));
			}
			else if (pb == pa + 2)
			{
				pair[0] = va;
				pair[1] = vf;
				pair[2] = vb;
				this.ClipSpan(y, bl + pa, pair);
			}
			else if (rows == SubRows && wholeRows)
			{
				// Full rows with full edge pixels: written with the interiors below.
				if (fullStart < 0)
				{
					fullStart = y;
				}

				fullEnd = y + 1;
			}
			else
			{
				pair[0] = va;
				pair[1] = vf;
				this.ClipSpan(y, bl + pa, pair.Slice(0, 2));
				if (rows == SubRows)
				{
					// Full rows: their interiors are blended together below (distinct pixels, order irrelevant).
					if (fullStart < 0)
					{
						fullStart = y;
					}

					fullEnd = y + 1;
				}
				else
				{
					this.ClipRun(y, bl + pa + 2, pb - pa - 2, vf);
				}

				this.ClipRun(y, bl + pb, 1, vb);
			}
		}

		if (fullStart >= 0)
		{
			if (wholeRows)
			{
				this.RunRows(fullStart, fullEnd, bl + pa, pb - pa + 1, 255);
			}
			else
			{
				this.RunRows(fullStart, fullEnd, bl + pa + 2, pb - pa - 2, 255);
			}
		}
	}

	/// <summary>Counts the sample rows of pixel row <paramref name="row"/> inside [<paramref name="top"/>, <paramref name="bottom"/>).</summary>
	private static int SubRowsInside(long row, double top, double bottom, float pixelCenter)
	{
		int rows = 0;
		for (int k = 0; k < SupersampleRasterizer.SubRows; k++)
		{
			double sy = row + (double)pixelCenter - 0.5 + ((double)k / SupersampleRasterizer.SubRows);
			if (top <= sy && sy < bottom)
			{
				rows++;
			}
		}

		return rows;
	}

	/// <summary>
	/// Blends the same run into rows <paramref name="y0"/> to <paramref name="y1"/> (exclusive), which lie inside
	/// <see cref="DrawBounds"/>: without a clip or with a rectangular one, an opaque solid fill writes the rows directly
	/// and other sources skip the clip; anything else goes through <see cref="ClipRun"/> row by row.
	/// </summary>
	private void RunRows(int y0, int y1, int x, int length, byte coverage)
	{
		PixelLayout layout = this.target.Layout;
		bool whole = this.ClipIsBounds;
		if (whole && coverage == 255 && this.paint == null && (this.opaque || (this.copy && !this.gamma))
			&& layout is PixelLayout.Format32bppPArgb or PixelLayout.Format32bppArgb or PixelLayout.Format32bppRgb
			&& x >= 0 && length > 0 && x + length <= this.target.Width && y0 >= this.originY && y1 <= this.windowBottom)
		{
			// The value FillSolid writes for the layout.
			uint value = layout switch
			{
				PixelLayout.Format32bppPArgb => this.solid,
				PixelLayout.Format32bppArgb => this.solidStraight,
				_ => this.solid | 0xFF000000u,
			};
			Span<byte> data = this.target.Span;
			int stride = this.target.Stride;
			_ = data.Slice(((y0 - this.originY) * stride) + (x * 4), ((y1 - y0 - 1) * stride) + (length * 4));
			ref byte first = ref Unsafe.Add(ref MemoryMarshal.GetReference(data), ((y0 - this.originY) * stride) + (x * 4));
			if (stride == length * 4 && y1 - y0 > 1)
			{
				// Whole rows of a buffer without padding: one stretch of memory.
				long pixels = (long)length * (y1 - y0);
				if (pixels <= int.MaxValue)
				{
					FillStretch(MemoryMarshal.Cast<byte, uint>(data.Slice((y0 - this.originY) * stride, (int)pixels * 4)), value);
					return;
				}
			}

			for (int y = y0; y < y1; y++, first = ref Unsafe.Add(ref first, stride))
			{
				FillPixels(ref Unsafe.As<byte, uint>(ref first), length, value);
			}

			return;
		}

		if (whole)
		{
			for (int y = y0; y < y1; y++)
			{
				this.RunCore(y, x, length, coverage);
			}

			return;
		}

		for (int y = y0; y < y1; y++)
		{
			this.ClipRun(y, x, length, coverage);
		}
	}

	/// <summary>
	/// Fills many rows at once. Optimized from the first call on: the runtime can use a slow, instrumented version of
	/// <see cref="Span{T}.Fill"/> for the first half second of a process.
	/// </summary>
	[MethodImpl(MethodImplOptions.AggressiveOptimization | MethodImplOptions.NoInlining)]
	private static void FillStretch(Span<uint> pixels, uint value)
	{
#if NET
		ref uint start = ref MemoryMarshal.GetReference(pixels);
		nuint i = 0, length = (nuint)pixels.Length;
		if (Vector256.IsHardwareAccelerated && length >= 32)
		{
			Vector256<uint> v = Vector256.Create(value);
			for (; i <= length - 32; i += 32)
			{
				v.StoreUnsafe(ref start, i);
				v.StoreUnsafe(ref start, i + 8);
				v.StoreUnsafe(ref start, i + 16);
				v.StoreUnsafe(ref start, i + 24);
			}
		}
		else if (Vector128.IsHardwareAccelerated && length >= 16)
		{
			Vector128<uint> v = Vector128.Create(value);
			for (; i <= length - 16; i += 16)
			{
				v.StoreUnsafe(ref start, i);
				v.StoreUnsafe(ref start, i + 4);
				v.StoreUnsafe(ref start, i + 8);
				v.StoreUnsafe(ref start, i + 12);
			}
		}

		for (; i < length; i++)
		{
			Unsafe.Add(ref start, i) = value;
		}
#else
		pixels.Fill(value);
#endif
	}

	/// <summary>Writes <paramref name="value"/> into <paramref name="length"/> pixels (the last vector may overlap the previous one).</summary>
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static void FillPixels(ref uint start, int length, uint value)
	{
#if NET
		if (SimdMath.UseVector256 && length >= 8)
		{
			Vector256<uint> v = Vector256.Create(value);
			int i = 0;
			for (; i < length - 8; i += 8)
			{
				v.StoreUnsafe(ref start, (nuint)i);
			}

			v.StoreUnsafe(ref start, (nuint)(length - 8));
		}
		else if (SimdMath.UseVector128Basic && length >= 4)
		{
			Vector128<uint> v = Vector128.Create(value);
			int i = 0;
			for (; i < length - 4; i += 4)
			{
				v.StoreUnsafe(ref start, (nuint)i);
			}

			v.StoreUnsafe(ref start, (nuint)(length - 4));
		}
		else
#endif
		{
			// Two pixels per 64-bit store (the scalar path: Mono without accelerated vectors, as its plain AOT code).
			ulong pair = ((ulong)value << 32) | value;
			int i = 0;
			for (; i + 2 <= length; i += 2)
			{
				Unsafe.WriteUnaligned(ref Unsafe.As<uint, byte>(ref Unsafe.Add(ref start, i)), pair);
			}

			if (i < length)
			{
				Unsafe.Add(ref start, i) = value;
			}
		}
	}

	private static byte BoxCoverage(int samples)
	{
		const int Samples = SupersampleRasterizer.SubColumns * SupersampleRasterizer.SubRows;
		return (byte)(((samples * 255) + (Samples / 2)) / Samples);
	}
}
