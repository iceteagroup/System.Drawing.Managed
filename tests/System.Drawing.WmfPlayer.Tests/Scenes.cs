// Copyright (c) Ice Tea Group LLC.

using System.Text;

namespace System.Drawing.WmfPlayer.Tests;

/// <summary>The proof-of-concept scenes, extended: whole pictures that exercise many records together.</summary>
internal static class Scenes
{
	private static int Rgb(int r, int g, int b) => WmfWriter.Rgb(r, g, b);

	public static IEnumerable<(string Name, WmfWriter Writer, Rectangle? Placeable, int Inch)> All()
	{
		yield return ("shapes", Shapes(), new Rectangle(0, 0, 5760, 4320), 1440);
		yield return ("text", Text(), new Rectangle(0, 0, 4000, 3000), 1000);
		yield return ("bitmaps", Bitmaps(), new Rectangle(0, 0, 400, 300), 96);
		yield return ("plain-yup", PlainYUp(), null, 1440);
		yield return ("rops", Rops(), new Rectangle(0, 0, 400, 300), 96);
	}

	public static WmfWriter Shapes()
	{
		// Placeable, 1440 units per inch, 4x3 inch, MM_ANISOTROPIC.
		WmfWriter w = new();
		w.SetMapMode(8);
		w.SetWindowOrg(0, 0);
		w.SetWindowExt(5760, 4320);
		w.SetBkMode(1);
		w.SetPolyFillMode(1);
		int pen = w.CreatePen(0, 30, Rgb(0, 0, 128));
		int red = w.CreateBrush(0, Rgb(220, 40, 40));
		int hatch = w.CreateBrush(2, Rgb(0, 120, 0), 5);
		int nullBrush = w.CreateBrush(1, 0);
		w.Select(pen);
		w.Select(red);
		w.Rectangle(200, 200, 1600, 1200);
		w.Select(hatch);
		w.RoundRect(1800, 200, 3400, 1200, 400, 400);
		w.SetBkMode(2);
		w.SetBkColor(Rgb(255, 255, 160));
		w.Ellipse(3600, 200, 5560, 1200);
		w.SetBkMode(1);
		int blue = w.CreateBrush(0, Rgb(60, 120, 230));
		w.Select(blue);
		w.Pie(200, 1400, 1600, 2800, 1600, 1400, 1600, 2800);
		w.Chord(1800, 1400, 3400, 2800, 3400, 2100, 1800, 2100);
		int thick = w.CreatePen(0x2200, 80, Rgb(200, 100, 0));
		w.Select(thick);
		w.Arc(3600, 1400, 5560, 2800, 5560, 1400, 3600, 1400);
		int dash = w.CreatePen(1, 0, Rgb(0, 0, 0));
		w.Select(dash);
		w.Select(nullBrush);
		w.SetBkMode(2);
		w.SetBkColor(Rgb(255, 200, 200));
		w.MoveTo(200, 3000);
		w.LineTo(5560, 3000);
		w.SetBkMode(1);
		w.Select(thick);
		w.Delete(dash);
		w.Polyline((200, 4100), (800, 3200), (1400, 4100), (2000, 3200));
		int green = w.CreateBrush(0, Rgb(80, 180, 80));
		w.Select(green);
		w.Select(pen);
		w.SetPolyFillMode(2);
		w.Polygon((2400, 4200), (2900, 3150), (3400, 4200), (2300, 3500), (3500, 3500));
		w.SetPolyFillMode(1);
		w.PolyPolygon(new[] { (3800, 3150), (5500, 3150), (5500, 4200), (3800, 4200) }, new[] { (4300, 3400), (5000, 3400), (5000, 3950), (4300, 3950) });
		return w;
	}

	public static WmfWriter Text()
	{
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		WmfWriter w = new();
		w.SetMapMode(8);
		w.SetWindowOrg(0, 0);
		w.SetWindowExt(4000, 3000);
		w.SetBkMode(1);
		int guide = w.CreatePen(2, 0, Rgb(160, 160, 160));
		w.Select(guide);
		w.MoveTo(2000, 0);
		w.LineTo(2000, 3000);
		w.MoveTo(0, 400);
		w.LineTo(4000, 400);
		int arialNeg = w.CreateFont(-200, "Arial");
		int arialPos = w.CreateFont(200, "Arial", 700);
		int times = w.CreateFont(-180, "Times New Roman", 400, italic: true);
		w.Select(arialNeg);
		w.SetTextColor(Rgb(0, 0, 0));
		w.SetTextAlign(0x18);
		w.TextOut(2000, 400, "Left/Baseline");
		w.SetTextAlign(0x18 | 2);
		w.TextOut(2000, 400, "Right");
		w.Select(arialPos);
		w.SetTextAlign(6);
		w.SetTextColor(Rgb(0, 0, 160));
		w.TextOut(2000, 600, "Top/Center, height +200 bold");
		w.Select(times);
		w.SetTextAlign(0);
		w.SetTextColor(Rgb(128, 0, 0));
		w.TextOut(100, 1000, Encoding.GetEncoding(1252).GetBytes("Café crème – € 1252"));
		int cyr = w.CreateFont(-180, "Arial", 400, charset: 204);
		w.Select(cyr);
		w.TextOut(100, 1300, Encoding.GetEncoding(1251).GetBytes("Привет 1251"));
		int symbol = w.CreateFont(-180, "Symbol", charset: 2);
		w.Select(symbol);
		w.TextOut(2300, 1300, Encoding.ASCII.GetBytes("abgdp S"));
		int rotated = w.CreateFont(-160, "Arial", 700, escapement: 300);
		w.Select(rotated);
		w.SetTextColor(Rgb(0, 128, 0));
		w.TextOut(2300, 2000, "Escapement 30");
		w.Select(arialNeg);
		w.SetTextColor(Rgb(255, 255, 255));
		w.SetBkColor(Rgb(0, 0, 128));
		w.ExtTextOut(100, 2200, 0x0002 | 0x0004, Rectangle.FromLTRB(100, 2200, 1700, 2450), Encoding.ASCII.GetBytes("Opaque+clipped ExtTextOut text"));
		w.SetTextColor(Rgb(0, 0, 0));
		byte[] spaced = Encoding.ASCII.GetBytes("SPACED");
		w.ExtTextOut(100, 2600, 0, null, spaced, spaced.Select(_ => 250).ToArray());
		w.SetTextAlign(1);
		w.MoveTo(2300, 2600);
		w.TextOut(0, 0, "Update");
		w.TextOut(0, 0, "CP");
		return w;
	}

	public static WmfWriter Bitmaps()
	{
		WmfWriter w = new();
		w.SetMapMode(8);
		w.SetWindowOrg(0, 0);
		w.SetWindowExt(400, 300);
		byte[] dib24 = WmfWriter.Dib(64, 48, 24, (x, y) => Rgb(x * 4, y * 5, 128));
		int[] pal = Enumerable.Range(0, 16).Select(i => Rgb(i * 16, 255 - (i * 16), (i % 2) * 255)).ToArray();
		byte[] dib8 = WmfWriter.Dib(16, 16, 8, (x, y) => ((x / 4) + (y / 4 * 4)) % 16, pal);
		w.StretchDib(10, 10, 180, 135, 0, 0, 64, 48, dib24);
		w.DibStretchBlt(210, 10, 180, 135, 0, 0, 16, 16, dib8);
		w.SaveDC();
		w.IntersectClipRect(10, 160, 190, 290);
		w.ExcludeClipRect(60, 200, 140, 250);
		int br = w.CreateBrush(0, Rgb(255, 160, 0));
		int pn = w.CreatePen(5, 0, 0);
		w.Select(br);
		w.Select(pn);
		w.Ellipse(0, 150, 200, 300);
		w.RestoreDC(-1);
		w.StretchDib(230, 170, 60, 60, 16, 12, 32, 24, dib24);
		for (int i = 0; i < 40; i++)
		{
			w.SetPixel(300 + (i * 2), 260 - i, Rgb(255, 0, 0));
		}

		w.Escape(0x000F, Encoding.ASCII.GetBytes("WMFC-not-really"));
		return w;
	}

	public static WmfWriter PlainYUp()
	{
		// Non-placeable WMF with a y-up window (origin bottom-left): the frame is inferred from SETWINDOWORG/EXT.
		WmfWriter w = new();
		w.SetMapMode(8);
		w.SetWindowOrg(0, 1000);
		w.SetWindowExt(1000, -1000);
		int pen = w.CreatePen(0, 10, Rgb(0, 0, 0));
		int brush = w.CreateBrush(0, Rgb(120, 200, 255));
		w.Select(pen);
		w.Select(brush);
		w.Rectangle(100, 100, 400, 300);
		w.Pie(500, 500, 900, 900, 900, 700, 700, 900);
		int f = w.CreateFont(-60, "Arial");
		w.Select(f);
		w.SetTextAlign(0x18);
		w.TextOut(100, 50, "y-up window: text stays upright");
		return w;
	}

	public static WmfWriter Rops()
	{
		// Classic clip-art transparency: a mask with SRCAND, then the sprite with SRCPAINT; XOR pens; inversion.
		WmfWriter w = new();
		w.SetMapMode(8);
		w.SetWindowOrg(0, 0);
		w.SetWindowExt(400, 300);
		int stripes = w.CreateBrush(2, Rgb(0, 0, 200), 1);
		w.Select(stripes);
		w.SetBkMode(2);
		w.SetBkColor(Rgb(230, 230, 255));
		w.PatBlt(0, 0, 400, 300, 0x00F00021);
		byte[] mask = WmfWriter.Dib(32, 32, 24, (x, y) => (x - 16) * (x - 16) + ((y - 16) * (y - 16)) < 196 ? 0 : 0xFFFFFF);
		byte[] sprite = WmfWriter.Dib(32, 32, 24, (x, y) => (x - 16) * (x - 16) + ((y - 16) * (y - 16)) < 196 ? Rgb(255, 128 + (x * 4), 0) : 0);
		w.StretchDib(20, 20, 160, 160, 0, 0, 32, 32, mask, 0x008800C6);
		w.StretchDib(20, 20, 160, 160, 0, 0, 32, 32, sprite, 0x00EE0086);
		int pen = w.CreatePen(0, 12, Rgb(255, 255, 255));
		w.Select(pen);
		w.SetROP2(7);
		w.MoveTo(200, 20);
		w.LineTo(380, 180);
		w.MoveTo(380, 20);
		w.LineTo(200, 180);
		w.SetROP2(13);
		w.PatBlt(220, 200, 160, 80, 0x00550009);
		return w;
	}
}
