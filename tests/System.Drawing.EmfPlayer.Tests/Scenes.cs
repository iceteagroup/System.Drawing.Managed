// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.EmfPlayer.Tests;

/// <summary>Rich test metafiles that exercise most record groups, for rendering, timing and mutation tests.</summary>
internal static class Scenes
{
	/// <summary>An EMF scene of 400 x 300 device pixels: shapes, pens, brushes, paths, text, bitmaps, gradients, clipping.</summary>
	public static byte[] EmfScene(bool text = true)
	{
		EmfWriter w = new();
		int Rgb(int r, int g, int b) => EmfWriter.Rgb(r, g, b);
		w.SetMapMode(8);
		w.SetWindowOrg(0, 0);
		w.SetWindowExt(4000, 3000);
		w.SetViewportExt(400, 300);

		// Background gradient.
		w.GradientFillRect(false, (0, 0, Color.FromArgb(230, 240, 255)), (4000, 3000, Color.FromArgb(255, 255, 255)));

		// Shapes with a geometric pen and brushes.
		w.Select(w.ExtCreatePen(0x10000 | 0x2000, 30, Rgb(20, 40, 120)));
		w.Select(w.CreateBrush(0, Rgb(250, 180, 60)));
		w.Rectangle(200, 200, 1200, 1000);
		w.Select(w.CreateBrush(2, Rgb(0, 120, 0), 5));
		w.SetBkMode(1);
		w.Ellipse(1400, 200, 2400, 1000);
		w.Select(w.CreateBrush(0, Rgb(200, 60, 160)));
		w.Arc(47, 2600, 200, 3600, 1200, 3600, 700, 3100, 200);
		w.Select(w.ExtCreatePen(0x10000 | 7, 20, Rgb(200, 0, 0), userStyle: new[] { 80, 40 }));
		w.Line(200, 1150, 3800, 1150);
		w.Select(w.CreatePen(0, 0, Rgb(0, 0, 0)));
		w.Poly(2, (200, 1600), (900, 1200), (1600, 2000), (2300, 1300));

		// A star with winding fill in a path.
		w.SetPolyFillMode(2);
		w.Select(w.CreateBrush(0, Rgb(255, 215, 0)));
		w.BeginPath();
		w.Poly16(86, (3000, 1300), (3200, 1900), (2700, 1500), (3300, 1500), (2800, 1900));
		w.EndPath();
		w.StrokeAndFillPath();

		// Text.
		if (text)
		{
			w.Select(w.CreateFont(-180, "Arial", 700));
			w.SetTextColor(Rgb(30, 30, 30));
			w.ExtTextOutW(200, 2100, "EMF scene éè");
			w.Select(w.CreateFont(-140, "Times New Roman", 400, italic: true, escapement: 300));
			w.SetTextColor(Rgb(160, 0, 0));
			w.ExtTextOutW(2500, 2800, "rotated");
		}

		// Bitmaps.
		byte[] dib = EmfWriter.Dib32(16, 16, (x, y) => ((x / 4) + (y / 4)) % 2 == 0 ? 0x2060C0 : 0xF0F0F0);
		w.StretchDIBits(200, 2400, 500, 500, dib);
		byte[] alpha = EmfWriter.Dib32(8, 8, (x, y) => unchecked((int)((uint)(x * 32) << 24 | (uint)(x * 32))));
		w.AlphaBlend(800, 2400, 500, 500, alpha, 255, true);

		// Clipped region fill and a triangle gradient.
		w.SaveDC();
		w.IntersectClipRect(1500, 2300, 2300, 2900);
		w.GradientFillTriangle((1500, 2300, Color.Red), (2300, 2300, Color.Lime), (1900, 2900, Color.Blue));
		w.RestoreDC(-1);
		w.FrameRgn(w.CreateBrush(0, Rgb(0, 0, 0)), 1, 1, new Rectangle(1490, 2290, 820, 620));
		return w.Build(400, 300);
	}

	/// <summary>An EMF+ dual scene of 400 x 300 pixels.</summary>
	public static byte[] EmfPlusScene(bool text = true)
	{
		return TestUtil.PlusFile(
			p =>
			{
				p.SetAntiAlias(true);
				p.Object(0, 1, EmfPlusWriter.LinearGradientBrush(new RectangleF(0, 0, 400, 300), Color.LightSteelBlue, Color.White));
				p.FillRects(0, 0, new RectangleF(0, 0, 400, 300));
				p.Object(1, 2, EmfPlusWriter.Pen(4, EmfPlusWriter.SolidBrush(Color.Navy)));
				p.Object(2, 1, EmfPlusWriter.HatchBrush(10, Color.DarkGreen, Color.Honeydew));
				p.FillEllipseBrush(2, new RectangleF(20, 20, 120, 80));
				p.DrawEllipse(1, new RectangleF(20, 20, 120, 80));
				p.FillPie(Color.Orange, 0, 270, new RectangleF(160, 20, 80, 80));
				p.DrawArc(1, 270, 90, new RectangleF(160, 20, 80, 80));
				PointF[] star = { new(320, 20), new(340, 90), new(280, 45), new(360, 45), new(300, 90) };
				p.Object(3, 1, EmfPlusWriter.PathGradientBrush(star, Color.White, new PointF(320, 55), new[] { Color.Gold }));
				p.Object(4, 3, EmfPlusWriter.Path(star, new byte[] { 0, 1, 1, 1, 0x81 }));
				p.FillPathBrush(4, 3);
				p.DrawPath(4, 1);
				p.Save(1);
				p.TranslateWorldTransform(200, 200);
				p.RotateWorldTransform(-20);
				p.Object(5, 6, EmfPlusWriter.Font(28, "Arial", style: 1));
				if (text)
				{
					p.DrawString(5, Color.DarkRed, -1, new RectangleF(-150, -20, 0, 0), "EMF+ scene");
				}

				p.Restore(1);
				p.DrawCurve(1, 0.5f, new PointF(20, 150), new PointF(80, 120), new PointF(140, 180), new PointF(200, 130));
				byte[] image = EmfPlusWriter.Bitmap(16, 16, (x, y) => Color.FromArgb(255, x * 16, y * 16, 128));
				p.Object(6, 5, image);
				p.DrawImage(6, new RectangleF(0, 0, 16, 16), new RectangleF(20, 200, 80, 80));
				p.SetClipRect(0, new RectangleF(120, 200, 80, 80));
				p.FillEllipse(Color.FromArgb(160, Color.Purple), new RectangleF(100, 180, 120, 120));
				p.ResetClip();
				p.Object(7, 2, EmfPlusWriter.Pen(3, EmfPlusWriter.SolidBrush(Color.Black), flags: 0x20, optional: new[] { 3 }));
				p.DrawLines(7, true, new PointF(240, 220), new PointF(380, 220), new PointF(380, 290), new PointF(240, 290));
			},
			size: 400);
	}
}
