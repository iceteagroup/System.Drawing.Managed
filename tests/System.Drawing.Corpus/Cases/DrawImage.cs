// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace DrawingCorpus.Cases;

/// <summary>
/// DrawImage overloads, interpolation, transforms, source rectangles, wrap modes; ImageAttributes.
/// Includes the scenarios of the earlier image probe.
/// </summary>
internal static class DrawImageCases
{
	/// <summary>
	/// Registers the cases.
	/// </summary>
	/// <param name="list">The list.</param>
	public static void Register(CaseList list)
	{
		InterpolationMode[] modes =
		{
			InterpolationMode.Default, InterpolationMode.Low, InterpolationMode.High, InterpolationMode.Bilinear,
			InterpolationMode.Bicubic, InterpolationMode.NearestNeighbor, InterpolationMode.HighQualityBilinear, InterpolationMode.HighQualityBicubic,
		};
		foreach (InterpolationMode im in modes)
		{
			string s = Util.Slug(im);
			list.Add($"drawimage/upscale-{s}", 100, 80, g =>
			{
				g.InterpolationMode = im;
				using Bitmap img = Util.Pattern(10, 8);
				g.DrawImage(img, new Rectangle(0, 0, 100, 80));
			});
			list.Add($"drawimage/upscale-redblue-{s}", 100, 60, g =>
			{
				g.InterpolationMode = im;
				using Bitmap img = Util.RedBlue();
				g.DrawImage(img, new Rectangle(10, 10, 80, 40));
			});
			list.Add($"drawimage/downscale-{s}", 40, 30, g =>
			{
				g.InterpolationMode = im;
				using Bitmap img = Util.Pattern(160, 120);
				g.DrawImage(img, new Rectangle(0, 0, 40, 30));
			});
			list.Add($"drawimage/downscale-checker-{s}", 20, 20, c =>
			{
				c.G.InterpolationMode = im;
				using Bitmap img = Util.Checker(200, 200);
				c.G.DrawImage(img, new Rectangle(0, 0, 20, 20));
				c.Pixel("centre", 10, 10, 24);
			});
			list.Add($"drawimage/rotated-{s}", 100, 100, g =>
			{
				g.InterpolationMode = im;
				using Bitmap img = Util.Pattern(40, 30);
				g.TranslateTransform(50, 50);
				g.RotateTransform(30);
				g.DrawImage(img, -20, -15);
			});
			list.Add($"drawimage/alpha-upscale-{s}", 80, 80, g =>
			{
				g.InterpolationMode = im;
				g.FillRectangle(Brushes.Black, 0, 0, 40, 80);
				using Bitmap img = Util.Pattern(8, 8, alpha: true);
				g.DrawImage(img, new Rectangle(0, 0, 80, 80));
			});
		}

		foreach (PixelOffsetMode pom in new[] { PixelOffsetMode.Default, PixelOffsetMode.Half, PixelOffsetMode.HighQuality })
		{
			list.Add($"drawimage/upscale-nearest-pixeloffset-{Util.Slug(pom)}", 80, 40, g =>
			{
				g.InterpolationMode = InterpolationMode.NearestNeighbor;
				g.PixelOffsetMode = pom;
				using Bitmap img = Util.Pattern(8, 4);
				g.DrawImage(img, new Rectangle(0, 0, 80, 40));
			});
		}

		list.Add("drawimage/unscaled-1to1", 40, 30, g =>
		{
			using Bitmap img = Util.Pattern(20, 10);
			g.DrawImage(img, 3, 4);
			g.DrawImageUnscaled(img, 15, 18);
		});
		list.Add("drawimage/unscaled-hq-exact-copy", 40, 30, c =>
		{
			c.G.InterpolationMode = InterpolationMode.HighQualityBicubic;
			using Bitmap img = Util.RedBlue();
			c.G.DrawImage(img, 3, 4);
			c.Pixel("tl", 3, 4, 0);
			c.Pixel("br", 22, 13, 0);
			c.Pixel("left-outside", 2, 4, 0);
		});
		list.Add("drawimage/fractional-position", 40, 40, g =>
		{
			using Bitmap img = Util.RedBlue();
			g.DrawImage(img, 3.5f, 3.5f);
			g.DrawImage(img, 5.25f, 20.75f);
		});
		list.Add("drawimage/fractional-dest-width", 40, 40, g =>
		{
			using var src = new Bitmap(10, 10);
			using (var sg = Graphics.FromImage(src))
			{
				sg.Clear(Color.Red);
			}

			g.DrawImage(src, new RectangleF(5, 5, 2.5f, 20));
			g.DrawImage(src, new RectangleF(15.5f, 5.5f, 10, 10));
		});
		list.Add("drawimage/dpi-physical-size", 60, 60, g =>
		{
			using var img = new Bitmap(40, 40);
			using (var ig = Graphics.FromImage(img))
			{
				ig.Clear(Color.Blue);
			}

			img.SetResolution(192, 192);
			g.DrawImage(img, 0, 0);
		});
		list.Add("drawimage/dpi-unscaled", 60, 60, g =>
		{
			using var img = new Bitmap(40, 40);
			using (var ig = Graphics.FromImage(img))
			{
				ig.Clear(Color.Blue);
			}

			img.SetResolution(48, 48);
			g.DrawImageUnscaled(img, 0, 0);
		});
		list.Add("drawimage/unscaled-and-clipped", 60, 60, g =>
		{
			using Bitmap img = Util.Pattern(40, 40);
			g.TranslateTransform(5, 5);
			g.DrawImageUnscaledAndClipped(img, new Rectangle(10, 10, 20, 15));
		});
		list.Add("drawimage/negative-dest-width-mirror", 60, 40, g =>
		{
			using Bitmap img = Util.RedBlue();
			g.DrawImage(img, new Rectangle(50, 5, -40, 20));
		});
		list.Add("drawimage/negative-dest-height-flip", 60, 40, g =>
		{
			using Bitmap img = Util.Pattern(20, 10);
			g.DrawImage(img, new Rectangle(5, 35, 40, -30));
		});
		list.Add("drawimage/src-rect-right-half", 60, 60, g =>
		{
			using Bitmap img = Util.RedBlue();
			g.DrawImage(img, new RectangleF(10, 10, 40, 40), new RectangleF(10, 0, 10, 10), GraphicsUnit.Pixel);
		});
		list.Add("drawimage/src-rect-fractional", 60, 30, g =>
		{
			using Bitmap img = Util.RedBlue();
			g.DrawImage(img, 10f, 10f, new RectangleF(5.5f, 0, 10, 10), GraphicsUnit.Pixel);
		});
		list.Add("drawimage/src-rect-beyond-image", 80, 40, g =>
		{
			using Bitmap img = Util.RedBlue();
			g.DrawImage(img, new Rectangle(0, 0, 80, 40), -10, -5, 40, 20, GraphicsUnit.Pixel);
		});
		list.Add("drawimage/parallelogram", 200, 100, g =>
		{
			using Bitmap img = Util.Pattern(20, 10);
			g.DrawImage(img, new PointF[] { new(10, 10), new(50, 10), new(20, 30) });
			g.DrawImage(img, new Point[] { new(190, 60), new(150, 60), new(190, 80) });
			g.DrawImage(img, new PointF[] { new(60, 40), new(140, 20), new(80, 95) });
		});
		list.Add("drawimage/parallelogram-src-rect", 100, 60, g =>
		{
			using Bitmap img = Util.Pattern(20, 10);
			g.DrawImage(img, new PointF[] { new(10, 10), new(90, 15), new(15, 55) }, new RectangleF(5, 2, 10, 6), GraphicsUnit.Pixel);
		});
		list.Add("drawimage/skew-transform", 120, 80, g =>
		{
			using Bitmap img = Util.RedBlue();
			g.Transform = new Matrix(2, 0, 1, 3, 10, 20);
			g.DrawImage(img, new RectangleF(0, 0, 20, 10), new RectangleF(0, 0, 20, 10), GraphicsUnit.Pixel);
		});
		list.Add("drawimage/rotate-90-flipxy", 200, 120, g =>
		{
			using Bitmap img = Util.RedBlue();
			using var ia = new ImageAttributes();
			ia.SetWrapMode(WrapMode.TileFlipXY);
			g.TranslateTransform(100, 50);
			g.RotateTransform(90);
			g.DrawImage(img, new Rectangle(0, 0, 20, 10), 0, 0, 20, 10, GraphicsUnit.Pixel, ia);
			g.DrawImage(img, new Rectangle(40, 30, 20, 10), 0, 0, 20, 10, GraphicsUnit.Pixel, ia);
		});
		list.Add("drawimage/rotate-about-origin", 40, 40, g =>
		{
			using Bitmap img = Util.RedBlue();
			g.RotateTransform(90);
			g.DrawImage(img, new Rectangle(0, -10, 20, 10), 0, 0, 20, 10, GraphicsUnit.Pixel);
		});
		list.Add("drawimage/graphicsunit-src", 100, 60, g =>
		{
			using Bitmap img = Util.Pattern(96, 48);
			g.DrawImage(img, new Rectangle(0, 0, 100, 60), 0, 0, 0.5f, 0.25f, GraphicsUnit.Inch);
		});
		list.Add("drawimage/pageunit-mm", 120, 80, g =>
		{
			g.PageUnit = GraphicsUnit.Millimeter;
			using Bitmap img = Util.Pattern(20, 10);
			g.DrawImage(img, 2, 2);
			g.DrawImage(img, new RectangleF(5, 8, 20, 10));
		});
		list.Add("drawimage/source-copy-alpha", 60, 40, g =>
		{
			g.FillRectangle(Brushes.Red, 0, 0, 60, 40);
			g.CompositingMode = CompositingMode.SourceCopy;
			using Bitmap img = Util.Pattern(20, 20, alpha: true);
			g.DrawImage(img, 5, 5);
			g.CompositingMode = CompositingMode.SourceOver;
			g.DrawImage(img, 35, 5);
		});
		list.Add("drawimage/clip-applies", 60, 40, g =>
		{
			using Bitmap img = Util.RedBlue();
			g.SetClip(new Rectangle(0, 0, 25, 40));
			g.DrawImage(img, new Rectangle(0, 0, 60, 40));
		});
		list.Add("drawimage/self-24bpp-source", 60, 40, g =>
		{
			using var img = new Bitmap(20, 10, PixelFormat.Format24bppRgb);
			using (var ig = Graphics.FromImage(img))
			{
				ig.Clear(Color.Teal);
				ig.FillEllipse(Brushes.Yellow, 2, 2, 16, 6);
			}

			g.DrawImage(img, new Rectangle(0, 0, 60, 40));
		});
		list.Add("drawimage/indexed-source", 60, 40, g =>
		{
			using var img = new Bitmap(4, 4, PixelFormat.Format8bppIndexed);
			ColorPalette pal = img.Palette;
			if (pal.Entries.Length >= 3)
			{
				pal.Entries[1] = Color.Red;
				pal.Entries[2] = Color.Lime;
				img.Palette = pal;
			}
			BitmapData d = img.LockBits(new Rectangle(0, 0, 4, 4), ImageLockMode.WriteOnly, PixelFormat.Format8bppIndexed);
			var bytes = new byte[d.Stride * 4];
			for (int i = 0; i < bytes.Length; i++)
			{
				bytes[i] = (byte)(i % 3);
			}

			System.Runtime.InteropServices.Marshal.Copy(bytes, 0, d.Scan0, bytes.Length);
			img.UnlockBits(d);
			g.InterpolationMode = InterpolationMode.NearestNeighbor;
			g.DrawImage(img, new Rectangle(0, 0, 40, 40));
		});
		list.Add("drawimage/draw-into-self-copy", 40, 40, c =>
		{
			using Bitmap img = Util.Pattern(40, 40);
			using (Graphics g = Graphics.FromImage(img))
			{
				using Bitmap copy = (Bitmap)img.Clone();
				g.DrawImage(copy, 10, 10, 20, 20);
			}

			c.SetImage((Bitmap)img.Clone());
		});
		list.Add("drawimage/null-and-invalid", c =>
		{
			c.Throws("null-image", () => c.G.DrawImage(null!, 0, 0));
			using Bitmap img = Util.RedBlue();
			c.Throws("bad-points", () => c.G.DrawImage(img, new PointF[] { new(0, 0), new(1, 1) }));
			c.Throws("zero-size", () => c.G.DrawImage(img, new Rectangle(0, 0, 0, 0)));
			var disposed = Util.RedBlue();
			disposed.Dispose();
			c.Throws("disposed-image", () => c.G.DrawImage(disposed, 0, 0));
		});

		// ImageAttributes.
		var matrices = new (string Name, float[][] M)[]
		{
			("alpha-half", Cm(a: 0.5f)),
			("grayscale", new[] { new[] { 0.3f, 0.3f, 0.3f, 0f, 0f }, new[] { 0.59f, 0.59f, 0.59f, 0f, 0f }, new[] { 0.11f, 0.11f, 0.11f, 0f, 0f }, new[] { 0f, 0f, 0f, 1f, 0f }, new[] { 0f, 0f, 0f, 0f, 1f } }),
			("invert", new[] { new[] { -1f, 0f, 0f, 0f, 0f }, new[] { 0f, -1f, 0f, 0f, 0f }, new[] { 0f, 0f, -1f, 0f, 0f }, new[] { 0f, 0f, 0f, 1f, 0f }, new[] { 1f, 1f, 1f, 0f, 1f } }),
			("offset-row5", new[] { new[] { 1f, 0f, 0f, 0f, 0f }, new[] { 0f, 1f, 0f, 0f, 0f }, new[] { 0f, 0f, 1f, 0f, 0f }, new[] { 0f, 0f, 0f, 1f, 0f }, new[] { 0f, 0.5f, 0f, 0f, 1f } }),
			("column5-ignored", new[] { new[] { 1f, 0f, 0f, 0f, 0.5f }, new[] { 0f, 1f, 0f, 0f, 0.5f }, new[] { 0f, 0f, 1f, 0f, 0.5f }, new[] { 0f, 0f, 0f, 1f, 0.5f }, new[] { 0f, 0f, 0f, 0f, 1f } }),
			("channel-swap", new[] { new[] { 0f, 0f, 1f, 0f, 0f }, new[] { 0f, 1f, 0f, 0f, 0f }, new[] { 1f, 0f, 0f, 0f, 0f }, new[] { 0f, 0f, 0f, 1f, 0f }, new[] { 0f, 0f, 0f, 0f, 1f } }),
			("oversaturate", Cm(r: 2f, g: 2f, b: 2f)),
			("alpha-from-red", new[] { new[] { 1f, 0f, 0f, 1f, 0f }, new[] { 0f, 1f, 0f, 0f, 0f }, new[] { 0f, 0f, 1f, 0f, 0f }, new[] { 0f, 0f, 0f, 0f, 0f }, new[] { 0f, 0f, 0f, 0f, 1f } }),
		};
		foreach ((string name, float[][] m) in matrices)
		{
			list.Add($"imageattributes/colormatrix-{name}", 60, 40, c =>
			{
				c.G.FillRectangle(Brushes.Black, 0, 0, 30, 40);
				using Bitmap img = Util.Pattern(20, 20, alpha: true);
				using var ia = new ImageAttributes();
				ia.SetColorMatrix(new ColorMatrix(m));
				c.G.DrawImage(img, new Rectangle(5, 10, 50, 25), 0, 0, 20, 20, GraphicsUnit.Pixel, ia);
				using var solid = new Bitmap(4, 4);
				using (var sg = Graphics.FromImage(solid))
				{
					sg.Clear(Color.FromArgb(255, 200, 100, 50));
				}

				c.G.DrawImage(solid, new Rectangle(0, 0, 4, 4), 0, 0, 4, 4, GraphicsUnit.Pixel, ia);
				c.Pixel("solid", 1, 1, 3);
			});
		}

		foreach (float gamma in new[] { 0.5f, 1f, 2.2f })
		{
			list.Add($"imageattributes/gamma-{Util.N(gamma)}", 60, 30, g =>
			{
				using Bitmap img = Util.Pattern(30, 15);
				using var ia = new ImageAttributes();
				ia.SetGamma(gamma);
				g.DrawImage(img, new Rectangle(0, 0, 60, 30), 0, 0, 30, 15, GraphicsUnit.Pixel, ia);
			});
		}

		foreach (float th in new[] { 0.25f, 0.5f, 0.75f })
		{
			list.Add($"imageattributes/threshold-{Util.N(th)}", 60, 30, g =>
			{
				using Bitmap img = Util.Pattern(30, 15);
				using var ia = new ImageAttributes();
				ia.SetThreshold(th);
				g.DrawImage(img, new Rectangle(0, 0, 60, 30), 0, 0, 30, 15, GraphicsUnit.Pixel, ia);
			});
		}

		list.Add("imageattributes/colorkey", 60, 30, g =>
		{
			using Bitmap img = Util.RedBlue();
			using var ia = new ImageAttributes();
			ia.SetColorKey(Color.FromArgb(0, 0, 200), Color.FromArgb(0, 0, 255));
			g.DrawImage(img, new Rectangle(0, 0, 60, 30), 0, 0, 20, 10, GraphicsUnit.Pixel, ia);
		});
		list.Add("imageattributes/colorkey-range", 60, 30, g =>
		{
			using Bitmap img = Util.Pattern(30, 15);
			using var ia = new ImageAttributes();
			ia.SetColorKey(Color.FromArgb(0, 0, 0), Color.FromArgb(128, 128, 255));
			g.DrawImage(img, new Rectangle(0, 0, 60, 30), 0, 0, 30, 15, GraphicsUnit.Pixel, ia);
		});
		list.Add("imageattributes/remap-table", 60, 30, g =>
		{
			using Bitmap img = Util.RedBlue();
			using var ia = new ImageAttributes();
			ia.SetRemapTable(new[] { new ColorMap { OldColor = Color.Red, NewColor = Color.Lime } });
			g.DrawImage(img, new Rectangle(0, 0, 60, 30), 0, 0, 20, 10, GraphicsUnit.Pixel, ia);
		});
		list.Add("imageattributes/brush-category-ignored", 60, 30, g =>
		{
			using Bitmap img = Util.RedBlue();
			using var ia = new ImageAttributes();
			ia.SetColorMatrix(new ColorMatrix(Cm(a: 0.2f)), ColorMatrixFlag.Default, ColorAdjustType.Brush);
			g.DrawImage(img, new Rectangle(0, 0, 60, 30), 0, 0, 20, 10, GraphicsUnit.Pixel, ia);
		});
		list.Add("imageattributes/default-kept-after-brush-gamma", 60, 30, g =>
		{
			using Bitmap img = Util.RedBlue();
			using var ia = new ImageAttributes();
			ia.SetColorMatrix(new ColorMatrix(Cm(a: 0.5f)));
			ia.SetGamma(2f, ColorAdjustType.Brush);
			g.DrawImage(img, new Rectangle(0, 0, 60, 30), 0, 0, 20, 10, GraphicsUnit.Pixel, ia);
		});
		list.Add("imageattributes/noop-and-clear", 60, 30, g =>
		{
			using Bitmap img = Util.RedBlue();
			using var ia = new ImageAttributes();
			ia.SetColorMatrix(new ColorMatrix(Cm(a: 0.3f)));
			ia.SetNoOp();
			g.DrawImage(img, new Rectangle(0, 0, 30, 30), 0, 0, 20, 10, GraphicsUnit.Pixel, ia);
			ia.ClearNoOp();
			ia.ClearColorMatrix();
			ia.SetGamma(0.4f);
			ia.ClearGamma();
			g.DrawImage(img, new Rectangle(30, 0, 30, 30), 0, 0, 20, 10, GraphicsUnit.Pixel, ia);
		});
		list.Add("imageattributes/grays-flag", 60, 30, g =>
		{
			using Bitmap img = Util.Pattern(20, 10);
			using var ia = new ImageAttributes();
			Dyn.Call(ia, "SetColorMatrices", new ColorMatrix(Cm(r: 0f)), new ColorMatrix(Cm(r: 2f, g: 2f, b: 2f)), ColorMatrixFlag.AltGrays);
			g.DrawImage(img, new Rectangle(0, 0, 60, 30), 0, 0, 20, 10, GraphicsUnit.Pixel, ia);
		});
		foreach (WrapMode wm in Util.Values<WrapMode>())
		{
			list.Add($"imageattributes/wrap-{Util.Slug(wm)}", 80, 40, g =>
			{
				using Bitmap img = Util.RedBlue();
				using var ia = new ImageAttributes();
				ia.SetWrapMode(wm, Color.Lime);
				g.DrawImage(img, new Rectangle(0, 0, 80, 40), -10, -5, 40, 20, GraphicsUnit.Pixel, ia);
			});
		}

		list.Add("imageattributes/output-channel", 80, 20, g =>
		{
			using Bitmap img = Util.Pattern(20, 10);
			int i = 0;
			foreach (ColorChannelFlag ch in new[] { ColorChannelFlag.ColorChannelC, ColorChannelFlag.ColorChannelM, ColorChannelFlag.ColorChannelY, ColorChannelFlag.ColorChannelK })
			{
				using var ia = new ImageAttributes();
				ia.SetOutputChannel(ch);
				g.DrawImage(img, new Rectangle(i * 20, 0, 20, 20), 0, 0, 20, 10, GraphicsUnit.Pixel, ia);
				i++;
			}
		});
		list.Add("imageattributes/adjusted-palette", c =>
		{
			using var ia = new ImageAttributes();
			ia.SetColorMatrix(new ColorMatrix(new[] { new[] { 1f, 0f, 0f, 0f, 0f }, new[] { 0f, 1f, 0f, 0f, 0f }, new[] { 0f, 0f, 1f, 0f, 0f }, new[] { 0f, 0f, 0f, 1f, 0f }, new[] { 0.5f, 0f, 0f, 0f, 1f } }));
			using var pb = new Bitmap(2, 2, PixelFormat.Format8bppIndexed);
			ColorPalette pal = pb.Palette;
			c.Record("palette.count", pal.Entries.Length);
			if (pal.Entries.Length > 0)
			{
				pal.Entries[0] = Color.Black;
				ia.GetAdjustedPalette(pal, ColorAdjustType.Bitmap);
				c.Record("entry0", pal.Entries[0], 2);
			}
		});
		list.Add("imageattributes/invalid", c =>
		{
			using var ia = new ImageAttributes();
			c.Throws("gamma-zero", () => ia.SetGamma(0));
			c.Throws("colormatrix-null", () => ia.SetColorMatrix(null!));
			c.Throws("adjusttype-any", () => ia.SetGamma(1, ColorAdjustType.Any));
			c.Throws("bad-matrix-size", () => new ColorMatrix(new[] { new[] { 1f } }));
		});
	}

	private static float[][] Cm(float r = 1, float g = 1, float b = 1, float a = 1)
		=> new[] { new[] { r, 0f, 0f, 0f, 0f }, new[] { 0f, g, 0f, 0f, 0f }, new[] { 0f, 0f, b, 0f, 0f }, new[] { 0f, 0f, 0f, a, 0f }, new[] { 0f, 0f, 0f, 0f, 1f } };
}
