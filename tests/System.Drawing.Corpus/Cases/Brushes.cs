// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace DrawingCorpus.Cases;

/// <summary>
/// Brushes: solid, all hatch styles, linear and path gradients, texture brushes. Includes the scenarios of the
/// earlier brush probe.
/// </summary>
internal static class BrushCases
{
	/// <summary>
	/// Registers the cases.
	/// </summary>
	/// <param name="list">The list.</param>
	public static void Register(CaseList list)
	{
		foreach (HatchStyle hs in Util.Values<HatchStyle>())
		{
			list.Add($"brushes/hatch-{Util.Slug(hs)}", 32, 32, g =>
			{
				using var b = new HatchBrush(hs, Color.Black, Color.White);
				g.FillRectangle(b, 0, 0, 32, 32);
			});
		}

		list.Add("brushes/hatch-colors-alpha", 64, 32, g =>
		{
			using var b = new HatchBrush(HatchStyle.DiagonalCross, Color.FromArgb(200, 255, 0, 0), Color.FromArgb(60, 0, 0, 255));
			g.FillRectangle(Brushes.Yellow, 0, 0, 64, 16);
			g.FillRectangle(b, 0, 0, 64, 32);
		});
		list.Add("brushes/hatch-default-background", 32, 32, c =>
		{
			using var b = new HatchBrush(HatchStyle.Cross, Color.Red);
			c.Record("background", b.BackgroundColor);
			c.Record("foreground", b.ForegroundColor);
			c.Record("style", b.HatchStyle);
			c.G.FillRectangle(b, 0, 0, 32, 32);
		});
		list.Add("brushes/hatch-offset-fill", 40, 40, g =>
		{
			using var b = new HatchBrush(HatchStyle.Weave, Color.Black, Color.White);
			g.FillRectangle(b, 3, 5, 30, 30);
			g.FillEllipse(b, 20, 20, 19, 19);
		});
		list.Add("brushes/hatch-aa-ellipse", 60, 60, g =>
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using var b = new HatchBrush(HatchStyle.LargeGrid, Color.Navy, Color.LightYellow);
			g.FillEllipse(b, 5, 5, 50, 50);
		});
		list.Add("brushes/hatch-invalid", c => c.Throws("ex", () => new HatchBrush((HatchStyle)99, Color.Black)));

		// Linear gradients.
		foreach (LinearGradientMode mode in Util.Values<LinearGradientMode>())
		{
			list.Add($"brushes/linear-mode-{Util.Slug(mode)}", 120, 60, c =>
			{
				using var b = new LinearGradientBrush(new RectangleF(10, 5, 100, 50), Color.Red, Color.Blue, mode);
				c.G.FillRectangle(b, 0, 0, 120, 60);
				Util.MatrixData(c, "transform", b.Transform, 1e-3);
				c.Record("rectangle", b.Rectangle);
			});
		}

		foreach (float angle in new[] { 0f, 30f, 45f, 90f, 135f, 180f, 225f, 300f, -45f })
		{
			list.Add($"brushes/linear-angle-{Util.N(angle)}", 120, 60, c =>
			{
				using var b = new LinearGradientBrush(new RectangleF(0, 0, 120, 60), Color.Yellow, Color.DarkGreen, angle);
				c.G.FillRectangle(b, 0, 0, 120, 60);
				Util.MatrixData(c, "transform", b.Transform, 1e-3);
			});
			list.Add($"brushes/linear-angle-{Util.N(angle)}-noscale", 120, 60, c =>
			{
				using var b = new LinearGradientBrush(new RectangleF(0, 0, 120, 60), Color.Yellow, Color.DarkGreen, angle, false);
				c.G.FillRectangle(b, 0, 0, 120, 60);
				Util.MatrixData(c, "transform", b.Transform, 1e-3);
			});
		}

		var pointPairs = new (string Name, PointF A, PointF B)[]
		{
			("horizontal", new(0, 0), new(100, 0)),
			("vertical", new(0, 0), new(0, 60)),
			("diagonal", new(0, 0), new(100, 100)),
			("reversed", new(100, 0), new(0, 0)),
			("short", new(40, 20), new(60, 30)),
		};
		foreach ((string name, PointF a, PointF b2) in pointPairs)
		{
			list.Add($"brushes/linear-points-{name}", 120, 60, c =>
			{
				using var b = new LinearGradientBrush(a, b2, Color.Red, Color.Blue);
				c.G.FillRectangle(b, 0, 0, 120, 60);
				Util.MatrixData(c, "transform", b.Transform, 1e-3);
				c.Record("rectangle", b.Rectangle, 1e-3);
				c.Record("wrapmode", b.WrapMode);
			});
		}

		foreach (WrapMode wm in Util.Values<WrapMode>())
		{
			list.Add($"brushes/linear-wrap-{Util.Slug(wm)}", 120, 40, c =>
			{
				using var b = new LinearGradientBrush(new PointF(40, 0), new PointF(70, 0), Color.Red, Color.Blue);
				c.Throws("set", () => b.WrapMode = wm);
				c.G.FillRectangle(b, 0, 0, 120, 40);
			});
		}

		list.Add("brushes/linear-blend", 120, 40, c =>
		{
			using var b = new LinearGradientBrush(new RectangleF(0, 0, 120, 40), Color.Black, Color.White, 0f);
			b.Blend = new Blend { Factors = new[] { 0f, 1f, 0.2f, 1f }, Positions = new[] { 0f, 0.3f, 0.6f, 1f } };
			c.G.FillRectangle(b, 0, 0, 120, 40);
			c.Record("factors", b.Blend!.Factors);
		});
		list.Add("brushes/linear-interpolation-colors", 120, 40, c =>
		{
			using var b = new LinearGradientBrush(new RectangleF(0, 0, 120, 40), Color.Black, Color.White, 0f);
			b.InterpolationColors = new ColorBlend { Colors = new[] { Color.Red, Color.Yellow, Color.Lime, Color.Blue }, Positions = new[] { 0f, 0.2f, 0.7f, 1f } };
			c.G.FillRectangle(b, 0, 0, 120, 40);
			c.Record("count", b.InterpolationColors.Colors.Length);
			c.Throws("blend-after-interp", () => _ = b.Blend);
		});
		list.Add("brushes/linear-interpolation-invalid", c =>
		{
			using var b = new LinearGradientBrush(new RectangleF(0, 0, 120, 40), Color.Black, Color.White, 0f);
			c.Throws("not-starting-0", () => b.InterpolationColors = new ColorBlend { Colors = new[] { Color.Red, Color.Blue }, Positions = new[] { 0.1f, 1f } });
			c.Throws("one-color", () => b.InterpolationColors = new ColorBlend { Colors = new[] { Color.Red }, Positions = new[] { 0f } });
			c.Throws("blend-mismatch", () => b.Blend = new Blend { Factors = new[] { 0f, 1f }, Positions = new[] { 0f } });
			c.Throws("empty-rect", () => new LinearGradientBrush(new RectangleF(0, 0, 0, 10), Color.Red, Color.Blue, 0f));
			c.Throws("same-points", () => new LinearGradientBrush(new PointF(5, 5), new PointF(5, 5), Color.Red, Color.Blue));
		});
		foreach (float focus in new[] { 0f, 0.3f, 0.5f, 1f })
		{
			list.Add($"brushes/linear-sigma-{Util.N(focus)}", 120, 30, g =>
			{
				using var b = new LinearGradientBrush(new RectangleF(0, 0, 120, 30), Color.Black, Color.White, 0f);
				b.SetSigmaBellShape(focus);
				g.FillRectangle(b, 0, 0, 120, 30);
			});
			list.Add($"brushes/linear-triangular-{Util.N(focus)}", 120, 30, g =>
			{
				using var b = new LinearGradientBrush(new RectangleF(0, 0, 120, 30), Color.Black, Color.White, 0f);
				b.SetBlendTriangularShape(focus, 0.8f);
				g.FillRectangle(b, 0, 0, 120, 30);
			});
		}

		list.Add("brushes/linear-gamma", 120, 40, g =>
		{
			using var a = new LinearGradientBrush(new RectangleF(0, 0, 120, 20), Color.Red, Color.Lime, 0f);
			using var b = new LinearGradientBrush(new RectangleF(0, 20, 120, 20), Color.Red, Color.Lime, 0f) { GammaCorrection = true };
			g.FillRectangle(a, 0, 0, 120, 20);
			g.FillRectangle(b, 0, 20, 120, 20);
		});
		list.Add("brushes/linear-alpha-colors", 120, 40, g =>
		{
			g.FillRectangle(Brushes.Black, 0, 0, 60, 40);
			using var b = new LinearGradientBrush(new RectangleF(0, 0, 120, 40), Color.FromArgb(0, 255, 0, 0), Color.FromArgb(255, 0, 0, 255), 0f);
			g.FillRectangle(b, 0, 0, 120, 40);
		});
		list.Add("brushes/linear-transform-rotate", 100, 100, c =>
		{
			using var b = new LinearGradientBrush(new RectangleF(0, 0, 100, 100), Color.Red, Color.Blue, 0f);
			b.TranslateTransform(-50, -50, MatrixOrder.Append);
			b.RotateTransform(90, MatrixOrder.Append);
			b.TranslateTransform(50, 50, MatrixOrder.Append);
			c.G.FillRectangle(b, 0, 0, 100, 100);
			Util.MatrixData(c, "transform", b.Transform, 1e-3);
		});
		list.Add("brushes/linear-transform-multiply-reset", 100, 40, c =>
		{
			using var b = new LinearGradientBrush(new RectangleF(0, 0, 100, 100), Color.Red, Color.Blue, 0f);
			using var m = new Matrix();
			m.Scale(0.5f, 1f);
			b.MultiplyTransform(m);
			c.G.FillRectangle(b, 0, 0, 100, 20);
			b.ResetTransform();
			c.G.FillRectangle(b, 0, 20, 100, 20);
			Matrix t = b.Transform;
			t.Translate(10, 0);
			c.Record("getter-copy-identity", b.Transform.IsIdentity);
		});
		list.Add("brushes/linear-under-world-transform", 100, 100, g =>
		{
			using var b = new LinearGradientBrush(new RectangleF(0, 0, 50, 50), Color.Red, Color.Blue, 0f);
			g.TranslateTransform(20, 20);
			g.RotateTransform(30);
			g.FillRectangle(b, 0, 0, 60, 60);
		});
		list.Add("brushes/linear-clone-props", c =>
		{
			using var b = new LinearGradientBrush(new RectangleF(0, 0, 10, 10), Color.Red, Color.Blue, 30f);
			using var clone = (LinearGradientBrush)b.Clone();
			c.Record("colors0", clone.LinearColors[0]);
			c.Record("colors1", clone.LinearColors[1]);
			c.Record("wrap", clone.WrapMode);
			c.Record("gamma", clone.GammaCorrection);
			c.Record("blend.count", clone.Blend!.Factors.Length);
			Util.MatrixData(c, "transform", clone.Transform, 1e-3);
		});

		// Path gradients.
		var pgShapes = new (string Name, Func<PathGradientBrush> Make)[]
		{
			("ellipse", () => { var p = new GraphicsPath(); p.AddEllipse(10, 10, 80, 60); return new PathGradientBrush(p); }),
			("rect", () => { var p = new GraphicsPath(); p.AddRectangle(new RectangleF(10, 10, 80, 60)); return new PathGradientBrush(p); }),
			("triangle-points", () => new PathGradientBrush(new PointF[] { new(50, 5), new(95, 75), new(5, 75) })),
			("star-points", () => new PathGradientBrush(Util.Star(50, 40, 38))),
		};
		foreach ((string name, Func<PathGradientBrush> make) in pgShapes)
		{
			list.Add($"brushes/pathgradient-{name}", 100, 80, c =>
			{
				using PathGradientBrush b = make();
				b.CenterColor = Color.White;
				b.SurroundColors = new[] { Color.Navy };
				c.G.FillRectangle(b, 0, 0, 100, 80);
				c.Record("center", b.CenterPoint, 0.05);
				c.Record("rectangle", b.Rectangle, 0.05);
				c.Record("wrap", b.WrapMode);
			});
			list.Add($"brushes/pathgradient-{name}-surround-multi", 100, 80, g =>
			{
				using PathGradientBrush b = make();
				b.CenterColor = Color.White;
				try
				{
					b.SurroundColors = new[] { Color.Red, Color.Lime, Color.Blue, Color.Yellow, Color.Magenta };
				}
				catch (ArgumentException)
				{
					b.SurroundColors = new[] { Color.Red, Color.Lime, Color.Blue };
				}

				g.FillRectangle(b, 0, 0, 100, 80);
			});
			list.Add($"brushes/pathgradient-{name}-focus", 100, 80, g =>
			{
				using PathGradientBrush b = make();
				b.CenterColor = Color.Yellow;
				b.SurroundColors = new[] { Color.DarkRed };
				b.FocusScales = new PointF(0.5f, 0.3f);
				g.FillRectangle(b, 0, 0, 100, 80);
			});
			list.Add($"brushes/pathgradient-{name}-centerpoint", 100, 80, g =>
			{
				using PathGradientBrush b = make();
				b.CenterColor = Color.White;
				b.SurroundColors = new[] { Color.Black };
				b.CenterPoint = new PointF(30, 30);
				g.FillRectangle(b, 0, 0, 100, 80);
			});
		}

		foreach (WrapMode wm in Util.Values<WrapMode>())
		{
			list.Add($"brushes/pathgradient-wrap-{Util.Slug(wm)}", 120, 80, g =>
			{
				using var b = new PathGradientBrush(new PointF[] { new(30, 10), new(60, 40), new(30, 70), new(0, 40) }, wm);
				b.CenterColor = Color.White;
				b.SurroundColors = new[] { Color.Green };
				g.FillRectangle(b, 0, 0, 120, 80);
			});
		}

		list.Add("brushes/pathgradient-blend", 100, 80, g =>
		{
			using var p = new GraphicsPath();
			p.AddEllipse(5, 5, 90, 70);
			using var b = new PathGradientBrush(p) { CenterColor = Color.White, SurroundColors = new[] { Color.Black } };
			b.Blend = new Blend { Factors = new[] { 0f, 1f, 0f, 1f }, Positions = new[] { 0f, 0.4f, 0.7f, 1f } };
			g.FillRectangle(b, 0, 0, 100, 80);
		});
		list.Add("brushes/pathgradient-interpolation-colors", 100, 80, g =>
		{
			using var p = new GraphicsPath();
			p.AddEllipse(5, 5, 90, 70);
			using var b = new PathGradientBrush(p);
			b.InterpolationColors = new ColorBlend { Colors = new[] { Color.Blue, Color.Lime, Color.Red }, Positions = new[] { 0f, 0.5f, 1f } };
			g.FillRectangle(b, 0, 0, 100, 80);
		});
		list.Add("brushes/pathgradient-sigma-triangular", 200, 80, g =>
		{
			using var p = new GraphicsPath();
			p.AddEllipse(5, 5, 90, 70);
			using var b = new PathGradientBrush(p) { CenterColor = Color.White, SurroundColors = new[] { Color.Black } };
			b.SetSigmaBellShape(0.5f);
			g.FillRectangle(b, 0, 0, 100, 80);
			using var p2 = new GraphicsPath();
			p2.AddEllipse(105, 5, 90, 70);
			using var b2 = new PathGradientBrush(p2) { CenterColor = Color.White, SurroundColors = new[] { Color.Black } };
			b2.SetBlendTriangularShape(0.3f);
			g.FillRectangle(b2, 100, 0, 100, 80);
		});
		list.Add("brushes/pathgradient-transform", 100, 100, g =>
		{
			using var p = new GraphicsPath();
			p.AddEllipse(0, 0, 50, 50);
			using var b = new PathGradientBrush(p) { CenterColor = Color.White, SurroundColors = new[] { Color.Purple } };
			b.ScaleTransform(1.5f, 1f);
			b.RotateTransform(30, MatrixOrder.Append);
			b.TranslateTransform(30, 10, MatrixOrder.Append);
			g.FillRectangle(b, 0, 0, 100, 100);
		});
		list.Add("brushes/pathgradient-props", c =>
		{
			using var p = new GraphicsPath();
			p.AddRectangle(new RectangleF(0, 0, 40, 20));
			using var b = new PathGradientBrush(p);
			c.Record("center.default", b.CenterPoint, 0.01);
			c.Record("centercolor.default", b.CenterColor);
			c.Record("surround.count", b.SurroundColors.Length);
			c.Record("surround0", b.SurroundColors[0]);
			c.Record("focus.default", b.FocusScales);
			c.Record("blend.count", b.Blend!.Factors.Length);
			c.Throws("too-many-surround", () => b.SurroundColors = new Color[10]);
			c.Throws("two-points", () => new PathGradientBrush(new PointF[] { new(0, 0), new(1, 1) }));
		});

		// Texture brushes.
		foreach (WrapMode wm in Util.Values<WrapMode>())
		{
			list.Add($"brushes/texture-wrap-{Util.Slug(wm)}", 100, 80, g =>
			{
				using Bitmap img = Util.Pattern(16, 12);
				using var b = new TextureBrush(img, wm);
				g.FillRectangle(b, 0, 0, 100, 80);
			});
			list.Add($"brushes/texture-wrap-{Util.Slug(wm)}-offset", 100, 80, g =>
			{
				using Bitmap img = Util.Pattern(16, 12);
				using var b = new TextureBrush(img, wm);
				b.TranslateTransform(7, 5);
				g.FillRectangle(b, 0, 0, 100, 80);
			});
		}

		list.Add("brushes/texture-scaled", 100, 80, g =>
		{
			using Bitmap img = Util.Pattern(16, 12);
			using var b = new TextureBrush(img);
			b.ScaleTransform(3, 2.5f);
			g.FillRectangle(b, 0, 0, 100, 80);
		});
		list.Add("brushes/texture-rotated", 100, 80, g =>
		{
			using Bitmap img = Util.Pattern(16, 12);
			using var b = new TextureBrush(img);
			b.RotateTransform(30);
			b.ScaleTransform(2, 2, MatrixOrder.Append);
			g.FillRectangle(b, 0, 0, 100, 80);
		});
		foreach (InterpolationMode im in new[] { InterpolationMode.NearestNeighbor, InterpolationMode.Bilinear, InterpolationMode.HighQualityBicubic })
		{
			list.Add($"brushes/texture-scaled-interp-{Util.Slug(im)}", 100, 80, g =>
			{
				g.InterpolationMode = im;
				using Bitmap img = Util.Pattern(8, 8);
				using var b = new TextureBrush(img);
				b.ScaleTransform(5, 5);
				g.FillRectangle(b, 0, 0, 100, 80);
			});
		}

		list.Add("brushes/texture-src-rect", 100, 80, g =>
		{
			using Bitmap img = Util.Pattern(32, 32);
			using var b = new TextureBrush(img, new Rectangle(8, 4, 12, 10));
			g.FillRectangle(b, 0, 0, 100, 80);
		});
		list.Add("brushes/texture-alpha", 100, 80, g =>
		{
			g.FillRectangle(Brushes.Black, 0, 0, 50, 80);
			using Bitmap img = Util.Pattern(16, 16, alpha: true);
			using var b = new TextureBrush(img);
			g.FillRectangle(b, 0, 0, 100, 80);
		});
		list.Add("brushes/texture-image-attributes", 100, 80, g =>
		{
			using Bitmap img = Util.Pattern(16, 16);
			using var ia = new ImageAttributes();
			ia.SetColorMatrix(new ColorMatrix(new[]
			{
				new[] { 0.3f, 0.3f, 0.3f, 0f, 0f },
				new[] { 0.59f, 0.59f, 0.59f, 0f, 0f },
				new[] { 0.11f, 0.11f, 0.11f, 0f, 0f },
				new[] { 0f, 0f, 0f, 1f, 0f },
				new[] { 0f, 0f, 0f, 0f, 1f },
			}));
			using var b = new TextureBrush(img, new Rectangle(0, 0, 16, 16), ia);
			g.FillRectangle(b, 0, 0, 100, 80);
		});
		list.Add("brushes/texture-ellipse-aa", 100, 80, g =>
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using Bitmap img = Util.Pattern(16, 12);
			using var b = new TextureBrush(img);
			g.FillEllipse(b, 5, 5, 90, 70);
		});
		list.Add("brushes/texture-under-world-transform", 100, 80, g =>
		{
			using Bitmap img = Util.Pattern(16, 12);
			using var b = new TextureBrush(img);
			g.TranslateTransform(10, 10);
			g.ScaleTransform(2, 2);
			g.FillRectangle(b, 0, 0, 40, 30);
		});
		list.Add("brushes/texture-props", c =>
		{
			using Bitmap img = Util.Pattern(16, 12);
			using var b = new TextureBrush(img, WrapMode.TileFlipXY);
			c.Record("wrap", b.WrapMode);
			c.Record("image.size", (SizeF)b.Image.Size);
			c.Record("transform.identity", b.Transform.IsIdentity);
			c.Throws("bad-src-rect", () => new TextureBrush(img, new Rectangle(10, 10, 20, 20)));
			c.Throws("bad-wrap", () => b.WrapMode = (WrapMode)7);
		});
		list.Add("brushes/solid-props", c =>
		{
			using var b = new SolidBrush(Color.FromArgb(10, 20, 30, 40));
			c.Record("color", b.Color);
			b.Color = Color.Coral;
			c.Record("color2", b.Color);
			using var clone = (SolidBrush)b.Clone();
			c.Record("clone", clone.Color);
			c.Throws("system-brush-modify", () => ((SolidBrush)Brushes.Red).Color = Color.Blue);
			c.Record("system-brush-after", ((SolidBrush)Brushes.Red).Color);
		});
		list.Add("brushes/solid-known-colors", 160, 40, g =>
		{
			Color[] colors = { Color.AliceBlue, Color.Coral, Color.DarkOrchid, Color.Gold, Color.LightSeaGreen, Color.MediumVioletRed, Color.SlateGray, Color.Tomato };
			for (int i = 0; i < colors.Length; i++)
			{
				using var b = new SolidBrush(colors[i]);
				g.FillRectangle(b, i * 20, 0, 20, 40);
			}
		});
	}
}
