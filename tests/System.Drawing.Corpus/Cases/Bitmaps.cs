// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DrawingCorpus.Cases;

/// <summary>
/// Bitmap: pixel formats, GetPixel/SetPixel, LockBits (formats, sub-rectangles, modes, user buffers), Clone,
/// RotateFlip, MakeTransparent, palettes and resolution. Includes the scenarios of the earlier smoke probe.
/// </summary>
internal static class Bitmaps
{
	private static readonly PixelFormat[] Formats =
	{
		PixelFormat.Format1bppIndexed, PixelFormat.Format4bppIndexed, PixelFormat.Format8bppIndexed,
		PixelFormat.Format16bppGrayScale, PixelFormat.Format16bppRgb555, PixelFormat.Format16bppRgb565, PixelFormat.Format16bppArgb1555,
		PixelFormat.Format24bppRgb, PixelFormat.Format32bppRgb, PixelFormat.Format32bppArgb, PixelFormat.Format32bppPArgb,
		PixelFormat.Format48bppRgb, PixelFormat.Format64bppArgb, PixelFormat.Format64bppPArgb,
	};

	private static readonly PixelFormat[] LockFormats =
	{
		PixelFormat.Format16bppRgb555, PixelFormat.Format16bppRgb565, PixelFormat.Format16bppArgb1555,
		PixelFormat.Format24bppRgb, PixelFormat.Format32bppRgb, PixelFormat.Format32bppArgb, PixelFormat.Format32bppPArgb,
		PixelFormat.Format48bppRgb, PixelFormat.Format64bppArgb, PixelFormat.Format64bppPArgb,
	};

	/// <summary>
	/// Registers the cases.
	/// </summary>
	/// <param name="list">The list.</param>
	public static void Register(CaseList list)
	{
		foreach (PixelFormat pf in Formats)
		{
			string s = Util.Slug(pf.ToString().Replace("Format", string.Empty, StringComparison.Ordinal));
			list.Add($"bitmap/create-{s}", c =>
			{
				using var bmp = new Bitmap(7, 5, pf);
				c.Record("pixelformat", bmp.PixelFormat);
				c.Record("flags", bmp.Flags);
				c.Record("palette.count", bmp.Palette.Entries.Length);
				c.Record("hres", bmp.HorizontalResolution);
				c.Record("rawformat", bmp.RawFormat.Guid.ToString());
				c.Try("getpixel", () => bmp.GetPixel(1, 1));
				c.Throws("setpixel", () => bmp.SetPixel(1, 1, Color.FromArgb(200, 10, 120, 250)));
				c.Try("getpixel-after-set", () => bmp.GetPixel(1, 1), 8);
				c.Throws("graphics", () => { using Graphics g = Graphics.FromImage(bmp); g.Clear(Color.Red); });
				c.Try("getpixel-after-graphics", () => bmp.GetPixel(0, 0), 8);
				c.Try("isAlpha", () => Image.IsAlphaPixelFormat(pf));
				c.Try("isExtended", () => Image.IsExtendedPixelFormat(pf));
				c.Try("size", () => Image.GetPixelFormatSize(pf));
			});
			list.Add($"bitmap/lockbits-native-{s}", c =>
			{
				using var bmp = new Bitmap(7, 5, pf);
				BitmapData d = bmp.LockBits(new Rectangle(0, 0, 7, 5), ImageLockMode.ReadOnly, pf);
				c.Record("stride", d.Stride);
				c.Record("width", d.Width);
				c.Record("height", d.Height);
				c.Record("format", d.PixelFormat);
				var bytes = new byte[Math.Abs(d.Stride) * d.Height];
				Marshal.Copy(d.Scan0, bytes, 0, bytes.Length);
				c.Hash("bytes", bytes);
				bmp.UnlockBits(d);
			});
		}

		foreach (PixelFormat target in LockFormats)
		{
			string s = Util.Slug(target.ToString().Replace("Format", string.Empty, StringComparison.Ordinal));
			list.Add($"bitmap/lockbits-from-argb-as-{s}", c =>
			{
				using Bitmap bmp = Util.Pattern(9, 4, alpha: true);
				BitmapData d = bmp.LockBits(new Rectangle(0, 0, 9, 4), ImageLockMode.ReadOnly, target);
				c.Record("stride", d.Stride);
				c.Record("format", d.PixelFormat);
				var bytes = new byte[d.Stride * d.Height];
				Marshal.Copy(d.Scan0, bytes, 0, bytes.Length);
				int rowBytes = (Image.GetPixelFormatSize(target) * 9 + 7) / 8;
				for (int y = 0; y < 4; y++)
				{
					c.Record("row" + y, Convert.ToHexString(bytes, y * d.Stride, Math.Min(rowBytes, 48)));
				}

				bmp.UnlockBits(d);
			});
			list.Add($"bitmap/lockbits-write-as-{s}", c =>
			{
				using var bmp = new Bitmap(5, 3, PixelFormat.Format32bppArgb);
				BitmapData d = bmp.LockBits(new Rectangle(0, 0, 5, 3), ImageLockMode.WriteOnly, target);
				var bytes = new byte[d.Stride * d.Height];
				for (int i = 0; i < bytes.Length; i++)
				{
					bytes[i] = (byte)((i * 37) + 11);
				}

				Marshal.Copy(bytes, 0, d.Scan0, bytes.Length);
				bmp.UnlockBits(d);
				for (int y = 0; y < 3; y++)
				{
					for (int x = 0; x < 5; x++)
					{
						c.Record($"p{x}.{y}", bmp.GetPixel(x, y), 1);
					}
				}
			});
		}

		// Smoke probe.
		list.Add("bitmap/lockbits-while-graphics-open", 200, 120, c =>
		{
			Graphics g = c.G;
			g.FillRectangle(Brushes.Red, 20, 20, 160, 80);
			BitmapData d = c.Canvas.LockBits(new Rectangle(0, 0, 200, 120), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
			c.Record("stride", d.Stride);
			c.Record("centre", Marshal.ReadInt32(d.Scan0 + (60 * d.Stride) + (100 * 4)).ToString("X8", System.Globalization.CultureInfo.InvariantCulture));
			c.Canvas.UnlockBits(d);
			g.FillEllipse(Brushes.Blue, 90, 50, 20, 20);
		});
		list.Add("bitmap/lockbits-subrect", c =>
		{
			using var bmp = new Bitmap(50, 40);
			bmp.SetPixel(10, 5, Color.Lime);
			BitmapData d = bmp.LockBits(new Rectangle(10, 5, 7, 3), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
			c.Record("size", new SizeF(d.Width, d.Height));
			c.Record("stride", d.Stride);
			c.Record("origin", Marshal.ReadInt32(d.Scan0).ToString("X8", System.Globalization.CultureInfo.InvariantCulture));
			Marshal.WriteInt32(d.Scan0 + (2 * d.Stride) + (6 * 4), unchecked((int)0xFF0000FF));
			bmp.UnlockBits(d);
			c.Record("written", bmp.GetPixel(16, 7));
			c.Record("outside", bmp.GetPixel(0, 0));
		});
		list.Add("bitmap/lockbits-readonly-not-written", c =>
		{
			using var bmp = new Bitmap(4, 4);
			BitmapData d = bmp.LockBits(new Rectangle(0, 0, 4, 4), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
			Marshal.WriteInt32(d.Scan0, unchecked((int)0xFFFF0000));
			bmp.UnlockBits(d);
			c.Record("p", bmp.GetPixel(0, 0));
		});
		list.Add("bitmap/lockbits-24bpp-odd-width", c =>
		{
			using var bmp = new Bitmap(5, 3);
			bmp.SetPixel(4, 2, Color.FromArgb(255, 1, 2, 3));
			BitmapData d = bmp.LockBits(new Rectangle(0, 0, 5, 3), ImageLockMode.ReadWrite, PixelFormat.Format24bppRgb);
			c.Record("stride", d.Stride);
			var row = new byte[16];
			Marshal.Copy(d.Scan0 + (2 * d.Stride), row, 0, 16);
			c.Record("row2", Convert.ToHexString(row, 0, 15));
			Marshal.WriteByte(d.Scan0, 0, 200);
			bmp.UnlockBits(d);
			c.Record("p0", bmp.GetPixel(0, 0));
		});
		list.Add("bitmap/lockbits-user-buffer", c =>
		{
			using var bmp = new Bitmap(3, 2);
			bmp.SetPixel(1, 1, Color.Yellow);
			var buf = new uint[6];
			GCHandle h = GCHandle.Alloc(buf, GCHandleType.Pinned);
			try
			{
				var ud = new BitmapData { Scan0 = h.AddrOfPinnedObject(), Stride = 12 };
				bmp.LockBits(new Rectangle(0, 0, 3, 2), ImageLockMode.ReadWrite | ImageLockMode.UserInputBuffer, PixelFormat.Format32bppArgb, ud);
				c.Record("read", buf[4].ToString("X8", System.Globalization.CultureInfo.InvariantCulture));
				buf[0] = 0xFF123456;
				bmp.UnlockBits(ud);
			}
			finally
			{
				h.Free();
			}

			c.Record("written", bmp.GetPixel(0, 0));
		});
		list.Add("bitmap/lockbits-invalid", c =>
		{
			using var bmp = new Bitmap(3, 3);
			c.Throws("rect-outside", () => bmp.LockBits(new Rectangle(1, 1, 3, 3), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb));
			c.Throws("rect-empty", () => bmp.LockBits(new Rectangle(0, 0, 0, 3), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb));
			c.Throws("format-indexed", () => { BitmapData d = bmp.LockBits(new Rectangle(0, 0, 3, 3), ImageLockMode.ReadOnly, PixelFormat.Format8bppIndexed); bmp.UnlockBits(d); });
			c.Throws("format-undefined", () => bmp.LockBits(new Rectangle(0, 0, 3, 3), ImageLockMode.ReadOnly, PixelFormat.Undefined));
			BitmapData first = bmp.LockBits(new Rectangle(0, 0, 3, 3), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
			c.Throws("double-lock", () => bmp.LockBits(new Rectangle(0, 0, 3, 3), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb));
			c.Throws("getpixel-while-locked", () => bmp.GetPixel(0, 0));
			bmp.UnlockBits(first);
			c.Throws("double-unlock", () => bmp.UnlockBits(first));
		});
		list.Add("bitmap/48bpp-64bpp-channel-order", c =>
		{
			using var bmp = new Bitmap(3, 2);
			bmp.SetPixel(2, 1, Color.Red);
			BitmapData d = bmp.LockBits(new Rectangle(0, 0, 3, 2), ImageLockMode.ReadOnly, PixelFormat.Format48bppRgb);
			var r = new short[3];
			Marshal.Copy(d.Scan0 + d.Stride + 12, r, 0, 3);
			bmp.UnlockBits(d);
			c.Record("48", string.Join(",", r.Select(v => (ushort)v)));
			d = bmp.LockBits(new Rectangle(0, 0, 3, 2), ImageLockMode.ReadOnly, PixelFormat.Format64bppArgb);
			var q = new short[4];
			Marshal.Copy(d.Scan0 + d.Stride + 16, q, 0, 4);
			bmp.UnlockBits(d);
			c.Record("64", string.Join(",", q.Select(v => (ushort)v)));
			using var b48 = new Bitmap(2, 2, PixelFormat.Format48bppRgb);
			b48.SetPixel(1, 1, Color.FromArgb(10, 20, 30));
			c.Record("48-roundtrip", b48.GetPixel(1, 1), 1);
		});
		list.Add("bitmap/getpixel-setpixel-alpha", c =>
		{
			using var bmp = new Bitmap(4, 4);
			c.Record("initial", bmp.GetPixel(0, 0));
			bmp.SetPixel(1, 1, Color.FromArgb(128, 255, 0, 0));
			c.Record("half", bmp.GetPixel(1, 1));
			bmp.SetPixel(2, 2, Color.FromArgb(0, 255, 255, 255));
			c.Record("zero-alpha", bmp.GetPixel(2, 2));
			c.Record("named", bmp.GetPixel(1, 1).IsNamedColor);
			c.Throws("out-of-range", () => bmp.GetPixel(4, 0));
			c.Throws("negative", () => bmp.SetPixel(-1, 0, Color.Red));
		});
		list.Add("bitmap/pargb-roundtrip", c =>
		{
			using var bmp = new Bitmap(4, 1, PixelFormat.Format32bppPArgb);
			Color[] colors = { Color.FromArgb(128, 255, 0, 0), Color.FromArgb(1, 255, 255, 255), Color.FromArgb(254, 3, 7, 11), Color.FromArgb(77, 200, 100, 50) };
			for (int i = 0; i < 4; i++)
			{
				bmp.SetPixel(i, 0, colors[i]);
				c.Record("p" + i, bmp.GetPixel(i, 0));
			}

			BitmapData d = bmp.LockBits(new Rectangle(0, 0, 4, 1), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
			var raw = new byte[16];
			Marshal.Copy(d.Scan0, raw, 0, 16);
			bmp.UnlockBits(d);
			c.Record("raw", Convert.ToHexString(raw));
		});
		list.Add("bitmap/16bpp-roundtrip", c =>
		{
			foreach (PixelFormat pf in new[] { PixelFormat.Format16bppRgb555, PixelFormat.Format16bppRgb565, PixelFormat.Format16bppArgb1555 })
			{
				using var bmp = new Bitmap(2, 1, pf);
				c.Throws("set." + Util.Slug(pf), () => bmp.SetPixel(0, 0, Color.FromArgb(100, 123, 201, 77)));
				c.Try("get." + Util.Slug(pf), () => bmp.GetPixel(0, 0));
			}
		});

		foreach (RotateFlipType rf in Util.Values<RotateFlipType>().Where(v => (int)v < 8))
		{
			list.Add($"bitmap/rotateflip-{Util.Slug(rf)}", 40, 40, c =>
			{
				using Bitmap img = Util.Pattern(20, 10);
				img.RotateFlip(rf);
				c.Record("size", (SizeF)img.Size);
				c.G.DrawImageUnscaled(img, 5, 5);
			});
		}

		list.Add("bitmap/rotateflip-24bpp-and-indexed", c =>
		{
			using var b24 = new Bitmap(6, 3, PixelFormat.Format24bppRgb);
			b24.SetPixel(0, 0, Color.Red);
			b24.RotateFlip(RotateFlipType.Rotate90FlipNone);
			c.Record("24.size", (SizeF)b24.Size);
			c.Record("24.format", b24.PixelFormat);
			c.Record("24.p", b24.GetPixel(2, 0));
			using var b8 = new Bitmap(6, 3, PixelFormat.Format8bppIndexed);
			c.Throws("8.rotate", () => b8.RotateFlip(RotateFlipType.Rotate270FlipX));
			c.Record("8.size", (SizeF)b8.Size);
			c.Record("8.format", b8.PixelFormat);
		});
		list.Add("bitmap/clone-rect-formats", c =>
		{
			using Bitmap src = Util.Pattern(16, 16, alpha: true);
			foreach (PixelFormat pf in new[] { PixelFormat.Format24bppRgb, PixelFormat.Format32bppArgb, PixelFormat.Format32bppPArgb, PixelFormat.Format16bppRgb565, PixelFormat.Format8bppIndexed, PixelFormat.Format1bppIndexed })
			{
				string k = Util.Slug(pf);
				c.Try(k + ".pixel", () =>
				{
					using Bitmap clone = src.Clone(new Rectangle(4, 4, 8, 8), pf);
					c.Record(k + ".format", clone.PixelFormat);
					c.Record(k + ".size", (SizeF)clone.Size);
					return clone.GetPixel(3, 2);
				}, 6);
			}

			c.Throws("outside", () => src.Clone(new Rectangle(10, 10, 10, 10), PixelFormat.Format32bppArgb));
		});
		list.Add("bitmap/clone-independent", 40, 20, c =>
		{
			using Bitmap a = Util.Pattern(20, 20);
			using var b = (Bitmap)a.Clone();
			a.SetPixel(0, 0, Color.Red);
			c.Record("b.p", b.GetPixel(0, 0));
			c.Record("b.format", b.PixelFormat);
			c.G.DrawImageUnscaled(a, 0, 0);
			c.G.DrawImageUnscaled(b, 20, 0);
		});
		list.Add("bitmap/maketransparent", 40, 20, c =>
		{
			using var bmp = new Bitmap(20, 20);
			using (Graphics g = Graphics.FromImage(bmp))
			{
				g.Clear(Color.White);
				g.FillRectangle(Brushes.Blue, 0, 0, 10, 10);
			}

			bmp.MakeTransparent(Color.White);
			c.Record("p.white", bmp.GetPixel(15, 5));
			c.Record("p.blue", bmp.GetPixel(5, 5));
			c.Record("format", bmp.PixelFormat);
			c.G.DrawImageUnscaled(bmp, 0, 0);
		});
		list.Add("bitmap/maketransparent-default-and-24bpp", c =>
		{
			using var bmp = new Bitmap(10, 10, PixelFormat.Format24bppRgb);
			using (Graphics g = Graphics.FromImage(bmp))
			{
				g.Clear(Color.Green);
				g.FillRectangle(Brushes.Red, 0, 0, 5, 5);
			}

			bmp.SetPixel(0, 9, Color.Yellow);
			bmp.MakeTransparent();
			c.Record("format", bmp.PixelFormat);
			c.Record("p.yellow", bmp.GetPixel(0, 9));
			c.Record("p.green", bmp.GetPixel(9, 9));
			c.Record("p.red", bmp.GetPixel(1, 1));
		});
		list.Add("bitmap/palettes", c =>
		{
			foreach (PixelFormat pf in new[] { PixelFormat.Format1bppIndexed, PixelFormat.Format4bppIndexed, PixelFormat.Format8bppIndexed })
			{
				using var bmp = new Bitmap(2, 2, pf);
				Color[] e = bmp.Palette.Entries;
				string k = Util.Slug(pf);
				c.Record(k + ".count", e.Length);
				c.Record(k + ".flags", bmp.Palette.Flags);
				for (int i = 0; i < e.Length; i += Math.Max(1, e.Length / 8))
				{
					c.Record($"{k}.e{i}", e[i]);
				}

				if (e.Length > 0)
				{
					c.Record(k + ".last", e[^1]);
				}
			}
		});
		list.Add("bitmap/indexed-write-and-read", c =>
		{
			using var bmp = new Bitmap(10, 2, PixelFormat.Format4bppIndexed);
			BitmapData d = bmp.LockBits(new Rectangle(0, 0, 10, 2), ImageLockMode.WriteOnly, PixelFormat.Format4bppIndexed);
			c.Record("stride", d.Stride);
			var bytes = new byte[d.Stride * 2];
			for (int i = 0; i < bytes.Length; i++)
			{
				bytes[i] = (byte)((i * 0x23) & 0xFF);
			}

			Marshal.Copy(bytes, 0, d.Scan0, bytes.Length);
			bmp.UnlockBits(d);
			for (int x = 0; x < 10; x++)
			{
				c.Record("p" + x, bmp.GetPixel(x, 0));
			}
		});
		list.Add("bitmap/resolution-and-props", c =>
		{
			using var bmp = new Bitmap(30, 20);
			c.Record("hres", bmp.HorizontalResolution);
			c.Record("vres", bmp.VerticalResolution);
			bmp.SetResolution(150, 75);
			c.Record("hres2", bmp.HorizontalResolution);
			c.Record("physical", bmp.PhysicalDimension);
			var boundsArgs = new object?[] { GraphicsUnit.Display };
			c.Try("bounds", () =>
			{
				System.Reflection.MethodInfo m = bmp.GetType().GetMethod("GetBounds") ?? throw new MissingMethodException("Image", "GetBounds");
				object? r = m.Invoke(bmp, boundsArgs);
				c.Record("bounds.unit", (Enum)boundsArgs[0]!);
				return r;
			});
			c.Record("flags", bmp.Flags);
			c.Record("frames", bmp.GetFrameCount(FrameDimension.Page));
			c.Try("propids", () => ((int[])Dyn.Get(bmp, "PropertyIdList")!).Length);
			c.Throws("setres-zero", () => bmp.SetResolution(0, 96));
			using Graphics g = Graphics.FromImage(bmp);
			c.Record("graphics.dpix", g.DpiX);
		});
		list.Add("bitmap/constructors", c =>
		{
			c.Throws("zero", () => new Bitmap(0, 10));
			c.Throws("negative", () => new Bitmap(-1, 10));
			c.Throws("huge", () => new Bitmap(100000, 100000));
			c.Throws("bad-format", () => new Bitmap(10, 10, PixelFormat.Indexed));
			c.Throws("bad-format-undefined", () => new Bitmap(10, 10, PixelFormat.Undefined));
			using Bitmap src = Util.Pattern(20, 10);
			using var scaled = new Bitmap(src, new Size(40, 30));
			c.Record("scaled.size", (SizeF)scaled.Size);
			c.Record("scaled.format", scaled.PixelFormat);
			c.Record("scaled.p", scaled.GetPixel(20, 15), 20);
			using var copy = new Bitmap(src);
			c.Record("copy.p", copy.GetPixel(3, 3));
			c.Try("withG.format", () =>
			{
				using var withG = (Bitmap)Dyn.New("System.Drawing.Bitmap", 10, 10, c.G);
				c.Record("withG.res", withG.HorizontalResolution);
				return withG.PixelFormat;
			});
			var bytes = new byte[8 * 2 * 4];
			for (int i = 0; i < bytes.Length; i++)
			{
				bytes[i] = (byte)(i * 7);
			}

			GCHandle h = GCHandle.Alloc(bytes, GCHandleType.Pinned);
			try
			{
				c.Try("scan0.p", () =>
				{
					using var scan = (Bitmap)Dyn.New("System.Drawing.Bitmap", 8, 2, 32, PixelFormat.Format32bppArgb, h.AddrOfPinnedObject());
					Color p = scan.GetPixel(3, 1);
					scan.SetPixel(0, 0, Color.FromArgb(1, 2, 3, 4));
					c.Record("scan0.shared", Convert.ToHexString(bytes, 0, 4));
					return p;
				});
			}
			finally
			{
				h.Free();
			}
		});
		list.Add("bitmap/graphics-fromimage-formats", c =>
		{
			foreach (PixelFormat pf in Formats)
			{
				c.Throws(Util.Slug(pf), () =>
				{
					using var bmp = new Bitmap(4, 4, pf);
					using Graphics g = Graphics.FromImage(bmp);
				});
			}
		});
		list.Add("bitmap/draw-into-24bpp", 40, 40, c =>
		{
			var bmp = new Bitmap(40, 40, PixelFormat.Format24bppRgb);
			using (Graphics g = Graphics.FromImage(bmp))
			{
				c.Record("initial", bmp.GetPixel(0, 0));
				g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
				using var b = new SolidBrush(Color.FromArgb(128, 255, 0, 0));
				g.FillEllipse(b, 5, 5, 30, 30);
				g.Clear(Color.FromArgb(0, 0, 255, 0));
				g.FillEllipse(b, 5, 5, 30, 30);
			}

			c.Record("clear-transparent", bmp.GetPixel(0, 0));
			c.SetImage(bmp);
		});
		list.Add("bitmap/draw-into-565", 40, 40, c =>
		{
			var bmp = new Bitmap(40, 40, PixelFormat.Format16bppRgb565);
			using (Graphics g = Graphics.FromImage(bmp))
			{
				g.Clear(Color.White);
				g.FillEllipse(Brushes.Coral, 5, 5, 30, 30);
				using var lg = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, 40, 40), Color.Black, Color.White, 0f);
				g.FillRectangle(lg, 0, 30, 40, 10);
			}

			c.SetImage(bmp);
		});
		list.Add("bitmap/draw-into-pargb", 40, 40, c =>
		{
			var bmp = new Bitmap(40, 40, PixelFormat.Format32bppPArgb);
			using (Graphics g = Graphics.FromImage(bmp))
			{
				using var b = new SolidBrush(Color.FromArgb(100, 0, 0, 255));
				g.FillEllipse(b, 5, 5, 30, 30);
				g.FillRectangle(b, 15, 15, 20, 20);
			}

			c.Record("p", bmp.GetPixel(20, 20), 2);
			c.SetImage(bmp);
		});
		list.Add("bitmap/disposed-access", c =>
		{
			var bmp = new Bitmap(4, 4);
			bmp.Dispose();
			c.Throws("width", () => _ = bmp.Width);
			c.Throws("getpixel", () => bmp.GetPixel(0, 0));
			c.Throws("graphics", () => Graphics.FromImage(bmp));
			c.Throws("clone", () => bmp.Clone());
		});
		list.Add("bitmap/graphics-disposed-and-busy", c =>
		{
			using var bmp = new Bitmap(4, 4);
			Graphics g = Graphics.FromImage(bmp);
			g.Dispose();
			c.Throws("fill-after-dispose", () => g.FillRectangle(Brushes.Red, 0, 0, 2, 2));
			c.Throws("transform-after-dispose", () => _ = g.Transform);
			using Graphics g2 = Graphics.FromImage(bmp);
			c.Throws("getpixel-while-graphics", () => bmp.GetPixel(0, 0));
			c.Throws("setpixel-while-graphics", () => bmp.SetPixel(0, 0, Color.Red));
		});
	}
}
