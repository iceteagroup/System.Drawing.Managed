// Copyright (c) Ice Tea Group LLC.

// Builds WMF files per [MS-WMF] (sections 2.3.2.2 META_HEADER, 2.3.2.3 META_PLACEABLE and the record
// layouts in 2.3). Parameters inside a WMF record are stored in reverse order of the GDI call arguments.
using System.Drawing;
using System.Text;

namespace SdmMetafileTests;

/// <summary>Builds test metafiles from the [MS-WMF] specification.</summary>
internal sealed class WmfWriter
{
	private readonly List<byte[]> records = new();
	private int objectCount;
	private int liveObjects;

	public static int Rgb(int r, int g, int b) => r | (g << 8) | (b << 16);

	public void Raw(ushort function, byte[] payload)
	{
		if (payload.Length % 2 != 0) Array.Resize(ref payload, payload.Length + 1);
		var ms = new MemoryStream();
		var w = new BinaryWriter(ms);
		w.Write((uint)(3 + payload.Length / 2));
		w.Write(function);
		w.Write(payload);
		this.records.Add(ms.ToArray());
	}

	public void Rec(ushort function, params int[] words)
	{
		var payload = new byte[words.Length * 2];
		for (int i = 0; i < words.Length; i++) BitConverter.GetBytes((short)words[i]).CopyTo(payload, i * 2);
		this.Raw(function, payload);
	}

	private static int[] Color(int colorRef) => new[] { colorRef & 0xFFFF, (colorRef >> 16) & 0xFFFF };

	// State records (2.3.5)
	public void SetMapMode(int mode) => this.Rec(0x0103, mode);
	public void SetWindowOrg(int x, int y) => this.Rec(0x020B, y, x);
	public void SetWindowExt(int x, int y) => this.Rec(0x020C, y, x);
	public void SetBkMode(int mode) => this.Rec(0x0102, mode);
	public void SetBkColor(int c) => this.Rec(0x0201, Color(c));
	public void SetTextColor(int c) => this.Rec(0x0209, Color(c));
	public void SetTextAlign(int a) => this.Rec(0x012E, a);
	public void SetPolyFillMode(int m) => this.Rec(0x0106, m);
	public void SetROP2(int rop) => this.Rec(0x0104, rop);
	public void SaveDC() => this.Rec(0x001E);
	public void RestoreDC(int n) => this.Rec(0x0127, n);
	public void MoveTo(int x, int y) => this.Rec(0x0214, y, x);
	public void IntersectClipRect(int l, int t, int r, int b) => this.Rec(0x0416, b, r, t, l);
	public void ExcludeClipRect(int l, int t, int r, int b) => this.Rec(0x0415, b, r, t, l);

	// Object records (2.3.4). Returns the object-table index (lowest free slot, 3.1.4.1).
	private readonly SortedSet<int> free = new();
	private int Alloc()
	{
		this.liveObjects++;
		if (this.free.Count > 0) { int i = this.free.Min; this.free.Remove(i); return i; }
		return this.objectCount++;
	}

	public int CreatePen(int style, int width, int color)
	{
		this.Rec(0x02FA, new[] { style, width, 0 }.Concat(Color(color)).ToArray());
		return this.Alloc();
	}

	public int CreateBrush(int style, int color, int hatch = 0)
	{
		this.Rec(0x02FC, new[] { style }.Concat(Color(color)).Append(hatch).ToArray());
		return this.Alloc();
	}

	public int CreateFont(int height, string face, int weight = 400, bool italic = false, bool underline = false, int escapement = 0, int charset = 0)
	{
		var ms = new MemoryStream();
		var w = new BinaryWriter(ms);
		w.Write((short)height); w.Write((short)0); w.Write((short)escapement); w.Write((short)escapement);
		w.Write((short)weight); w.Write((byte)(italic ? 1 : 0)); w.Write((byte)(underline ? 1 : 0)); w.Write((byte)0);
		w.Write((byte)charset); w.Write((byte)0); w.Write((byte)0); w.Write((byte)0); w.Write((byte)0);
		var name = new byte[32];
		Encoding.ASCII.GetBytes(face).CopyTo(name, 0);
		w.Write(name);
		this.Raw(0x02FB, ms.ToArray());
		return this.Alloc();
	}

	public void Select(int index) => this.Rec(0x012D, index);
	public void Delete(int index) { this.Rec(0x01F0, index); this.free.Add(index); }

	// Drawing records (2.3.3)
	public void LineTo(int x, int y) => this.Rec(0x0213, y, x);
	public void Rectangle(int l, int t, int r, int b) => this.Rec(0x041B, b, r, t, l);
	public void Ellipse(int l, int t, int r, int b) => this.Rec(0x0418, b, r, t, l);
	public void RoundRect(int l, int t, int r, int b, int w, int h) => this.Rec(0x061C, h, w, b, r, t, l);
	public void Arc(int l, int t, int r, int b, int xs, int ys, int xe, int ye) => this.Rec(0x0817, ye, xe, ys, xs, b, r, t, l);
	public void Chord(int l, int t, int r, int b, int xs, int ys, int xe, int ye) => this.Rec(0x0830, ye, xe, ys, xs, b, r, t, l);
	public void Pie(int l, int t, int r, int b, int xs, int ys, int xe, int ye) => this.Rec(0x081A, ye, xe, ys, xs, b, r, t, l);
	public void SetPixel(int x, int y, int c) => this.Rec(0x041F, Color(c).Concat(new[] { y, x }).ToArray());

	public void Polyline(params (int X, int Y)[] pts) => this.Rec(0x0325, new[] { pts.Length }.Concat(pts.SelectMany(p => new[] { p.X, p.Y })).ToArray());
	public void Polygon(params (int X, int Y)[] pts) => this.Rec(0x0324, new[] { pts.Length }.Concat(pts.SelectMany(p => new[] { p.X, p.Y })).ToArray());
	public void PolyPolygon(params (int X, int Y)[][] polys)
		=> this.Rec(0x0538, new[] { polys.Length }.Concat(polys.Select(p => p.Length)).Concat(polys.SelectMany(p => p.SelectMany(q => new[] { q.X, q.Y }))).ToArray());

	public void TextOut(int x, int y, byte[] text)
	{
		var ms = new MemoryStream(); var w = new BinaryWriter(ms);
		w.Write((short)text.Length); w.Write(text); if (text.Length % 2 != 0) w.Write((byte)0);
		w.Write((short)y); w.Write((short)x);
		this.Raw(0x0521, ms.ToArray());
	}

	public void ExtTextOut(int x, int y, int options, Rectangle? rect, byte[] text, int[]? dx = null)
	{
		var ms = new MemoryStream(); var w = new BinaryWriter(ms);
		w.Write((short)y); w.Write((short)x); w.Write((short)text.Length); w.Write((ushort)options);
		if (rect is Rectangle r) { w.Write((short)r.Left); w.Write((short)r.Top); w.Write((short)r.Right); w.Write((short)r.Bottom); }
		w.Write(text); if (text.Length % 2 != 0) w.Write((byte)0);
		if (dx != null) foreach (int d in dx) w.Write((short)d);
		this.Raw(0x0A32, ms.ToArray());
	}

	// Bitmap records (2.3.1). dib = BITMAPINFOHEADER + colour table + bits (a DeviceIndependentBitmap, 2.2.2.9).
	public void StretchDib(int xd, int yd, int wd, int hd, int xs, int ys, int ws, int hs, byte[] dib, uint rop = 0x00CC0020)
	{
		var ms = new MemoryStream(); var w = new BinaryWriter(ms);
		w.Write(rop); w.Write((ushort)0 /* DIB_RGB_COLORS */);
		foreach (int v in new[] { hs, ws, ys, xs, hd, wd, yd, xd }) w.Write((short)v);
		w.Write(dib);
		this.Raw(0x0F43, ms.ToArray());
	}

	public void DibStretchBlt(int xd, int yd, int wd, int hd, int xs, int ys, int ws, int hs, byte[] dib, uint rop = 0x00CC0020)
	{
		var ms = new MemoryStream(); var w = new BinaryWriter(ms);
		w.Write(rop);
		foreach (int v in new[] { hs, ws, ys, xs, hd, wd, yd, xd }) w.Write((short)v);
		w.Write(dib);
		this.Raw(0x0B41, ms.ToArray());
	}

	public void PatBlt(int x, int y, int w, int h, uint rop) => this.Rec(0x061D, (int)(rop & 0xFFFF), (int)(rop >> 16), h, w, y, x);

	public void Escape(int function, byte[] data)
	{
		var ms = new MemoryStream(); var w = new BinaryWriter(ms);
		w.Write((ushort)function); w.Write((ushort)data.Length); w.Write(data);
		this.Raw(0x0626, ms.ToArray());
	}

	public static byte[] Dib(int width, int height, int bpp, Func<int, int, int> rgbAt, int[]? palette = null)
	{
		var ms = new MemoryStream(); var w = new BinaryWriter(ms);
		int stride = ((width * bpp + 31) / 32) * 4;
		w.Write(40); w.Write(width); w.Write(height); w.Write((short)1); w.Write((short)bpp); w.Write(0); w.Write(stride * height);
		w.Write(2835); w.Write(2835); w.Write(palette?.Length ?? 0); w.Write(0);
		if (palette != null) foreach (int c in palette) { w.Write((byte)((c >> 16) & 255)); w.Write((byte)((c >> 8) & 255)); w.Write((byte)(c & 255)); w.Write((byte)0); }
		for (int row = height - 1; row >= 0; row--) // bottom-up
		{
			var line = new byte[stride];
			for (int x = 0; x < width; x++)
			{
				int v = rgbAt(x, row);
				if (bpp == 24) { line[x * 3] = (byte)((v >> 16) & 255); line[x * 3 + 1] = (byte)((v >> 8) & 255); line[x * 3 + 2] = (byte)(v & 255); }
				else if (bpp == 8) line[x] = (byte)v;
			}
			w.Write(line);
		}
		return ms.ToArray();
	}

	public byte[] Build(Rectangle? placeable, int inch = 1440)
	{
		var ms = new MemoryStream();
		var w = new BinaryWriter(ms);
		if (placeable is Rectangle bb)
		{
			var p = new MemoryStream(); var pw = new BinaryWriter(p);
			pw.Write(0x9AC6CDD7u); pw.Write((ushort)0);
			pw.Write((short)bb.Left); pw.Write((short)bb.Top); pw.Write((short)bb.Right); pw.Write((short)bb.Bottom);
			pw.Write((ushort)inch); pw.Write(0u);
			byte[] head = p.ToArray();
			ushort checksum = 0;
			for (int i = 0; i < 20; i += 2) checksum ^= BitConverter.ToUInt16(head, i);
			w.Write(head); w.Write(checksum);
		}

		var eof = new byte[] { 3, 0, 0, 0, 0, 0 };
		var all = this.records.Append(eof).ToList();
		uint size = 9 + (uint)all.Sum(r => r.Length / 2);
		w.Write((ushort)1); w.Write((ushort)9); w.Write((ushort)0x0300);
		w.Write(size); w.Write((ushort)this.objectCount); w.Write((uint)all.Max(r => r.Length / 2)); w.Write((ushort)0);
		foreach (var r in all) w.Write(r);
		return ms.ToArray();
	}
}
