// Copyright (c) Ice Tea Group LLC.

using System.Text;

namespace System.Drawing.EmfPlayer.Tests;

/// <summary>
/// Builds EMF+ records from [MS-EMFPLUS] 2.3 ({Type, Flags, Size, DataSize, data}) and serialized objects (2.2.1),
/// to be wrapped into EMR_COMMENT records by <see cref="EmfWriter.EmfPlus"/>.
/// </summary>
internal sealed class EmfPlusWriter
{
	public const int Version = unchecked((int)0xDBC01002);

	private readonly List<byte[]> records = new();

	public static int F(float v) => BitConverter.SingleToInt32Bits(v);

	public static int Argb(Color c) => c.ToArgb();

	public void Rec(ushort type, ushort flags, byte[] data)
	{
		int padded = (data.Length + 3) & ~3;
		byte[] record = new byte[12 + padded];
		BitConverter.GetBytes(type).CopyTo(record, 0);
		BitConverter.GetBytes(flags).CopyTo(record, 2);
		BitConverter.GetBytes(12 + padded).CopyTo(record, 4);
		BitConverter.GetBytes(data.Length).CopyTo(record, 8);
		data.CopyTo(record, 12);
		this.records.Add(record);
	}

	public void Rec(ushort type, ushort flags, params int[] fields) => this.Rec(type, flags, EmfWriter.Fields(fields));

	public byte[] Build()
	{
		byte[] all = EmfWriter.Concat(this.records.ToArray());
		this.records.Clear();
		return all;
	}

	/// <summary>Writes the EMF+ header and returns the records so far.</summary>
	public void Header(bool dual, int dpi = 100, bool display = true) => this.Rec(0x4001, (ushort)(dual ? 1 : 0), Version, display ? 1 : 0, dpi, dpi);

	public void EndOfFile() => this.Rec(0x4002, 0);

	public void GetDC() => this.Rec(0x4004, 0);

	// Objects.
	public void Object(int id, int type, byte[] data) => this.Rec(0x4008, (ushort)(id | (type << 8)), data);

	public void ObjectContinued(int id, int type, byte[] data, int chunk)
	{
		for (int o = 0; o < data.Length; o += chunk)
		{
			int n = Math.Min(chunk, data.Length - o);
			byte[] part = data.AsSpan(o, n).ToArray();
			if (o + n < data.Length)
			{
				this.Rec(0x4008, (ushort)(id | (type << 8) | 0x8000), EmfWriter.Concat(BitConverter.GetBytes(data.Length), part));
			}
			else
			{
				this.Rec(0x4008, (ushort)(id | (type << 8)), part);
			}
		}
	}

	public static byte[] SolidBrush(Color c) => EmfWriter.Fields(Version, 0, Argb(c));

	public static byte[] HatchBrush(int style, Color fore, Color back) => EmfWriter.Fields(Version, 1, style, Argb(fore), Argb(back));

	public static byte[] LinearGradientBrush(RectangleF rect, Color start, Color end)
		=> EmfWriter.Fields(Version, 4, 0, 0, F(rect.X), F(rect.Y), F(rect.Width), F(rect.Height), Argb(start), Argb(end), 0, 0);

	public static byte[] PathGradientBrush(PointF[] points, Color center, PointF centerPoint, Color[] surround)
	{
		List<int> f = new() { Version, 3, 0, 0, Argb(center), F(centerPoint.X), F(centerPoint.Y), surround.Length };
		f.AddRange(surround.Select(Argb));
		f.Add(points.Length);
		foreach (PointF p in points)
		{
			f.Add(F(p.X));
			f.Add(F(p.Y));
		}

		return EmfWriter.Fields(f.ToArray());
	}

	public static byte[] TextureBrush(byte[] image) => EmfWriter.Concat(EmfWriter.Fields(Version, 2, 0, 0), image);

	/// <summary>A pen: flags and optional data (in flag order) and a brush.</summary>
	public static byte[] Pen(float width, byte[] brush, int unit = 2, int flags = 0, params int[] optional)
	{
		List<int> f = new() { Version, 0, flags, unit, F(width) };
		f.AddRange(optional);
		return EmfWriter.Concat(EmfWriter.Fields(f.ToArray()), brush);
	}

	public static byte[] Path(PointF[] points, byte[] types)
	{
		List<byte> bytes = new(EmfWriter.Fields(Version, points.Length, 0));
		foreach (PointF p in points)
		{
			bytes.AddRange(BitConverter.GetBytes(p.X));
			bytes.AddRange(BitConverter.GetBytes(p.Y));
		}

		bytes.AddRange(types);
		while (bytes.Count % 4 != 0)
		{
			bytes.Add(0);
		}

		return bytes.ToArray();
	}

	public static byte[] RectRegionNode(RectangleF r) => EmfWriter.Fields(0x10000000, F(r.X), F(r.Y), F(r.Width), F(r.Height));

	public static byte[] Region(int nodes, params byte[][] tree) => EmfWriter.Concat(new[] { EmfWriter.Fields(Version, nodes) }.Concat(tree).ToArray());

	public static byte[] Font(float size, string family, int unit = 2, int style = 0)
		=> EmfWriter.Concat(EmfWriter.Fields(Version, F(size), unit, style, 0, family.Length), Encoding.Unicode.GetBytes(family));

	public static byte[] StringFormat(int alignment, int lineAlignment, int flags = 0)
		=> EmfWriter.Fields(Version, flags, 0, alignment, lineAlignment, 0, 0, 0, 0, 0, 0, F(1), 0, 0, 0);

	/// <summary>A 32 bpp ARGB bitmap image object.</summary>
	public static byte[] Bitmap(int width, int height, Func<int, int, Color> pixel)
	{
		List<int> f = new() { Version, 1, width, height, width * 4, 0x0026200A, 0 };
		for (int y = 0; y < height; y++)
		{
			for (int x = 0; x < width; x++)
			{
				f.Add(Argb(pixel(x, y)));
			}
		}

		return EmfWriter.Fields(f.ToArray());
	}

	public static byte[] CompressedImage(byte[] file, int width, int height)
		=> EmfWriter.Concat(EmfWriter.Fields(Version, 1, width, height, 0, 0x0026200A, 1), file);

	public static byte[] MetafileImage(int type, byte[] metafile)
		=> EmfWriter.Concat(EmfWriter.Fields(Version, 2, type, metafile.Length), metafile);

	public static byte[] ImageAttributes(int wrap, Color clamp) => EmfWriter.Fields(Version, 0, wrap, Argb(clamp), 0, 0);

	// Records.
	public void Clear(Color c) => this.Rec(0x4009, 0, Argb(c));

	public void FillRects(Color c, params RectangleF[] rects) => this.FillRects(0x8000, Argb(c), rects);

	public void FillRects(ushort flags, int brush, params RectangleF[] rects)
	{
		List<int> f = new() { brush, rects.Length };
		foreach (RectangleF r in rects)
		{
			f.AddRange(new[] { F(r.X), F(r.Y), F(r.Width), F(r.Height) });
		}

		this.Rec(0x400A, flags, f.ToArray());
	}

	public void FillRectsCompressed(Color c, params Rectangle[] rects)
	{
		MemoryStream ms = new();
		BinaryWriter w = new(ms);
		w.Write(Argb(c));
		w.Write(rects.Length);
		foreach (Rectangle r in rects)
		{
			w.Write((short)r.X);
			w.Write((short)r.Y);
			w.Write((short)r.Width);
			w.Write((short)r.Height);
		}

		this.Rec(0x400A, 0x8000 | 0x4000, ms.ToArray());
	}

	public void DrawRects(int pen, params RectangleF[] rects)
	{
		List<int> f = new() { rects.Length };
		foreach (RectangleF r in rects)
		{
			f.AddRange(new[] { F(r.X), F(r.Y), F(r.Width), F(r.Height) });
		}

		this.Rec(0x400B, (ushort)pen, f.ToArray());
	}

	public void FillPolygon(Color c, params PointF[] points) => this.Rec(0x400C, 0x8000, Points(Argb(c), points));

	public void FillPolygonRelative(Color c, byte[] relative, int count)
		=> this.Rec(0x400C, 0x8000 | 0x0800, EmfWriter.Concat(EmfWriter.Fields(Argb(c), count), relative));

	public void DrawLines(int pen, bool closed, params PointF[] points)
	{
		List<int> f = new() { points.Length };
		foreach (PointF p in points)
		{
			f.Add(F(p.X));
			f.Add(F(p.Y));
		}

		this.Rec(0x400D, (ushort)(pen | (closed ? 0x2000 : 0)), f.ToArray());
	}

	public void FillEllipse(Color c, RectangleF r) => this.Rec(0x400E, 0x8000, Argb(c), F(r.X), F(r.Y), F(r.Width), F(r.Height));

	public void FillEllipseBrush(int brush, RectangleF r) => this.Rec(0x400E, 0, brush, F(r.X), F(r.Y), F(r.Width), F(r.Height));

	public void DrawEllipse(int pen, RectangleF r) => this.Rec(0x400F, (ushort)pen, F(r.X), F(r.Y), F(r.Width), F(r.Height));

	public void FillPie(Color c, float start, float sweep, RectangleF r)
		=> this.Rec(0x4010, 0x8000, Argb(c), F(start), F(sweep), F(r.X), F(r.Y), F(r.Width), F(r.Height));

	public void DrawArc(int pen, float start, float sweep, RectangleF r)
		=> this.Rec(0x4012, (ushort)pen, F(start), F(sweep), F(r.X), F(r.Y), F(r.Width), F(r.Height));

	public void FillRegion(int region, Color c) => this.Rec(0x4013, (ushort)(region | 0x8000), Argb(c));

	public void FillPath(int path, Color c) => this.Rec(0x4014, (ushort)(path | 0x8000), Argb(c));

	public void FillPathBrush(int path, int brush) => this.Rec(0x4014, (ushort)path, brush);

	public void DrawPath(int path, int pen) => this.Rec(0x4015, (ushort)path, pen);

	public void FillClosedCurve(Color c, float tension, params PointF[] points)
		=> this.Rec(0x4016, 0x8000, EmfWriter.Concat(EmfWriter.Fields(Argb(c), F(tension)), Points(points)));

	public void DrawCurve(int pen, float tension, params PointF[] points)
		=> this.Rec(0x4018, (ushort)pen, EmfWriter.Concat(EmfWriter.Fields(F(tension), 0, points.Length - 1), Points(points)));

	public void DrawBeziers(int pen, params PointF[] points) => this.Rec(0x4019, (ushort)pen, Points(points));

	public void DrawImage(int image, RectangleF src, RectangleF dst, int attributes = -1)
		=> this.Rec(0x401A, (ushort)image, attributes, 2, F(src.X), F(src.Y), F(src.Width), F(src.Height), F(dst.X), F(dst.Y), F(dst.Width), F(dst.Height));

	public void DrawImagePoints(int image, RectangleF src, PointF a, PointF b, PointF c)
		=> this.Rec(0x401B, (ushort)image, -1, 2, F(src.X), F(src.Y), F(src.Width), F(src.Height), 3, F(a.X), F(a.Y), F(b.X), F(b.Y), F(c.X), F(c.Y));

	public void DrawString(int font, Color c, int format, RectangleF layout, string text)
		=> this.Rec(0x401C, (ushort)(font | 0x8000), EmfWriter.Concat(EmfWriter.Fields(Argb(c), format, text.Length, F(layout.X), F(layout.Y), F(layout.Width), F(layout.Height)), Encoding.Unicode.GetBytes(text)));

	public void DrawDriverString(int font, Color c, int options, string glyphs, PointF[] positions)
	{
		List<byte> data = new(EmfWriter.Fields(Argb(c), options, 0, glyphs.Length));
		data.AddRange(Encoding.Unicode.GetBytes(glyphs));
		foreach (PointF p in positions)
		{
			data.AddRange(BitConverter.GetBytes(p.X));
			data.AddRange(BitConverter.GetBytes(p.Y));
		}

		this.Rec(0x4036, (ushort)(font | 0x8000), data.ToArray());
	}

	public void SetAntiAlias(bool on) => this.Rec(0x401E, (ushort)(on ? 0x01 | (4 << 1) : 0));

	public void Save(int index) => this.Rec(0x4025, 0, index);

	public void Restore(int index) => this.Rec(0x4026, 0, index);

	public void BeginContainer(RectangleF dst, RectangleF src, int unit, int index)
		=> this.Rec(0x4027, (ushort)unit, F(dst.X), F(dst.Y), F(dst.Width), F(dst.Height), F(src.X), F(src.Y), F(src.Width), F(src.Height), index);

	public void BeginContainerNoParams(int index) => this.Rec(0x4028, 0, index);

	public void EndContainer(int index) => this.Rec(0x4029, 0, index);

	public void SetWorldTransform(float m11, float m12, float m21, float m22, float dx, float dy)
		=> this.Rec(0x402A, 0, F(m11), F(m12), F(m21), F(m22), F(dx), F(dy));

	public void ResetWorldTransform() => this.Rec(0x402B, 0);

	public void TranslateWorldTransform(float dx, float dy, bool append = false) => this.Rec(0x402D, (ushort)(append ? 0x2000 : 0), F(dx), F(dy));

	public void ScaleWorldTransform(float sx, float sy, bool append = false) => this.Rec(0x402E, (ushort)(append ? 0x2000 : 0), F(sx), F(sy));

	public void RotateWorldTransform(float angle, bool append = false) => this.Rec(0x402F, (ushort)(append ? 0x2000 : 0), F(angle));

	public void SetPageTransform(int unit, float scale) => this.Rec(0x4030, (ushort)unit, F(scale));

	public void ResetClip() => this.Rec(0x4031, 0);

	public void SetClipRect(int mode, RectangleF r) => this.Rec(0x4032, (ushort)(mode << 8), F(r.X), F(r.Y), F(r.Width), F(r.Height));

	public void SetClipPath(int mode, int path) => this.Rec(0x4033, (ushort)((mode << 8) | path));

	public void SetClipRegion(int mode, int region) => this.Rec(0x4034, (ushort)((mode << 8) | region));

	public void OffsetClip(float dx, float dy) => this.Rec(0x4035, 0, F(dx), F(dy));

	private static byte[] Points(int first, PointF[] points)
	{
		List<int> f = new() { first, points.Length };
		foreach (PointF p in points)
		{
			f.Add(F(p.X));
			f.Add(F(p.Y));
		}

		return EmfWriter.Fields(f.ToArray());
	}

	private static byte[] Points(PointF[] points)
	{
		List<int> f = new() { points.Length };
		foreach (PointF p in points)
		{
			f.Add(F(p.X));
			f.Add(F(p.Y));
		}

		return EmfWriter.Fields(f.ToArray());
	}
}
