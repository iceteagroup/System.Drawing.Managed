// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace DrawingCorpus.Cases;

/// <summary>
/// Graphics fills: rectangles, ellipses, pies, polygons, closed curves, smoothing, pixel offset and compositing.
/// </summary>
internal static class Fills
{
	/// <summary>
	/// Registers the cases.
	/// </summary>
	/// <param name="list">The list.</param>
	public static void Register(CaseList list)
	{
		list.Add("fills/rect-int", 40, 30, g => g.FillRectangle(Brushes.Red, 5, 5, 20, 10));
		list.Add("fills/rect-float-half", 40, 30, g => g.FillRectangle(Brushes.Red, 5.5f, 5.5f, 20f, 10f));
		list.Add("fills/rect-float-quarter", 40, 30, g => g.FillRectangle(Brushes.Red, 5.25f, 5.75f, 20.5f, 10.25f));
		list.Add("fills/rect-negative-size", 40, 30, g => g.FillRectangle(Brushes.Red, 25, 15, -20, -10));
		list.Add("fills/rect-zero-size", 40, 30, g => { g.FillRectangle(Brushes.Red, 5, 5, 0, 10); g.FillRectangle(Brushes.Red, 15, 5, 10, 0); });
		list.Add("fills/rect-offcanvas", 40, 30, g => g.FillRectangle(Brushes.Red, -10, -10, 30, 25));
		list.Add("fills/rect-huge", 40, 30, g => g.FillRectangle(Brushes.Red, -100000, -100000, 200000, 200000));
		list.Add("fills/rect-subpixel", 40, 30, g => g.FillRectangle(Brushes.Black, 10.2f, 10.2f, 0.5f, 0.5f));
		list.Add("fills/rects-array", 60, 40, g => g.FillRectangles(Brushes.Navy, new[] { new RectangleF(2, 2, 10, 10), new RectangleF(20, 5, 15, 25), new RectangleF(40, 30, 18, 8) }));
		list.Add("fills/rect-alpha-overlap", 60, 40, g =>
		{
			using var a = new SolidBrush(Color.FromArgb(128, 255, 0, 0));
			using var b = new SolidBrush(Color.FromArgb(128, 0, 0, 255));
			g.FillRectangle(a, 5, 5, 30, 20);
			g.FillRectangle(b, 20, 15, 30, 20);
		});
		list.Add("fills/rect-alpha-on-transparent", 60, 40, c =>
		{
			using var a = new SolidBrush(Color.FromArgb(128, 255, 0, 0));
			c.G.Clear(Color.Transparent);
			c.G.FillRectangle(a, 5, 5, 30, 20);
			c.G.FillRectangle(a, 20, 15, 30, 20);
			c.Pixel("single", 10, 10);
			c.Pixel("double", 25, 20);
		});

		foreach (SmoothingMode sm in new[] { SmoothingMode.None, SmoothingMode.AntiAlias, SmoothingMode.HighQuality, SmoothingMode.HighSpeed })
		{
			string s = Util.Slug(sm);
			list.Add($"fills/ellipse-{s}", 60, 50, g => { g.SmoothingMode = sm; g.FillEllipse(Brushes.DarkGreen, 5, 5, 50, 40); });
			list.Add($"fills/ellipse-small-{s}", 30, 30, g => { g.SmoothingMode = sm; g.FillEllipse(Brushes.Black, 3, 3, 3, 3); g.FillEllipse(Brushes.Black, 10, 10, 5, 4); g.FillEllipse(Brushes.Black, 18, 18, 1.5f, 1.5f); });
			list.Add($"fills/polygon-triangle-{s}", 60, 50, g => { g.SmoothingMode = sm; g.FillPolygon(Brushes.Purple, new PointF[] { new(5, 45), new(30, 3), new(55, 40) }); });
			list.Add($"fills/rect-fractional-{s}", 40, 30, g => { g.SmoothingMode = sm; g.FillRectangle(Brushes.Black, 5.3f, 5.6f, 20.4f, 10.2f); });
			list.Add($"fills/pie-{s}", 60, 60, g => { g.SmoothingMode = sm; g.FillPie(Brushes.Orange, 5, 5, 50, 50, 30, 120); });
		}

		foreach (PixelOffsetMode pom in new[] { PixelOffsetMode.Default, PixelOffsetMode.HighSpeed, PixelOffsetMode.HighQuality, PixelOffsetMode.None, PixelOffsetMode.Half })
		{
			string s = Util.Slug(pom);
			list.Add($"fills/pixeloffset-rect-{s}", 30, 30, g => { g.PixelOffsetMode = pom; g.FillRectangle(Brushes.Black, 5, 5, 10, 10); g.FillRectangle(Brushes.Black, 18.5f, 5.5f, 8, 8); });
			list.Add($"fills/pixeloffset-rect-aa-{s}", 30, 30, g => { g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = pom; g.FillRectangle(Brushes.Black, 5, 5, 10, 10); g.FillRectangle(Brushes.Black, 18.5f, 5.5f, 8, 8); });
			list.Add($"fills/pixeloffset-ellipse-aa-{s}", 40, 40, g => { g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = pom; g.FillEllipse(Brushes.Black, 5, 5, 30, 30); });
		}

		float[][] pies = { new[] { 0f, 90f }, new[] { 45f, 270f }, new[] { -30f, 60f }, new[] { 0f, 360f }, new[] { 90f, -120f }, new[] { 10f, 400f }, new[] { 0f, 0.5f }, new[] { 200f, 1f } };
		foreach (float[] p in pies)
		{
			list.Add($"fills/pie-{Util.N(p[0])}-{Util.N(p[1])}", 60, 60, g => g.FillPie(Brushes.Teal, 5, 5, 50, 50, p[0], p[1]));
		}

		list.Add("fills/pie-ellipse-nonsquare", 80, 50, g => g.FillPie(Brushes.Teal, 5, 5, 70, 40, 30, 100));
		list.Add("fills/ellipse-nonsquare-thin", 80, 40, g => { g.FillEllipse(Brushes.Black, 5, 5, 70, 4); g.FillEllipse(Brushes.Black, 5, 15, 2, 20); });
		list.Add("fills/ellipse-negative", 60, 50, g => g.FillEllipse(Brushes.Black, 55, 45, -50, -40));

		foreach (FillMode fm in Util.Values<FillMode>())
		{
			string s = Util.Slug(fm);
			list.Add($"fills/polygon-star-{s}", 100, 100, (Graphics g) => Dyn.Call(g, "FillPolygon", Brushes.Black, Util.Star(), fm));
			list.Add($"fills/polygon-star-aa-{s}", 100, 100, (Graphics g) => { g.SmoothingMode = SmoothingMode.AntiAlias; Dyn.Call(g, "FillPolygon", Brushes.Black, Util.Star(), fm); });
			list.Add($"fills/closedcurve-{s}", 100, 100, g => g.FillClosedCurve(Brushes.Black, Util.Star(), fm));
			list.Add($"fills/closedcurve-tension-0-{s}", 100, 100, g => g.FillClosedCurve(Brushes.Black, Util.Star(), fm, 0f));
			list.Add($"fills/closedcurve-tension-1.5-{s}", 100, 100, g => g.FillClosedCurve(Brushes.Black, Util.Star(), fm, 1.5f));
			list.Add($"fills/path-rings-{s}", 100, 100, g =>
			{
				using var path = new GraphicsPath(fm);
				path.AddEllipse(10, 10, 80, 80);
				path.AddEllipse(25, 25, 50, 50);
				path.AddRectangle(new RectangleF(40, 40, 20, 20));
				g.FillPath(Brushes.Black, path);
			});
		}

		list.Add("fills/polygon-degenerate", 40, 40, g =>
		{
			g.FillPolygon(Brushes.Black, new PointF[] { new(5, 5), new(30, 5) });
			g.FillPolygon(Brushes.Black, new PointF[] { new(5, 15), new(30, 15), new(30, 15) });
			g.FillPolygon(Brushes.Black, new PointF[] { new(5, 25), new(30, 25), new(17, 25.5f) });
		});
		list.Add("fills/polygon-collinear-thin", 40, 40, g => g.FillPolygon(Brushes.Black, new PointF[] { new(5, 5), new(35, 35), new(5, 5.8f) }));
		list.Add("fills/polygon-concave", 60, 60, g => g.FillPolygon(Brushes.Black, new PointF[] { new(5, 5), new(55, 5), new(30, 30), new(55, 55), new(5, 55) }));
		list.Add("fills/polygon-int-points", 40, 40, g => g.FillPolygon(Brushes.Black, new Point[] { new(5, 5), new(35, 10), new(20, 35) }));

		foreach (CompositingMode cm in Util.Values<CompositingMode>())
		{
			string s = Util.Slug(cm);
			list.Add($"fills/compositing-{s}", 60, 40, c =>
			{
				Graphics g = c.G;
				g.FillRectangle(Brushes.Blue, 5, 5, 30, 30);
				g.CompositingMode = cm;
				using var b = new SolidBrush(Color.FromArgb(128, 255, 0, 0));
				g.FillRectangle(b, 20, 10, 35, 20);
				c.Pixel("over-blue", 25, 20);
				c.Pixel("over-white", 45, 20);
			});
			list.Add($"fills/compositing-{s}-transparent-canvas", 60, 40, c =>
			{
				Graphics g = c.G;
				g.Clear(Color.Transparent);
				using var a = new SolidBrush(Color.FromArgb(100, 0, 0, 255));
				g.FillRectangle(a, 5, 5, 30, 30);
				g.CompositingMode = cm;
				using var b = new SolidBrush(Color.FromArgb(128, 255, 0, 0));
				g.FillRectangle(b, 20, 10, 35, 20);
				c.Pixel("over-blue", 25, 20);
				c.Pixel("over-none", 45, 20);
			});
		}

		foreach (CompositingQuality cq in new[] { CompositingQuality.Default, CompositingQuality.HighSpeed, CompositingQuality.HighQuality, CompositingQuality.GammaCorrected, CompositingQuality.AssumeLinear })
		{
			list.Add($"fills/compositing-quality-{Util.Slug(cq)}", 60, 40, c =>
			{
				Graphics g = c.G;
				g.CompositingQuality = cq;
				g.FillRectangle(Brushes.Blue, 5, 5, 30, 30);
				using var b = new SolidBrush(Color.FromArgb(128, 255, 255, 0));
				g.FillRectangle(b, 20, 10, 35, 20);
				c.Pixel("over-blue", 25, 20);
				c.Pixel("over-white", 45, 20);
			});
		}

		list.Add("fills/clear-alpha", 30, 30, c =>
		{
			c.G.Clear(Color.FromArgb(100, 10, 200, 30));
			c.Pixel("p", 5, 5, 0);
		});
		list.Add("fills/clear-then-fill-alpha", 30, 30, c =>
		{
			c.G.Clear(Color.FromArgb(100, 10, 200, 30));
			using var b = new SolidBrush(Color.FromArgb(100, 200, 0, 0));
			c.G.FillRectangle(b, 0, 0, 15, 30);
			c.Pixel("p", 5, 5);
		});
		list.Add("fills/region-rect", 40, 40, g => { using var r = new Region(new Rectangle(5, 5, 20, 20)); r.Union(new Rectangle(15, 15, 20, 20)); g.FillRegion(Brushes.Black, r); });
		list.Add("fills/many-small-rects", 64, 64, g =>
		{
			for (int i = 0; i < 16; i++)
			{
				for (int j = 0; j < 16; j++)
				{
					using var b = new SolidBrush(Color.FromArgb(255, i * 16, j * 16, 128));
					g.FillRectangle(b, i * 4, j * 4, 3, 3);
				}
			}
		});
	}
}
