// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;

namespace DrawingCorpus;

/// <summary>
/// Small helpers shared by the case files.
/// </summary>
internal static class Util
{
	/// <summary>
	/// Converts an enum or name to an id segment (lower case, words joined by '-').
	/// </summary>
	/// <param name="value">The value.</param>
	/// <returns>The id segment.</returns>
	public static string Slug(object value)
	{
		string s = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "null";
		var b = new System.Text.StringBuilder();
		for (int i = 0; i < s.Length; i++)
		{
			char ch = s[i];
			if (char.IsUpper(ch) && i > 0 && (char.IsLower(s[i - 1]) || char.IsDigit(s[i - 1])))
			{
				b.Append('-');
			}

			b.Append(char.IsLetterOrDigit(ch) || ch == '.' ? char.ToLowerInvariant(ch) : '-');
		}

		return b.ToString().Trim('-').Replace("--", "-", StringComparison.Ordinal);
	}

	/// <summary>
	/// Formats a number for an id.
	/// </summary>
	/// <param name="value">The number.</param>
	/// <returns>The text (invariant, '.' kept).</returns>
	public static string N(double value) => value.ToString("0.##", CultureInfo.InvariantCulture).Replace('-', 'm');

	/// <summary>
	/// Returns all values of an enum, without duplicates (aliases), in numeric order.
	/// </summary>
	/// <typeparam name="T">The enum.</typeparam>
	/// <returns>The values.</returns>
	public static T[] Values<T>()
		where T : struct, Enum
		=> Enum.GetValues<T>().Distinct().ToArray();

	/// <summary>
	/// Creates a 20x10 test image: left half red, right half blue (the image probe's pattern).
	/// </summary>
	/// <returns>The bitmap.</returns>
	public static Bitmap RedBlue()
	{
		var bmp = new Bitmap(20, 10, PixelFormat.Format32bppArgb);
		for (int y = 0; y < 10; y++)
		{
			for (int x = 0; x < 20; x++)
			{
				bmp.SetPixel(x, y, x < 10 ? Color.Red : Color.Blue);
			}
		}

		return bmp;
	}

	/// <summary>
	/// Creates a deterministic colourful test image (gradient plus a checker and a diagonal), drawn with SetPixel only.
	/// </summary>
	/// <param name="w">The width.</param>
	/// <param name="h">The height.</param>
	/// <param name="alpha">Whether to vary alpha too.</param>
	/// <returns>The bitmap.</returns>
	public static Bitmap Pattern(int w, int h, bool alpha = false)
	{
		var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
		for (int y = 0; y < h; y++)
		{
			for (int x = 0; x < w; x++)
			{
				int r = x * 255 / Math.Max(1, w - 1);
				int g = y * 255 / Math.Max(1, h - 1);
				int b = ((x / 4) + (y / 4)) % 2 == 0 ? 220 : 40;
				if (x == y)
				{
					r = g = b = 0;
				}

				int a = alpha ? 255 - ((x + y) * 200 / Math.Max(1, w + h - 2)) : 255;
				bmp.SetPixel(x, y, Color.FromArgb(a, r, g, b));
			}
		}

		return bmp;
	}

	/// <summary>
	/// Creates a 1-pixel black/white checkerboard.
	/// </summary>
	/// <param name="w">The width.</param>
	/// <param name="h">The height.</param>
	/// <returns>The bitmap.</returns>
	public static Bitmap Checker(int w, int h)
	{
		var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
		for (int y = 0; y < h; y++)
		{
			for (int x = 0; x < w; x++)
			{
				bmp.SetPixel(x, y, ((x + y) & 1) == 0 ? Color.Black : Color.White);
			}
		}

		return bmp;
	}

	/// <summary>
	/// A five-pointed star (self-intersecting), centred in a 100x100 box.
	/// </summary>
	/// <param name="cx">The centre x.</param>
	/// <param name="cy">The centre y.</param>
	/// <param name="r">The radius.</param>
	/// <returns>The points.</returns>
	public static PointF[] Star(float cx = 50, float cy = 50, float r = 40)
	{
		var pts = new PointF[5];
		for (int i = 0; i < 5; i++)
		{
			double a = (-90 + (i * 144)) * Math.PI / 180;
			pts[i] = new PointF(cx + (float)(r * Math.Cos(a)), cy + (float)(r * Math.Sin(a)));
		}

		return pts;
	}

	/// <summary>
	/// Records the counts of painted (non-background) pixels and the bounding box of the ink on the canvas.
	/// </summary>
	/// <param name="c">The context.</param>
	/// <param name="key">The key prefix.</param>
	/// <param name="tolerance">The tolerance for the count and box.</param>
	public static void Ink(Corpus c, string key = "ink", double tolerance = 2)
	{
		Corpus.Flush(c.G);
		Bitmap bmp = c.Canvas;
		byte[] px = Corpus.ReadArgb(bmp);
		int count = 0, minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
		for (int y = 0; y < bmp.Height; y++)
		{
			for (int x = 0; x < bmp.Width; x++)
			{
				int i = ((y * bmp.Width) + x) * 4;
				if (px[i] < 128 || px[i + 1] < 128 || px[i + 2] < 128)
				{
					count++;
					minX = Math.Min(minX, x);
					minY = Math.Min(minY, y);
					maxX = Math.Max(maxX, x);
					maxY = Math.Max(maxY, y);
				}
			}
		}

		c.Record(key + ".count", count, Math.Max(tolerance, count * 0.05));
		if (count > 0)
		{
			c.Record(key + ".box", RectangleF.FromLTRB(minX, minY, maxX + 1, maxY + 1), tolerance);
		}
	}

	/// <summary>
	/// Records a path's points, types and bounds.
	/// </summary>
	/// <param name="c">The context.</param>
	/// <param name="key">The key prefix.</param>
	/// <param name="path">The path.</param>
	/// <param name="tolerance">The point tolerance.</param>
	public static void PathData(Corpus c, string key, GraphicsPath path, double tolerance = 0.01)
	{
		c.Record(key + ".count", path.PointCount);
		if (path.PointCount > 0)
		{
			c.Record(key + ".types", string.Join(",", path.PathTypes.Select(t => t.ToString("X2", CultureInfo.InvariantCulture))));
			c.Record(key + ".points", path.PathPoints, tolerance);
			c.Record(key + ".bounds", path.GetBounds(), tolerance);
		}

		c.Record(key + ".fillMode", path.FillMode);
	}

	/// <summary>
	/// Records a matrix's six elements.
	/// </summary>
	/// <param name="c">The context.</param>
	/// <param name="key">The key.</param>
	/// <param name="m">The matrix.</param>
	/// <param name="tolerance">The tolerance.</param>
	public static void MatrixData(Corpus c, string key, Matrix m, double tolerance = 1e-4)
	{
		float[] e = m.Elements;
		c.Record(key, e, tolerance);
	}

	/// <summary>
	/// Calls Graphics.TransformPoints(CoordinateSpace, CoordinateSpace, PointF[]) (late bound: missing from SDM 4.2).
	/// </summary>
	/// <param name="g">The graphics.</param>
	/// <param name="to">The destination space name.</param>
	/// <param name="from">The source space name.</param>
	/// <param name="points">The points, transformed in place.</param>
	public static void TransformPoints(Graphics g, string to, string from, PointF[] points)
		=> Dyn.Call(g, "TransformPoints", Dyn.Enum("System.Drawing.Drawing2D.CoordinateSpace", to), Dyn.Enum("System.Drawing.Drawing2D.CoordinateSpace", from), points);
}
