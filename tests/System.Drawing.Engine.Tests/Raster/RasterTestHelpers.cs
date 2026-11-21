// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Raster;
using Xunit;

namespace System.Drawing.Engine.Tests.Raster;

/// <summary>Collects coverage into a dense grid and checks the sink contract (order, no overlap, no zeros).</summary>
internal sealed class CoverageGrid : ICoverageSink
{
	private int lastY = int.MinValue;
	private int lastEnd = int.MinValue;

	public CoverageGrid(Rectangle bounds)
	{
		this.Bounds = bounds;
		this.Values = new byte[bounds.Width * bounds.Height];
	}

	public Rectangle Bounds { get; }

	public byte[] Values { get; }

	public int Calls { get; private set; }

	public byte this[int x, int y] => this.Values[((y - this.Bounds.Y) * this.Bounds.Width) + (x - this.Bounds.X)];

	public static CoverageGrid Rasterize(Polygon polygon, Rectangle bounds, bool antialias, float center)
	{
		var grid = new CoverageGrid(bounds);
		new Rasterizer().Rasterize(polygon, bounds, antialias, center, ref grid);
		return grid;
	}

	public void Span(int y, int x, ReadOnlySpan<byte> coverage)
	{
		Assert.True(coverage.Length > 0);
		Assert.NotEqual(0, coverage[0]);
		Assert.NotEqual(0, coverage[^1]);
		this.Check(y, x, coverage.Length);
		for (int i = 0; i < coverage.Length; i++)
		{
			this.Values[((y - this.Bounds.Y) * this.Bounds.Width) + (x + i - this.Bounds.X)] = coverage[i];
		}
	}

	public void Run(int y, int x, int length, byte coverage)
	{
		Assert.True(length > 0);
		Assert.NotEqual(0, coverage);
		this.Check(y, x, length);
		for (int i = 0; i < length; i++)
		{
			this.Values[((y - this.Bounds.Y) * this.Bounds.Width) + (x + i - this.Bounds.X)] = coverage;
		}
	}

	private void Check(int y, int x, int length)
	{
		this.Calls++;
		Assert.InRange(y, this.Bounds.Top, this.Bounds.Bottom - 1);
		Assert.InRange(x, this.Bounds.Left, this.Bounds.Right - length);
		Assert.True(y >= this.lastY, "rows must increase");
		if (y == this.lastY)
		{
			Assert.True(x >= this.lastEnd, "spans must not overlap and must increase");
		}

		this.lastY = y;
		this.lastEnd = x + length;
	}
}

/// <summary>Reference implementations computed per pixel, independently of the rasterizer.</summary>
internal static class RasterReference
{
	/// <summary>Exact area of a simple polygon inside the pixel square of (x, y) (Sutherland-Hodgman clipping).</summary>
	public static double PixelArea(PointF[] contour, int x, int y, double center)
	{
		double x0 = x + center - 0.5, y0 = y + center - 0.5, x1 = x0 + 1, y1 = y0 + 1;
		var poly = new List<(double X, double Y)>();
		foreach (PointF p in contour)
		{
			poly.Add((p.X, p.Y));
		}

		poly = Clip(poly, p => p.X >= x0, (a, b) => Lerp(a, b, (x0 - a.X) / (b.X - a.X)));
		poly = Clip(poly, p => p.X <= x1, (a, b) => Lerp(a, b, (x1 - a.X) / (b.X - a.X)));
		poly = Clip(poly, p => p.Y >= y0, (a, b) => Lerp(a, b, (y0 - a.Y) / (b.Y - a.Y)));
		poly = Clip(poly, p => p.Y <= y1, (a, b) => Lerp(a, b, (y1 - a.Y) / (b.Y - a.Y)));
		double area = 0;
		for (int i = 0; i < poly.Count; i++)
		{
			var a = poly[i];
			var b = poly[(i + 1) % poly.Count];
			area += (a.X * b.Y) - (b.X * a.Y);
		}

		return Math.Abs(area) / 2;
	}

	/// <summary>Winding number at a pixel centre with the aliased tie rules (crossings at x &lt;= centre count,
	/// edges are half-open in y).</summary>
	public static int Winding(IEnumerable<PointF[]> contours, double px, double py)
	{
		int w = 0;
		foreach (PointF[] c in contours)
		{
			for (int i = 0; i < c.Length; i++)
			{
				double ax = c[i].X, ay = c[i].Y, bx = c[(i + 1) % c.Length].X, by = c[(i + 1) % c.Length].Y;
				if (ay == by)
				{
					continue;
				}

				int dir = ay < by ? 1 : -1;
				if (ay > by)
				{
					(ax, ay, bx, by) = (bx, by, ax, ay);
				}

				if (py >= ay && py < by)
				{
					double x = ax + ((py - ay) * (bx - ax) / (by - ay));
					if (x <= px)
					{
						w += dir;
					}
				}
			}
		}

		return w;
	}

	public static bool Inside(Polygon polygon, int x, int y, double center)
	{
		int w = Winding(polygon.Contours, x + center, y + center);
		return polygon.FillRule == FillRule.NonZero ? w != 0 : (w & 1) != 0;
	}

	private static (double X, double Y) Lerp((double X, double Y) a, (double X, double Y) b, double t) => (a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t));

	private static List<(double X, double Y)> Clip(List<(double X, double Y)> poly, Func<(double X, double Y), bool> inside, Func<(double X, double Y), (double X, double Y), (double X, double Y)> cut)
	{
		var result = new List<(double X, double Y)>();
		for (int i = 0; i < poly.Count; i++)
		{
			var a = poly[i];
			var b = poly[(i + 1) % poly.Count];
			bool ia = inside(a), ib = inside(b);
			if (ia)
			{
				result.Add(a);
			}

			if (ia != ib)
			{
				result.Add(cut(a, b));
			}
		}

		return result;
	}
}

/// <summary>Builders for test polygons.</summary>
internal static class Shapes
{
	public static Polygon Of(FillRule rule, params PointF[][] contours)
	{
		var p = new Polygon(rule);
		p.Contours.AddRange(contours);
		return p;
	}

	public static PointF[] Rect(float x, float y, float w, float h) => new[] { new PointF(x, y), new PointF(x + w, y), new PointF(x + w, y + h), new PointF(x, y + h) };

	public static PointF[] Pts(params float[] xy)
	{
		var pts = new PointF[xy.Length / 2];
		for (int i = 0; i < pts.Length; i++)
		{
			pts[i] = new PointF(xy[2 * i], xy[(2 * i) + 1]);
		}

		return pts;
	}

	public static PointF[] Circle(float cx, float cy, float r, int segments)
	{
		var pts = new PointF[segments];
		for (int i = 0; i < segments; i++)
		{
			double a = 2 * Math.PI * i / segments;
			pts[i] = new PointF((float)(cx + (r * Math.Cos(a))), (float)(cy + (r * Math.Sin(a))));
		}

		return pts;
	}

	public static PointF[] Pentagram(float cx, float cy, float r)
	{
		var pts = new PointF[5];
		for (int i = 0; i < 5; i++)
		{
			double a = (-Math.PI / 2) + (i * 4 * Math.PI / 5);
			pts[i] = new PointF((float)(cx + (r * Math.Cos(a))), (float)(cy + (r * Math.Sin(a))));
		}

		return pts;
	}
}
