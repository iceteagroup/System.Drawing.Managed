// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;

namespace DrawingCorpus.Cases;

/// <summary>
/// Regions and clipping: combine operations, hit testing, bounds, scans, clip state under transforms and compositing.
/// Includes the scenarios of the earlier clip probe.
/// </summary>
internal static class Regions
{
	/// <summary>
	/// Registers the cases.
	/// </summary>
	/// <param name="list">The list.</param>
	public static void Register(CaseList list)
	{
		var shapes = new (string Name, Func<Region> Make)[]
		{
			("rect", () => new Region(new Rectangle(10, 10, 50, 40))),
			("rectf", () => new Region(new RectangleF(10.5f, 10.25f, 50.5f, 40.75f))),
			("ellipse", () => { using var p = new GraphicsPath(); p.AddEllipse(30, 20, 60, 60); return new Region(p); }),
			("star", () => { using var p = new GraphicsPath(); p.AddPolygon(Util.Star()); return new Region(p); }),
			("star-winding", () => { using var p = new GraphicsPath(FillMode.Winding); p.AddPolygon(Util.Star()); return new Region(p); }),
		};
		string[] ops = { "union", "intersect", "xor", "exclude", "complement" };
		for (int i = 0; i < shapes.Length; i++)
		{
			for (int j = 0; j < shapes.Length; j++)
			{
				if (i == j || (j < i && i != 2 && j != 2))
				{
					continue;
				}

				(string an, Func<Region> a) = shapes[i];
				(string bn, Func<Region> b) = shapes[j];
				foreach (string op in ops)
				{
					list.Add($"regions/{op}-{an}-{bn}", 100, 100, c =>
					{
						using Region r = a();
						using Region s = b();
						switch (op)
						{
							case "union": r.Union(s); break;
							case "intersect": r.Intersect(s); break;
							case "xor": r.Xor(s); break;
							case "exclude": r.Exclude(s); break;
							default: r.Complement(s); break;
						}

						c.G.FillRegion(Brushes.Black, r);
						c.Record("bounds", r.GetBounds(c.G), 1);
						c.Record("empty", r.IsEmpty(c.G));
						c.Record("v.50.50", r.IsVisible(50, 50));
						c.Record("v.15.15", r.IsVisible(15, 15));
						c.Record("v.rect", r.IsVisible(new Rectangle(55, 45, 10, 10)));
						using var m = new Matrix();
						c.Record("scans", r.GetRegionScans(m).Length, 4);
					});
				}
			}
		}

		foreach ((string name, Func<Region> make) in shapes)
		{
			list.Add($"regions/scans-{name}", c =>
			{
				using Region r = make();
				using var m = new Matrix();
				RectangleF[] scans = r.GetRegionScans(m);
				c.Record("count", scans.Length, 2);
				float area = scans.Sum(s => s.Width * s.Height);
				c.Record("area", area, area * 0.02);
				if (scans.Length > 0)
				{
					c.Record("first", scans[0], 1);
					c.Record("last", scans[^1], 1);
				}

				using var rot = new Matrix();
				rot.Rotate(30);
				c.Record("rotated.area", r.GetRegionScans(rot).Sum(s => s.Width * s.Height), area * 0.05);
			});
			list.Add($"regions/clip-fill-{name}", 100, 100, g =>
			{
				using Region r = make();
				g.Clip = r;
				g.FillRectangle(Brushes.Red, 0, 0, 100, 100);
			});
			list.Add($"regions/clip-fill-aa-{name}", 100, 100, g =>
			{
				g.SmoothingMode = SmoothingMode.AntiAlias;
				using Region r = make();
				g.Clip = r;
				g.FillEllipse(Brushes.Red, 0, 0, 100, 100);
			});
			list.Add($"regions/translate-transform-{name}", 100, 100, c =>
			{
				using Region r = make();
				r.Translate(5.5f, -3);
				c.Record("translated", r.GetBounds(c.G), 0.6);
				using var m = new Matrix();
				m.RotateAt(20, new PointF(50, 50));
				r.Transform(m);
				c.Record("rotated", r.GetBounds(c.G), 1.5);
				c.G.FillRegion(Brushes.Black, r);
			});
		}

		list.Add("regions/empty-infinite", c =>
		{
			using var inf = new Region();
			c.Record("inf.isInfinite", inf.IsInfinite(c.G));
			c.Record("inf.isEmpty", inf.IsEmpty(c.G));
			c.Record("inf.bounds", inf.GetBounds(c.G), 1);
			inf.MakeEmpty();
			c.Record("empty.isEmpty", inf.IsEmpty(c.G));
			c.Record("empty.bounds", inf.GetBounds(c.G), 0);
			inf.MakeInfinite();
			c.Record("again.isInfinite", inf.IsInfinite(c.G));
			using var mm = new Matrix();
			mm.Rotate(30);
			inf.Transform(mm);
			c.Record("rotated.isInfinite", inf.IsInfinite(c.G));
			using var r = new Region(new Rectangle(0, 0, 10, 10));
			using var e = new Region(new Rectangle(0, 0, 10, 10));
			e.MakeEmpty();
			r.Intersect(e);
			c.Record("intersect-empty", r.IsEmpty(c.G));
			using var zero = new Region(new Rectangle(5, 5, 0, 10));
			c.Record("zero-width.isEmpty", zero.IsEmpty(c.G));
			using var neg = new Region(new Rectangle(5, 5, -10, 10));
			c.Record("negative.isEmpty", neg.IsEmpty(c.G));
			c.Record("negative.bounds", neg.GetBounds(c.G), 0);
		});
		list.Add("regions/equals-clone", c =>
		{
			using var a = new Region(new Rectangle(0, 0, 10, 10));
			using var b = new Region(new RectangleF(0, 0, 10, 10));
			using var p = new GraphicsPath();
			p.AddEllipse(0, 0, 10, 10);
			using var e = new Region(p);
			c.Record("same", a.Equals(b, c.G));
			c.Record("ellipse", a.Equals(e, c.G));
			using Region clone = a.Clone();
			clone.Translate(50, 0);
			c.Record("orig.bounds", a.GetBounds(c.G));
			c.Record("clone.bounds", clone.GetBounds(c.G));
			using var u = new Region(new Rectangle(0, 0, 5, 10));
			u.Union(new Rectangle(5, 0, 5, 10));
			c.Record("union-equal", u.Equals(a, c.G));
			c.G.ScaleTransform(2, 2);
			c.Record("bounds-ignores-transform", a.GetBounds(c.G));
		});
		list.Add("regions/isvisible-circle", c =>
		{
			using var p = new GraphicsPath();
			p.AddEllipse(0, 0, 100, 100);
			using var r = new Region(p);
			c.Record("corner", r.IsVisible(5, 5));
			c.Record("centre", r.IsVisible(50, 50));
			c.Record("rect-corner", r.IsVisible(new Rectangle(0, 0, 5, 5)));
			c.Record("rect-centre", r.IsVisible(new Rectangle(45, 45, 5, 5)));
			c.Record("edge.0.50", r.IsVisible(0, 50));
			c.Record("edge.99.50", r.IsVisible(99, 50));
			c.Record("edge.100.50", r.IsVisible(100, 50));
			c.Record("pointf.0.5.50", r.IsVisible(new PointF(0.5f, 50)));
		});
		list.Add("regions/isvisible-rect-edges", c =>
		{
			using var r = new Region(new RectangleF(10, 10, 20, 20));
			foreach (float v in new[] { 9.5f, 9.99f, 10f, 10.5f, 29.5f, 29.99f, 30f })
			{
				c.Record("x" + Util.N(v), r.IsVisible(v, 20f));
			}

			using var rf = new Region(new RectangleF(10.5f, 10.5f, 20f, 20f));
			foreach (float v in new[] { 10f, 10.4f, 10.5f, 10.6f, 30.4f, 30.5f })
			{
				c.Record("half.x" + Util.N(v), rf.IsVisible(v, 20f));
			}
		});
		list.Add("regions/data-roundtrip", c =>
		{
			using var p = new GraphicsPath();
			p.AddEllipse(0, 0, 40, 30);
			using var r = new Region(p);
			r.Union(new Rectangle(30, 30, 20, 20));
			object? data = Dyn.Call(r, "GetRegionData");
			c.Record("hasdata", data != null);
			using var r2 = (Region)Dyn.New("System.Drawing.Region", data);
			c.Record("equal", r.Equals(r2, c.G));
			c.Record("bounds", r2.GetBounds(c.G), 0.5);
		});

		// Clip state (clip probe).
		list.Add("regions/clip-rotated-after-reset", 100, 100, c =>
		{
			Graphics g = c.G;
			g.TranslateTransform(50, 50);
			g.RotateTransform(45);
			g.SetClip(new RectangleF(-20, -20, 40, 40));
			g.ResetTransform();
			g.FillRectangle(Brushes.Red, 0, 0, 100, 100);
			c.Record("clipbounds", g.ClipBounds, 0.1);
		});
		list.Add("regions/clip-device-space", 100, 100, c =>
		{
			Graphics g = c.G;
			g.ScaleTransform(2, 2);
			g.SetClip(new Rectangle(10, 10, 10, 10));
			c.Record("world", g.ClipBounds);
			g.ResetTransform();
			c.Record("device", g.ClipBounds);
			g.FillRectangle(Brushes.Red, 0, 0, 100, 100);
			g.TranslateTransform(5, 5);
			c.Record("translated", g.ClipBounds);
			using Region r = g.Clip;
			c.Record("getter", r.GetBounds(g));
			g.Clip = new Region(new Rectangle(0, 0, 10, 10));
			g.ResetTransform();
			c.Record("setter", g.ClipBounds);
		});
		list.Add("regions/clip-ops", 100, 100, c =>
		{
			Graphics g = c.G;
			g.SetClip(new Rectangle(10, 10, 40, 40));
			g.IntersectClip(new Rectangle(25, 25, 50, 50));
			c.Record("intersect", g.ClipBounds);
			g.IntersectClip(new RectangleF(20, 20, 20, 20));
			c.Record("intersectf", g.ClipBounds);
			g.SetClip(new Rectangle(20, 20, 30, 30));
			g.ExcludeClip(new Rectangle(30, 30, 10, 10));
			g.FillRectangle(Brushes.Red, 0, 0, 100, 100);
			g.TranslateClip(10, 0);
			c.Record("translate", g.ClipBounds);
			g.TranslateClip(0.5f, 0f);
			c.Record("translatef", g.ClipBounds);
			using (var r = new Region(new Rectangle(0, 0, 40, 100)))
			{
				g.IntersectClip(r);
			}

			c.Record("intersect-region", g.ClipBounds);
			using (var r = new Region(new Rectangle(0, 0, 35, 100)))
			{
				g.ExcludeClip(r);
			}

			c.Record("exclude-region", g.ClipBounds);
			g.FillRectangle(Brushes.Blue, 0, 0, 100, 100);
			g.ResetClip();
			c.Record("reset.infinite", g.Clip.IsInfinite(g));
			c.Record("reset.isClipEmpty", g.IsClipEmpty);
			g.ScaleTransform(2, 2);
			g.SetClip(new Rectangle(0, 0, 10, 10));
			g.TranslateClip(5, 0);
			c.Record("translate-scaled", g.ClipBounds);
		});
		foreach (CombineMode mode in Util.Values<CombineMode>())
		{
			list.Add($"regions/setclip-combine-{Util.Slug(mode)}", 100, 100, c =>
			{
				Graphics g = c.G;
				g.SetClip(new Rectangle(10, 10, 50, 50));
				using var p = new GraphicsPath();
				p.AddEllipse(30, 30, 60, 60);
				g.SetClip(p, mode);
				g.FillRectangle(Brushes.Green, 0, 0, 100, 100);
				c.Record("bounds", g.ClipBounds, 1);
				c.Record("empty", g.IsClipEmpty);
			});
		}

		list.Add("regions/visible-clip-bounds", 100, 100, c =>
		{
			Graphics g = c.G;
			c.Record("initial", g.VisibleClipBounds);
			c.Record("initial.clipbounds-huge", g.ClipBounds.Width > 1e6);
			g.TranslateTransform(10, 10);
			c.Record("translated", g.VisibleClipBounds);
			g.ResetTransform();
			g.SetClip(new Rectangle(-10, 90, 50, 50));
			c.Record("clipped", g.VisibleClipBounds);
			c.Try("isvisible.5.95", () => Dyn.Call(g, "IsVisible", 5, 95));
			c.Try("isvisible.50.95", () => Dyn.Call(g, "IsVisible", 50, 95));
			c.Try("isvisible.rect", () => Dyn.Call(g, "IsVisible", new Rectangle(35, 80, 10, 15)));
			c.Try("isvisible.pointf", () => Dyn.Call(g, "IsVisible", new PointF(5, 50)));
			c.Try("isvisibleclipempty", () => g.IsVisibleClipEmpty);
		});
		list.Add("regions/clip-compositing-sourceover", 40, 40, c =>
		{
			using (var b = new SolidBrush(Color.FromArgb(128, 0, 0, 255)))
			{
				c.G.FillRectangle(b, 0, 0, 40, 40);
			}

			c.G.SetClip(new Rectangle(10, 10, 20, 20));
			using (var b = new SolidBrush(Color.FromArgb(128, 255, 0, 0)))
			{
				c.G.FillRectangle(b, 0, 0, 40, 40);
			}

			c.Pixel("in", 20, 20);
			c.Pixel("out", 5, 5);
		});
		list.AddTransparent("regions/clip-compositing-sourcecopy-transparent", 40, 40, g =>
		{
			g.SetClip(new Rectangle(10, 10, 20, 20));
			g.CompositingMode = CompositingMode.SourceCopy;
			using var b = new SolidBrush(Color.FromArgb(128, 255, 0, 0));
			g.FillRectangle(b, 0, 0, 40, 40);
		});
		list.AddTransparent("regions/clip-ellipse-edge-aliasing", 40, 40, g =>
		{
			using var p = new GraphicsPath();
			p.AddEllipse(0, 0, 40, 40);
			g.SetClip(p);
			g.FillRectangle(Brushes.Red, 0, 0, 40, 40);
		});
		list.AddTransparent("regions/clip-ellipse-edge-aliasing-aa", 40, 40, g =>
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using var p = new GraphicsPath();
			p.AddEllipse(0, 0, 40, 40);
			g.SetClip(p);
			g.FillRectangle(Brushes.Red, 0, 0, 40, 40);
		});
		list.Add("regions/clip-fractional-rect", 40, 40, g =>
		{
			g.SetClip(new RectangleF(5.5f, 5.3f, 20.2f, 20.7f));
			g.FillRectangle(Brushes.Black, 0, 0, 40, 40);
		});
		list.Add("regions/clip-fractional-rect-aa", 40, 40, g =>
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			g.SetClip(new RectangleF(5.5f, 5.3f, 20.2f, 20.7f));
			g.FillRectangle(Brushes.Black, 0, 0, 40, 40);
		});
		list.Add("regions/clip-drawstring-translate", 200, 60, g =>
		{
			g.SetClip(new Rectangle(100, 0, 100, 60));
			g.TranslateTransform(100, 0);
			using var f = new Font(Fonts.Sans, 20);
			g.DrawString("WWWW", f, Brushes.Black, new RectangleF(0, 0, 100, 60));
		});
		list.Add("regions/clip-then-drawimage", 60, 40, g =>
		{
			using Bitmap img = Util.RedBlue();
			g.SetClip(new Rectangle(0, 0, 30, 40));
			g.DrawImage(img, 0, 0, 60, 40);
		});
		list.Add("regions/clip-empty-draws-nothing", 40, 40, c =>
		{
			c.G.SetClip(new Rectangle(0, 0, 0, 0));
			c.Record("isClipEmpty", c.G.IsClipEmpty);
			c.G.FillRectangle(Brushes.Black, 0, 0, 40, 40);
		});
	}
}
