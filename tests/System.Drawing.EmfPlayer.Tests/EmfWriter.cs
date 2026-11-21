// Copyright (c) Ice Tea Group LLC.

using System.Text;

namespace System.Drawing.EmfPlayer.Tests;

/// <summary>
/// Builds enhanced metafiles from [MS-EMF]: the EMR_HEADER (2.3.4.2) and the records of 2.3, each {Type, Size, fields}.
/// The reference device is 1000 x 1000 pixels on 254 x 254 mm (100 dpi), so a frame of N pixels is (N - 1) * 25.4
/// hundredths of a millimeter (inclusive) and plays 1:1 onto an N x N bitmap. Object-creating methods return the index
/// they use.
/// </summary>
internal sealed class EmfWriter
{
	private readonly List<byte[]> records = new();
	private int nextHandle = 1;

	public static int Rgb(int r, int g, int b) => r | (g << 8) | (b << 16);

	public int RecordCount => this.records.Count;

	/// <summary>Adds a record from 32-bit fields.</summary>
	public void Rec(uint type, params int[] fields)
	{
		byte[] body = new byte[fields.Length * 4];
		for (int i = 0; i < fields.Length; i++)
		{
			BitConverter.GetBytes(fields[i]).CopyTo(body, i * 4);
		}

		this.Raw(type, body);
	}

	/// <summary>Adds a record from a body (padded to 4 bytes).</summary>
	public void Raw(uint type, byte[] body)
	{
		int size = 8 + ((body.Length + 3) & ~3);
		byte[] record = new byte[size];
		BitConverter.GetBytes(type).CopyTo(record, 0);
		BitConverter.GetBytes(size).CopyTo(record, 4);
		body.CopyTo(record, 8);
		this.records.Add(record);
	}

	/// <summary>Adds raw bytes as a record (for malformed-input tests).</summary>
	public void RawRecord(byte[] bytes) => this.records.Add(bytes);

	public static byte[] Fields(params int[] fields)
	{
		byte[] body = new byte[fields.Length * 4];
		for (int i = 0; i < fields.Length; i++)
		{
			BitConverter.GetBytes(fields[i]).CopyTo(body, i * 4);
		}

		return body;
	}

	public static int F(float value) => BitConverter.SingleToInt32Bits(value);

	// State.
	public void SetMapMode(int mode) => this.Rec(17, mode);

	public void SetWindowOrg(int x, int y) => this.Rec(10, x, y);

	public void SetWindowExt(int x, int y) => this.Rec(9, x, y);

	public void SetViewportOrg(int x, int y) => this.Rec(12, x, y);

	public void SetViewportExt(int x, int y) => this.Rec(11, x, y);

	public void SetWorldTransform(float m11, float m12, float m21, float m22, float dx, float dy)
		=> this.Rec(35, F(m11), F(m12), F(m21), F(m22), F(dx), F(dy));

	public void ModifyWorldTransform(float m11, float m12, float m21, float m22, float dx, float dy, int mode)
		=> this.Rec(36, F(m11), F(m12), F(m21), F(m22), F(dx), F(dy), mode);

	public void SetBkMode(int mode) => this.Rec(18, mode);

	public void SetBkColor(int color) => this.Rec(25, color);

	public void SetTextColor(int color) => this.Rec(24, color);

	public void SetTextAlign(int align) => this.Rec(22, align);

	public void SetPolyFillMode(int mode) => this.Rec(19, mode);

	public void SetRop2(int rop2) => this.Rec(20, rop2);

	public void SetArcDirection(int direction) => this.Rec(57, direction);

	public void SaveDC() => this.Rec(33);

	public void RestoreDC(int n) => this.Rec(34, n);

	public void MoveTo(int x, int y) => this.Rec(27, x, y);

	// Objects.
	public int CreatePen(int style, int width, int color)
	{
		int h = this.nextHandle++;
		this.Rec(38, h, style, width, 0, color);
		return h;
	}

	public int ExtCreatePen(int style, int width, int color, int brushStyle = 0, int hatch = 0, int[]? userStyle = null)
	{
		int h = this.nextHandle++;
		List<int> f = new() { h, 0, 0, 0, 0, style, width, brushStyle, color, hatch, userStyle?.Length ?? 0 };
		if (userStyle is not null)
		{
			f.AddRange(userStyle);
		}

		this.Rec(95, f.ToArray());
		return h;
	}

	public int CreateBrush(int style, int color, int hatch = 0)
	{
		int h = this.nextHandle++;
		this.Rec(39, h, style, color, hatch);
		return h;
	}

	public int CreateDibPatternBrush(byte[] dib, int headerSize)
	{
		int h = this.nextHandle++;
		byte[] body = Concat(Fields(h, 0, 32, headerSize, 32 + headerSize, dib.Length - headerSize), dib);
		this.Raw(94, body);
		return h;
	}

	public int CreateFont(int height, string face, int weight = 400, bool italic = false, int escapement = 0, int width = 0, int charSet = 0)
	{
		int h = this.nextHandle++;
		byte[] body = new byte[4 + 92];
		BitConverter.GetBytes(h).CopyTo(body, 0);
		BitConverter.GetBytes(height).CopyTo(body, 4);
		BitConverter.GetBytes(width).CopyTo(body, 8);
		BitConverter.GetBytes(escapement).CopyTo(body, 12);
		BitConverter.GetBytes(escapement).CopyTo(body, 16);
		BitConverter.GetBytes(weight).CopyTo(body, 20);
		body[24] = (byte)(italic ? 1 : 0);
		body[27] = (byte)charSet;
		Encoding.Unicode.GetBytes(face).CopyTo(body, 32);
		this.Raw(82, body);
		return h;
	}

	public void Select(int handle) => this.Rec(37, handle);

	public void SelectStock(int index) => this.Rec(37, unchecked((int)0x80000000) | index);

	public void Delete(int handle) => this.Rec(40, handle);

	// Drawing.
	public void Rectangle(int l, int t, int r, int b) => this.Rec(43, l, t, r, b);

	public void Ellipse(int l, int t, int r, int b) => this.Rec(42, l, t, r, b);

	public void RoundRect(int l, int t, int r, int b, int w, int h) => this.Rec(44, l, t, r, b, w, h);

	public void Arc(uint type, int l, int t, int r, int b, int x1, int y1, int x2, int y2) => this.Rec(type, l, t, r, b, x1, y1, x2, y2);

	public void LineTo(int x, int y) => this.Rec(54, x, y);

	public void Line(int x1, int y1, int x2, int y2)
	{
		this.MoveTo(x1, y1);
		this.LineTo(x2, y2);
	}

	/// <summary>A 32-bit point record (POLYGON 3, POLYLINE 4, POLYBEZIER 2, POLYLINETO 6, POLYBEZIERTO 5).</summary>
	public void Poly(uint type, params (int X, int Y)[] points)
	{
		List<int> f = new() { 0, 0, 0, 0, points.Length };
		foreach ((int x, int y) in points)
		{
			f.Add(x);
			f.Add(y);
		}

		this.Rec(type, f.ToArray());
	}

	/// <summary>A 16-bit point record (POLYGON16 86, POLYLINE16 87, POLYBEZIER16 85, ...).</summary>
	public void Poly16(uint type, params (int X, int Y)[] points)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		w.Write(new byte[16]);
		w.Write(points.Length);
		foreach ((int x, int y) in points)
		{
			w.Write((short)x);
			w.Write((short)y);
		}

		this.Raw(type, ms.ToArray());
	}

	public void PolyPolygon16(params (int X, int Y)[][] polygons)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		w.Write(new byte[16]);
		w.Write(polygons.Length);
		w.Write(polygons.Sum(p => p.Length));
		foreach ((int X, int Y)[] p in polygons)
		{
			w.Write(p.Length);
		}

		foreach ((int X, int Y)[] p in polygons)
		{
			foreach ((int x, int y) in p)
			{
				w.Write((short)x);
				w.Write((short)y);
			}
		}

		this.Raw(91, ms.ToArray());
	}

	public void SetPixel(int x, int y, int color) => this.Rec(15, x, y, color);

	// Paths.
	public void BeginPath() => this.Rec(59);

	public void EndPath() => this.Rec(60);

	public void CloseFigure() => this.Rec(61);

	public void FillPath() => this.Rec(62, 0, 0, 0, 0);

	public void StrokeAndFillPath() => this.Rec(63, 0, 0, 0, 0);

	public void StrokePath() => this.Rec(64, 0, 0, 0, 0);

	public void SelectClipPath(int mode) => this.Rec(67, mode);

	public void WidenPath() => this.Rec(66);

	// Clipping.
	public void IntersectClipRect(int l, int t, int r, int b) => this.Rec(30, l, t, r, b);

	public void ExcludeClipRect(int l, int t, int r, int b) => this.Rec(29, l, t, r, b);

	public static byte[] RegionData(params Rectangle[] rects)
	{
		List<int> f = new() { 32, 1, rects.Length, rects.Length * 16, 0, 0, 0, 0 };
		foreach (Rectangle r in rects)
		{
			f.AddRange(new[] { r.Left, r.Top, r.Right, r.Bottom });
		}

		return Fields(f.ToArray());
	}

	public void ExtSelectClipRgn(int mode, params Rectangle[] rects)
	{
		byte[] data = rects.Length == 0 ? Array.Empty<byte>() : RegionData(rects);
		this.Raw(75, Concat(Fields(data.Length, mode), data));
	}

	public void FillRgn(int brush, params Rectangle[] rects)
	{
		byte[] data = RegionData(rects);
		this.Raw(71, Concat(Fields(0, 0, 0, 0, data.Length, brush), data));
	}

	public void PaintRgn(params Rectangle[] rects)
	{
		byte[] data = RegionData(rects);
		this.Raw(74, Concat(Fields(0, 0, 0, 0, data.Length), data));
	}

	public void InvertRgn(params Rectangle[] rects)
	{
		byte[] data = RegionData(rects);
		this.Raw(73, Concat(Fields(0, 0, 0, 0, data.Length), data));
	}

	public void FrameRgn(int brush, int width, int height, params Rectangle[] rects)
	{
		byte[] data = RegionData(rects);
		this.Raw(72, Concat(Fields(0, 0, 0, 0, data.Length, brush, width, height), data));
	}

	// Text.
	public void ExtTextOutW(int x, int y, string text, int options = 0, Rectangle? rect = null, int[]? dx = null)
	{
		// Bounds, iGraphicsMode, exScale, eyScale, EmrText (Reference, Chars, offString, Options, Rectangle, offDx).
		int offString = 8 + 68;
		byte[] chars = Encoding.Unicode.GetBytes(text);
		int padded = (chars.Length + 3) & ~3;
		int offDx = dx is null ? 0 : offString + padded;
		Rectangle r = rect ?? System.Drawing.Rectangle.Empty;
		byte[] head = Fields(0, 0, 0, 0, 1, F(1), F(1), x, y, text.Length, offString, options, r.Left, r.Top, r.Right, r.Bottom, offDx);
		byte[] body = Concat(head, chars, new byte[padded - chars.Length], dx is null ? Array.Empty<byte>() : Fields(dx));
		this.Raw(84, body);
	}

	public void ExtTextOutA(int x, int y, byte[] text, int options = 0)
	{
		int offString = 8 + 68;
		byte[] head = Fields(0, 0, 0, 0, 1, F(1), F(1), x, y, text.Length, offString, options, 0, 0, 0, 0, 0);
		this.Raw(83, Concat(head, text));
	}

	// Bitmaps.

	/// <summary>A bottom-up 32 bpp BI_RGB DIB (BITMAPINFOHEADER and bits) with a pixel function returning ARGB.</summary>
	public static byte[] Dib32(int width, int height, Func<int, int, int> pixel)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		w.Write(40);
		w.Write(width);
		w.Write(height);
		w.Write((short)1);
		w.Write((short)32);
		w.Write(0);
		w.Write(width * height * 4);
		w.Write(0);
		w.Write(0);
		w.Write(0);
		w.Write(0);
		for (int y = height - 1; y >= 0; y--)
		{
			for (int x = 0; x < width; x++)
			{
				w.Write(pixel(x, y));
			}
		}

		return ms.ToArray();
	}

	public void StretchDIBits(int xDest, int yDest, int cxDest, int cyDest, byte[] dib, int rop = 0x00CC0020, int xSrc = 0, int ySrc = 0, int cxSrc = -1, int cySrc = -1)
	{
		int width = BitConverter.ToInt32(dib, 4), height = Math.Abs(BitConverter.ToInt32(dib, 8));
		cxSrc = cxSrc < 0 ? width : cxSrc;
		cySrc = cySrc < 0 ? height : cySrc;
		const int Fixed = 8 + 72;
		byte[] head = Fields(0, 0, 0, 0, xDest, yDest, xSrc, ySrc, cxSrc, cySrc, Fixed, 40, Fixed + 40, dib.Length - 40, 0, rop, cxDest, cyDest);
		this.Raw(81, Concat(head, dib));
	}

	public void BitBlt(int xDest, int yDest, int cx, int cy, byte[]? dib, int rop)
	{
		// Bounds, xDest, yDest, cxDest, cyDest, rop, xSrc, ySrc, XformSrc, BkColorSrc, UsageSrc, offBmi, cbBmi, offBits, cbBits.
		const int Fixed = 8 + 92;
		int[] xform = { F(1), 0, 0, F(1), 0, 0 };
		List<int> f = new() { 0, 0, 0, 0, xDest, yDest, cx, cy, rop, 0, 0 };
		f.AddRange(xform);
		f.AddRange(dib is null ? new[] { 0, 0, 0, 0, 0, 0 } : new[] { 0, 0, Fixed, 40, Fixed + 40, dib.Length - 40 });
		this.Raw(76, Concat(Fields(f.ToArray()), dib ?? Array.Empty<byte>()));
	}

	public void AlphaBlend(int xDest, int yDest, int cx, int cy, byte[] dib, int constantAlpha, bool sourceAlpha)
	{
		int width = BitConverter.ToInt32(dib, 4), height = Math.Abs(BitConverter.ToInt32(dib, 8));
		const int Fixed = 8 + 100;
		int blend = (constantAlpha << 16) | ((sourceAlpha ? 1 : 0) << 24);
		List<int> f = new() { 0, 0, 0, 0, xDest, yDest, cx, cy, blend, 0, 0, F(1), 0, 0, F(1), 0, 0, 0, 0, Fixed, 40, Fixed + 40, dib.Length - 40, width, height };
		this.Raw(114, Concat(Fields(f.ToArray()), dib));
	}

	public void TransparentBlt(int xDest, int yDest, int cx, int cy, byte[] dib, int color)
	{
		int width = BitConverter.ToInt32(dib, 4), height = Math.Abs(BitConverter.ToInt32(dib, 8));
		const int Fixed = 8 + 100;
		List<int> f = new() { 0, 0, 0, 0, xDest, yDest, cx, cy, color, 0, 0, F(1), 0, 0, F(1), 0, 0, 0, 0, Fixed, 40, Fixed + 40, dib.Length - 40, width, height };
		this.Raw(116, Concat(Fields(f.ToArray()), dib));
	}

	public void GradientFillRect(bool horizontal, (int X, int Y, Color C) a, (int X, int Y, Color C) b)
	{
		List<int> f = new() { 0, 0, 0, 0, 2, 1, horizontal ? 0 : 1 };
		foreach ((int x, int y, Color c) in new[] { a, b })
		{
			f.AddRange(new[] { x, y, (c.R << 8) | (c.G << 24), c.B << 8 });
		}

		f.AddRange(new[] { 0, 1 });
		this.Rec(118, f.ToArray());
	}

	public void GradientFillTriangle((int X, int Y, Color C) a, (int X, int Y, Color C) b, (int X, int Y, Color C) c)
	{
		List<int> f = new() { 0, 0, 0, 0, 3, 1, 2 };
		foreach ((int x, int y, Color col) in new[] { a, b, c })
		{
			f.AddRange(new[] { x, y, (col.R << 8) | (col.G << 24), col.B << 8 });
		}

		f.AddRange(new[] { 0, 1, 2 });
		this.Rec(118, f.ToArray());
	}

	// EMF+.
	public void Comment(byte[] data)
	{
		byte[] body = Concat(BitConverter.GetBytes(data.Length), data);
		this.Raw(70, body);
	}

	public void EmfPlus(byte[] records) => this.Comment(Concat(BitConverter.GetBytes(0x2B464D45), records));

	/// <summary>Builds the metafile: header (frame of the given device pixels), records, EMR_EOF.</summary>
	public byte[] Build(int width, int height, int handles = 0)
	{
		List<byte[]> all = new(this.records);
		byte[] eof = new byte[20];
		BitConverter.GetBytes(14).CopyTo(eof, 0);
		BitConverter.GetBytes(20).CopyTo(eof, 4);
		BitConverter.GetBytes(16).CopyTo(eof, 16);
		all.Add(eof);
		int total = 108 + all.Sum(r => r.Length);

		// The frame is inclusive ([MS-EMF] 2.2.9), as GDI and GDI+ write and read it: the right and bottom edges at the
		// start of the last pixel (GDI+ reads MetafileHeader.Bounds as that frame plus one pixel).
		byte[] header = Fields(
			1, 108, 0, 0, width - 1, height - 1,
			0, 0, (int)Math.Floor((width - 1) * 25.4), (int)Math.Floor((height - 1) * 25.4),
			0x464D4520, 0x10000, total, all.Count + 1, handles == 0 ? this.nextHandle + 1 : handles, 0, 0, 0,
			1000, 1000, 254, 254, 0, 0, 0, 254000, 254000);
		return Concat(new[] { header }.Concat(all).ToArray());
	}

	public static byte[] Concat(params byte[][] parts)
	{
		byte[] result = new byte[parts.Sum(p => p.Length)];
		int o = 0;
		foreach (byte[] p in parts)
		{
			p.CopyTo(result, o);
			o += p.Length;
		}

		return result;
	}
}
