// Copyright (c) Ice Tea Group LLC.

using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace SystemDrawingManaged.Fuzz;

/// <summary>Seed files for the targets that the repository has hardly any files for: metafiles and PDF.</summary>
internal static class SeedFiles
{
	public static int Write(string target, string folder)
	{
		(string Name, byte[] Data)[] files = target.ToLowerInvariant() switch
		{
			"metafile" => Metafiles().ToArray(),
			"pdf" => Pdfs().ToArray(),
			_ => Array.Empty<(string, byte[])>(),
		};
		Directory.CreateDirectory(folder);
		foreach ((string name, byte[] data) in files)
		{
			File.WriteAllBytes(Path.Combine(folder, "written_" + name), data);
		}

		Console.WriteLine($"{target}: {files.Length} written file(s) -> {folder}");
		return 0;
	}

	private static IEnumerable<(string Name, byte[] Data)> Metafiles()
	{
		foreach (EmfType type in new[] { EmfType.EmfOnly, EmfType.EmfPlusOnly, EmfType.EmfPlusDual })
		{
			yield return ($"shapes-{type}.emf", Record(type, Shapes));
			yield return ($"text-{type}.emf", Record(type, Text));
			yield return ($"pictures-{type}.emf", Record(type, Pictures));
		}

		yield return ("shapes.wmf", Wmf(placeable: true));
		yield return ("plain.wmf", Wmf(placeable: false));
	}

	private static byte[] Record(EmfType type, Action<Graphics> draw)
	{
		using var stream = new MemoryStream();
		using (var recording = new Metafile(stream, IntPtr.Zero, new Rectangle(0, 0, 100, 100), MetafileFrameUnit.Pixel, type))
		using (Graphics graphics = Graphics.FromImage(recording))
		{
			draw(graphics);
		}

		return stream.ToArray();
	}

	private static void Shapes(Graphics g)
	{
		using var gradient = new LinearGradientBrush(new Rectangle(0, 0, 50, 50), Color.Red, Color.Blue, 30f);
		using var hatch = new HatchBrush(HatchStyle.Cross, Color.Green, Color.White);
		using var dashed = new Pen(Color.Navy, 3) { DashStyle = DashStyle.DashDot, StartCap = LineCap.ArrowAnchor, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
		using var path = new GraphicsPath();
		path.AddBezier(10, 10, 40, 0, 60, 90, 90, 50);
		path.AddLine(90, 50, 50, 90);
		path.CloseFigure();
		using var center = new PathGradientBrush(path) { CenterColor = Color.Yellow, SurroundColors = new[] { Color.Purple } };
		g.SmoothingMode = SmoothingMode.AntiAlias;
		g.FillRectangle(gradient, 0, 0, 50, 50);
		g.FillEllipse(hatch, 40, 10, 50, 30);
		g.FillPath(center, path);
		GraphicsState state = g.Save();
		g.TranslateTransform(20, 30);
		g.RotateTransform(20);
		g.ScaleTransform(0.8f, 1.2f);
		g.SetClip(new Rectangle(0, 0, 60, 40));
		g.DrawPath(dashed, path);
		using (var region = new Region(path))
		{
			region.Exclude(new Rectangle(20, 20, 10, 10));
			g.FillRegion(Brushes.Orange, region);
		}

		g.Restore(state);
		g.DrawPie(dashed, 10, 60, 40, 30, 20, 120);
		g.DrawCurve(Pens.Black, new[] { new PointF(5, 90), new PointF(30, 60), new PointF(60, 95), new PointF(95, 70) }, 0.6f);
		g.FillPolygon(Brushes.Teal, new[] { new Point(70, 70), new Point(95, 80), new Point(75, 95) }, FillMode.Winding);
	}

	private static void Text(Graphics g)
	{
		using var font = new Font("Arial", 12f, FontStyle.Bold | FontStyle.Underline);
		using var format = new StringFormat { Alignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisWord };
		g.DrawString("Seed file", font, Brushes.Black, 5, 5);
		g.DrawString("Some words that wrap in a rectangle", font, Brushes.DarkRed, new RectangleF(5, 30, 90, 40), format);
		g.RotateTransform(-10);
		g.DrawString("rotated", font, Brushes.Green, 5, 85);
	}

	private static void Pictures(Graphics g)
	{
		using var bitmap = new Bitmap(16, 12, PixelFormat.Format32bppArgb);
		using (Graphics inner = Graphics.FromImage(bitmap))
		{
			inner.FillEllipse(Brushes.Red, 1, 1, 13, 9);
		}

		using var attributes = new ImageAttributes();
		attributes.SetColorMatrix(new ColorMatrix { Matrix33 = 0.5f, Matrix01 = 0.3f });
		using var texture = new TextureBrush(bitmap, WrapMode.TileFlipXY);
		g.DrawImage(bitmap, 5, 5, 40, 30);
		g.DrawImage(bitmap, new[] { new PointF(50, 5), new PointF(95, 15), new PointF(45, 40) });
		g.DrawImage(bitmap, new Rectangle(5, 50, 40, 40), 2, 2, 10, 8, GraphicsUnit.Pixel, attributes);
		g.FillRectangle(texture, 50, 50, 45, 45);
	}

	/// <summary>A WMF by hand ([MS-WMF] 2.3): the library reads the format and doesn't write it.</summary>
	private static byte[] Wmf(bool placeable)
	{
		var records = new List<short[]>();
		void Add(int function, params int[] words) => records.Add(new[] { (short)(words.Length + 3), (short)0, (short)function }.Concat(words.Select(w => unchecked((short)w))).ToArray());
		Add(0x0103, 8);
		Add(0x020B, 0, 0);
		Add(0x020C, 1000, 1000);
		Add(0x02FA, 0, 20, 0, 0xFF, 0);
		Add(0x02FC, 0, 0x80FF, 0x20, 0);
		Add(0x012D, 0);
		Add(0x012D, 1);
		Add(0x041B, 500, 500, 100, 100);
		Add(0x0418, 900, 900, 500, 500);
		Add(0x0817, 100, 600, 500, 900, 400, 900, 100, 600);
		Add(0x0324, 3, 100, 600, 400, 700, 200, 950);
		Add(0x0325, 3, 600, 100, 900, 200, 700, 450);
		Add(0x0538, 2, 3, 3, 600, 600, 700, 600, 650, 700, 800, 800, 900, 800, 850, 900);
		Add(0x001E);
		Add(0x0416, 800, 800, 200, 200);
		Add(0x061C, 50, 50, 700, 700, 300, 300);
		Add(0x0127, -1);
		Add(0x02FB, -120, 0, 0, 0, 700, 0, 0, 0, 0x7241, 0x6169, 0x006C);
		Add(0x012D, 2);
		Add(0x0521, 4, 0x6553, 0x6465, 100, 100);
		Add(0x0A32, 300, 100, 4, 0, 0x6553, 0x6465, 60, 60, 60, 60);

		// A picture of 4 x 4 pixels and 24 bits (META_STRETCHDIB).
		int[] picture = { 0x0020, 0x00CC, 0, 4, 4, 0, 0, 300, 300, 650, 650, 40, 0, 4, 0, 4, 0, 1, 24, 0, 0, 48, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
		Add(0x0F43, picture.Concat(Enumerable.Range(0, 24).Select(i => i * 2729)).ToArray());
		Add(0x01F0, 0);
		Add(0);
		using var stream = new MemoryStream();
		using var writer = new BinaryWriter(stream);
		if (placeable)
		{
			short[] head = { unchecked((short)0xCDD7), unchecked((short)0x9AC6), 0, 0, 0, 1000, 1000, 1440, 0, 0 };
			short sum = 0;
			foreach (short word in head)
			{
				writer.Write(word);
				sum ^= word;
			}

			writer.Write(sum);
		}

		foreach (short word in new short[] { 1, 9, 0x300 })
		{
			writer.Write(word);
		}

		writer.Write(records.Sum(r => r.Length) + 9);
		writer.Write((short)3);
		writer.Write(records.Max(r => r.Length));
		writer.Write((short)0);
		foreach (short word in records.SelectMany(r => r))
		{
			writer.Write(word);
		}

		return stream.ToArray();
	}

	/// <summary>
	/// Small PDF files, most with uncompressed contents, so that a change of a number or a word changes what is drawn
	/// (ISO 32000-1: 7.5 file structure, 8 graphics, 9 text, 11 transparency).
	/// </summary>
	private static IEnumerable<(string Name, byte[] Data)> Pdfs()
	{
		const string pageStart = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Contents 4 0 R /Resources << ";
		byte[] Page(string resources, string content, params object[] more)
			=> Pdf(new object[] { "<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 >>", pageStart + resources + " >> >>", Flow("", content) }.Concat(more).ToArray());

		yield return ("paths.pdf", Page(
			"/ExtGState << /G 5 0 R >>",
			"q 1 0 0 1 5 5 cm 1 0 0 RG 0 1 0 rg 4 w 1 J 1 j [6 3] 2 d 10 10 m 40 60 60 20 80 80 c 20 80 l h B Q /G gs 0.2 0.4 0.1 0 k 0 0.5 1 0.2 K "
			+ "50 50 40 30 re 60 60 10 10 re f* q 20 20 50 50 re W n 0.5 g 0 0 100 100 re f Q 3 M 0 j 10 w 10 90 m 50 95 l 12 85 l S 5 50 m 30 20 50 40 v 60 60 70 10 y b*",
			"<< /Type /ExtGState /ca 0.5 /CA 0.7 /BM /Multiply /LW 2 /D [[3 1] 0] >>"));

		yield return ("text.pdf", Page(
			"/Font << /F1 5 0 R /F2 6 0 R /F3 7 0 R >>",
			"BT /F1 14 Tf 10 80 Td (Seed text) Tj 0 -18 TD 1 Tr 0.5 w [(W) 120 (AV) -200 (es)] TJ 2 Tc 3 Tw 80 Tz 16 TL T* (a b c) ' 5 Ts <48656C6C6F> Tj ET "
			+ "BT 0 Tr /F2 12 Tf 0.9 0.2 -0.2 0.9 20 30 Tm (Times) Tj ET BT /F3 10 Tf 60 10 Td (ab) Tj ET q BT 7 Tr /F1 40 Tf 5 5 Td (Clip) Tj ET 1 0 0 rg 0 0 100 100 re f Q",
			"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica-Bold /Encoding << /Type /Encoding /BaseEncoding /WinAnsiEncoding /Differences [97 /b /Eacute] >> >>",
			"<< /Type /Font /Subtype /TrueType /BaseFont /TimesNewRoman /FirstChar 32 /LastChar 34 /Widths [250 333 408] >>",
			"<< /Type /Font /Subtype /Type3 /FontBBox [0 0 1000 1000] /FontMatrix [0.001 0 0 0.001 0 0] /FirstChar 97 /LastChar 98 /Widths [1000 800] "
			+ "/Encoding << /Differences [97 /sq /tr] >> /CharProcs << /sq 8 0 R /tr 9 0 R >> /Resources << >> >>",
			Flow("", "1000 0 0 0 750 750 d1 0 0 750 750 re f"),
			Flow("", "800 0 d0 1 0 0 rg 0 0 m 375 750 l 750 0 l f")));

		const string blend = "<< /FunctionType 2 /Domain [0 1] /C0 [1 0 0] /C1 [0 0 1] /N 1.5 >>";
		yield return ("shadings.pdf", Page(
			"/Shading << /A 5 0 R /R 6 0 R /F 7 0 R /T 8 0 R /M 9 0 R >> /Pattern << /P 10 0 R /S 11 0 R >>",
			"q 0 0 40 40 re W n /A sh Q q 40 0 60 40 re W n /R sh Q q 0 40 40 30 re W n /F sh Q /T sh /M sh /Pattern cs /P scn 5 75 40 20 re f /S scn 50 75 45 20 re f",
			$"<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [0 0 40 40] /Extend [true false] /Function {blend} >>",
			$"<< /ShadingType 3 /ColorSpace /DeviceRGB /Coords [60 20 5 70 20 20] /Extend [true true] /Function << /FunctionType 3 /Domain [0 1] /Functions [{blend} {blend}] /Bounds [0.4] /Encode [0 1 1 0] >> >>",
			Flow("/ShadingType 1 /ColorSpace /DeviceRGB /Domain [0 1 0 1] /Matrix [40 0 0 30 0 40] /Function 12 0 R", ""),
			Flow("/ShadingType 4 /ColorSpace /DeviceRGB /BitsPerCoordinate 8 /BitsPerComponent 8 /BitsPerFlag 8 /Decode [40 100 40 70 0 1 0 1 0 1] /Filter /ASCIIHexDecode", "000000FF000000FF0000FF000080FF0000FF01FFFF808080>"),
			Flow("/ShadingType 7 /ColorSpace /DeviceRGB /BitsPerCoordinate 8 /BitsPerComponent 8 /BitsPerFlag 8 /Decode [0 100 0 100 0 1 0 1 0 1] /Filter /ASCIIHexDecode",
				"00" + "808080908AA080B090B0A0A8B0B0B0B0A0A890B08098808A8888889898989888" + "FF000000FF000000FFFFFF00>"),
			Flow("/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 8 8] /XStep 9 /YStep 7 /Matrix [1 0.2 0 1 2 3] /Resources << >>", "0 0.6 0 rg 1 1 5 5 re f"),
			"<< /Type /Pattern /PatternType 2 /Shading 5 0 R /Matrix [1 0 0 1 50 60] >>",
			Flow("/FunctionType 4 /Domain [0 1 0 1] /Range [0 1 0 1 0 1]", "{ 2 copy mul 3 1 roll 360 mul sin abs exch dup 0.5 gt { pop 1 } { 2 div } ifelse exch }")));

		string hex = string.Concat(Enumerable.Range(0, 48).Select(i => (i * 5).ToString("X2", CultureInfo.InvariantCulture)));
		yield return ("pictures.pdf", Page(
			"/XObject << /A 5 0 R /B 6 0 R /C 7 0 R /D 9 0 R /E 10 0 R /J 11 0 R >> /ColorSpace << /S [/Separation /Spot /DeviceCMYK 12 0 R] >>",
			"q 40 0 0 40 5 5 cm /A Do Q q 30 0 0 30 50 5 cm /B Do Q q 30 10 -10 30 20 50 cm /C Do Q q 20 0 0 20 70 50 cm /D Do Q q 20 0 0 20 70 75 cm /E Do Q q 20 0 0 20 45 75 cm /J Do Q "
			+ "/S cs 0.6 scn 0 0 5 100 re f q 10 0 0 10 90 0 cm BI /W 4 /H 4 /BPC 1 /IM true /D [1 0] /F /AHx ID A0 50 A0 50> EI Q",
			Flow("/Type /XObject /Subtype /Image /Width 4 /Height 4 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /ASCIIHexDecode /SMask 8 0 R", hex + ">"),
			Flow("/Type /XObject /Subtype /Image /Width 8 /Height 4 /ColorSpace [/Indexed /DeviceRGB 3 <000000FF000000FF000000FF>] /BitsPerComponent 2 /Filter /ASCIIHexDecode /Mask [2 2]", "1B1BE4E41B1BE4E4>"),
			Flow("/Type /XObject /Subtype /Image /Width 4 /Height 4 /ColorSpace /DeviceCMYK /BitsPerComponent 4 /Decode [1 0 0 1 0 1 0 1] /Interpolate true /Filter /ASCIIHexDecode", hex[..64] + ">"),
			Flow("/Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 /Matte [0 0 0] /Filter /ASCIIHexDecode", "FF804020>"),
			Flow("/Type /XObject /Subtype /Image /Width 8 /Height 8 /ImageMask true /BitsPerComponent 1 /Filter [/ASCIIHexDecode /RunLengthDecode]", "07AA55AA55AA55AA5580>"),
			Flow("/Type /XObject /Subtype /Image /Width 6 /Height 3 /ColorSpace [/Lab << /WhitePoint [0.95 1 1.09] /Range [-100 100 -100 100] >>] /BitsPerComponent 8 /Filter /FlateDecode "
				+ "/DecodeParms << /Predictor 15 /Colors 3 /Columns 6 >>", Deflate(Enumerable.Range(0, 57).Select(i => i % 19 == 0 ? (byte)((i / 19) + 1) : (byte)(i * 3)).ToArray())),
			Flow("/Type /XObject /Subtype /Image /Width 16 /Height 12 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode", Jpeg()),
			"<< /FunctionType 2 /Domain [0 1] /C0 [0 0 0 0] /C1 [0 0.8 1 0.1] /N 1 >>"));

		yield return ("groups.pdf", Page(
			"/ExtGState << /M 5 0 R /N << /SMask /None /BM [/Bogus /Screen] >> >> /XObject << /F 6 0 R >> /Properties << /L 8 0 R >>",
			"/M gs 1 0 0 rg 0 0 60 60 re f /N gs /F Do q 0.5 0 0 0.5 50 50 cm /F Do Q /OC /L BDC 0 0 1 rg 80 80 20 20 re f EMC",
			"<< /Type /ExtGState /SMask << /Type /Mask /S /Luminosity /G 7 0 R /BC [0.2] /TR << /FunctionType 0 /Domain [0 1] /Range [0 1] /Size [2] /BitsPerSample 8 >> >> >>",
			Flow("/Type /XObject /Subtype /Form /BBox [0 0 80 80] /Matrix [1 0 0 1 10 10] /Group << /S /Transparency /I true /K true /CS /DeviceRGB >> /Resources << /XObject << /F 7 0 R >> >>",
				"0 1 0 rg 0 0 50 50 re f 0.8 g 30 30 50 50 re f /F Do"),
			Flow("/Type /XObject /Subtype /Form /BBox [0 0 100 100] /Group << /S /Transparency /CS /DeviceGray >>", "1 g 0 0 50 100 re f 0.4 g 50 0 30 100 re f"),
			"<< /Type /OCG /Name (Layer) >>"));

		// What the library writes itself: compressed, with embedded fonts.
		yield return ("saved-shapes.pdf", Saved(Shapes));
		yield return ("saved-text.pdf", Saved(Text));
		yield return ("saved-pictures.pdf", Saved(Pictures));
	}

	private static byte[] Saved(Action<Graphics> draw)
	{
		using var metafile = new Metafile(new MemoryStream(Record(EmfType.EmfPlusDual, draw)));
		using var stream = new MemoryStream();
		metafile.Save(stream, ImageFormat.Pdf);
		return stream.ToArray();
	}

	private static byte[] Jpeg()
	{
		using var bitmap = new Bitmap(16, 12, PixelFormat.Format24bppRgb);
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.Clear(Color.Orange);
			g.FillEllipse(Brushes.Navy, 3, 2, 9, 7);
		}

		using var stream = new MemoryStream();
		bitmap.Save(stream, ImageFormat.Jpeg);
		return stream.ToArray();
	}

	private static byte[] Deflate(byte[] data)
	{
		using var stream = new MemoryStream();
		using (var zlib = new ZLibStream(stream, CompressionLevel.Optimal))
		{
			zlib.Write(data);
		}

		return stream.ToArray();
	}

	private static byte[] Flow(string entries, string content) => Flow(entries, Encoding.Latin1.GetBytes(content));

	private static byte[] Flow(string entries, byte[] content)
		=> Encoding.Latin1.GetBytes($"<< {entries} /Length {content.Length} >>\nstream\n").Concat(content).Concat("\nendstream"u8.ToArray()).ToArray();

	/// <summary>The file: objects numbered from 1, a cross-reference table and the trailer.</summary>
	private static byte[] Pdf(params object[] objects)
	{
		using var stream = new MemoryStream();
		void Text(string text) => stream.Write(Encoding.Latin1.GetBytes(text));
		Text("%PDF-1.7\n");
		var offsets = new List<long>();
		for (int i = 0; i < objects.Length; i++)
		{
			offsets.Add(stream.Position);
			Text($"{i + 1} 0 obj\n");
			stream.Write(objects[i] as byte[] ?? Encoding.Latin1.GetBytes((string)objects[i]));
			Text("\nendobj\n");
		}

		long table = stream.Position;
		Text($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
		foreach (long offset in offsets)
		{
			Text(offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
		}

		Text($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
		return stream.ToArray();
	}
}
