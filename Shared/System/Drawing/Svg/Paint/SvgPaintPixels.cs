// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Pixels;
using System.Drawing.Svg.Filters;

namespace System.Drawing.Svg.Paint;

/// <summary>
/// Pixel helpers shared by the paint servers.
/// </summary>
internal static class SvgPaintPixels
{
	/// <summary>Areas at least this large may be evaluated in parallel over rows (see <see cref="ParallelRows"/>).</summary>
	public const int ParallelThreshold = 256 * 256;

	/// <summary>Returns a buffer of <paramref name="size"/> filled with <paramref name="color"/> times <paramref name="opacity"/>, premultiplied.</summary>
	public static SvgPixelBuffer Solid(Size size, Color color, float opacity)
	{
		var buffer = new SvgPixelBuffer(Math.Max(0, size.Width), Math.Max(0, size.Height));
		float a = color.A / 255f * Math.Min(1f, Math.Max(0f, opacity));
		float r = color.R / 255f * a;
		float g = color.G / 255f * a;
		float b = color.B / 255f * a;
		float[] data = buffer.Data;
		for (int o = 0; o < data.Length; o += 4)
		{
			data[o] = r;
			data[o + 1] = g;
			data[o + 2] = b;
			data[o + 3] = a;
		}

		return buffer;
	}

	/// <summary>
	/// Runs <paramref name="row"/> for every row. Large areas run in parallel when the process is otherwise idle (see
	/// <see cref="ParallelRows"/>); every row writes only its own pixels, so the result is the same either way.
	/// </summary>
	public static void ForRows(int height, int width, Action<int> row)
	{
		if ((long)height * width >= ParallelThreshold)
		{
			ParallelRows.For(0, height, width, row);
		}
		else
		{
			for (int y = 0; y < height; y++)
			{
				row(y);
			}
		}
	}
}
