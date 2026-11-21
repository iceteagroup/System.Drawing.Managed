// Copyright (c) Ice Tea Group LLC.

using System.Text;

namespace System.Drawing.WmfPlayer.Tests;

/// <summary>
/// Builds Windows Metafiles from [MS-WMF]: the META_PLACEABLE (2.3.2.3) and META_HEADER (2.3.2.2) headers and the
/// records of 2.3, whose parameters are stored in reverse order of the GDI call arguments. Object-creating methods
/// return the object table index (the lowest free slot, 3.1.4.1).
/// </summary>
internal sealed class WmfWriter
{
	private readonly List<byte[]> records = new();
	private readonly SortedSet<int> free = new();
	private int objectCount;

	public static int Rgb(int r, int g, int b) => r | (g << 8) | (b << 16);

	public void Raw(ushort function, byte[] payload)
	{
		if (payload.Length % 2 != 0)
		{
			Array.Resize(ref payload, payload.Length + 1);
		}

		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		w.Write((uint)(3 + (payload.Length / 2)));
		w.Write(function);
		w.Write(payload);
		this.records.Add(ms.ToArray());
	}

	/// <summary>Adds a record with a raw size field (for malformed-input tests).</summary>
	public void RawRecord(byte[] bytes) => this.records.Add(bytes);

	public void Rec(ushort function, params int[] words)
	{
		byte[] payload = new byte[words.Length * 2];
		for (int i = 0; i < words.Length; i++)
		{
			BitConverter.GetBytes((short)words[i]).CopyTo(payload, i * 2);
		}

		this.Raw(function, payload);
	}

	private static int[] Color(int colorRef) => new[] { colorRef & 0xFFFF, (colorRef >> 16) & 0xFFFF };

	// State records (2.3.5).
	public void SetMapMode(int mode) => this.Rec(0x0103, mode);

	public void SetWindowOrg(int x, int y) => this.Rec(0x020B, y, x);

	public void SetWindowExt(int x, int y) => this.Rec(0x020C, y, x);

	public void SetViewportOrg(int x, int y) => this.Rec(0x020D, y, x);

	public void SetViewportExt(int x, int y) => this.Rec(0x020E, y, x);

	public void OffsetWindowOrg(int x, int y) => this.Rec(0x020F, y, x);

	public void ScaleWindowExt(int xNum, int xDenom, int yNum, int yDenom) => this.Rec(0x0410, yDenom, yNum, xDenom, xNum);

	public void SetBkMode(int mode) => this.Rec(0x0102, mode);

	public void SetBkColor(int c) => this.Rec(0x0201, Color(c));

	public void SetTextColor(int c) => this.Rec(0x0209, Color(c));

	public void SetTextAlign(int a) => this.Rec(0x012E, a);

	public void SetPolyFillMode(int m) => this.Rec(0x0106, m);

	public void SetROP2(int rop) => this.Rec(0x0104, rop);

	public void SetStretchBltMode(int mode) => this.Rec(0x0107, mode);

	public void SetTextCharExtra(int extra) => this.Rec(0x0108, extra);

	public void SetTextJustification(int extra, int count) => this.Rec(0x020A, count, extra);

	public void SaveDC() => this.Rec(0x001E);

	public void RestoreDC(int n) => this.Rec(0x0127, n);

	public void MoveTo(int x, int y) => this.Rec(0x0214, y, x);

	public void IntersectClipRect(int l, int t, int r, int b) => this.Rec(0x0416, b, r, t, l);

	public void ExcludeClipRect(int l, int t, int r, int b) => this.Rec(0x0415, b, r, t, l);

	public void OffsetClipRgn(int x, int y) => this.Rec(0x0220, y, x);

	// Object records (2.3.4).
	private int Alloc()
	{
		if (this.free.Count > 0)
		{
			int i = this.free.Min;
			this.free.Remove(i);
			return i;
		}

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

	public int CreateFont(int height, string face, int weight = 400, bool italic = false, bool underline = false, int escapement = 0, int charset = 0, int width = 0, int pitchAndFamily = 0)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		w.Write((short)height);
		w.Write((short)width);
		w.Write((short)escapement);
		w.Write((short)escapement);
		w.Write((short)weight);
		w.Write((byte)(italic ? 1 : 0));
		w.Write((byte)(underline ? 1 : 0));
		w.Write((byte)0);
		w.Write((byte)charset);
		w.Write((byte)0);
		w.Write((byte)0);
		w.Write((byte)0);
		w.Write((byte)pitchAndFamily);
		byte[] name = new byte[32];
		Encoding.ASCII.GetBytes(face).CopyTo(name, 0);
		w.Write(name);
		this.Raw(0x02FB, ms.ToArray());
		return this.Alloc();
	}

	public int CreatePalette(params int[] colors)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		w.Write((ushort)0x0300);
		w.Write((ushort)colors.Length);
		foreach (int c in colors)
		{
			w.Write(c);
		}

		this.Raw(0x00F7, ms.ToArray());
		return this.Alloc();
	}

	/// <summary>CREATEREGION with one scan per rectangle (rectangles must not share scan lines).</summary>
	public int CreateRegion(params Rectangle[] rects)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		Rectangle bounds = rects.Length == 0 ? System.Drawing.Rectangle.Empty : rects.Aggregate(System.Drawing.Rectangle.Union);
		w.Write((short)0);
		w.Write((short)6);
		w.Write(0);
		w.Write((short)(11 + (rects.Length * 5)));
		w.Write((short)rects.Length);
		w.Write((short)5);
		w.Write((short)bounds.Left);
		w.Write((short)bounds.Top);
		w.Write((short)bounds.Right);
		w.Write((short)bounds.Bottom);
		foreach (Rectangle r in rects)
		{
			w.Write((ushort)2);
			w.Write((short)r.Top);
			w.Write((short)r.Bottom);
			w.Write((short)r.Left);
			w.Write((short)r.Right);
			w.Write((ushort)2);
		}

		this.Raw(0x06FF, ms.ToArray());
		return this.Alloc();
	}

	public int DibCreatePatternBrush(byte[] dib, int style = 5, int colorUsage = 0)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		w.Write((ushort)style);
		w.Write((ushort)colorUsage);
		w.Write(dib);
		this.Raw(0x0142, ms.ToArray());
		return this.Alloc();
	}

	/// <summary>CREATEPATTERNBRUSH with a monochrome Bitmap16 (rows of whole bytes, top-down).</summary>
	public int CreatePatternBrush(int width, int height, byte[] rows, int widthBytes)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		w.Write((short)0);
		w.Write((short)width);
		w.Write((short)height);
		w.Write((short)widthBytes);
		w.Write((byte)1);
		w.Write((byte)1);
		w.Write(0);
		w.Write(new byte[18]);
		w.Write(rows);
		this.Raw(0x01F9, ms.ToArray());
		return this.Alloc();
	}

	/// <summary>Adds a creation record of an object kind the tests treat as opaque, taking a slot.</summary>
	public int CreateRaw(ushort function, byte[] payload)
	{
		this.Raw(function, payload);
		return this.Alloc();
	}

	public void Select(int index) => this.Rec(0x012D, index);

	public void SelectPalette(int index) => this.Rec(0x0234, index);

	public void SelectClipRegion(int index) => this.Rec(0x012C, index);

	public void Delete(int index)
	{
		this.Rec(0x01F0, index);
		this.free.Add(index);
	}

	public void FillRegion(int region, int brush) => this.Rec(0x0228, region, brush);

	public void FrameRegion(int region, int brush, int width, int height) => this.Rec(0x0429, region, brush, height, width);

	public void InvertRegion(int region) => this.Rec(0x012A, region);

	public void PaintRegion(int region) => this.Rec(0x012B, region);

	// Drawing records (2.3.3).
	public void LineTo(int x, int y) => this.Rec(0x0213, y, x);

	public void Rectangle(int l, int t, int r, int b) => this.Rec(0x041B, b, r, t, l);

	public void Ellipse(int l, int t, int r, int b) => this.Rec(0x0418, b, r, t, l);

	public void RoundRect(int l, int t, int r, int b, int w, int h) => this.Rec(0x061C, h, w, b, r, t, l);

	public void Arc(int l, int t, int r, int b, int xs, int ys, int xe, int ye) => this.Rec(0x0817, ye, xe, ys, xs, b, r, t, l);

	public void Chord(int l, int t, int r, int b, int xs, int ys, int xe, int ye) => this.Rec(0x0830, ye, xe, ys, xs, b, r, t, l);

	public void Pie(int l, int t, int r, int b, int xs, int ys, int xe, int ye) => this.Rec(0x081A, ye, xe, ys, xs, b, r, t, l);

	public void SetPixel(int x, int y, int c) => this.Rec(0x041F, Color(c).Concat(new[] { y, x }).ToArray());

	public void FloodFill(int x, int y, int c) => this.Rec(0x0419, Color(c).Concat(new[] { y, x }).ToArray());

	public void ExtFloodFill(int x, int y, int c, int mode) => this.Rec(0x0548, new[] { mode }.Concat(Color(c)).Concat(new[] { y, x }).ToArray());

	public void Polyline(params (int X, int Y)[] pts) => this.Rec(0x0325, new[] { pts.Length }.Concat(pts.SelectMany(p => new[] { p.X, p.Y })).ToArray());

	public void Polygon(params (int X, int Y)[] pts) => this.Rec(0x0324, new[] { pts.Length }.Concat(pts.SelectMany(p => new[] { p.X, p.Y })).ToArray());

	public void PolyPolygon(params (int X, int Y)[][] polys)
		=> this.Rec(0x0538, new[] { polys.Length }.Concat(polys.Select(p => p.Length)).Concat(polys.SelectMany(p => p.SelectMany(q => new[] { q.X, q.Y }))).ToArray());

	public void TextOut(int x, int y, byte[] text)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		w.Write((short)text.Length);
		w.Write(text);
		if (text.Length % 2 != 0)
		{
			w.Write((byte)0);
		}

		w.Write((short)y);
		w.Write((short)x);
		this.Raw(0x0521, ms.ToArray());
	}

	public void TextOut(int x, int y, string text) => this.TextOut(x, y, Encoding.ASCII.GetBytes(text));

	public void ExtTextOut(int x, int y, int options, Rectangle? rect, byte[] text, int[]? dx = null)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		w.Write((short)y);
		w.Write((short)x);
		w.Write((short)text.Length);
		w.Write((ushort)options);
		if (rect is Rectangle r)
		{
			w.Write((short)r.Left);
			w.Write((short)r.Top);
			w.Write((short)r.Right);
			w.Write((short)r.Bottom);
		}

		w.Write(text);
		if (text.Length % 2 != 0)
		{
			w.Write((byte)0);
		}

		if (dx != null)
		{
			foreach (int d in dx)
			{
				w.Write((short)d);
			}
		}

		this.Raw(0x0A32, ms.ToArray());
	}

	// Bitmap records (2.3.1).
	public void StretchDib(int xd, int yd, int wd, int hd, int xs, int ys, int ws, int hs, byte[] dib, uint rop = 0x00CC0020, int colorUsage = 0)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		w.Write(rop);
		w.Write((ushort)colorUsage);
		foreach (int v in new[] { hs, ws, ys, xs, hd, wd, yd, xd })
		{
			w.Write((short)v);
		}

		w.Write(dib);
		this.Raw(0x0F43, ms.ToArray());
	}

	public void DibStretchBlt(int xd, int yd, int wd, int hd, int xs, int ys, int ws, int hs, byte[] dib, uint rop = 0x00CC0020)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		w.Write(rop);
		foreach (int v in new[] { hs, ws, ys, xs, hd, wd, yd, xd })
		{
			w.Write((short)v);
		}

		w.Write(dib);
		this.Raw(0x0B41, ms.ToArray());
	}

	public void DibBitBlt(int xd, int yd, int wd, int hd, int xs, int ys, byte[]? dib, uint rop = 0x00CC0020)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		w.Write(rop);
		w.Write((short)ys);
		w.Write((short)xs);
		if (dib is null)
		{
			w.Write((short)0);
		}

		foreach (int v in new[] { hd, wd, yd, xd })
		{
			w.Write((short)v);
		}

		if (dib is not null)
		{
			w.Write(dib);
		}

		this.Raw(0x0940, ms.ToArray());
	}

	/// <summary>BITBLT with a Bitmap16 (device-dependent bitmap).</summary>
	public void BitBlt(int xd, int yd, int wd, int hd, int xs, int ys, byte[] bitmap16, uint rop = 0x00CC0020)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		w.Write(rop);
		w.Write((short)ys);
		w.Write((short)xs);
		foreach (int v in new[] { hd, wd, yd, xd })
		{
			w.Write((short)v);
		}

		w.Write(bitmap16);
		this.Raw(0x0922, ms.ToArray());
	}

	public void StretchBlt(int xd, int yd, int wd, int hd, int xs, int ys, int ws, int hs, byte[] bitmap16, uint rop = 0x00CC0020)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		w.Write(rop);
		foreach (int v in new[] { hs, ws, ys, xs, hd, wd, yd, xd })
		{
			w.Write((short)v);
		}

		w.Write(bitmap16);
		this.Raw(0x0B23, ms.ToArray());
	}

	public void SetDibToDev(int xd, int yd, int width, int height, int xDib, int yDib, int startScan, int scanCount, byte[] dib, int colorUsage = 0)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		w.Write((ushort)colorUsage);
		foreach (int v in new[] { scanCount, startScan, yDib, xDib, height, width, yd, xd })
		{
			w.Write((short)v);
		}

		w.Write(dib);
		this.Raw(0x0D33, ms.ToArray());
	}

	public void PatBlt(int x, int y, int w, int h, uint rop) => this.Rec(0x061D, (int)(rop & 0xFFFF), (int)(rop >> 16), h, w, y, x);

	public void Escape(int function, byte[] data)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		w.Write((ushort)function);
		w.Write((ushort)data.Length);
		w.Write(data);
		this.Raw(0x0626, ms.ToArray());
	}

	/// <summary>Embeds an EMF in META_ESCAPE_ENHANCED_METAFILE chunks ([MS-WMF] 2.3.6.25).</summary>
	public void EmbedEmf(byte[] emf, int chunkSize)
	{
		int count = (emf.Length + chunkSize - 1) / chunkSize;
		for (int i = 0, offset = 0; i < count; i++)
		{
			int size = Math.Min(chunkSize, emf.Length - offset);
			MemoryStream ms = new();
			BinaryWriter w = new(ms);
			w.Write(0x43464D57u);
			w.Write(1u);
			w.Write(0x00010000u);
			w.Write((ushort)0);
			w.Write(0u);
			w.Write((uint)count);
			w.Write((uint)size);
			w.Write((uint)(emf.Length - offset - size));
			w.Write((uint)emf.Length);
			w.Write(emf, offset, size);
			this.Escape(0x000F, ms.ToArray());
			offset += size;
		}
	}

	/// <summary>A DIB with a BITMAPINFOHEADER: 1, 4, 8 (palette indexes from <paramref name="at"/>), 24 or 32 bits (RGB).</summary>
	public static byte[] Dib(int width, int height, int bpp, Func<int, int, int> at, int[]? palette = null, bool topDown = false)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		int stride = ((width * bpp) + 31) / 32 * 4;
		w.Write(40);
		w.Write(width);
		w.Write(topDown ? -height : height);
		w.Write((short)1);
		w.Write((short)bpp);
		w.Write(0);
		w.Write(stride * height);
		w.Write(2835);
		w.Write(2835);
		w.Write(palette?.Length ?? 0);
		w.Write(0);
		WritePalette(w, palette, 4);
		WriteRows(w, width, height, bpp, stride, at, topDown);
		return ms.ToArray();
	}

	/// <summary>A DIB with a BITMAPCOREHEADER (12 bytes, RGBTRIPLE palette).</summary>
	public static byte[] CoreDib(int width, int height, int bpp, Func<int, int, int> at, int[]? palette = null)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		int stride = ((width * bpp) + 31) / 32 * 4;
		w.Write(12);
		w.Write((ushort)width);
		w.Write((ushort)height);
		w.Write((ushort)1);
		w.Write((ushort)bpp);

		// A core DIB always has the full colour table.
		int[]? table = palette is null || bpp > 8 ? palette : palette.Concat(new int[(1 << bpp) - palette.Length]).ToArray();
		WritePalette(w, table, 3);
		WriteRows(w, width, height, bpp, stride, at, false);
		return ms.ToArray();
	}

	/// <summary>A BI_BITFIELDS 16-bit 565 DIB.</summary>
	public static byte[] Dib565(int width, int height, Func<int, int, int> rgbAt)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		int stride = ((width * 16) + 31) / 32 * 4;
		w.Write(40);
		w.Write(width);
		w.Write(height);
		w.Write((short)1);
		w.Write((short)16);
		w.Write(3);
		w.Write(stride * height);
		w.Write(0);
		w.Write(0);
		w.Write(0);
		w.Write(0);
		w.Write(0xF800u);
		w.Write(0x07E0u);
		w.Write(0x001Fu);
		for (int row = height - 1; row >= 0; row--)
		{
			byte[] line = new byte[stride];
			for (int x = 0; x < width; x++)
			{
				int c = rgbAt(x, row);
				int v = (((c & 0xFF) >> 3) << 11) | ((((c >> 8) & 0xFF) >> 2) << 5) | (((c >> 16) & 0xFF) >> 3);
				BitConverter.GetBytes((ushort)v).CopyTo(line, x * 2);
			}

			w.Write(line);
		}

		return ms.ToArray();
	}

	/// <summary>A BI_RLE8 DIB from encoded bits.</summary>
	public static byte[] Rle8Dib(int width, int height, int[] palette, byte[] bits)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		w.Write(40);
		w.Write(width);
		w.Write(height);
		w.Write((short)1);
		w.Write((short)8);
		w.Write(1);
		w.Write(bits.Length);
		w.Write(0);
		w.Write(0);
		w.Write(palette.Length);
		w.Write(0);
		WritePalette(w, palette, 4);
		w.Write(bits);
		return ms.ToArray();
	}

	/// <summary>A BI_RLE4 DIB from encoded bits.</summary>
	public static byte[] Rle4Dib(int width, int height, int[] palette, byte[] bits)
	{
		byte[] dib = Rle8Dib(width, height, palette, bits);
		BitConverter.GetBytes((short)4).CopyTo(dib, 14);
		BitConverter.GetBytes(2).CopyTo(dib, 16);
		return dib;
	}

	/// <summary>A DIB whose bits are a complete PNG stream (BI_PNG).</summary>
	public static byte[] PngDib(int width, int height, byte[] png)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		w.Write(40);
		w.Write(width);
		w.Write(height);
		w.Write((short)1);
		w.Write((short)0);
		w.Write(5);
		w.Write(png.Length);
		w.Write(0);
		w.Write(0);
		w.Write(0);
		w.Write(0);
		w.Write(png);
		return ms.ToArray();
	}

	/// <summary>A Bitmap16 (2.2.2.1): header and top-down rows.</summary>
	public static byte[] Bitmap16(int width, int height, int bitsPixel, Func<int, int, int> at)
	{
		int widthBytes = (((width * bitsPixel) + 15) / 16) * 2;
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		w.Write((short)0);
		w.Write((short)width);
		w.Write((short)height);
		w.Write((short)widthBytes);
		w.Write((byte)1);
		w.Write((byte)bitsPixel);
		for (int y = 0; y < height; y++)
		{
			byte[] line = new byte[widthBytes];
			for (int x = 0; x < width; x++)
			{
				int v = at(x, y);
				if (bitsPixel == 1)
				{
					line[x / 8] |= (byte)((v & 1) << (7 - (x % 8)));
				}
				else if (bitsPixel == 24)
				{
					line[x * 3] = (byte)((v >> 16) & 255);
					line[(x * 3) + 1] = (byte)((v >> 8) & 255);
					line[(x * 3) + 2] = (byte)(v & 255);
				}
			}

			w.Write(line);
		}

		return ms.ToArray();
	}

	private static void WritePalette(BinaryWriter w, int[]? palette, int entrySize)
	{
		if (palette == null)
		{
			return;
		}

		foreach (int c in palette)
		{
			w.Write((byte)((c >> 16) & 255));
			w.Write((byte)((c >> 8) & 255));
			w.Write((byte)(c & 255));
			if (entrySize == 4)
			{
				w.Write((byte)0);
			}
		}
	}

	private static void WriteRows(BinaryWriter w, int width, int height, int bpp, int stride, Func<int, int, int> at, bool topDown)
	{
		for (int i = 0; i < height; i++)
		{
			int row = topDown ? i : height - 1 - i;
			byte[] line = new byte[stride];
			for (int x = 0; x < width; x++)
			{
				int v = at(x, row);
				switch (bpp)
				{
					case 32:
						line[x * 4] = (byte)((v >> 16) & 255);
						line[(x * 4) + 1] = (byte)((v >> 8) & 255);
						line[(x * 4) + 2] = (byte)(v & 255);
						break;
					case 24:
						line[x * 3] = (byte)((v >> 16) & 255);
						line[(x * 3) + 1] = (byte)((v >> 8) & 255);
						line[(x * 3) + 2] = (byte)(v & 255);
						break;
					case 8:
						line[x] = (byte)v;
						break;
					case 4:
						line[x / 2] |= (byte)((v & 15) << (x % 2 == 0 ? 4 : 0));
						break;
					case 1:
						line[x / 8] |= (byte)((v & 1) << (7 - (x % 8)));
						break;
				}
			}

			w.Write(line);
		}
	}

	/// <summary>The bytes of the metafile and the matching header (as the Metafile stream's reader would produce it).</summary>
	public (byte[] Data, Imaging.Metafiles.WmfHeader Header) Build(Rectangle? placeable, int inch = 1440, bool eof = true)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		if (placeable is Rectangle bb)
		{
			MemoryStream p = new();
			BinaryWriter pw = new(p);
			pw.Write(0x9AC6CDD7u);
			pw.Write((ushort)0);
			pw.Write((short)bb.Left);
			pw.Write((short)bb.Top);
			pw.Write((short)bb.Right);
			pw.Write((short)bb.Bottom);
			pw.Write((ushort)inch);
			pw.Write(0u);
			byte[] head = p.ToArray();
			ushort checksum = 0;
			for (int i = 0; i < 20; i += 2)
			{
				checksum ^= BitConverter.ToUInt16(head, i);
			}

			w.Write(head);
			w.Write(checksum);
		}

		int recordsOffset = (int)ms.Length + 18;
		List<byte[]> all = eof ? this.records.Append(new byte[] { 3, 0, 0, 0, 0, 0 }).ToList() : this.records.ToList();
		uint size = 9 + (uint)all.Sum(r => r.Length / 2);
		w.Write((ushort)1);
		w.Write((ushort)9);
		w.Write((ushort)0x0300);
		w.Write(size);
		w.Write((ushort)this.objectCount);
		w.Write((uint)(all.Count == 0 ? 0 : all.Max(r => r.Length / 2)));
		w.Write((ushort)0);
		foreach (byte[] r in all)
		{
			w.Write(r);
		}

		byte[] data = ms.ToArray();
		Imaging.Metafiles.WmfHeader header = new()
		{
			IsPlaceable = placeable.HasValue,
			Bounds = placeable ?? System.Drawing.Rectangle.Empty,
			UnitsPerInch = placeable.HasValue ? inch : 1440,
			Size = data.Length,
			RecordsOffset = recordsOffset,
		};
		return (data, header);
	}
}
