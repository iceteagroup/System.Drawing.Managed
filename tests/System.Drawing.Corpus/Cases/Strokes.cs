// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace DrawingCorpus.Cases;

/// <summary>
/// Strokes and pens: widths, dashes, caps, joins, alignment, pen transforms, compound pens and the Draw* methods.
/// Includes the scenarios of the earlier pen probe.
/// </summary>
internal static class Strokes
{
	private static readonly PointF[] Spike = { new(30, 90), new(50, 30), new(70, 90) };

	/// <summary>
	/// Registers the cases.
	/// </summary>
	/// <param name="list">The list.</param>
	public static void Register(CaseList list)
	{
		float[] widths = { 0f, 0.5f, 1f, 1.5f, 2f, 3f, 5f, 10f };
		foreach (float w in widths)
		{
			list.Add($"strokes/width-{Util.N(w)}-lines", 80, 60, c =>
			{
				using var pen = new Pen(Color.Black, w);
				c.G.DrawLine(pen, 5, 10, 75, 10);
				c.G.DrawLine(pen, 10, 15, 10, 55);
				c.G.DrawLine(pen, 20, 20, 70, 55);
				c.G.DrawLine(pen, 30.5f, 30.5f, 70.5f, 30.5f);
				Util.Ink(c);
			});
			list.Add($"strokes/width-{Util.N(w)}-lines-aa", 80, 60, g =>
			{
				g.SmoothingMode = SmoothingMode.AntiAlias;
				using var pen = new Pen(Color.Black, w);
				g.DrawLine(pen, 5, 10, 75, 10);
				g.DrawLine(pen, 10, 15, 10, 55);
				g.DrawLine(pen, 20, 20, 70, 55);
				g.DrawLine(pen, 30.5f, 30.5f, 70.5f, 30.5f);
			});
			list.Add($"strokes/width-{Util.N(w)}-rectangle", 60, 50, g =>
			{
				using var pen = new Pen(Color.Black, w);
				g.DrawRectangle(pen, 10, 10, 40, 30);
			});
			list.Add($"strokes/width-{Util.N(w)}-ellipse-aa", 60, 50, g =>
			{
				g.SmoothingMode = SmoothingMode.AntiAlias;
				using var pen = new Pen(Color.Black, w);
				g.DrawEllipse(pen, 10, 10, 40, 30);
			});
		}

		foreach (DashStyle ds in new[] { DashStyle.Solid, DashStyle.Dash, DashStyle.Dot, DashStyle.DashDot, DashStyle.DashDotDot })
		{
			foreach (float w in new[] { 1f, 3f })
			{
				list.Add($"strokes/dash-{Util.Slug(ds)}-w{Util.N(w)}", 100, 40, g =>
				{
					using var pen = new Pen(Color.Black, w) { DashStyle = ds };
					g.DrawLine(pen, 0, 10, 100, 10);
					g.DrawRectangle(pen, 10, 18, 80, 15);
				});
			}

			foreach (DashCap dc in new[] { DashCap.Flat, DashCap.Round, DashCap.Triangle })
			{
				list.Add($"strokes/dashcap-{Util.Slug(dc)}-{Util.Slug(ds)}", 100, 30, g =>
				{
					using var pen = new Pen(Color.Black, 6) { DashStyle = ds, DashCap = dc };
					g.DrawLine(pen, 0, 15, 100, 15);
				});
			}
		}

		foreach (float off in new[] { 0f, 0.5f, 1f, 3f, -1f })
		{
			list.Add($"strokes/dash-offset-{Util.N(off)}", 100, 20, g =>
			{
				using var pen = new Pen(Color.Black, 2) { DashStyle = DashStyle.Dash, DashOffset = off };
				g.DrawLine(pen, 0, 10, 100, 10);
			});
		}

		list.Add("strokes/dash-pattern-custom", 100, 20, c =>
		{
			using var pen = new Pen(Color.Black, 2) { DashPattern = new[] { 4f, 1f, 1f, 1f } };
			c.G.DrawLine(pen, 0, 10, 100, 10);
			c.Record("style", pen.DashStyle);
			c.Record("pattern", pen.DashPattern);
		});
		list.Add("strokes/dash-pattern-of-preset", c =>
		{
			foreach (DashStyle ds in new[] { DashStyle.Dash, DashStyle.Dot, DashStyle.DashDot, DashStyle.DashDotDot })
			{
				using var pen = new Pen(Color.Black, 3) { DashStyle = ds };
				c.Record("pattern." + Util.Slug(ds), pen.DashPattern);
			}

			using var solid = new Pen(Color.Black);
			c.Throws("solid.pattern", () => _ = solid.DashPattern);
		});
		list.Add("strokes/dash-invalid", c =>
		{
			using var pen = new Pen(Color.Black);
			c.Throws("empty", () => pen.DashPattern = Array.Empty<float>());
			c.Throws("zero", () => pen.DashPattern = new[] { 0f, 1f });
			c.Throws("negative", () => pen.DashPattern = new[] { -1f, 1f });
			c.Throws("custom-style", () => pen.DashStyle = DashStyle.Custom);
			c.Record("style-after", pen.DashStyle);
		});

		LineCap[] caps = { LineCap.Flat, LineCap.Square, LineCap.Round, LineCap.Triangle, LineCap.NoAnchor, LineCap.SquareAnchor, LineCap.RoundAnchor, LineCap.DiamondAnchor, LineCap.ArrowAnchor };
		foreach (LineCap cap in caps)
		{
			list.Add($"strokes/cap-start-{Util.Slug(cap)}", 100, 40, g =>
			{
				using var pen = new Pen(Color.Black, 6) { StartCap = cap };
				g.DrawLine(pen, 25, 20, 80, 20);
			});
			list.Add($"strokes/cap-both-{Util.Slug(cap)}-aa", 100, 60, g =>
			{
				g.SmoothingMode = SmoothingMode.AntiAlias;
				using var pen = new Pen(Color.DarkBlue, 4) { StartCap = cap, EndCap = cap };
				g.DrawLine(pen, 20, 15, 80, 15);
				g.DrawLine(pen, 20, 50, 80, 30);
			});
		}

		list.Add("strokes/cap-width1-anchors", 100, 40, g =>
		{
			using var pen = new Pen(Color.Black, 1) { StartCap = LineCap.ArrowAnchor, EndCap = LineCap.RoundAnchor };
			g.DrawLine(pen, 20, 20, 80, 20);
		});
		list.Add("strokes/adjustable-arrow-cap", 100, 60, c =>
		{
			object cap = Dyn.New("System.Drawing.Drawing2D.AdjustableArrowCap", 4f, 6f, true);
			object cap2 = Dyn.New("System.Drawing.Drawing2D.AdjustableArrowCap", 3f, 3f, false);
			Dyn.Set(cap2, "MiddleInset", 1f);
			using var pen = new Pen(Color.Black, 2);
			Dyn.Set(pen, "CustomStartCap", cap2);
			Dyn.Set(pen, "CustomEndCap", cap);
			c.G.SmoothingMode = SmoothingMode.AntiAlias;
			c.G.DrawLine(pen, 20, 30, 80, 30);
			c.Try("width", () => Dyn.Get(cap, "Width"));
			c.Try("height", () => Dyn.Get(cap, "Height"));
			c.Try("filled", () => Dyn.Get(cap, "Filled"));
			c.Try("baseInset", () => Dyn.Get(cap, "BaseInset"));
			c.Record("endcap", pen.EndCap);
		});
		list.Add("strokes/custom-line-cap-path", 100, 60, g =>
		{
			using var capPath = new GraphicsPath();
			capPath.AddLine(-2, 0, 0, 3);
			capPath.AddLine(0, 3, 2, 0);
			object cap = Dyn.New("System.Drawing.Drawing2D.CustomLineCap", null, capPath);
			using var pen = new Pen(Color.Black, 3);
			Dyn.Set(pen, "CustomEndCap", cap);
			g.DrawLine(pen, 20, 30, 80, 30);
		});

		foreach (LineJoin join in Util.Values<LineJoin>())
		{
			list.Add($"strokes/join-{Util.Slug(join)}", 100, 100, g =>
			{
				using var pen = new Pen(Color.Black, 10) { LineJoin = join };
				g.DrawLines(pen, Spike);
			});
			list.Add($"strokes/join-{Util.Slug(join)}-miterlimit-2", 100, 100, g =>
			{
				using var pen = new Pen(Color.Black, 10) { LineJoin = join, MiterLimit = 2 };
				g.DrawLines(pen, Spike);
			});
			list.Add($"strokes/join-{Util.Slug(join)}-rect-aa", 80, 60, g =>
			{
				g.SmoothingMode = SmoothingMode.AntiAlias;
				using var pen = new Pen(Color.Black, 8) { LineJoin = join };
				g.DrawRectangle(pen, 15, 15, 50, 30);
			});
			list.Add($"strokes/join-{Util.Slug(join)}-acute-aa", 100, 100, g =>
			{
				g.SmoothingMode = SmoothingMode.AntiAlias;
				using var pen = new Pen(Color.Black, 6) { LineJoin = join };
				g.DrawLines(pen, new PointF[] { new(10, 90), new(50, 10), new(60, 90) });
			});
		}

		foreach (PenAlignment al in new[] { PenAlignment.Center, PenAlignment.Inset, PenAlignment.Outset, PenAlignment.Left, PenAlignment.Right })
		{
			list.Add($"strokes/align-{Util.Slug(al)}-rect", 100, 100, g =>
			{
				using var pen = new Pen(Color.FromArgb(160, 0, 0, 255), 6) { Alignment = al };
				g.DrawRectangle(pen, 20, 20, 60, 60);
				g.DrawRectangle(Pens.Red, 20, 20, 60, 60);
			});
			list.Add($"strokes/align-{Util.Slug(al)}-ellipse", 100, 100, g =>
			{
				using var pen = new Pen(Color.FromArgb(160, 0, 0, 255), 6) { Alignment = al };
				g.DrawEllipse(pen, 20, 20, 60, 60);
			});
			list.Add($"strokes/align-{Util.Slug(al)}-polygon", 100, 100, g =>
			{
				using var pen = new Pen(Color.FromArgb(160, 0, 0, 255), 6) { Alignment = al };
				g.DrawPolygon(pen, new PointF[] { new(20, 20), new(80, 30), new(50, 80) });
			});
		}

		list.Add("strokes/pen-transform-scale-y", 100, 100, g =>
		{
			using var pen = new Pen(Color.Black, 2) { Transform = new Matrix(1, 0, 0, 4, 0, 0) };
			g.DrawLine(pen, 10, 50, 90, 50);
			g.DrawLine(pen, 50, 10, 50, 40);
		});
		list.Add("strokes/pen-transform-rotate", 100, 100, g =>
		{
			var m = new Matrix();
			m.Scale(4, 1);
			m.Rotate(90, MatrixOrder.Append);
			using var pen = new Pen(Color.Black, 2) { Transform = m };
			g.DrawLine(pen, 10, 50, 90, 50);
			g.DrawEllipse(pen, 20, 20, 60, 60);
		});
		list.Add("strokes/pen-transform-props", c =>
		{
			using var pen = new Pen(Color.Black, 2);
			Dyn.Call(pen, "ScaleTransform", 2f, 3f);
			Dyn.Call(pen, "RotateTransform", 30f);
			Dyn.Call(pen, "TranslateTransform", 5f, 5f);
			Util.MatrixData(c, "m", pen.Transform);
			Dyn.Call(pen, "ResetTransform");
			c.Record("identity", pen.Transform.IsIdentity);
		});
		list.Add("strokes/world-scale-nonuniform", 100, 100, g =>
		{
			using var pen = new Pen(Color.Black, 2);
			g.ScaleTransform(1, 4);
			g.DrawLine(pen, 10, 20, 90, 20);
			g.DrawEllipse(pen, 10, 2, 30, 10);
		});
		list.Add("strokes/world-scale-10-thin", 100, 100, g =>
		{
			using var pen = new Pen(Color.Black, 0.2f);
			g.ScaleTransform(10, 10);
			g.DrawLine(pen, 1, 3, 9, 3);
			g.DrawRectangle(pen, 2, 5, 5, 3);
		});
		list.Add("strokes/world-rotate-90", 100, 100, g =>
		{
			using var pen = new Pen(Color.Black, 6);
			g.TranslateTransform(50, 0);
			g.RotateTransform(90);
			g.DrawLine(pen, 10, 0, 90, 0);
		});
		list.Add("strokes/world-scale-width0", 100, 100, g =>
		{
			using var pen = new Pen(Color.Black, 0);
			g.ScaleTransform(5, 5);
			g.DrawRectangle(pen, 2, 2, 15, 15);
		});

		float[][] compounds = { new[] { 0f, 0.3f, 0.7f, 1f }, new[] { 0f, 0.1f, 0.2f, 0.4f, 0.6f, 1f }, new[] { 0f, 1f } };
		for (int i = 0; i < compounds.Length; i++)
		{
			float[] ca = compounds[i];
			list.Add($"strokes/compound-{i}", 100, 100, c =>
			{
				using var pen = new Pen(Color.Black, 12);
				Dyn.Set(pen, "CompoundArray", ca);
				c.G.DrawLine(pen, 10, 20, 90, 20);
				c.G.DrawRectangle(pen, 20, 45, 60, 40);
				c.Record("compound", (float[])Dyn.Get(pen, "CompoundArray")!);
			});
		}

		list.Add("strokes/compound-invalid", c =>
		{
			using var pen = new Pen(Color.Black, 12);
			c.Throws("unsorted", () => Dyn.Set(pen, "CompoundArray", new[] { 0f, 0.6f, 0.4f, 1f }));
			c.Throws("out-of-range", () => Dyn.Set(pen, "CompoundArray", new[] { 0f, 1.5f }));
			c.Throws("odd", () => Dyn.Set(pen, "CompoundArray", new[] { 0f, 0.5f, 1f }));
		});

		float[][] arcs = { new[] { 0f, 90f }, new[] { 45f, 180f }, new[] { -45f, 90f }, new[] { 0f, 360f }, new[] { 30f, -200f }, new[] { 0f, 720f } };
		foreach (float[] a in arcs)
		{
			list.Add($"strokes/arc-{Util.N(a[0])}-{Util.N(a[1])}", 80, 60, g =>
			{
				using var pen = new Pen(Color.Black, 3);
				g.DrawArc(pen, 10, 10, 60, 40, a[0], a[1]);
			});
		}

		list.Add("strokes/pie-outline", 80, 80, g => { using var pen = new Pen(Color.Black, 2); g.DrawPie(pen, 10, 10, 60, 60, 20, 110); });
		list.Add("strokes/bezier", 100, 80, g => { using var pen = new Pen(Color.Black, 2); g.DrawBezier(pen, 10, 70, 30, 0, 70, 0, 90, 70); });
		list.Add("strokes/beziers-multi", 120, 80, g =>
		{
			using var pen = new Pen(Color.Black, 2);
			g.DrawBeziers(pen, new PointF[] { new(5, 40), new(20, 0), new(40, 80), new(60, 40), new(80, 0), new(100, 80), new(115, 40) });
		});
		list.Add("strokes/beziers-bad-count", c => c.Throws("ex", () => c.G.DrawBeziers(Pens.Black, new PointF[] { new(0, 0), new(1, 1), new(2, 2) })));
		foreach (float t in new[] { 0f, 0.5f, 1f, 2f })
		{
			list.Add($"strokes/curve-tension-{Util.N(t)}", 100, 80, g =>
			{
				using var pen = new Pen(Color.Black, 2);
				g.DrawCurve(pen, new PointF[] { new(5, 70), new(25, 10), new(50, 60), new(75, 10), new(95, 70) }, t);
			});
			list.Add($"strokes/closedcurve-tension-{Util.N(t)}", 100, 100, (Graphics g) =>
			{
				using var pen = new Pen(Color.Black, 2);
				Dyn.Call(g, "DrawClosedCurve", pen, Util.Star(), t, FillMode.Alternate);
			});
		}

		list.Add("strokes/curve-offset-segments", 100, 80, g =>
		{
			using var pen = new Pen(Color.Black, 2);
			g.DrawCurve(pen, new PointF[] { new(5, 70), new(25, 10), new(50, 60), new(75, 10), new(95, 70) }, 1, 2, 0.5f);
		});
		list.Add("strokes/lines-closed-vs-open", 100, 60, g =>
		{
			using var pen = new Pen(Color.Black, 5) { LineJoin = LineJoin.Miter };
			g.DrawLines(pen, new PointF[] { new(10, 50), new(30, 10), new(50, 50) });
			g.DrawPolygon(pen, new PointF[] { new(60, 50), new(75, 10), new(90, 50) });
		});
		list.Add("strokes/rectangles-array", 100, 60, g => g.DrawRectangles(Pens.Black, new[] { new Rectangle(5, 5, 20, 20), new Rectangle(30, 10, 30, 40), new Rectangle(70, 5, 25, 50) }));
		list.Add("strokes/rect-1px-int", 30, 30, g => g.DrawRectangle(Pens.Black, 5, 5, 10, 10));
		list.Add("strokes/rect-1px-float-half", 30, 30, g => g.DrawRectangle(Pens.Black, 5.5f, 5.5f, 10f, 10f));
		list.Add("strokes/rect-zero-size", 30, 30, g => { g.DrawRectangle(Pens.Black, 5, 5, 0, 10); g.DrawRectangle(Pens.Black, 15, 5, 0, 0); });
		list.Add("strokes/line-zero-length", 30, 30, g =>
		{
			using var round = new Pen(Color.Black, 6) { StartCap = LineCap.Round, EndCap = LineCap.Round };
			g.DrawLine(round, 10, 10, 10, 10);
			using var sq = new Pen(Color.Black, 6) { StartCap = LineCap.Square, EndCap = LineCap.Square };
			g.DrawLine(sq, 20, 20, 20, 20);
		});
		list.Add("strokes/line-1px-diagonals", 40, 40, g =>
		{
			g.DrawLine(Pens.Black, 0, 0, 39, 39);
			g.DrawLine(Pens.Black, 0, 39, 39, 20);
			g.DrawLine(Pens.Black, 5, 0, 10, 39);
		});
		list.Add("strokes/line-1px-endpoints", 30, 30, g =>
		{
			g.DrawLine(Pens.Black, 5, 5, 20, 5);
			g.DrawLine(Pens.Black, 20, 10, 5, 10);
			g.DrawLine(Pens.Black, 5, 15, 5, 25);
		});
		list.Add("strokes/pen-brush-gradient", 100, 60, g =>
		{
			using var brush = new LinearGradientBrush(new Point(0, 0), new Point(100, 0), Color.Red, Color.Blue);
			using var pen = new Pen(brush, 10);
			g.DrawLine(pen, 5, 15, 95, 15);
			g.DrawEllipse(pen, 20, 25, 60, 30);
		});
		list.Add("strokes/pen-brush-hatch", 100, 60, g =>
		{
			using var brush = new HatchBrush(HatchStyle.Cross, Color.Black, Color.Yellow);
			using var pen = new Pen(brush, 12);
			g.DrawRectangle(pen, 15, 15, 70, 30);
		});
		list.Add("strokes/pen-props", c =>
		{
			using var pen = new Pen(Color.Red, 5);
			c.Record("width", pen.Width);
			c.Record("color", pen.Color);
			c.Record("pentype", pen.PenType);
			c.Record("alignment", pen.Alignment);
			c.Record("startcap", pen.StartCap);
			c.Record("dashcap", pen.DashCap);
			c.Record("linejoin", pen.LineJoin);
			c.Record("miterlimit", pen.MiterLimit);
			c.Record("dashoffset", pen.DashOffset);
			pen.Brush = new SolidBrush(Color.Green);
			c.Record("color-after-brush", pen.Color);
			pen.Brush = new HatchBrush(HatchStyle.Cross, Color.Black);
			c.Record("pentype-hatch", pen.PenType);
			c.Throws("color-of-hatch", () => _ = pen.Color);
			pen.SetLineCap(LineCap.Round, LineCap.Triangle, DashCap.Round);
			c.Record("startcap2", pen.StartCap);
			c.Record("endcap2", pen.EndCap);
			c.Record("dashcap2", pen.DashCap);
			using var clone = (Pen)pen.Clone();
			c.Record("clone.startcap", clone.StartCap);
			c.Record("clone.width", clone.Width);
			c.Throws("pens-black-modify", () => Pens.Black.Width = 3);
			c.Throws("negative-width", () => { using var p = new Pen(Color.Black, -1); c.Record("negative-width.value", p.Width); });
			c.Throws("dashcap-invalid", () => pen.DashCap = (DashCap)1);
		});
		list.Add("strokes/probe-dash-offset-units", 100, 20, c =>
		{
			using var pen = new Pen(Color.Black, 2) { DashStyle = DashStyle.Dash };
			c.G.SmoothingMode = SmoothingMode.None;
			c.G.DrawLine(pen, 0, 5, 100, 5);
			pen.DashOffset = 3;
			c.G.DrawLine(pen, 0, 15, 100, 15);
			for (int x = 0; x < 12; x++)
			{
				c.Pixel($"a{x}", x, 5, 64);
				c.Pixel($"b{x}", x, 15, 64);
			}
		});
		list.Add("strokes/probe-miter-tip", 100, 100, c =>
		{
			using var pen = new Pen(Color.Black, 10) { LineJoin = LineJoin.Miter };
			c.G.DrawLines(pen, Spike);
			Util.Ink(c);
		});
		list.Add("strokes/probe-inset-pixels", 100, 100, c =>
		{
			using var pen = new Pen(Color.Black, 6) { Alignment = PenAlignment.Inset };
			c.G.DrawRectangle(pen, 20, 20, 60, 60);
			Util.Ink(c);
			foreach (int x in new[] { 18, 19, 20, 24, 25, 26, 27 })
			{
				c.Pixel($"x{x}", x, 50, 64);
			}
		});
	}
}
