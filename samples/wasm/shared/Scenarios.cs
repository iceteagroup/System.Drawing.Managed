// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

public static class Scenarios
{
	/// <summary>Thumbnails (name, PNG base64) of the first output of each case, when <see cref="CaptureThumbnails"/> is set.</summary>
	public static List<(string Name, string Png)> Thumbnails { get; } = new();

	public static bool CaptureThumbnails { get; set; }

	private static string Thumbnail(Bitmap b)
	{
		int w = Math.Min(360, b.Width), h = (int)Math.Round(b.Height * (w / (double)b.Width));
		using var t = new Bitmap(w, h);
		using (Graphics g = Graphics.FromImage(t))
		{
			g.Clear(Color.White);
			g.InterpolationMode = InterpolationMode.HighQualityBicubic;
			g.PixelOffsetMode = PixelOffsetMode.HighQuality;
			g.DrawImage(b, new Rectangle(0, 0, w, h));
		}

		return Convert.ToBase64String(Encode(t, ImageFormat.Png));
	}

	public static string MandalaPngBase64()
	{
		byte[] bytes = Resource("2-mandala.svg");
		using Image image = Image.FromStream(new MemoryStream(bytes));
		using var b = new Bitmap(800, 600);
		using (Graphics g = Graphics.FromImage(b))
		{
			g.Clear(Color.White);
			g.DrawImage(image, new Rectangle(0, 0, 800, 600));
		}

		return Convert.ToBase64String(Encode(b, ImageFormat.Png));
	}

	/// <summary>
	/// The browser has no system fonts. The SVG samples ask for DejaVu Sans; both runs map it (and Arial) to the bundled
	/// Liberation Sans so that native and WebAssembly draw with the same font. A real app loads its own fonts with
	/// <see cref="FontRegistry.AddMemoryFont(ReadOnlySpan{byte})"/>.
	/// </summary>
	public static void RegisterFonts()
	{
		foreach (string family in new[] { "Arial", "DejaVu Sans", "DejaVu Sans Mono" })
		{
			FontRegistry.AddAlias(family, "Liberation Sans", FontAliasMode.Always);
		}
	}

	public static string Run(Func<double> now)
	{
		var sb = new StringBuilder();
		void Case(string name, int iterations, Func<Bitmap?> body)
		{
			Bitmap? first = null;
			string hash = "";
			try
			{
				double t0 = now();
				first = body(); // first run: includes JIT/AOT warm-up
				double firstMs = now() - t0;
				hash = first is null ? "-" : Hash(first);
				if (CaptureThumbnails && first is not null)
				{
					Thumbnails.Add((name, Thumbnail(first)));
				}
				first?.Dispose();
				var times = new List<double>();
				for (int i = 0; i < iterations; i++)
				{
					double s = now();
					body()?.Dispose();
					times.Add(now() - s);
				}

				times.Sort();
				sb.AppendLine($"{name}\t{times[times.Count / 2]:F2}\t{firstMs:F2}\t{hash}");
			}
			catch (Exception e)
			{
				sb.AppendLine($"{name}\tERROR\t\t{e.GetType().Name}: {e.Message.Replace('\n', ' ')}");
			}
		}

		using Bitmap photo = MakePhoto(2000, 1500);
		byte[] jpeg = Encode(photo, ImageFormat.Jpeg);
		byte[] png = Encode(photo, ImageFormat.Png);

		Case("Draw scene 800x600", 20, () => DrawScene(800, 600));
		Case("Draw text (60 lines)", 20, DrawText);
		Case("Fill 1000 rectangles", 20, FillRects);
		Case("Encode PNG 2000x1500", 5, () => { Encode(photo, ImageFormat.Png); return null; });
		Case("Decode PNG 2000x1500", 5, () => Decode(png));
		Case("Encode JPEG 2000x1500", 5, () => { Encode(photo, ImageFormat.Jpeg); return null; });
		Case("Decode JPEG 2000x1500", 5, () => Decode(jpeg));
		Case("Resize 2000x1500 to 400x300 bicubic", 5, () => Resize(photo, 400, 300));
		Case("Rotate 2000x1500 by 30 degrees", 5, () => Rotate(photo));
		foreach (string svg in new[] { "2-mandala", "3-dashboard", "4-stress" })
		{
			byte[] bytes = Resource(svg + ".svg");
			Case($"SVG {svg} at 800x600", 5, () =>
			{
				using Image image = Image.FromStream(new MemoryStream(bytes));
				var b = new Bitmap(800, 600);
				using (Graphics g = Graphics.FromImage(b))
				{
					g.Clear(Color.White);
					g.DrawImage(image, new Rectangle(0, 0, 800, 600));
				}

				return b;
			});
		}

		Case("Metafile record and play", 10, Metafile);
		return sb.ToString();
	}

	private static Bitmap MakePhoto(int w, int h)
	{
		var b = new Bitmap(w, h, PixelFormat.Format24bppRgb);
		using Graphics g = Graphics.FromImage(b);
		using var lg = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.SteelBlue, Color.Orange, 35f);
		g.FillRectangle(lg, 0, 0, w, h);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		var rnd = new Random(42);
		for (int i = 0; i < 400; i++)
		{
			using var br = new SolidBrush(Color.FromArgb(rnd.Next(40, 200), rnd.Next(256), rnd.Next(256), rnd.Next(256)));
			g.FillEllipse(br, rnd.Next(w), rnd.Next(h), rnd.Next(20, 300), rnd.Next(20, 300));
		}

		return b;
	}

	private static Bitmap DrawScene(int w, int h)
	{
		var b = new Bitmap(w, h);
		using Graphics g = Graphics.FromImage(b);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
		g.Clear(Color.White);
		using var lg = new LinearGradientBrush(new Rectangle(0, 0, w, 120), Color.Navy, Color.CornflowerBlue, 0f);
		g.FillRectangle(lg, 0, 0, w, 120);
		using var font = new Font("Arial", 20f, FontStyle.Bold);
		g.DrawString("Dashboard", font, Brushes.White, 20, 40);
		using var pen = new Pen(Color.DarkRed, 3f) { LineJoin = LineJoin.Round };
		var pts = new PointF[60];
		for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(40 + i * 12, 400 - (float)(Math.Sin(i / 5.0) * 120));
		g.DrawCurve(pen, pts);
		using var path = new GraphicsPath();
		path.AddEllipse(500, 150, 200, 200);
		path.AddRectangle(new Rectangle(550, 200, 100, 100));
		using var pg = new PathGradientBrush(path) { CenterColor = Color.Gold, SurroundColors = new[] { Color.DarkGreen } };
		g.FillPath(pg, path);
		using var hatch = new HatchBrush(HatchStyle.DiagonalCross, Color.Gray, Color.White);
		g.FillRectangle(hatch, 40, 450, 300, 120);
		using var small = new Font("Arial", 10f);
		for (int i = 0; i < 8; i++) g.DrawString($"Row {i}: value {i * 137 % 1000}", small, Brushes.Black, 380, 460 + i * 15);
		return b;
	}

	private static Bitmap DrawText()
	{
		var b = new Bitmap(800, 900);
		using Graphics g = Graphics.FromImage(b);
		g.Clear(Color.White);
		g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
		using var font = new Font("Arial", 11f);
		for (int i = 0; i < 60; i++) g.DrawString($"{i:00} The quick brown fox jumps over the lazy dog, 0123456789 ({i * 7})", font, Brushes.Black, 10, 10 + i * 14.5f);
		return b;
	}

	private static Bitmap FillRects()
	{
		var b = new Bitmap(800, 600);
		using Graphics g = Graphics.FromImage(b);
		var rnd = new Random(7);
		for (int i = 0; i < 1000; i++)
		{
			using var br = new SolidBrush(Color.FromArgb(rnd.Next(256), rnd.Next(256), rnd.Next(256)));
			g.FillRectangle(br, rnd.Next(800), rnd.Next(600), rnd.Next(1, 120), rnd.Next(1, 120));
		}

		return b;
	}

	private static Bitmap Resize(Bitmap src, int w, int h)
	{
		var b = new Bitmap(w, h);
		using Graphics g = Graphics.FromImage(b);
		g.InterpolationMode = InterpolationMode.HighQualityBicubic;
		g.PixelOffsetMode = PixelOffsetMode.HighQuality;
		g.DrawImage(src, new Rectangle(0, 0, w, h));
		return b;
	}

	private static Bitmap Rotate(Bitmap src)
	{
		var b = new Bitmap(src.Width, src.Height);
		using Graphics g = Graphics.FromImage(b);
		g.InterpolationMode = InterpolationMode.Bilinear;
		g.TranslateTransform(src.Width / 2f, src.Height / 2f);
		g.RotateTransform(30);
		g.DrawImage(src, -src.Width / 2, -src.Height / 2);
		return b;
	}

	private static Bitmap Metafile()
	{
		var stream = new MemoryStream();
		{
			using var mf = new Metafile(stream, IntPtr.Zero, new RectangleF(0, 0, 400, 300), MetafileFrameUnit.Pixel);
			using Graphics g = Graphics.FromImage(mf);
			g.SmoothingMode = SmoothingMode.AntiAlias;
			for (int i = 0; i < 50; i++) g.DrawEllipse(Pens.Blue, i * 7, i * 5, 100, 60);
			using var f = new Font("Arial", 12f);
			g.DrawString("Recorded EMF+", f, Brushes.Black, 10, 10);
		}

		stream.Position = 0;
		using var played = new Metafile(stream);
		var b = new Bitmap(400, 300);
		using (Graphics g = Graphics.FromImage(b))
		{
			g.Clear(Color.White);
			g.DrawImage(played, new Rectangle(0, 0, 400, 300));
		}

		return b;
	}

	private static byte[] Encode(Image image, ImageFormat format)
	{
		var ms = new MemoryStream();
		image.Save(ms, format);
		return ms.ToArray();
	}

	private static Bitmap Decode(byte[] bytes)
	{
		using Image image = Image.FromStream(new MemoryStream(bytes));
		return new Bitmap(image);
	}

	private static byte[] Resource(string name)
	{
		Assembly a = typeof(Scenarios).Assembly;
		string full = a.GetManifestResourceNames().First(n => n.EndsWith(name, StringComparison.Ordinal));
		using Stream s = a.GetManifestResourceStream(full)!;
		var ms = new MemoryStream();
		s.CopyTo(ms);
		return ms.ToArray();
	}

	private static string Hash(Bitmap b)
	{
		BitmapData d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			byte[] row = new byte[b.Width * 4];
			ulong h = 1469598103934665603UL;
			for (int y = 0; y < b.Height; y++)
			{
				Marshal.Copy(d.Scan0 + y * d.Stride, row, 0, row.Length);
				foreach (byte x in row) { h ^= x; h *= 1099511628211UL; }
			}

			return h.ToString("x16");
		}
		finally
		{
			b.UnlockBits(d);
		}
	}
}
