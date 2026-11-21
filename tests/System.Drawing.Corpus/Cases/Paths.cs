// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace DrawingCorpus.Cases;

/// <summary>
/// GraphicsPath: construction (PathPoints/PathTypes), bounds, flatten, widen, warp, hit testing, iterators and fills.
/// Includes the scenarios of the earlier path probe.
/// </summary>
internal static class Paths
{
	/// <summary>
	/// Registers the cases.
	/// </summary>
	/// <param name="list">The list.</param>
	public static void Register(CaseList list)
	{
		var builders = new (string Name, Action<GraphicsPath> Build)[]
		{
			("line", p => p.AddLine(10, 10, 90, 40)),
			("lines", p => p.AddLines(new PointF[] { new(10, 10), new(50, 80), new(90, 10), new(60, 5) })),
			("rectangle", p => p.AddRectangle(new RectangleF(10, 20, 60, 40))),
			("rectangles", p => p.AddRectangles(new[] { new RectangleF(5, 5, 20, 20), new RectangleF(40, 40, 30, 10) })),
			("ellipse", p => p.AddEllipse(10, 20, 60, 40)),
			("ellipse-circle-small", p => p.AddEllipse(1, 1, 3, 3)),
			("arc-0-90", p => p.AddArc(10, 10, 80, 60, 0, 90)),
			("arc-30-300", p => p.AddArc(10, 10, 80, 60, 30, 300)),
			("arc-negative-sweep", p => p.AddArc(10, 10, 80, 60, 45, -135)),
			("arc-full", p => p.AddArc(10, 10, 80, 60, 0, 360)),
			("arc-over-360", p => p.AddArc(10, 10, 80, 60, 10, 500)),
			("arc-tiny-sweep", p => p.AddArc(10, 10, 80, 60, 10, 0.01f)),
			("pie", p => p.AddPie(10, 10, 80, 60, 30, 120)),
			("pie-full", p => p.AddPie(10, 10, 80, 60, 0, 360)),
			("bezier", p => p.AddBezier(10, 80, 30, 0, 70, 0, 90, 80)),
			("beziers", p => p.AddBeziers(new PointF[] { new(5, 40), new(20, 0), new(40, 80), new(60, 40), new(80, 0), new(100, 80), new(115, 40) })),
			("polygon", p => p.AddPolygon(Util.Star())),
			("curve", p => p.AddCurve(new PointF[] { new(5, 70), new(25, 10), new(50, 60), new(75, 10), new(95, 70) })),
			("curve-tension-0", p => p.AddCurve(new PointF[] { new(5, 70), new(25, 10), new(50, 60) }, 0f)),
			("curve-segment", p => p.AddCurve(new PointF[] { new(5, 70), new(25, 10), new(50, 60), new(75, 10), new(95, 70) }, 1, 2, 0.7f)),
			("closedcurve", p => p.AddClosedCurve(Util.Star())),
			("closedcurve-tension-0", p => p.AddClosedCurve(Util.Star(), 0f)),
			("lines-then-arc", p => { p.AddLine(10, 10, 50, 10); p.AddArc(30, 10, 40, 40, 270, 90); p.AddLine(70, 30, 70, 80); }),
			("two-figures", p => { p.AddLine(10, 10, 50, 10); p.StartFigure(); p.AddLine(10, 30, 50, 30); p.AddLine(50, 30, 30, 50); }),
			("closefigure", p => { p.AddLine(10, 10, 50, 10); p.AddLine(50, 10, 30, 50); p.CloseFigure(); p.AddLine(60, 60, 90, 60); }),
			("closeallfigures", p => { p.AddLine(10, 10, 50, 10); p.AddLine(50, 10, 30, 50); p.StartFigure(); p.AddLine(60, 60, 90, 60); p.AddLine(90, 60, 90, 90); p.CloseAllFigures(); }),
			("markers", p => { p.AddLine(10, 10, 50, 10); p.SetMarkers(); p.AddLine(50, 10, 30, 50); p.CloseFigure(); p.SetMarkers(); p.AddRectangle(new RectangleF(60, 60, 20, 20)); }),
			("path-in-path-connect", p => { using var q = new GraphicsPath(); q.AddLine(50, 50, 90, 90); p.AddLine(10, 10, 40, 10); p.AddPath(q, true); }),
			("path-in-path-noconnect", p => { using var q = new GraphicsPath(); q.AddLine(50, 50, 90, 90); p.AddLine(10, 10, 40, 10); p.AddPath(q, false); }),
			("duplicate-points", p => p.AddLines(new PointF[] { new(10, 10), new(10, 10), new(50, 10), new(50, 10), new(50, 50) })),
			("reverse", p => { p.AddLine(0, 0, 10, 0); p.AddLine(10, 0, 10, 10); p.CloseFigure(); p.Reverse(); }),
			("reverse-two-figures", p => { p.AddLine(0, 0, 10, 0); p.StartFigure(); p.AddBezier(20, 20, 30, 0, 40, 40, 50, 20); p.Reverse(); }),
		};

		foreach ((string name, Action<GraphicsPath> build) in builders)
		{
			list.Add($"paths/build-{name}", 120, 100, c =>
			{
				using var path = new GraphicsPath();
				build(path);
				Util.PathData(c, "path", path, 0.01);
				c.G.SmoothingMode = SmoothingMode.AntiAlias;
				using var fill = new SolidBrush(Color.FromArgb(80, 0, 0, 255));
				c.G.FillPath(fill, path);
				c.G.DrawPath(Pens.Black, path);
			});
			list.Add($"paths/flatten-{name}", c =>
			{
				using var path = new GraphicsPath();
				build(path);
				path.Flatten();
				c.Record("count", path.PointCount, Math.Max(2, path.PointCount * 0.25));
				c.Record("bounds", path.GetBounds(), 0.25);
				c.Record("closes", path.PathTypes.Count(t => (t & 0x80) != 0));
				c.Record("starts", path.PathTypes.Count(t => t == 0));
			});
			list.Add($"paths/bounds-{name}", c =>
			{
				using var path = new GraphicsPath();
				build(path);
				c.Record("plain", path.GetBounds(), 0.01);
				using var m = new Matrix();
				m.Rotate(30);
				m.Translate(5, 7);
				c.Record("matrix", path.GetBounds(m), 0.05);
				using var pen = new Pen(Color.Black, 6);
				c.Record("pen", path.GetBounds(null, pen), 0.05);
				c.Record("last", path.PointCount > 0 ? path.GetLastPoint() : PointF.Empty, 0.01);
			});
			list.Add($"paths/widen-{name}", 120, 100, c =>
			{
				using var path = new GraphicsPath();
				build(path);
				using var pen = new Pen(Color.Black, 6);
				path.Widen(pen);
				c.Record("bounds", path.GetBounds(), 0.5);
				c.Record("figures", path.PathTypes.Count(t => t == 0), 1);
				c.G.FillPath(Brushes.Black, path);
			});
		}

		// Hit testing on a grid.
		var shapes = new (string Name, Action<GraphicsPath> Build)[]
		{
			("ring-alternate", p => { p.AddEllipse(10, 10, 80, 80); p.AddEllipse(30, 30, 40, 40); }),
			("ring-winding", p => { p.FillMode = FillMode.Winding; p.AddEllipse(10, 10, 80, 80); p.AddEllipse(30, 30, 40, 40); }),
			("star-alternate", p => p.AddPolygon(Util.Star())),
			("star-winding", p => { p.FillMode = FillMode.Winding; p.AddPolygon(Util.Star()); }),
			("open-triangle", p => p.AddLines(new PointF[] { new(10, 90), new(50, 10), new(90, 90) })),
			("circle", p => p.AddEllipse(0, 0, 100, 100)),
			("rect-edges", p => p.AddRectangle(new RectangleF(20, 20, 60, 60))),
		};
		foreach ((string name, Action<GraphicsPath> build) in shapes)
		{
			list.Add($"paths/isvisible-{name}", c =>
			{
				using var path = new GraphicsPath();
				build(path);
				var bits = new System.Text.StringBuilder();
				for (int y = 0; y <= 100; y += 5)
				{
					for (int x = 0; x <= 100; x += 5)
					{
						bits.Append(path.IsVisible(x, y) ? '1' : '0');
					}

					bits.Append('/');
				}

				c.Record("grid", bits.ToString());
				c.Record("edge.20.50", path.IsVisible(20f, 50f));
				c.Record("edge.80.50", path.IsVisible(80f, 50f));
				c.Record("edge.50.80", path.IsVisible(50f, 80f));
				c.Record("frac.19.5", path.IsVisible(19.5f, 50f));
			});
			list.Add($"paths/isoutlinevisible-{name}", c =>
			{
				using var path = new GraphicsPath();
				build(path);
				using var pen = new Pen(Color.Black, 4);
				var bits = new System.Text.StringBuilder();
				for (int y = 0; y <= 100; y += 5)
				{
					for (int x = 0; x <= 100; x += 5)
					{
						bits.Append(path.IsOutlineVisible(x, y, pen) ? '1' : '0');
					}

					bits.Append('/');
				}

				c.Record("grid", bits.ToString());
			});
		}

		list.Add("paths/isoutlinevisible-thin-dash", c =>
		{
			using var path = new GraphicsPath();
			path.AddLine(0, 10, 100, 10);
			c.Record("thin.on", path.IsOutlineVisible(50, 10, Pens.Black));
			c.Record("thin.off", path.IsOutlineVisible(50, 12, Pens.Black));
			using var dash = new Pen(Color.Black, 2) { DashStyle = DashStyle.Dash };
			c.Record("dash.on", path.IsOutlineVisible(2, 10, dash));
			c.Record("dash.gap", path.IsOutlineVisible(7, 10, dash));
		});
		list.Add("paths/isvisible-with-graphics-transform", c =>
		{
			using var path = new GraphicsPath();
			path.AddRectangle(new RectangleF(0, 0, 10, 10));
			c.G.TranslateTransform(100, 100);
			c.Record("p5", path.IsVisible(5, 5, c.G));
			c.Record("p105", path.IsVisible(105, 105, c.G));
		});

		// Widen probes.
		list.Add("paths/probe-widen-line", c =>
		{
			using var p = new GraphicsPath();
			p.AddLine(0, 0, 100, 0);
			using var pen = new Pen(Color.Black, 10);
			p.Widen(pen);
			c.Record("bounds", p.GetBounds(), 0.5);
			c.Record("in", p.IsVisible(50f, 0f));
			c.Record("out", p.IsVisible(50f, 6f));
		});
		list.Add("paths/probe-widen-thin", c =>
		{
			using var p = new GraphicsPath();
			p.AddLine(0, 0, 100, 0);
			using var pen = new Pen(Color.Black, 0.25f);
			p.Widen(pen);
			c.Record("bounds", p.GetBounds(), 0.1);
			c.Record("nonempty", p.PointCount > 0);
		});
		list.Add("paths/probe-widen-matrix", c =>
		{
			using var p = new GraphicsPath();
			p.AddLine(0, 0, 100, 0);
			using var pen = new Pen(Color.Black, 10);
			using var m = new Matrix(1, 0, 0, 1, 50, 50);
			p.Widen(pen, m);
			c.Record("bounds", p.GetBounds(), 0.5);
		});
		list.Add("paths/probe-widen-dashed", c =>
		{
			using var p = new GraphicsPath();
			p.AddLine(0, 0, 100, 0);
			using var pen = new Pen(Color.Black, 2) { DashStyle = DashStyle.Dash };
			p.Widen(pen);
			c.Record("figures", p.PathTypes.Count(t => t == 0), 1);
			c.Record("bounds", p.GetBounds(), 0.5);
		});
		list.Add("paths/probe-widen-dash-offset", c =>
		{
			using var p = new GraphicsPath();
			p.AddLine(0, 0, 100, 0);
			using var pen = new Pen(Color.Black, 2) { DashStyle = DashStyle.Dash, DashOffset = 1.5f };
			p.Widen(pen);
			using var it = new GraphicsPathIterator(p);
			using var first = new GraphicsPath();
			it.NextSubpath(first, out _);
			c.Record("first", first.GetBounds(), 0.3);
		});
		list.Add("paths/probe-widen-rect-ring", c =>
		{
			using var p = new GraphicsPath();
			p.AddRectangle(new RectangleF(0, 0, 100, 100));
			using var pen = new Pen(Color.Black, 10) { LineJoin = LineJoin.Miter };
			p.Widen(pen);
			c.Record("bounds", p.GetBounds(), 0.5);
			c.Record("hole", p.IsVisible(50f, 50f));
			c.Record("edge", p.IsVisible(0f, 50f));
			c.Record("corner", p.IsVisible(-4.5f, -4.5f));
		});
		list.Add("paths/probe-widen-round-caps", c =>
		{
			using var p = new GraphicsPath();
			p.AddLine(0, 0, 100, 0);
			using var pen = new Pen(Color.Black, 10) { StartCap = LineCap.Round, EndCap = LineCap.Round };
			p.Widen(pen);
			c.Record("bounds", p.GetBounds(), 0.5);
		});
		list.Add("paths/probe-widen-ellipse", c =>
		{
			using var p = new GraphicsPath();
			p.AddEllipse(0, 0, 100, 100);
			using var pen = new Pen(Color.Black, 4);
			p.Widen(pen);
			c.Record("bounds", p.GetBounds(), 0.5);
			c.Record("hole", p.IsVisible(50f, 50f));
			c.Record("ring", p.IsVisible(0f, 50f));
		});
		list.Add("paths/probe-widen-dashed-rect", c =>
		{
			using var p = new GraphicsPath();
			p.AddRectangle(new RectangleF(0, 0, 100, 100));
			using var pen = new Pen(Color.Black, 2) { DashStyle = DashStyle.Dash };
			p.Widen(pen);
			c.Record("figures", p.PathTypes.Count(t => t == 0), 2);
		});
		list.Add("paths/probe-addbezier-after-widen", c =>
		{
			using var p = new GraphicsPath();
			p.AddLine(0, 0, 100, 0);
			using var pen = new Pen(Color.Black, 4);
			p.Widen(pen);
			p.AddBezier(10, 200, 20, 210, 30, 220, 40, 230);
			c.Record("last", p.GetLastPoint());
			p.AddEllipse(200, 200, 100, 50);
			c.Record("last2", p.GetLastPoint());
		});
		list.Add("paths/probe-ellipse-direction", c =>
		{
			using var p = new GraphicsPath();
			p.AddEllipse(1, 1, 1, 1);
			c.Record("points", p.PathPoints, 1e-4);
		});
		list.Add("paths/zero-size-exceptions", c =>
		{
			using var p = new GraphicsPath();
			c.Throws("arc-w0", () => p.AddArc(0, 0, 0, 10, 0, 90));
			c.Throws("pie-w0", () => p.AddPie(0, 0, 0, 10, 0, 90));
			c.Throws("ellipse-w0", () => p.AddEllipse(0, 0, 0, 10));
			c.Throws("rect-w0", () => p.AddRectangle(new RectangleF(0, 0, 0, 10)));
			c.Throws("polygon-2", () => p.AddPolygon(new PointF[] { new(0, 0), new(1, 1) }));
			c.Throws("curve-1", () => p.AddCurve(new PointF[] { new(0, 0) }));
			c.Throws("beziers-5", () => p.AddBeziers(new PointF[] { new(0, 0), new(1, 1), new(2, 2), new(3, 3), new(4, 4) }));
			c.Throws("lines-empty", () => p.AddLines(Array.Empty<PointF>()));
			c.Record("count-after", p.PointCount);
			c.Throws("lastpoint-empty", () => new GraphicsPath().GetLastPoint());
		});

		// GetLastPoint of an empty path: System.Drawing.Common 8.0 throws, 9.0 returns a point (which one?).
		list.Add("paths/lastpoint-empty-value", c =>
		{
			using var empty = new GraphicsPath();
			c.Try("empty", () => empty.GetLastPoint());
			using var reset = new GraphicsPath();
			reset.AddLine(3, 4, 30, 40);
			reset.Reset();
			c.Try("after-reset", () => reset.GetLastPoint());
		});
		list.Add("paths/iterator", c =>
		{
			using var p = new GraphicsPath();
			p.AddLine(0, 0, 10, 0);
			p.AddLine(10, 0, 10, 10);
			p.CloseFigure();
			p.SetMarkers();
			p.AddBezier(20, 20, 30, 0, 40, 40, 50, 20);
			p.StartFigure();
			p.AddRectangle(new RectangleF(60, 60, 10, 10));
			using var it = new GraphicsPathIterator(p);
			c.Record("count", it.Count);
			c.Record("subpaths", it.SubpathCount);
			c.Record("hascurve", it.HasCurve());
			int n = 0;
			while (true)
			{
				int got = it.NextSubpath(out int start, out int end, out bool closed);
				if (got == 0 || n > 10)
				{
					break;
				}

				c.Record($"sub{n}", $"{got}:{start}-{end}:{closed}");
				n++;
			}

			it.Rewind();
			int m = 0;
			while (true)
			{
				int got = it.NextMarker(out int start, out int end);
				if (got == 0 || m > 10)
				{
					break;
				}

				c.Record($"marker{m}", $"{got}:{start}-{end}");
				m++;
			}

			it.Rewind();
			int k = 0;
			it.NextSubpath(out _, out _, out _);
			while (true)
			{
				int got = it.NextPathType(out byte type, out int start, out int end);
				if (got == 0 || k > 10)
				{
					break;
				}

				c.Record($"type{k}", $"{got}:{type}:{start}-{end}");
				k++;
			}
		});
		list.Add("paths/transform-and-warp", 120, 120, c =>
		{
			using var p = new GraphicsPath();
			p.AddRectangle(new RectangleF(0, 0, 40, 40));
			p.AddEllipse(10, 10, 20, 20);
			using var m = new Matrix();
			m.RotateAt(45, new PointF(20, 20));
			m.Translate(30, 30, MatrixOrder.Append);
			p.Transform(m);
			Util.PathData(c, "rotated", p, 0.01);
			using var w = new GraphicsPath();
			w.AddRectangle(new RectangleF(0, 0, 40, 40));
			Dyn.Call(w, "Warp", new PointF[] { new(10, 70), new(110, 60), new(20, 115), new(100, 110) }, new RectangleF(0, 0, 40, 40), null, Dyn.Enum("System.Drawing.Drawing2D.WarpMode", "Perspective"), 0.25f);
			c.Record("warp.bounds", w.GetBounds(), 0.5);
			c.G.DrawPath(Pens.Black, p);
			c.G.FillPath(Brushes.Gray, w);
		});
		list.Add("paths/warp-bilinear", 120, 120, c =>
		{
			using var w = new GraphicsPath();
			w.AddEllipse(0, 0, 40, 40);
			Dyn.Call(w, "Warp", new PointF[] { new(10, 10), new(110, 20), new(5, 100), new(100, 110) }, new RectangleF(0, 0, 40, 40), null, Dyn.Enum("System.Drawing.Drawing2D.WarpMode", "Bilinear"), 0.25f);
			c.Record("bounds", w.GetBounds(), 0.5);
			c.G.FillPath(Brushes.Gray, w);
		});
		list.Add("paths/clone-reset-props", c =>
		{
			using var p = new GraphicsPath(FillMode.Winding);
			p.AddEllipse(0, 0, 10, 10);
			using var q = (GraphicsPath)p.Clone();
			p.Reset();
			c.Record("p.count", p.PointCount);
			c.Record("p.fillmode", p.FillMode);
			c.Record("q.count", q.PointCount);
			c.Record("q.fillmode", q.FillMode);
			using var r = new GraphicsPath(new PointF[] { new(0, 0), new(10, 0), new(10, 10) }, new byte[] { 0, 1, 0x81 });
			Util.PathData(c, "fromdata", r);
			c.Throws("mismatched-arrays", () => new GraphicsPath(new PointF[] { new(0, 0) }, new byte[] { 0, 1 }));
		});
		list.Add("paths/addstring", 200, 80, c =>
		{
			using var p = new GraphicsPath();
			using FontFamily family = Fonts.Family(Fonts.Sans);
			p.AddString("Hag", family, (int)FontStyle.Regular, 40, new PointF(5, 5), StringFormat.GenericDefault);
			c.Record("bounds", p.GetBounds(), 1.5);
			c.Record("count", p.PointCount, p.PointCount * 0.5);
			c.G.SmoothingMode = SmoothingMode.AntiAlias;
			c.G.FillPath(Brushes.Black, p);
		}) ;
		list.Add("paths/addstring-typographic-rect", 200, 100, c =>
		{
			using var p = new GraphicsPath();
			using FontFamily family = Fonts.Family(Fonts.Serif);
			using var sf = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
			p.AddString("Centred text", family, (int)FontStyle.Bold, 24, new RectangleF(0, 0, 200, 100), sf);
			c.Record("bounds", p.GetBounds(), 1.5);
			c.G.SmoothingMode = SmoothingMode.AntiAlias;
			c.G.FillPath(Brushes.Black, p);
		});
		list.Add("paths/fill-open-figure-implicit-close", 100, 100, g =>
		{
			using var p = new GraphicsPath();
			p.AddLines(new PointF[] { new(10, 90), new(50, 10), new(90, 90) });
			p.StartFigure();
			p.AddLine(10, 20, 30, 20);
			g.FillPath(Brushes.Black, p);
		});
		list.Add("paths/draw-closed-vs-open-caps", 100, 100, g =>
		{
			using var pen = new Pen(Color.Black, 8) { StartCap = LineCap.Round, EndCap = LineCap.ArrowAnchor };
			using var p = new GraphicsPath();
			p.AddLines(new PointF[] { new(10, 40), new(30, 10), new(50, 40) });
			p.StartFigure();
			p.AddLines(new PointF[] { new(50, 90), new(70, 60), new(90, 90) });
			p.CloseFigure();
			g.DrawPath(pen, p);
		});
	}
}
