// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Pixels;
using System.Drawing.Engine.Raster;
using Xunit;

namespace System.Drawing.Engine.Tests.Raster;

/// <summary>
/// <see cref="Compositor.FillAxisRectangle"/> must give exactly the pixels of filling the rectangle's polygon.
/// </summary>
public class AxisRectangleTests
{
	public static IEnumerable<object[]> Modes() =>
		from mode in new[] { 0, 1, 2 } // aliased, box filter, exact area
		from center in new[] { 0f, 0.5f }
		from layout in new[] { (int)PixelLayout.Format32bppPArgb, (int)PixelLayout.Format32bppArgb, (int)PixelLayout.Format24bppRgb }
		select new object[] { mode, center, layout };

	[Theory]
	[MemberData(nameof(Modes))]
	public void MatchesPolygonFill(int mode, float center, int layoutValue)
	{
		PixelLayout layout = (PixelLayout)layoutValue;
		Random random = new Random(mode * 31 + (int)(center * 10) + (int)layout);
		bool antialias = mode != 0;
		bool box = mode == 1;
		int handled = 0;
		for (int i = 0; i < 400; i++)
		{
			// Integral, half and quarter positions, sub-pixel sizes, rectangles partly or wholly outside.
			double Coord(int range) => random.Next(4) switch
			{
				0 => random.Next(-4, range + 4),
				1 => random.Next(-4, range + 4) + 0.5,
				2 => random.Next(-4, range + 4) + (random.Next(8) / 8.0),
				_ => (random.NextDouble() * (range + 8)) - 4,
			};

			float x0 = (float)Coord(40), y0 = (float)Coord(30);
			float x1 = random.Next(5) == 0 ? x0 + (float)(random.NextDouble() * 1.5) : (float)Coord(40);
			float y1 = random.Next(5) == 0 ? y0 + (float)(random.NextDouble() * 1.5) : (float)Coord(30);
			if (mode == 2 && random.Next(4) != 0)
			{
				// The exact-area path handles rectangles on its pixel grid.
				float shift = 0.5f - center;
				(x0, y0, x1, y1) = (MathF.Round(x0) - shift, MathF.Round(y0) - shift, MathF.Round(x1) - shift, MathF.Round(y1) - shift);
			}

			uint argb = random.Next(3) switch { 0 => 0xFF2080C0u, 1 => 0x80C04020u, _ => 0x3399FF33u };
			bool copy = random.Next(4) == 0;
			bool clip = random.Next(3) == 0;
			Rectangle clipRect = new Rectangle(random.Next(0, 20), random.Next(0, 15), random.Next(5, 30), random.Next(5, 20));

			PixelBuffer expected = Canvas(layout), actual = Canvas(layout);
			Compositor ce = Setup(expected, box, copy, clip, clipRect);
			Compositor ca = Setup(actual, box, copy, clip, clipRect);
			ce.SetSource(argb);
			ca.SetSource(argb);
			Polylines figure = new Polylines();
			figure.BeginFigure();
			figure.Add(new PointF(x0, y0));
			figure.Add(new PointF(x1, y0));
			figure.Add(new PointF(x1, y1));
			figure.Add(new PointF(x0, y1));
			figure.EndFigure(true);
			ce.FillFigures(figure, FillRule.NonZero, antialias, center);
			if (ca.FillAxisRectangle(x0, y0, x1, y1, antialias, center))
			{
				handled++;
				Assert.True(expected.Span.SequenceEqual(actual.Span), $"rect ({x0}, {y0}) - ({x1}, {y1}) mode {mode} centre {center} copy {copy} clip {clip}");
			}
			else
			{
				Assert.True(mode == 2, "only the exact-area mode may refuse");
			}
		}

		Assert.True(handled > 250, $"handled {handled}");
	}

	private static PixelBuffer Canvas(PixelLayout layout)
	{
		PixelBuffer b = new PixelBuffer(40, 30, layout);
		new Random(5).NextBytes(b.Span);
		if (layout == PixelLayout.Format32bppPArgb)
		{
			// Valid premultiplied pixels.
			Span<uint> p = Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(b.Span);
			for (int i = 0; i < p.Length; i++)
			{
				p[i] = ColorMath.Premultiply(p[i]);
			}
		}

		return b;
	}

	private static Compositor Setup(PixelBuffer target, bool box, bool copy, bool clip, Rectangle clipRect)
	{
		return new Compositor(target)
		{
			BoxFilter = box,
			CompositingMode = copy ? CompositingMode.SourceCopy : CompositingMode.SourceOver,
			Clip = clip ? new RasterClip(ScanRegion.FromRectangle(clipRect)) : null,
		};
	}
}
