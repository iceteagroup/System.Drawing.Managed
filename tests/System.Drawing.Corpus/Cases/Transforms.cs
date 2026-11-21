// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace DrawingCorpus.Cases;

/// <summary>
/// Matrix arithmetic, world/page transforms, coordinate spaces and Graphics state (Save/Restore, containers).
/// </summary>
internal static class Transforms
{
	/// <summary>
	/// Registers the cases.
	/// </summary>
	/// <param name="list">The list.</param>
	public static void Register(CaseList list)
	{
		var matrixOps = new (string Name, Action<Matrix> Op)[]
		{
			("translate", m => m.Translate(10, 20)),
			("translate-append", m => m.Translate(10, 20, MatrixOrder.Append)),
			("scale", m => m.Scale(2, 3)),
			("scale-append", m => m.Scale(2, 3, MatrixOrder.Append)),
			("rotate-30", m => m.Rotate(30)),
			("rotate-90", m => m.Rotate(90)),
			("rotate-180", m => m.Rotate(180)),
			("rotate-minus-45-append", m => m.Rotate(-45, MatrixOrder.Append)),
			("rotateat", m => m.RotateAt(30, new PointF(50, 50))),
			("rotateat-append", m => m.RotateAt(30, new PointF(50, 50), MatrixOrder.Append)),
			("shear", m => m.Shear(0.5f, 0.25f)),
			("shear-append", m => m.Shear(0.5f, 0.25f, MatrixOrder.Append)),
			("multiply", m => { using var n = new Matrix(1, 2, 3, 4, 5, 6); m.Multiply(n); }),
			("multiply-append", m => { using var n = new Matrix(1, 2, 3, 4, 5, 6); m.Multiply(n, MatrixOrder.Append); }),
			("invert", m => m.Invert()),
			("reset", m => m.Reset()),
		};
		foreach ((string name, Action<Matrix> op) in matrixOps)
		{
			list.Add($"transforms/matrix-{name}", c =>
			{
				using var m = new Matrix(1.5f, 0.5f, -0.25f, 2f, 7f, -3f);
				op(m);
				Util.MatrixData(c, "m", m);
				c.Record("identity", m.IsIdentity);
				c.Record("invertible", m.IsInvertible);
				c.Record("offset", new PointF(m.OffsetX, m.OffsetY), 1e-4);
				var pts = new[] { new PointF(0, 0), new PointF(10, 0), new PointF(3.5f, -7.25f) };
				m.TransformPoints(pts);
				c.Record("points", pts, 1e-3);
				var vec = new[] { new PointF(10, 0), new PointF(3.5f, -7.25f) };
				m.TransformVectors(vec);
				c.Record("vectors", vec, 1e-3);
			});
		}

		list.Add("transforms/matrix-ctors", c =>
		{
			using var a = new Matrix(new RectangleF(0, 0, 10, 20), new[] { new PointF(5, 5), new PointF(25, 10), new PointF(0, 40) });
			Util.MatrixData(c, "rect-parallelogram", a);
			using var b = new Matrix(new Rectangle(1, 2, 3, 4), new[] { new Point(0, 0), new Point(6, 0), new Point(0, 8) });
			Util.MatrixData(c, "int", b);
			c.Throws("bad-points", () => new Matrix(new RectangleF(0, 0, 10, 20), new[] { new PointF(5, 5) }));
			using var singular = new Matrix(1, 2, 2, 4, 0, 0);
			c.Record("singular.invertible", singular.IsInvertible);
			c.Throws("singular.invert", () => singular.Invert());
			using var e = new Matrix(1, 0, 0, 1, 0, 0);
			using var f = new Matrix();
			c.Record("equals", e.Equals(f));
			c.Try("matrix3x2", () => Dyn.Get(e, "MatrixElements")?.ToString());
			using var g = new Matrix(1, 2, 3, 4, 5, 6);
			using Matrix clone = g.Clone();
			clone.Translate(1, 1);
			Util.MatrixData(c, "orig-after-clone", g);
			var vp = new[] { new Point(3, 4) };
			g.VectorTransformPoints(vp);
			c.Record("vectortransform", new PointF(vp[0].X, vp[0].Y));
			var ip = new[] { new Point(1, 1) };
			using var r = new Matrix();
			r.Rotate(45);
			r.TransformPoints(ip);
			c.Record("int-points-rounding", new PointF(ip[0].X, ip[0].Y));
		});

		var worlds = new (string Name, Action<Graphics> Apply)[]
		{
			("translate", g => g.TranslateTransform(20, 10)),
			("scale", g => g.ScaleTransform(1.5f, 0.75f)),
			("scale-negative", g => { g.TranslateTransform(100, 0); g.ScaleTransform(-1, 1); }),
			("rotate-30", g => g.RotateTransform(30)),
			("rotate-at-centre", g => { g.TranslateTransform(50, 50); g.RotateTransform(-60); g.TranslateTransform(-50, -50); }),
			("rotate-append", g => { g.TranslateTransform(50, 0); g.RotateTransform(30, MatrixOrder.Append); }),
			("shear", g => { using var m = new Matrix(1, 0.3f, 0.5f, 1, 0, 0); g.Transform = m; }),
			("multiply", g => { g.TranslateTransform(10, 0); using var m = new Matrix(2, 0, 0, 2, 0, 0); g.MultiplyTransform(m); }),
			("multiply-append", g => { g.TranslateTransform(10, 0); using var m = new Matrix(2, 0, 0, 2, 0, 0); g.MultiplyTransform(m, MatrixOrder.Append); }),
			("fractional-offset", g => g.TranslateTransform(0.5f, 0.25f)),
		};
		foreach ((string name, Action<Graphics> apply) in worlds)
		{
			list.Add($"transforms/world-{name}", 100, 100, c =>
			{
				Graphics g = c.G;
				apply(g);
				Util.MatrixData(c, "m", g.Transform);
				g.FillRectangle(Brushes.SteelBlue, 10, 10, 40, 30);
				using var pen = new Pen(Color.Black, 3);
				g.DrawEllipse(pen, 40, 40, 40, 30);
				g.DrawLine(Pens.Red, 0, 0, 90, 90);
				c.Record("visibleclip", g.VisibleClipBounds, 0.01);
			});
		}

		foreach (GraphicsUnit unit in new[] { GraphicsUnit.Pixel, GraphicsUnit.Point, GraphicsUnit.Inch, GraphicsUnit.Millimeter, GraphicsUnit.Document, GraphicsUnit.Display })
		{
			list.Add($"transforms/pageunit-{Util.Slug(unit)}", 120, 120, c =>
			{
				Graphics g = c.G;
				g.PageUnit = unit;
				float size = unit switch
				{
					GraphicsUnit.Inch => 0.5f,
					GraphicsUnit.Millimeter => 12f,
					GraphicsUnit.Point => 36f,
					GraphicsUnit.Document => 150f,
					_ => 48f,
				};
				g.FillRectangle(Brushes.Orange, size * 0.1f, size * 0.1f, size, size);
				using var pen = new Pen(Color.Black, 1);
				g.DrawRectangle(pen, size * 0.1f, size * 0.1f, size, size);
				g.DrawLine(Pens.Blue, 0, size * 1.5f, size * 2, size * 1.5f);
				c.Record("visibleclip", g.VisibleClipBounds, 0.01);
				var pts = new[] { new PointF(size, size) };
				c.Try("device", () => { Util.TransformPoints(g, "Device", "World", pts); return pts; }, 0.01);
			});
		}

		list.Add("transforms/pagescale", 100, 100, c =>
		{
			Graphics g = c.G;
			g.PageScale = 2.5f;
			g.FillRectangle(Brushes.Orange, 2, 2, 10, 10);
			g.DrawLine(Pens.Black, 0, 20, 30, 20);
			c.Record("visibleclip", g.VisibleClipBounds, 0.01);
			c.Record("pagescale", g.PageScale);
			c.Throws("pagescale-zero", () => g.PageScale = 0);
		});
		list.Add("transforms/pagescale-and-world", 100, 100, c =>
		{
			Graphics g = c.G;
			g.PageUnit = GraphicsUnit.Point;
			g.PageScale = 0.5f;
			g.TranslateTransform(20, 10);
			g.RotateTransform(15);
			g.FillRectangle(Brushes.Orange, 0, 0, 60, 40);
			var pts = new[] { new PointF(60, 40) };
			c.Try("device", () => { Util.TransformPoints(g, "Device", "World", pts); return pts; }, 0.01);
			var back = new[] { new PointF(50, 50) };
			c.Try("world", () => { Util.TransformPoints(g, "World", "Device", back); return back; }, 0.01);
			var page = new[] { new PointF(10, 10) };
			c.Try("page", () => { Util.TransformPoints(g, "Page", "World", page); return page; }, 0.01);
		});
		list.Add("transforms/dpi-and-defaults", c =>
		{
			Graphics g = c.G;
			c.Record("dpix", g.DpiX);
			c.Record("dpiy", g.DpiY);
			c.Record("pageunit", g.PageUnit);
			c.Record("pagescale", g.PageScale);
			c.Record("smoothing", g.SmoothingMode);
			c.Record("interpolation", g.InterpolationMode);
			c.Record("pixeloffset", g.PixelOffsetMode);
			c.Record("compositing", g.CompositingMode);
			c.Record("compositingquality", g.CompositingQuality);
			c.Record("textrendering", g.TextRenderingHint);
			c.Record("textcontrast", g.TextContrast);
			c.Record("renderingorigin", new PointF(g.RenderingOrigin.X, g.RenderingOrigin.Y));
			c.Record("transform.identity", g.Transform.IsIdentity);
			c.Record("clip.infinite", g.Clip.IsInfinite(g));
		});
		list.Add("transforms/invalid-settings", c =>
		{
			Graphics g = c.G;
			c.Throws("smoothing-invalid", () => g.SmoothingMode = SmoothingMode.Invalid);
			c.Throws("interpolation-invalid", () => g.InterpolationMode = InterpolationMode.Invalid);
			c.Throws("pixeloffset-invalid", () => g.PixelOffsetMode = PixelOffsetMode.Invalid);
			c.Throws("pageunit-world", () => g.PageUnit = GraphicsUnit.World);
			c.Throws("singular-transform", () => g.Transform = new Matrix(1, 2, 2, 4, 0, 0));
			c.Throws("textcontrast-20", () => g.TextContrast = 20);
			c.Record("smoothing-after", g.SmoothingMode);
		});
		list.Add("transforms/save-restore", 100, 100, c =>
		{
			Graphics g = c.G;
			GraphicsState s1 = g.Save();
			c.Record("state.type", s1.GetType().FullName);
			g.SetClip(new Rectangle(0, 0, 20, 20));
			g.TranslateTransform(10, 10);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			GraphicsState s2 = g.Save();
			g.TranslateTransform(5, 5);
			g.SetClip(new Rectangle(0, 0, 5, 5));
			g.SmoothingMode = SmoothingMode.None;
			GraphicsState s3 = g.Save();
			g.Restore(s2);
			Util.MatrixData(c, "after-s2", g.Transform);
			c.Record("after-s2.clip", g.ClipBounds);
			c.Record("after-s2.smoothing", g.SmoothingMode);
			g.Restore(s1);
			c.Record("after-s1.identity", g.Transform.IsIdentity);
			c.Record("after-s1.clip-infinite", g.Clip.IsInfinite(g));
			c.Record("after-s1.smoothing", g.SmoothingMode);
			g.TranslateTransform(7, 0);
			g.Restore(s3);
			c.Record("popped-s3-noop.offset", g.Transform.OffsetX);
			g.FillRectangle(Brushes.Red, 0, 0, 10, 10);
		});
		list.Add("transforms/containers", 100, 100, c =>
		{
			Graphics g = c.G;
			g.TranslateTransform(3, 0);
			GraphicsContainer outer = g.BeginContainer();
			c.Record("inner.identity", g.Transform.IsIdentity);
			g.TranslateTransform(10, 0);
			GraphicsContainer inner = g.BeginContainer();
			g.TranslateTransform(20, 0);
			g.EndContainer(outer);
			c.Record("after-outer.offset", g.Transform.OffsetX);
			g.EndContainer(inner);
			c.Record("popped-inner-noop.offset", g.Transform.OffsetX);
			GraphicsState st = g.Save();
			g.BeginContainer();
			g.TranslateTransform(5, 5);
			g.Restore(st);
			c.Record("restore-pops-containers.offset", g.Transform.OffsetX);
			GraphicsContainer mapped = g.BeginContainer(new RectangleF(10, 10, 20, 20), new RectangleF(0, 0, 10, 10), GraphicsUnit.Pixel);
			var pts = new[] { new PointF(0, 0), new PointF(10, 10) };
			c.Try("mapped", () => { Util.TransformPoints(g, "Device", "World", pts); return pts; }, 0.01);
			g.FillRectangle(Brushes.Blue, 0, 0, 10, 10);
			g.EndContainer(mapped);
		});
		list.Add("transforms/container-clip-intersects", 100, 100, c =>
		{
			Graphics g = c.G;
			g.SetClip(new Rectangle(10, 10, 50, 50));
			GraphicsContainer k = g.BeginContainer();
			c.Record("inner.clip-infinite", g.Clip.IsInfinite(g));
			g.SetClip(new Rectangle(40, 40, 50, 50));
			g.FillRectangle(Brushes.Red, 0, 0, 100, 100);
			c.Record("inner.visibleclip", g.VisibleClipBounds);
			g.EndContainer(k);
			c.Record("outer.clip", g.ClipBounds);
		});
		list.Add("transforms/container-rendering-settings", 100, 60, c =>
		{
			Graphics g = c.G;
			g.SmoothingMode = SmoothingMode.AntiAlias;
			GraphicsContainer k = g.BeginContainer();
			c.Record("inner.smoothing", g.SmoothingMode);
			g.FillEllipse(Brushes.Black, 5, 5, 40, 40);
			g.EndContainer(k);
			g.FillEllipse(Brushes.Black, 55, 5, 40, 40);
		});
		list.Add("transforms/rendering-origin-hatch", 60, 60, g =>
		{
			using var hb = new HatchBrush(HatchStyle.LargeCheckerBoard, Color.Black, Color.White);
			g.FillRectangle(hb, 0, 0, 30, 60);
			g.RenderingOrigin = new Point(3, 5);
			g.FillRectangle(hb, 30, 0, 30, 60);
		});
		list.Add("transforms/hatch-under-world-transform", 60, 60, g =>
		{
			using var hb = new HatchBrush(HatchStyle.DiagonalCross, Color.Black, Color.White);
			g.ScaleTransform(2, 2);
			g.RotateTransform(10);
			g.FillRectangle(hb, 0, 0, 30, 30);
		});
		list.Add("transforms/large-coordinates", 100, 100, g =>
		{
			g.TranslateTransform(-1e6f, -1e6f);
			g.FillRectangle(Brushes.Black, 1e6f + 10, 1e6f + 10, 50, 50);
		});
		list.Add("transforms/tiny-scale", 100, 100, g =>
		{
			g.ScaleTransform(1e-3f, 1e-3f);
			g.FillRectangle(Brushes.Black, 10000, 10000, 50000, 50000);
		});
	}
}
