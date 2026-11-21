// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace DrawingCorpus.Cases;

/// <summary>
/// Miscellaneous API (colors, translators, stock pens/brushes) and composite scenarios typical of web UI
/// applications (rounded buttons, charts, thumbnails, avatars, badges, captchas).
/// </summary>
internal static class Misc
{
	/// <summary>
	/// Registers the cases.
	/// </summary>
	/// <param name="list">The list.</param>
	public static void Register(CaseList list)
	{
		list.Add("misc/color-translator", c =>
		{
			string[] html = { "#FF0000", "#f00", "Red", "red", "#80FF0000", "LightGoldenrodYellow", "#123456", "ButtonFace", "0x00FF00", "#GGGGGG", "" };
			foreach (string h in html)
			{
				c.Try("fromhtml." + Util.Slug(h.Length == 0 ? "empty" : h), () => ColorTranslator.FromHtml(h));
			}

			c.Record("tohtml.red", ColorTranslator.ToHtml(Color.Red));
			c.Record("tohtml.custom", ColorTranslator.ToHtml(Color.FromArgb(18, 52, 86)));
			c.Record("tohtml.alpha", ColorTranslator.ToHtml(Color.FromArgb(128, 18, 52, 86)));
			c.Record("tohtml.system", ColorTranslator.ToHtml(SystemColors.Control));
			c.Record("toole.red", ColorTranslator.ToOle(Color.Red));
			c.Record("fromole", ColorTranslator.FromOle(0x00332211));
			c.Record("towin32", ColorTranslator.ToWin32(Color.Blue));
		});
		list.Add("misc/color-struct", c =>
		{
			Color col = Color.FromArgb(200, 30, 140, 250);
			c.Record("hue", col.GetHue(), 0.01);
			c.Record("saturation", col.GetSaturation(), 1e-4);
			c.Record("brightness", col.GetBrightness(), 1e-4);
			c.Record("name", col.Name);
			c.Record("known.name", Color.CornflowerBlue.Name);
			c.Record("known.argb", Color.CornflowerBlue.ToArgb());
			c.Record("fromname", Color.FromName("Teal"));
			c.Record("fromname.unknown.isknown", Color.FromName("NotAColor").IsKnownColor);
			c.Record("knowncolor", Color.FromKnownColor(KnownColor.Highlight).IsSystemColor);
			c.Record("equals.named-vs-argb", Color.Red.Equals(Color.FromArgb(255, 0, 0)));
			c.Record("transparent", Color.Transparent);
		});
		list.Add("misc/system-colors", c =>
		{
			foreach (KnownColor kc in new[] { KnownColor.Control, KnownColor.ControlText, KnownColor.Window, KnownColor.WindowText, KnownColor.Highlight, KnownColor.HighlightText, KnownColor.GrayText, KnownColor.ButtonFace })
			{
				c.Info(kc.ToString(), Color.FromKnownColor(kc).ToArgb().ToString("X8", System.Globalization.CultureInfo.InvariantCulture));
			}

			c.Record("control.isSystem", SystemColors.Control.IsSystemColor);
		});
		list.Add("misc/stock-pens-brushes", 120, 40, c =>
		{
			c.G.DrawLine(Pens.Red, 5, 5, 115, 5);
			c.G.DrawLine(SystemPens.ControlDark, 5, 10, 115, 10);
			c.G.FillRectangle(Brushes.Green, 5, 15, 50, 20);
			c.G.FillRectangle(SystemBrushes.Highlight, 60, 15, 50, 20);
			c.Record("pens.red.width", Pens.Red.Width);
			c.Record("pens.red.color", Pens.Red.Color);
			c.Throws("pens.dispose", () => Pens.Red.Dispose());
			c.Throws("brushes.dispose", () => Brushes.Red.Dispose());
		});
		list.Add("misc/graphics-from-image-disposal-order", c =>
		{
			var bmp = new Bitmap(10, 10);
			Graphics g = Graphics.FromImage(bmp);
			bmp.Dispose();
			c.Throws("draw-after-image-disposed", () => g.FillRectangle(Brushes.Red, 0, 0, 5, 5));
			c.Throws("dispose-graphics", () => g.Dispose());
		});
		list.Add("misc/graphics-hdc", c =>
		{
			c.Throws("gethdc", () =>
			{
				object? hdc = Dyn.Call(c.G, "GetHdc");
				Dyn.Call(c.G, "ReleaseHdc", hdc);
			});
		});

		// UI composites.
		list.Add("misc/scenario-rounded-button", 160, 50, g =>
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			g.TextRenderingHint = TextRenderingHint.AntiAlias;
			using GraphicsPath p = RoundedRect(new RectangleF(5, 5, 150, 40), 10);
			using var fill = new LinearGradientBrush(new RectangleF(5, 5, 150, 40), Color.FromArgb(90, 160, 240), Color.FromArgb(30, 90, 200), 90f);
			g.FillPath(fill, p);
			using var border = new Pen(Color.FromArgb(20, 60, 140), 1.5f);
			g.DrawPath(border, p);
			using var font = new Font(Fonts.Sans, 12, FontStyle.Bold);
			using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
			g.DrawString("Submit", font, Brushes.White, new RectangleF(5, 5, 150, 40), sf);
		});
		list.Add("misc/scenario-line-chart", 240, 160, g =>
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using var axis = new Pen(Color.Gray, 1);
			g.DrawLine(axis, 30, 140, 230, 140);
			g.DrawLine(axis, 30, 10, 30, 140);
			using var grid = new Pen(Color.LightGray) { DashStyle = DashStyle.Dot };
			for (int i = 1; i < 5; i++)
			{
				g.DrawLine(grid, 30, 140 - (i * 26), 230, 140 - (i * 26));
			}

			float[] values = { 20, 45, 30, 80, 65, 95, 70, 110, 90 };
			var pts = values.Select((v, i) => new PointF(30 + (i * 25), 140 - v)).ToArray();
			using var line = new Pen(Color.SteelBlue, 2.5f) { LineJoin = LineJoin.Round };
			g.DrawLines(line, pts);
			foreach (PointF pt in pts)
			{
				g.FillEllipse(Brushes.White, pt.X - 3, pt.Y - 3, 6, 6);
				g.DrawEllipse(Pens.SteelBlue, pt.X - 3, pt.Y - 3, 6, 6);
			}

			using var font = new Font(Fonts.Sans, 7);
			for (int i = 0; i < values.Length; i++)
			{
				g.DrawString(((char)('A' + i)).ToString(), font, Brushes.Black, 26 + (i * 25), 143);
			}
		});
		list.Add("misc/scenario-pie-chart", 200, 160, g =>
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			float[] values = { 35, 25, 20, 12, 8 };
			Color[] colors = { Color.SteelBlue, Color.Orange, Color.SeaGreen, Color.IndianRed, Color.MediumPurple };
			float start = -90;
			for (int i = 0; i < values.Length; i++)
			{
				float sweep = values[i] * 3.6f;
				using var b = new SolidBrush(colors[i]);
				g.FillPie(b, 10, 10, 140, 140, start, sweep);
				g.DrawPie(Pens.White, 10, 10, 140, 140, start, sweep);
				start += sweep;
			}

			using var font = new Font(Fonts.Sans, 8);
			for (int i = 0; i < values.Length; i++)
			{
				using var b = new SolidBrush(colors[i]);
				g.FillRectangle(b, 155, 20 + (i * 16), 10, 10);
				g.DrawString(values[i] + "%", font, Brushes.Black, 168, 18 + (i * 16));
			}
		});
		list.Add("misc/scenario-bar-chart", 200, 120, g =>
		{
			int[] values = { 40, 75, 55, 95, 30 };
			for (int i = 0; i < values.Length; i++)
			{
				using var b = new LinearGradientBrush(new Rectangle(15 + (i * 36), 110 - values[i], 28, values[i]), Color.LightSkyBlue, Color.DodgerBlue, LinearGradientMode.Vertical);
				g.FillRectangle(b, 15 + (i * 36), 110 - values[i], 28, values[i]);
				g.DrawRectangle(Pens.Navy, 15 + (i * 36), 110 - values[i], 28, values[i]);
			}
		});
		list.Add("misc/scenario-thumbnail-hq", 64, 48, c =>
		{
			using Bitmap photo = Util.Pattern(320, 240);
			var thumb = new Bitmap(64, 48, PixelFormat.Format24bppRgb);
			using (Graphics g = Graphics.FromImage(thumb))
			{
				g.InterpolationMode = InterpolationMode.HighQualityBicubic;
				g.PixelOffsetMode = PixelOffsetMode.HighQuality;
				g.CompositingQuality = CompositingQuality.HighQuality;
				g.SmoothingMode = SmoothingMode.HighQuality;
				g.DrawImage(photo, 0, 0, 64, 48);
			}

			using var ms = new MemoryStream();
			thumb.Save(ms, ImageFormat.Png);
			c.Info("png.bytes", ms.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
			c.SetImage(thumb);
		});
		list.Add("misc/scenario-thumbnail-callback", 40, 30, c =>
		{
			using Bitmap photo = Util.Pattern(160, 120);
			c.Try("thumb", () =>
			{
				Type abort = Dyn.Type("System.Drawing.Image+GetThumbnailImageAbort");
				Delegate cb = Delegate.CreateDelegate(abort, typeof(Misc).GetMethod(nameof(NoAbort), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!);
				var t = (Image)Dyn.Call(photo, "GetThumbnailImage", 40, 30, cb, IntPtr.Zero)!;
				c.SetImage(new Bitmap(t));
				return t.Size;
			});
		});
		list.Add("misc/scenario-avatar-circle", 64, 64, g =>
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using Bitmap photo = Util.Pattern(64, 64);
			using var tb = new TextureBrush(photo);
			g.FillEllipse(tb, 2, 2, 60, 60);
			using var ring = new Pen(Color.White, 3);
			g.DrawEllipse(ring, 2, 2, 60, 60);
		});
		list.AddTransparent("misc/scenario-avatar-clip-transparent", 64, 64, g =>
		{
			using var p = new GraphicsPath();
			p.AddEllipse(0, 0, 64, 64);
			g.SetClip(p);
			using Bitmap photo = Util.Pattern(64, 64);
			g.DrawImage(photo, 0, 0, 64, 64);
		});
		list.Add("misc/scenario-badge", 60, 40, g =>
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
			g.FillEllipse(Brushes.Crimson, 30, 2, 26, 26);
			using var font = new Font(Fonts.Sans, 9, FontStyle.Bold);
			using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
			g.DrawString("12", font, Brushes.White, new RectangleF(30, 2, 26, 26), sf);
		});
		list.Add("misc/scenario-captcha", 160, 50, g =>
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using var hb = new HatchBrush(HatchStyle.Percent10, Color.LightGray, Color.White);
			g.FillRectangle(hb, 0, 0, 160, 50);
			using var font = new Font(Fonts.Serif, 24, FontStyle.Bold | FontStyle.Italic);
			using var path = new GraphicsPath();
			path.AddString("x7Kq2", font.FontFamily, (int)font.Style, 32, new PointF(10, 5), StringFormat.GenericDefault);
			using var m = new Matrix();
			m.Shear(0.2f, 0.05f);
			path.Transform(m);
			g.FillPath(Brushes.DarkSlateBlue, path);
			using var noise = new Pen(Color.FromArgb(120, 255, 0, 0), 2);
			g.DrawBezier(noise, 0, 40, 50, 0, 100, 50, 160, 10);
		});
		list.Add("misc/scenario-watermark", 120, 80, g =>
		{
			using Bitmap photo = Util.Pattern(120, 80);
			g.DrawImage(photo, 0, 0);
			using var font = new Font(Fonts.Sans, 16, FontStyle.Bold);
			using var b = new SolidBrush(Color.FromArgb(110, 255, 255, 255));
			g.TextRenderingHint = TextRenderingHint.AntiAlias;
			g.TranslateTransform(60, 40);
			g.RotateTransform(-30);
			using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
			g.DrawString("SAMPLE", font, b, 0, 0, sf);
		});
		list.Add("misc/scenario-label-ellipsis-grid", 200, 90, g =>
		{
			using var font = new Font(Fonts.Sans, 9);
			using var sf = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter, LineAlignment = StringAlignment.Center };
			string[] cells = { "Customer name", "A very long company name that does not fit", "Total", "1,234.56", "Status", "Pending approval by the manager" };
			for (int i = 0; i < cells.Length; i++)
			{
				var r = new RectangleF((i % 2) * 100, (i / 2) * 30, 100, 30);
				g.FillRectangle(i % 2 == 0 ? Brushes.WhiteSmoke : Brushes.White, r);
				g.DrawRectangle(Pens.Silver, r.X, r.Y, r.Width, r.Height);
				g.DrawString(cells[i], font, Brushes.Black, RectangleF.Inflate(r, -3, 0), sf);
			}
		});
		list.Add("misc/scenario-progress-bar", 200, 30, g =>
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using GraphicsPath track = RoundedRect(new RectangleF(5, 8, 190, 14), 7);
			g.FillPath(Brushes.Gainsboro, track);
			using GraphicsPath bar = RoundedRect(new RectangleF(5, 8, 120, 14), 7);
			using var b = new LinearGradientBrush(new RectangleF(5, 8, 120, 14), Color.LimeGreen, Color.ForestGreen, 90f);
			g.FillPath(b, bar);
		});
		list.Add("misc/scenario-signature-strokes", 200, 80, g =>
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			using var pen = new Pen(Color.Navy, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
			var pts = Enumerable.Range(0, 60).Select(i => new PointF(10 + (i * 3), 40 + (float)(18 * Math.Sin(i * 0.35)) + (float)(6 * Math.Cos(i * 1.3)))).ToArray();
			g.DrawCurve(pen, pts, 0.5f);
		});
		list.Add("misc/scenario-image-resize-24bpp-jpeg", 80, 60, c =>
		{
			using Bitmap src = Util.Pattern(200, 150);
			using var dst = new Bitmap(80, 60, PixelFormat.Format24bppRgb);
			using (Graphics g = Graphics.FromImage(dst))
			{
				g.InterpolationMode = InterpolationMode.HighQualityBicubic;
				g.DrawImage(src, new Rectangle(0, 0, 80, 60));
			}

			using var ms = new MemoryStream();
			dst.Save(ms, ImageFormat.Jpeg);
			ms.Position = 0;
			c.SetImage((Bitmap)Image.FromStream(ms));
		});
	}

	private static bool NoAbort() => false;

	private static GraphicsPath RoundedRect(RectangleF r, float radius)
	{
		float d = radius * 2;
		var p = new GraphicsPath();
		p.AddArc(r.X, r.Y, d, d, 180, 90);
		p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
		p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
		p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
		p.CloseFigure();
		return p;
	}
}
