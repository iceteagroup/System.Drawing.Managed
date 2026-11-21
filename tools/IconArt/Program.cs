// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO.Compression;

namespace IconArt;

/// <summary>
/// Draws the icon artwork of System.Drawing.Managed with System.Drawing.Managed and writes one ICO file per icon with
/// 16, 24, 32, 48 and 256 pixel images. Each image is stored in the smaller of two exact forms: a 32 bpp DIB with an
/// AND mask (the classic format) or a 32 bpp RGBA PNG (Windows Vista and later; GDI+ reads both). Both keep every
/// pixel, so the choice changes only the file size.
/// Every design is original: simple geometric shapes in a 256-unit box, no fonts, no third-party images.
/// </summary>
internal static class Program
{
	/// <summary>The sizes written to every icon.</summary>
	private static readonly int[] Sizes = { 16, 24, 32, 48, 256 };

	private static readonly Dictionary<string, Action<Graphics>> Designs = new()
	{
		["Information"] = g => { Disc(g, Color.FromArgb(0x3A, 0x8D, 0xE8), Color.FromArgb(0x1B, 0x5F, 0xB8)); LetterI(g, Color.White); },
		["Question"] = g => { Disc(g, Color.FromArgb(0x3A, 0x8D, 0xE8), Color.FromArgb(0x1B, 0x5F, 0xB8)); QuestionMark(g, Color.White); },
		["Error"] = g => { Disc(g, Color.FromArgb(0xEC, 0x55, 0x48), Color.FromArgb(0xB9, 0x24, 0x18)); Cross(g, Color.White); },
		["Warning"] = Warning,
		["Shield"] = Shield,
		["Application"] = Application,
		["WinLogo"] = WinLogo,
		["Document"] = Document,
		["Folder"] = Folder,
		["Drive"] = Drive,
		["Disc"] = OpticalDisc,
		["Printer"] = Printer,
		["Globe"] = Globe,
		["Computer"] = Computer,
		["Lock"] = Lock,
		["Search"] = Search,
		["Settings"] = Settings,
		["Users"] = Users,
		["Trash"] = Trash,
		["Link"] = Link,
	};

	/// <summary>Writes every icon to the folder given as the first argument.</summary>
	/// <param name="args">The output folder.</param>
	/// <returns>0 on success.</returns>
	public static int Main(string[] args)
	{
		if (args.Length == 2 && args[0] == "--sheet")
		{
			// a contact sheet of every design at 256, 48, 32, 24 and 16 pixels, for review.
			int columns = Designs.Count;
			using Bitmap sheet = new(columns * 260, 260 + 56, PixelFormat.Format32bppArgb);
			using (Graphics g = Graphics.FromImage(sheet))
			{
				g.Clear(Color.FromArgb(0xEE, 0xEE, 0xEE));
				int column = 0;
				foreach (Action<Graphics> draw in Designs.Values)
				{
					using (Bitmap big = Render(draw, 256))
					{
						g.DrawImageUnscaled(big, column * 260, 0);
					}

					int x = column * 260;
					foreach (int size in new[] { 48, 32, 24, 16 })
					{
						using Bitmap small = Render(draw, size);
						g.DrawImageUnscaled(small, x, 262);
						x += size + 8;
					}

					column++;
				}
			}

			sheet.Save(args[1], ImageFormat.Png);
			return 0;
		}

		string output = args.Length > 0 ? args[0] : "Resources/Icons";
		Directory.CreateDirectory(output);
		foreach ((string name, Action<Graphics> draw) in Designs)
		{
			List<(int Size, byte[] Data, bool Png)> images = new();
			foreach (int size in Sizes)
			{
				using Bitmap bitmap = Render(draw, size);
				byte[] dib = Dib(bitmap);
				byte[] png = Png(bitmap);
				bool usePng = png.Length < dib.Length;
				images.Add((size, usePng ? png : dib, usePng));
			}

			byte[] ico = Ico(images);
			File.WriteAllBytes(Path.Combine(output, name + ".ico"), ico);
			Console.WriteLine($"{name}.ico {ico.Length} bytes ({string.Join(", ", images.Select(i => $"{i.Size} {(i.Png ? "PNG" : "DIB")} {i.Data.Length}"))})");
		}

		return 0;
	}

	private static Bitmap Render(Action<Graphics> draw, int size)
	{
		Bitmap bitmap = new(size, size, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		g.Clear(Color.Transparent);
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.PixelOffsetMode = PixelOffsetMode.HighQuality;
		g.ScaleTransform(size / 256F, size / 256F);
		draw(g);
		return bitmap;
	}

	// --- designs (256 x 256 units) -------------------------------------------------------------------------------

	private static void Disc(Graphics g, Color light, Color dark)
	{
		RectangleF r = new(16, 16, 224, 224);
		using LinearGradientBrush fill = new(r, light, dark, LinearGradientMode.Vertical);
		g.FillEllipse(fill, r);
		using Pen rim = new(Color.FromArgb(160, dark), 8);
		g.DrawEllipse(rim, 20, 20, 216, 216);
	}

	private static void LetterI(Graphics g, Color color)
	{
		using SolidBrush brush = new(color);
		g.FillEllipse(brush, 108, 54, 40, 40);
		using GraphicsPath stem = RoundedRect(new RectangleF(110, 108, 36, 96), 14);
		g.FillPath(brush, stem);
	}

	private static void QuestionMark(Graphics g, Color color)
	{
		using Pen pen = new(color, 34) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
		using GraphicsPath hook = new();
		hook.AddArc(86, 60, 84, 76, 190, 260);
		hook.AddLine(146, 132, 128, 146);
		hook.AddLine(128, 146, 128, 160);
		g.DrawPath(pen, hook);
		using SolidBrush brush = new(color);
		g.FillEllipse(brush, 110, 178, 36, 36);
	}

	private static void Cross(Graphics g, Color color)
	{
		using Pen pen = new(color, 34) { StartCap = LineCap.Round, EndCap = LineCap.Round };
		g.DrawLine(pen, 88, 88, 168, 168);
		g.DrawLine(pen, 168, 88, 88, 168);
	}

	private static void Warning(Graphics g)
	{
		using GraphicsPath triangle = new();
		triangle.AddPolygon(new[] { new PointF(128, 22), new PointF(238, 222), new PointF(18, 222) });
		using LinearGradientBrush fill = new(new RectangleF(0, 20, 256, 210), Color.FromArgb(0xFF, 0xD6, 0x4A), Color.FromArgb(0xF2, 0xB1, 0x00), LinearGradientMode.Vertical);
		using Pen outline = new(Color.FromArgb(0xC2, 0x8A, 0x00), 14) { LineJoin = LineJoin.Round };
		g.FillPath(fill, triangle);
		g.DrawPath(outline, triangle);
		using SolidBrush ink = new(Color.FromArgb(0x30, 0x30, 0x30));
		using GraphicsPath bar = new();
		bar.AddPolygon(new[] { new PointF(110, 82), new PointF(146, 82), new PointF(138, 160), new PointF(118, 160) });
		g.FillPath(ink, bar);
		g.FillEllipse(ink, 111, 174, 34, 34);
	}

	private static void Shield(Graphics g)
	{
		using GraphicsPath shield = new();
		shield.AddLine(128, 16, 224, 50);
		shield.AddBezier(224, 50, 226, 150, 190, 210, 128, 242);
		shield.AddBezier(128, 242, 66, 210, 30, 150, 32, 50);
		shield.CloseFigure();
		using LinearGradientBrush fill = new(new RectangleF(0, 16, 256, 228), Color.FromArgb(0x3D, 0xB8, 0x6B), Color.FromArgb(0x1E, 0x84, 0x48), LinearGradientMode.Vertical);
		using Pen outline = new(Color.FromArgb(0x17, 0x6B, 0x3A), 10) { LineJoin = LineJoin.Round };
		g.FillPath(fill, shield);
		g.DrawPath(outline, shield);
		using Pen check = new(Color.White, 26) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
		g.DrawLines(check, new[] { new PointF(82, 128), new PointF(116, 162), new PointF(176, 94) });
	}

	private static void Application(Graphics g)
	{
		RectangleF frame = new(20, 36, 216, 184);
		using GraphicsPath outer = RoundedRect(frame, 18);
		using SolidBrush body = new(Color.FromArgb(0xFA, 0xFA, 0xFA));
		g.FillPath(body, outer);
		using GraphicsPath title = new();
		title.AddArc(frame.X, frame.Y, 36, 36, 180, 90);
		title.AddArc(frame.Right - 36, frame.Y, 36, 36, 270, 90);
		title.AddLine(frame.Right, frame.Y + 44, frame.X, frame.Y + 44);
		title.CloseFigure();
		using SolidBrush bar = new(Color.FromArgb(0x2D, 0x7D, 0xD2));
		g.FillPath(bar, title);
		using SolidBrush dots = new(Color.FromArgb(220, 255, 255, 255));
		g.FillEllipse(dots, 186, 50, 18, 18);
		g.FillEllipse(dots, 156, 50, 18, 18);
		using Pen outline = new(Color.FromArgb(0x5A, 0x5A, 0x5A), 8);
		g.DrawPath(outline, outer);
		using SolidBrush content = new(Color.FromArgb(0xD5, 0xDF, 0xEA));
		g.FillRectangle(content, 44, 104, 96, 12);
		g.FillRectangle(content, 44, 130, 168, 12);
		g.FillRectangle(content, 44, 156, 140, 12);
	}

	private static void WinLogo(Graphics g)
	{
		// four rounded panes in a diamond, shades of one teal: a neutral logo.
		Color[] shades = { Color.FromArgb(0x2A, 0xB3, 0xA6), Color.FromArgb(0x1F, 0x93, 0x88), Color.FromArgb(0x17, 0x76, 0x6D), Color.FromArgb(0x35, 0xC9, 0xBB) };
		GraphicsState state = g.Save();
		g.TranslateTransform(128, 128);
		g.RotateTransform(45);
		for (int i = 0; i < 4; i++)
		{
			float x = i % 2 == 0 ? -82 : 6;
			float y = i < 2 ? -82 : 6;
			using GraphicsPath pane = RoundedRect(new RectangleF(x, y, 76, 76), 16);
			using SolidBrush brush = new(shades[i]);
			g.FillPath(brush, pane);
		}

		g.Restore(state);
	}

	private static void Document(Graphics g)
	{
		using GraphicsPath page = new();
		page.AddLines(new[] { new PointF(52, 16), new PointF(160, 16), new PointF(212, 68), new PointF(212, 240), new PointF(52, 240) });
		page.CloseFigure();
		using SolidBrush paper = new(Color.White);
		using Pen outline = new(Color.FromArgb(0x70, 0x70, 0x70), 8) { LineJoin = LineJoin.Round };
		g.FillPath(paper, page);
		g.DrawPath(outline, page);
		using SolidBrush fold = new(Color.FromArgb(0xD8, 0xD8, 0xD8));
		g.FillPolygon(fold, new[] { new PointF(160, 16), new PointF(160, 68), new PointF(212, 68) });
		g.DrawLines(outline, new[] { new PointF(160, 16), new PointF(160, 68), new PointF(212, 68) });
		using SolidBrush lines = new(Color.FromArgb(0x9C, 0xB4, 0xCC));
		for (int i = 0; i < 5; i++)
		{
			g.FillRectangle(lines, 80, 100 + (i * 26), i % 2 == 0 ? 104 : 80, 10);
		}
	}

	private static void Folder(Graphics g)
	{
		using GraphicsPath back = new();
		back.AddLines(new[] { new PointF(20, 52), new PointF(96, 52), new PointF(116, 72), new PointF(236, 72), new PointF(236, 216), new PointF(20, 216) });
		back.CloseFigure();
		using SolidBrush backFill = new(Color.FromArgb(0xE0, 0xA8, 0x2E));
		g.FillPath(backFill, back);
		using GraphicsPath front = new();
		front.AddLines(new[] { new PointF(20, 96), new PointF(236, 96), new PointF(236, 216), new PointF(20, 216) });
		front.CloseFigure();
		using LinearGradientBrush frontFill = new(new RectangleF(0, 94, 256, 124), Color.FromArgb(0xFF, 0xD2, 0x6A), Color.FromArgb(0xF3, 0xB8, 0x3C), LinearGradientMode.Vertical);
		g.FillPath(frontFill, front);
		using Pen outline = new(Color.FromArgb(0xB0, 0x7C, 0x14), 6) { LineJoin = LineJoin.Round };
		g.DrawPath(outline, back);
	}

	private static void Drive(Graphics g)
	{
		using GraphicsPath box = RoundedRect(new RectangleF(20, 76, 216, 108), 18);
		using LinearGradientBrush fill = new(new RectangleF(0, 74, 256, 112), Color.FromArgb(0xD9, 0xDD, 0xE2), Color.FromArgb(0x9A, 0xA1, 0xAA), LinearGradientMode.Vertical);
		g.FillPath(fill, box);
		using Pen outline = new(Color.FromArgb(0x5F, 0x66, 0x70), 8);
		g.DrawPath(outline, box);
		using SolidBrush slot = new(Color.FromArgb(0x5F, 0x66, 0x70));
		g.FillRectangle(slot, 44, 146, 110, 10);
		using SolidBrush led = new(Color.FromArgb(0x2E, 0xCC, 0x55));
		g.FillEllipse(led, 186, 138, 26, 26);
	}

	private static void OpticalDisc(Graphics g)
	{
		RectangleF r = new(20, 20, 216, 216);
		using LinearGradientBrush fill = new(r, Color.FromArgb(0xF0, 0xF2, 0xF6), Color.FromArgb(0xA8, 0xB4, 0xC6), LinearGradientMode.ForwardDiagonal);
		g.FillEllipse(fill, r);
		using Pen rim = new(Color.FromArgb(0x7A, 0x84, 0x94), 8);
		g.DrawEllipse(rim, r);
		using Pen groove = new(Color.FromArgb(90, 0x7A, 0x84, 0x94), 4);
		g.DrawEllipse(groove, 56, 56, 144, 144);
		using SolidBrush hub = new(Color.FromArgb(0xC4, 0xCC, 0xD8));
		g.FillEllipse(hub, 96, 96, 64, 64);
		g.DrawEllipse(rim, 96, 96, 64, 64);
		using SolidBrush hole = new(Color.FromArgb(0x7A, 0x84, 0x94));
		g.FillEllipse(hole, 116, 116, 24, 24);
	}

	private static void Printer(Graphics g)
	{
		using SolidBrush paper = new(Color.White);
		using Pen outline = new(Color.FromArgb(0x5F, 0x66, 0x70), 8) { LineJoin = LineJoin.Round };
		g.FillRectangle(paper, 70, 24, 116, 80);
		g.DrawRectangle(outline, 70, 24, 116, 80);
		using GraphicsPath body = RoundedRect(new RectangleF(20, 92, 216, 100), 16);
		using LinearGradientBrush fill = new(new RectangleF(0, 90, 256, 104), Color.FromArgb(0xC9, 0xCE, 0xD6), Color.FromArgb(0x8E, 0x96, 0xA2), LinearGradientMode.Vertical);
		g.FillPath(fill, body);
		g.DrawPath(outline, body);
		g.FillRectangle(paper, 70, 160, 116, 76);
		g.DrawRectangle(outline, 70, 160, 116, 76);
		using SolidBrush text = new(Color.FromArgb(0x9C, 0xB4, 0xCC));
		g.FillRectangle(text, 88, 184, 80, 8);
		g.FillRectangle(text, 88, 204, 60, 8);
		using SolidBrush led = new(Color.FromArgb(0x2E, 0xCC, 0x55));
		g.FillEllipse(led, 196, 116, 18, 18);
	}

	private static void Globe(Graphics g)
	{
		RectangleF r = new(20, 20, 216, 216);
		using LinearGradientBrush fill = new(r, Color.FromArgb(0x5C, 0xB8, 0xF0), Color.FromArgb(0x1E, 0x7A, 0xC4), LinearGradientMode.Vertical);
		g.FillEllipse(fill, r);
		using Pen lines = new(Color.FromArgb(200, 255, 255, 255), 8);
		g.DrawEllipse(lines, 78, 22, 100, 212);
		g.DrawLine(lines, 128, 22, 128, 234);
		g.DrawLine(lines, 22, 128, 234, 128);
		g.DrawArc(lines, 34, 30, 188, 80, 20, 140);
		g.DrawArc(lines, 34, 146, 188, 80, 200, 140);
		using Pen rim = new(Color.FromArgb(0x16, 0x5E, 0x9C), 8);
		g.DrawEllipse(rim, r);
	}

	private static void Computer(Graphics g)
	{
		using GraphicsPath screen = RoundedRect(new RectangleF(20, 28, 216, 150), 14);
		using SolidBrush bezel = new(Color.FromArgb(0x4A, 0x50, 0x5A));
		g.FillPath(bezel, screen);
		using LinearGradientBrush glass = new(new RectangleF(36, 44, 184, 118), Color.FromArgb(0x6F, 0xC3, 0xF5), Color.FromArgb(0x24, 0x7C, 0xC8), LinearGradientMode.ForwardDiagonal);
		g.FillRectangle(glass, 36, 44, 184, 118);
		g.FillPolygon(bezel, new[] { new PointF(108, 178), new PointF(148, 178), new PointF(160, 214), new PointF(96, 214) });
		using GraphicsPath stand = RoundedRect(new RectangleF(68, 210, 120, 20), 8);
		g.FillPath(bezel, stand);
	}

	private static void Lock(Graphics g)
	{
		using Pen shackle = new(Color.FromArgb(0x8A, 0x92, 0x9E), 26);
		using GraphicsPath arc = new();
		arc.AddLine(72, 120, 72, 92);
		arc.AddArc(72, 36, 112, 112, 180, 180);
		arc.AddLine(184, 92, 184, 120);
		g.DrawPath(shackle, arc);
		using GraphicsPath body = RoundedRect(new RectangleF(40, 112, 176, 128), 20);
		using LinearGradientBrush fill = new(new RectangleF(0, 110, 256, 132), Color.FromArgb(0xFF, 0xCC, 0x4D), Color.FromArgb(0xE0, 0x9E, 0x10), LinearGradientMode.Vertical);
		g.FillPath(fill, body);
		using Pen outline = new(Color.FromArgb(0xA8, 0x74, 0x08), 8);
		g.DrawPath(outline, body);
		using SolidBrush hole = new(Color.FromArgb(0x6B, 0x4A, 0x06));
		g.FillEllipse(hole, 112, 150, 32, 32);
		g.FillRectangle(hole, 121, 170, 14, 40);
	}

	private static void Search(Graphics g)
	{
		using Pen handle = new(Color.FromArgb(0x5F, 0x66, 0x70), 34) { StartCap = LineCap.Round, EndCap = LineCap.Round };
		g.DrawLine(handle, 160, 160, 224, 224);
		using SolidBrush lens = new(Color.FromArgb(120, 0xBF, 0xE3, 0xFF));
		g.FillEllipse(lens, 30, 30, 148, 148);
		using Pen ring = new(Color.FromArgb(0x2D, 0x7D, 0xD2), 22);
		g.DrawEllipse(ring, 30, 30, 148, 148);
	}

	private static void Settings(Graphics g)
	{
		using GraphicsPath gear = new();
		const int Teeth = 8;
		List<PointF> points = new();
		for (int i = 0; i < Teeth * 4; i++)
		{
			double angle = (i - 0.5) * Math.PI * 2 / (Teeth * 4);
			double radius = (i % 4) is 0 or 1 ? 112 : 84;
			points.Add(new PointF(128 + (float)(radius * Math.Cos(angle)), 128 + (float)(radius * Math.Sin(angle))));
		}

		gear.AddPolygon(points.ToArray());
		gear.AddEllipse(92, 92, 72, 72);
		gear.FillMode = FillMode.Alternate;
		using LinearGradientBrush fill = new(new RectangleF(0, 0, 256, 256), Color.FromArgb(0x9A, 0xA4, 0xB2), Color.FromArgb(0x5F, 0x68, 0x76), LinearGradientMode.Vertical);
		g.FillPath(fill, gear);
		using Pen outline = new(Color.FromArgb(0x48, 0x50, 0x5C), 6) { LineJoin = LineJoin.Round };
		g.DrawPath(outline, gear);
	}

	private static void Users(Graphics g)
	{
		Person(g, 56, 0.8F, Color.FromArgb(0x7F, 0xA8, 0xD8));
		Person(g, 128, 1F, Color.FromArgb(0x2D, 0x7D, 0xD2));
	}

	private static void Person(Graphics g, float centerX, float scale, Color color)
	{
		GraphicsState state = g.Save();
		g.TranslateTransform(centerX, 236);
		g.ScaleTransform(scale, scale);
		using SolidBrush brush = new(color);
		g.FillEllipse(brush, -38, -204, 76, 76);
		using GraphicsPath body = new();
		body.AddArc(-72, -116, 144, 144, 180, 180);
		body.AddLine(72, -44, 72, 0);
		body.AddLine(-72, 0, -72, -44);
		body.CloseFigure();
		g.FillPath(brush, body);
		g.Restore(state);
	}

	private static void Trash(Graphics g)
	{
		using SolidBrush lid = new(Color.FromArgb(0x6E, 0x76, 0x82));
		using GraphicsPath top = RoundedRect(new RectangleF(36, 44, 184, 26), 8);
		g.FillPath(lid, top);
		g.FillRectangle(lid, 100, 26, 56, 24);
		using GraphicsPath bin = new();
		bin.AddLines(new[] { new PointF(56, 80), new PointF(200, 80), new PointF(186, 236), new PointF(70, 236) });
		bin.CloseFigure();
		using LinearGradientBrush fill = new(new RectangleF(50, 80, 156, 160), Color.FromArgb(0xC9, 0xCE, 0xD6), Color.FromArgb(0x96, 0x9E, 0xAA), LinearGradientMode.Horizontal);
		g.FillPath(fill, bin);
		using Pen outline = new(Color.FromArgb(0x5F, 0x66, 0x70), 8) { LineJoin = LineJoin.Round };
		g.DrawPath(outline, bin);
		using Pen ribs = new(Color.FromArgb(0x7A, 0x82, 0x8E), 10) { StartCap = LineCap.Round, EndCap = LineCap.Round };
		g.DrawLine(ribs, 100, 110, 104, 206);
		g.DrawLine(ribs, 128, 110, 128, 206);
		g.DrawLine(ribs, 156, 110, 152, 206);
	}

	private static void Link(Graphics g)
	{
		using GraphicsPath box = RoundedRect(new RectangleF(8, 8, 240, 240), 36);
		using SolidBrush paper = new(Color.White);
		g.FillPath(paper, box);
		using Pen outline = new(Color.FromArgb(0x70, 0x70, 0x70), 10);
		g.DrawPath(outline, box);
		using Pen arrow = new(Color.FromArgb(0x2D, 0x7D, 0xD2), 34) { StartCap = LineCap.Round, LineJoin = LineJoin.Round };
		using GraphicsPath curve = new();
		curve.AddBezier(64, 204, 64, 120, 100, 92, 168, 92);
		g.DrawPath(arrow, curve);
		using SolidBrush head = new(Color.FromArgb(0x2D, 0x7D, 0xD2));
		g.FillPolygon(head, new[] { new PointF(150, 40), new PointF(216, 92), new PointF(150, 144) });
	}

	private static GraphicsPath RoundedRect(RectangleF r, float radius)
	{
		float d = radius * 2;
		GraphicsPath path = new();
		path.AddArc(r.X, r.Y, d, d, 180, 90);
		path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
		path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
		path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
		path.CloseFigure();
		return path;
	}

	// --- PNG writer (PNG specification, W3C, second edition: IHDR, IDAT, IEND; colour type 6, 8 bits; filters 0-4) ---

	/// <summary>
	/// Encodes the bitmap as a minimal RGBA PNG (no ancillary chunks), trying each filter type for the whole image and
	/// a per-row choice, deflated at the smallest size, and returns the smallest result. Colour type 6 keeps the
	/// ICO entry at 32 bits per pixel and keeps the colour of transparent pixels.
	/// </summary>
	private static byte[] Png(Bitmap bitmap)
	{
		int w = bitmap.Width;
		int h = bitmap.Height;
		int stride = w * 4;
		byte[] raw = new byte[stride * h];
		for (int y = 0; y < h; y++)
		{
			for (int x = 0; x < w; x++)
			{
				Color c = bitmap.GetPixel(x, y);
				int o = (y * stride) + (x * 4);
				raw[o] = c.R;
				raw[o + 1] = c.G;
				raw[o + 2] = c.B;
				raw[o + 3] = c.A;
			}
		}

		byte[]? best = null;
		for (int strategy = -1; strategy <= 4; strategy++)
		{
			byte[] filtered = new byte[(stride + 1) * h];
			byte[] candidate = new byte[stride];
			for (int y = 0; y < h; y++)
			{
				ReadOnlySpan<byte> row = raw.AsSpan(y * stride, stride);
				ReadOnlySpan<byte> previous = y > 0 ? raw.AsSpan((y - 1) * stride, stride) : new byte[stride];
				int type = strategy;
				if (strategy < 0)
				{
					// the usual heuristic: the filter whose output has the smallest sum of absolute (signed) values.
					long bestSum = long.MaxValue;
					for (int t = 0; t <= 4; t++)
					{
						FilterRow(t, row, previous, candidate);
						long sum = 0;
						foreach (byte b in candidate)
						{
							sum += b < 128 ? b : 256 - b;
						}

						if (sum < bestSum)
						{
							bestSum = sum;
							type = t;
						}
					}
				}

				filtered[y * (stride + 1)] = (byte)type;
				FilterRow(type, row, previous, filtered.AsSpan((y * (stride + 1)) + 1, stride));
			}

			using MemoryStream idat = new();
			using (ZLibStream zlib = new(idat, CompressionLevel.SmallestSize, leaveOpen: true))
			{
				zlib.Write(filtered);
			}

			using MemoryStream png = new();
			png.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
			byte[] ihdr = new byte[13];
			BinaryPrimitives.WriteInt32BigEndian(ihdr, w);
			BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), h);
			ihdr[8] = 8;
			ihdr[9] = 6;
			Chunk(png, "IHDR", ihdr);
			Chunk(png, "IDAT", idat.ToArray());
			Chunk(png, "IEND", Array.Empty<byte>());
			if (best is null || png.Length < best.Length)
			{
				best = png.ToArray();
			}
		}

		return best!;
	}

	private static void FilterRow(int type, ReadOnlySpan<byte> row, ReadOnlySpan<byte> previous, Span<byte> output)
	{
		const int Bpp = 4;
		for (int i = 0; i < row.Length; i++)
		{
			int a = i >= Bpp ? row[i - Bpp] : 0;
			int b = previous[i];
			int c = i >= Bpp ? previous[i - Bpp] : 0;
			int predictor = type switch
			{
				1 => a,
				2 => b,
				3 => (a + b) >> 1,
				4 => Paeth(a, b, c),
				_ => 0,
			};
			output[i] = (byte)(row[i] - predictor);
		}
	}

	private static int Paeth(int a, int b, int c)
	{
		int p = a + b - c;
		int pa = Math.Abs(p - a);
		int pb = Math.Abs(p - b);
		int pc = Math.Abs(p - c);
		return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
	}

	private static void Chunk(Stream stream, string type, byte[] data)
	{
		Span<byte> word = stackalloc byte[4];
		BinaryPrimitives.WriteInt32BigEndian(word, data.Length);
		stream.Write(word);
		byte[] typeAndData = new byte[4 + data.Length];
		for (int i = 0; i < 4; i++)
		{
			typeAndData[i] = (byte)type[i];
		}

		data.CopyTo(typeAndData, 4);
		stream.Write(typeAndData);
		BinaryPrimitives.WriteUInt32BigEndian(word, Crc32(typeAndData));
		stream.Write(word);
	}

	/// <summary>The CRC-32 of PNG chunks (ISO 3309 polynomial, reflected, as given in the PNG specification).</summary>
	private static uint Crc32(byte[] data)
	{
		uint crc = 0xFFFFFFFF;
		foreach (byte b in data)
		{
			crc ^= b;
			for (int k = 0; k < 8; k++)
			{
				crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
			}
		}

		return ~crc;
	}

	// --- ICO writer (Microsoft "Icons" documentation: ICONDIR, ICONDIRENTRY, DIB with XOR image and AND mask) ---------

	private static byte[] Dib(Bitmap bitmap)
	{
		int w = bitmap.Width;
		int h = bitmap.Height;
		int maskStride = ((w + 31) / 32) * 4;
		byte[] dib = new byte[40 + (w * h * 4) + (maskStride * h)];
		BinaryPrimitives.WriteInt32LittleEndian(dib, 40);
		BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(4), w);
		BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(8), h * 2);
		BinaryPrimitives.WriteInt16LittleEndian(dib.AsSpan(12), 1);
		BinaryPrimitives.WriteInt16LittleEndian(dib.AsSpan(14), 32);
		BinaryPrimitives.WriteInt32LittleEndian(dib.AsSpan(20), (w * h * 4) + (maskStride * h));
		for (int y = 0; y < h; y++)
		{
			int row = h - 1 - y;
			for (int x = 0; x < w; x++)
			{
				Color c = bitmap.GetPixel(x, y);
				int o = 40 + (((row * w) + x) * 4);
				dib[o] = c.B;
				dib[o + 1] = c.G;
				dib[o + 2] = c.R;
				dib[o + 3] = c.A;
				if (c.A == 0)
				{
					dib[40 + (w * h * 4) + (row * maskStride) + (x >> 3)] |= (byte)(0x80 >> (x & 7));
				}
			}
		}

		return dib;
	}

	private static byte[] Ico(List<(int Size, byte[] Data, bool Png)> images)
	{
		using MemoryStream o = new();
		Span<byte> header = stackalloc byte[6];
		header.Clear();
		header[2] = 1;
		BinaryPrimitives.WriteUInt16LittleEndian(header.Slice(4), (ushort)images.Count);
		o.Write(header);
		int offset = 6 + (16 * images.Count);
		Span<byte> entry = stackalloc byte[16];
		foreach ((int size, byte[] data, bool _) in images)
		{
			entry.Clear();
			entry[0] = (byte)(size >= 256 ? 0 : size);
			entry[1] = (byte)(size >= 256 ? 0 : size);
			BinaryPrimitives.WriteUInt16LittleEndian(entry.Slice(4), 1);
			BinaryPrimitives.WriteUInt16LittleEndian(entry.Slice(6), 32);
			BinaryPrimitives.WriteUInt32LittleEndian(entry.Slice(8), (uint)data.Length);
			BinaryPrimitives.WriteUInt32LittleEndian(entry.Slice(12), (uint)offset);
			o.Write(entry);
			offset += data.Length;
		}

		foreach ((int _, byte[] data, bool _) in images)
		{
			o.Write(data);
		}

		return o.ToArray();
	}
}
