// Copyright (c) Ice Tea Group LLC.

// Windows interop checker of SDM's metafile recording: GDI+ must read the EMF+ files SDM records.
//
// For every script of MetafileRecordingScripts:
//   1. SDM records the script into an EMF+ only metafile (saved as <out>/<name>.emf);
//   2. System.Drawing.Common (real GDI+) loads the file, checks its header and enumerates it, and plays it into a
//      bitmap (<out>/<name>.gdiplus-play.png);
//   3. GDI+ draws the same script directly (<out>/<name>.gdiplus-direct.png) and SDM draws it directly
//      (<out>/<name>.sdm-direct.png);
//   4. GDI+ records the same script itself, against the screen's device context (<out>/<name>.gdiplus-record.emf),
//      and plays its own recording (<out>/<name>.gdiplus-record-play.png): the reference for the file format. Both
//      files are compared field by field and record by record in <out>/<name>.compare.txt (the EMR_HEADER fields,
//      the EmfPlusHeader, GDI+'s MetafileHeader of each, and the two record sequences side by side with the flags,
//      sizes and the first bytes of the data of each record), and the record-type sequences are printed.
// The playback is compared with both direct drawings, flattened onto white. GDI+ playback vs GDI+ direct is the test
// of the file format (the same engine draws both); vs SDM direct is the end-to-end result, reported for information.
// A differing pixel is an edge pixel when it lies on an edge in both drawings (anti-aliasing and sub-pixel placement),
// else a solid pixel (something drawn differently, or missing). A script passes when GDI+ loads and plays the file,
// the header is right, and its playback differs from the GDI+ direct drawing by at most the solid and edge tolerances.
// <out>/<name>.diff.png shows the solid differences in red and the edge differences in orange.
//
// Usage: MetafileInterop [outDir] [--tolerance PERCENT] [--edge-tolerance PERCENT] [--threshold LEVEL]
//   (defaults: metafile-interop-out, 0.5 % solid, 3 % edge, 24 levels in a channel)
// Prints PASS/FAIL per script and a RESULT line; exits 1 when a script fails.
extern alias sdc;
extern alias gdiscripts;

using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using DrawingCorpus.Cases;
using Gdi = sdc::System.Drawing;
using GdiImaging = sdc::System.Drawing.Imaging;
using GdiScripts = gdiscripts::DrawingCorpus.Cases.MetafileRecordingScripts;

string outDir = "metafile-interop-out";
double solidTolerance = 0.5, edgeTolerance = 3.0;
int threshold = 24;
for (int i = 0; i < args.Length; i++)
{
	if (args[i] == "--tolerance" && i + 1 < args.Length)
	{
		solidTolerance = double.Parse(args[++i], CultureInfo.InvariantCulture);
	}
	else if (args[i] == "--edge-tolerance" && i + 1 < args.Length)
	{
		edgeTolerance = double.Parse(args[++i], CultureInfo.InvariantCulture);
	}
	else if (args[i] == "--threshold" && i + 1 < args.Length)
	{
		threshold = int.Parse(args[++i], CultureInfo.InvariantCulture);
	}
	else
	{
		outDir = args[i];
	}
}

Directory.CreateDirectory(outDir);
if (!OperatingSystem.IsWindows())
{
	Console.WriteLine("RESULT: SKIPPED (GDI+ needs Windows)");
	return 2;
}

int width = MetafileRecordingScripts.Width, height = MetafileRecordingScripts.Height;
int failures = 0;
Console.WriteLine($"SDM: {typeof(Metafile).Assembly.GetName().Name} {typeof(Metafile).Assembly.GetName().Version}; GDI+: {typeof(GdiImaging.Metafile).Assembly.GetName().Name}");
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"A pixel differs when a channel differs by more than {threshold} (on white). Pass: GDI+ play vs GDI+ direct within {solidTolerance} % solid and {edgeTolerance} % edge pixels."));

// The GDI+ side of the scripts takes the screen's device context for each recording (nested metafiles):
// MetafileRecordingScripts.ReferenceDevice, compiled with CORPUS_GDIPLUS in MetafileInterop.GdiScripts.
foreach ((string name, Action<Graphics> draw) in MetafileRecordingScripts.All)
{
	string stage = "record (SDM)";
	try
	{
		// 1. SDM records.
		byte[] emf;
		using (MemoryStream stream = MetafileRecordingScripts.Record(draw))
		{
			emf = stream.ToArray();
		}

		File.WriteAllBytes(Path.Combine(outDir, name + ".emf"), emf);

		// 2. GDI+ loads, checks the header, enumerates and plays.
		stage = "load (GDI+)";
		using GdiImaging.Metafile gdiMetafile = new(new MemoryStream(emf));
		GdiImaging.MetafileHeader header = gdiMetafile.GetMetafileHeader();
		List<string> problems = new();
		if (header.Type != GdiImaging.MetafileType.EmfPlusOnly)
		{
			problems.Add($"header type {header.Type}");
		}

		// MetafileHeader.Bounds: the frame in reference pixels, which GDI+ maps onto the destination.
		if (header.Bounds.X != 0 || header.Bounds.Y != 0 || header.Bounds.Width != width || header.Bounds.Height != height)
		{
			problems.Add($"header bounds {header.Bounds} (expected 0, 0, {width}, {height})");
		}

		stage = "enumerate (GDI+)";
		int records = 0;
		using (Gdi.Bitmap scratch = new(8, 8))
		using (Gdi.Graphics g = Gdi.Graphics.FromImage(scratch))
		{
			g.EnumerateMetafile(gdiMetafile, new Point(0, 0), (type, flags, size, data, callbackData) =>
			{
				records++;
				return true;
			});
		}

		stage = "play (GDI+)";
		int[] gdiPlay;
		using (Gdi.Bitmap bitmap = new(width, height, GdiImaging.PixelFormat.Format32bppArgb))
		{
			using (Gdi.Graphics g = Gdi.Graphics.FromImage(bitmap))
			{
				g.DrawImage(gdiMetafile, new Rectangle(0, 0, width, height));
			}

			bitmap.Save(Path.Combine(outDir, name + ".gdiplus-play.png"), GdiImaging.ImageFormat.Png);
			gdiPlay = GdiPixels(bitmap);
		}

		// 3. GDI+ and SDM draw the script directly.
		stage = "direct drawing (GDI+ script)";
		int[] gdiDirect;
		using (Gdi.Bitmap bitmap = new(width, height, GdiImaging.PixelFormat.Format32bppArgb))
		{
			using (Gdi.Graphics g = Gdi.Graphics.FromImage(bitmap))
			{
				GdiScripts.All.First(s => s.Name == name).Draw(g);
			}

			bitmap.Save(Path.Combine(outDir, name + ".gdiplus-direct.png"), GdiImaging.ImageFormat.Png);
			gdiDirect = GdiPixels(bitmap);
		}

		stage = "direct drawing (SDM)";
		int[] sdmDirect;
		using (Bitmap bitmap = new(width, height, PixelFormat.Format32bppArgb))
		{
			using (Graphics g = Graphics.FromImage(bitmap))
			{
				draw(g);
			}

			bitmap.Save(Path.Combine(outDir, name + ".sdm-direct.png"), ImageFormat.Png);
			sdmDirect = SdmPixels(bitmap);
		}

		// 4. GDI+ records the script itself and plays its own recording: the reference of the file format.
		stage = "record (GDI+)";
		byte[] gdiEmf;
		using (MemoryStream stream = GdiScripts.Record(GdiScripts.All.First(s => s.Name == name).Draw))
		{
			gdiEmf = stream.ToArray();
		}

		File.WriteAllBytes(Path.Combine(outDir, name + ".gdiplus-record.emf"), gdiEmf);
		stage = "play own recording (GDI+)";
		int[] gdiOwnPlay;
		string ownTypes, sdmTypes;
		using (GdiImaging.Metafile own = new(new MemoryStream(gdiEmf)))
		{
			using (Gdi.Bitmap bitmap = new(width, height, GdiImaging.PixelFormat.Format32bppArgb))
			{
				using (Gdi.Graphics g = Gdi.Graphics.FromImage(bitmap))
				{
					g.DrawImage(own, new Rectangle(0, 0, width, height));
				}

				bitmap.Save(Path.Combine(outDir, name + ".gdiplus-record-play.png"), GdiImaging.ImageFormat.Png);
				gdiOwnPlay = GdiPixels(bitmap);
			}

			stage = "compare files";
			List<RecordInfo> ownRecords = Records(own);
			List<RecordInfo> sdmRecords = Records(gdiMetafile);
			ownTypes = string.Join(' ', ownRecords.Select(r => r.Type.ToString("X", CultureInfo.InvariantCulture)));
			sdmTypes = string.Join(' ', sdmRecords.Select(r => r.Type.ToString("X", CultureInfo.InvariantCulture)));
			File.WriteAllText(
				Path.Combine(outDir, name + ".compare.txt"),
				CompareFiles(name, emf, header, sdmRecords, gdiEmf, own.GetMetafileHeader(), ownRecords));
		}

		stage = "compare";
		Difference vsGdi = Compare(gdiPlay, gdiDirect, width, height, threshold, out int[] map);
		Difference ownVsGdi = Compare(gdiOwnPlay, gdiDirect, width, height, threshold, out _);
		Difference vsSdm = Compare(gdiPlay, sdmDirect, width, height, threshold, out _);
		SaveDiff(Path.Combine(outDir, name + ".diff.png"), gdiPlay, map, width, height);
		bool ok = problems.Count == 0 && vsGdi.Solid <= solidTolerance && vsGdi.Edge <= edgeTolerance;
		string detail = string.Create(
			CultureInfo.InvariantCulture,
			$"{emf.Length} bytes, {records} records, bounds {header.Bounds.Width}x{header.Bounds.Height}; GDI+ play vs GDI+ direct {vsGdi}; vs SDM direct {vsSdm}; GDI+ own recording played vs GDI+ direct {ownVsGdi}");
		if (problems.Count > 0)
		{
			detail += "; " + string.Join(", ", problems);
		}

		Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}: {detail}");
		Console.WriteLine($"  types SDM:  {sdmTypes}");
		Console.WriteLine($"  types GDI+: {ownTypes}{(sdmTypes == ownTypes ? "  (same)" : "  (DIFFERENT)")}");
		failures += ok ? 0 : 1;
	}
	catch (Exception e)
	{
		Console.WriteLine($"FAIL {name}: {stage}: {e.GetType().Name}: {e.Message}");
		failures++;
	}
}

Console.WriteLine(failures == 0 ? "RESULT: OK" : $"RESULT: {failures} of {MetafileRecordingScripts.All.Count} failed");
return failures == 0 ? 0 : 1;

// The records of a metafile as GDI+ enumerates them: type, flags, data size and the data.
static List<RecordInfo> Records(GdiImaging.Metafile metafile)
{
	List<RecordInfo> list = new();
	using Gdi.Bitmap scratch = new(8, 8);
	using Gdi.Graphics g = Gdi.Graphics.FromImage(scratch);
	g.EnumerateMetafile(metafile, new Point(0, 0), (type, flags, size, data, callbackData) =>
	{
		byte[] bytes = new byte[Math.Max(0, size)];
		if (size > 0 && data != IntPtr.Zero)
		{
			Marshal.Copy(data, bytes, 0, size);
		}

		list.Add(new RecordInfo((int)type, flags, size, bytes));
		return true;
	});
	return list;
}

// The report of an SDM recording and GDI+'s recording of the same script: the header fields side by side ('*' where
// they differ), then the records side by side by position, with the flags, the data size and the first bytes of the
// data ('*' where the type, the flags or the data differ).
static string CompareFiles(string name, byte[] sdm, GdiImaging.MetafileHeader sdmHeader, List<RecordInfo> sdmRecords, byte[] gdi, GdiImaging.MetafileHeader gdiHeader, List<RecordInfo> gdiRecords)
{
	CultureInfo c = CultureInfo.InvariantCulture;
	System.Text.StringBuilder text = new();
	text.AppendLine(c, $"{name}: SDM recording ({sdm.Length} bytes) vs GDI+ recording ({gdi.Length} bytes)");
	text.AppendLine();
	text.AppendLine("EMR_HEADER ([MS-EMF] 2.3.4.2), EmfPlusHeader ([MS-EMFPLUS] 2.3.3.3) and GDI+'s MetafileHeader");
	(string Field, Func<byte[], string> Read)[] fields =
	{
		("Type", b => U32(b, 0)),
		("Size", b => U32(b, 4)),
		("rclBounds (device pixels)", b => $"{I32(b, 8)}, {I32(b, 12)}, {I32(b, 16)}, {I32(b, 20)}"),
		("rclFrame (0.01 mm)", b => $"{I32(b, 24)}, {I32(b, 28)}, {I32(b, 32)}, {I32(b, 36)}"),
		("Signature", b => "0x" + BitConverter.ToUInt32(b, 40).ToString("X8", CultureInfo.InvariantCulture)),
		("Version", b => "0x" + BitConverter.ToUInt32(b, 44).ToString("X", CultureInfo.InvariantCulture)),
		("Bytes", b => U32(b, 48)),
		("Records", b => U32(b, 52)),
		("Handles", b => BitConverter.ToUInt16(b, 56).ToString(CultureInfo.InvariantCulture)),
		("Reserved", b => BitConverter.ToUInt16(b, 58).ToString(CultureInfo.InvariantCulture)),
		("nDescription", b => U32(b, 60)),
		("offDescription", b => U32(b, 64)),
		("nPalEntries", b => U32(b, 68)),
		("szlDevice", b => $"{I32(b, 72)} x {I32(b, 76)}"),
		("szlMillimeters", b => $"{I32(b, 80)} x {I32(b, 84)}"),
		("cbPixelFormat", b => Size(b) >= 100 ? U32(b, 88) : "-"),
		("offPixelFormat", b => Size(b) >= 100 ? U32(b, 92) : "-"),
		("bOpenGL", b => Size(b) >= 100 ? U32(b, 96) : "-"),
		("szlMicrometers", b => Size(b) >= 108 ? $"{I32(b, 100)} x {I32(b, 104)}" : "-"),
		("Description", Description),
		("EMR_COMMENT Size / DataSize", b => $"{U32(b, Size(b) + 4)} / {U32(b, Size(b) + 8)}"),
		("EmfPlusHeader Flags", b => PlusField(b, 2, 2, false)),
		("EmfPlusHeader Size / DataSize", b => $"{PlusField(b, 4, 4, false)} / {PlusField(b, 8, 4, false)}"),
		("EmfPlusHeader Version", b => PlusField(b, 12, 4, true)),
		("EmfPlusFlags", b => PlusField(b, 16, 4, false)),
		("LogicalDpiX", b => PlusField(b, 20, 4, false)),
		("LogicalDpiY", b => PlusField(b, 24, 4, false)),
	};
	List<(string Field, string Sdm, string Gdi)> rows = new();
	foreach ((string field, Func<byte[], string> read) in fields)
	{
		rows.Add((field, Safe(read, sdm), Safe(read, gdi)));
	}

	rows.Add(("MetafileHeader.Type", sdmHeader.Type.ToString(), gdiHeader.Type.ToString()));
	rows.Add(("MetafileHeader.Bounds", sdmHeader.Bounds.ToString(), gdiHeader.Bounds.ToString()));
	rows.Add(("MetafileHeader.DpiX / DpiY", string.Create(c, $"{sdmHeader.DpiX} / {sdmHeader.DpiY}"), string.Create(c, $"{gdiHeader.DpiX} / {gdiHeader.DpiY}")));
	rows.Add(("MetafileHeader.LogicalDpiX / Y", string.Create(c, $"{sdmHeader.LogicalDpiX} / {sdmHeader.LogicalDpiY}"), string.Create(c, $"{gdiHeader.LogicalDpiX} / {gdiHeader.LogicalDpiY}")));
	rows.Add(("MetafileHeader.EmfPlusHeaderSize", sdmHeader.EmfPlusHeaderSize.ToString(c), gdiHeader.EmfPlusHeaderSize.ToString(c)));
	rows.Add(("MetafileHeader.IsDisplay", sdmHeader.IsDisplay().ToString(), gdiHeader.IsDisplay().ToString()));
	text.AppendLine(c, $"  {"field",-34} {"SDM",-44} GDI+");
	foreach ((string field, string a, string b) in rows)
	{
		text.AppendLine(c, $"{(a == b ? "  " : "* ")}{field,-34} {a,-44} {b}");
	}

	text.AppendLine();
	text.AppendLine(c, $"Records (GDI+ EnumerateMetafile): SDM {sdmRecords.Count}, GDI+ {gdiRecords.Count}; data: the first 64 bytes in hexadecimal");
	int count = Math.Max(sdmRecords.Count, gdiRecords.Count);
	for (int i = 0; i < count; i++)
	{
		RecordInfo? a = i < sdmRecords.Count ? sdmRecords[i] : null;
		RecordInfo? b = i < gdiRecords.Count ? gdiRecords[i] : null;
		bool same = a is not null && b is not null && a.Type == b.Type && a.Flags == b.Flags && a.Data.AsSpan().SequenceEqual(b.Data);
		text.AppendLine(c, $"{(same ? " " : "*")}{i,4} SDM  {Describe(a)}");
		text.AppendLine(c, $"      GDI+ {Describe(b)}");
	}

	return text.ToString();

	static int Size(byte[] b) => BitConverter.ToInt32(b, 4);

	static string U32(byte[] b, int at) => BitConverter.ToUInt32(b, at).ToString(CultureInfo.InvariantCulture);

	static int I32(byte[] b, int at) => BitConverter.ToInt32(b, at);

	static string Safe(Func<byte[], string> read, byte[] b)
	{
		try
		{
			return read(b);
		}
		catch (ArgumentException)
		{
			return "(out of range)";
		}
	}

	static string Description(byte[] b)
	{
		int chars = BitConverter.ToInt32(b, 60), offset = BitConverter.ToInt32(b, 64);
		return chars > 0 && offset > 0 && offset + (chars * 2) <= b.Length
			? "\"" + System.Text.Encoding.Unicode.GetString(b, offset, chars * 2).Replace("\0", "\\0", StringComparison.Ordinal) + "\""
			: "-";
	}

	// A field of the EmfPlusHeader: the EMR_COMMENT after EMR_HEADER holds Type, Size, DataSize and "EMF+", then the record.
	static string PlusField(byte[] b, int offset, int size, bool hex)
	{
		int at = Size(b) + 16 + offset;
		if (at + size > b.Length || BitConverter.ToUInt32(b, Size(b)) != 70)
		{
			return "-";
		}

		uint v = size == 2 ? BitConverter.ToUInt16(b, at) : BitConverter.ToUInt32(b, at);
		return hex ? "0x" + v.ToString("X8", CultureInfo.InvariantCulture) : v.ToString(CultureInfo.InvariantCulture);
	}

	static string Describe(RecordInfo? r)
	{
		if (r is null)
		{
			return "-";
		}

		const int Shown = 64;
		string data = Convert.ToHexString(r.Data, 0, Math.Min(Shown, r.Data.Length));
		string kind = ((GdiImaging.EmfPlusRecordType)r.Type).ToString();
		return string.Create(
			CultureInfo.InvariantCulture,
			$"{r.Type:X4} {kind,-28} flags {r.Flags:X4} size {r.Size,6}  {data}{(r.Data.Length > Shown ? "..." : string.Empty)}");
	}
}

// Compares two drawings flattened onto white. A pixel differs when a channel differs by more than the threshold; it is
// an edge pixel when a 4-neighbour differs from it by more than the threshold in either drawing. The map holds 0 (same),
// 1 (edge) or 2 (solid) per pixel.
static Difference Compare(int[] a, int[] b, int width, int height, int threshold, out int[] map)
{
	int[] fa = Array.ConvertAll(a, OnWhite), fb = Array.ConvertAll(b, OnWhite);
	map = new int[a.Length];
	int edge = 0, solid = 0;
	for (int y = 0; y < height; y++)
	{
		for (int x = 0; x < width; x++)
		{
			int i = (y * width) + x;
			if (Distance(fa[i], fb[i]) <= threshold)
			{
				continue;
			}

			if (IsEdge(fa, x, y) && IsEdge(fb, x, y))
			{
				map[i] = 1;
				edge++;
			}
			else
			{
				map[i] = 2;
				solid++;
			}
		}
	}

	return new Difference(edge * 100.0 / a.Length, solid * 100.0 / a.Length);

	bool IsEdge(int[] p, int x, int y)
	{
		int c = p[(y * width) + x];
		return (x > 0 && Distance(c, p[(y * width) + x - 1]) > threshold)
			|| (x < width - 1 && Distance(c, p[(y * width) + x + 1]) > threshold)
			|| (y > 0 && Distance(c, p[((y - 1) * width) + x]) > threshold)
			|| (y < height - 1 && Distance(c, p[((y + 1) * width) + x]) > threshold);
	}
}

// The largest difference of the red, green and blue channels.
static int Distance(int a, int b)
{
	int d = 0;
	for (int shift = 0; shift < 24; shift += 8)
	{
		d = Math.Max(d, Math.Abs(((a >> shift) & 0xFF) - ((b >> shift) & 0xFF)));
	}

	return d;
}

// A straight ARGB pixel composited over opaque white.
static int OnWhite(int argb)
{
	int alpha = (argb >> 24) & 0xFF;
	int Channel(int shift) => ((((argb >> shift) & 0xFF) * alpha) + (255 * (255 - alpha)) + 127) / 255;
	return unchecked((int)0xFF000000) | (Channel(16) << 16) | (Channel(8) << 8) | Channel(0);
}

// Saves the playback dimmed, with the solid differences in red and the edge differences in orange.
static void SaveDiff(string path, int[] play, int[] map, int width, int height)
{
	using Gdi.Bitmap bitmap = new(width, height, GdiImaging.PixelFormat.Format32bppArgb);
	for (int y = 0; y < height; y++)
	{
		for (int x = 0; x < width; x++)
		{
			int i = (y * width) + x;
			int c = OnWhite(play[i]);
			int grey = 192 + ((((c >> 16) & 0xFF) + ((c >> 8) & 0xFF) + (c & 0xFF)) / 12);
			bitmap.SetPixel(x, y, map[i] switch
			{
				2 => Color.Red,
				1 => Color.Orange,
				_ => Color.FromArgb(grey, grey, grey),
			});
		}
	}

	bitmap.Save(path, GdiImaging.ImageFormat.Png);
}

static int[] GdiPixels(Gdi.Bitmap bitmap)
{
	GdiImaging.BitmapData data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), GdiImaging.ImageLockMode.ReadOnly, GdiImaging.PixelFormat.Format32bppArgb);
	try
	{
		return CopyRows(data.Scan0, data.Stride, bitmap.Width, bitmap.Height);
	}
	finally
	{
		bitmap.UnlockBits(data);
	}
}

static int[] SdmPixels(Bitmap bitmap)
{
	BitmapData data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
	try
	{
		return CopyRows(data.Scan0, data.Stride, bitmap.Width, bitmap.Height);
	}
	finally
	{
		bitmap.UnlockBits(data);
	}
}

static int[] CopyRows(IntPtr scan0, int stride, int width, int height)
{
	int[] pixels = new int[width * height];
	for (int y = 0; y < height; y++)
	{
		Marshal.Copy(scan0 + (y * stride), pixels, y * width, width);
	}

	return pixels;
}

/// <summary>A record of a metafile as GDI+ enumerates it.</summary>
/// <param name="Type">The record type.</param>
/// <param name="Flags">The flags.</param>
/// <param name="Size">The size of the data.</param>
/// <param name="Data">The data.</param>
internal sealed record RecordInfo(int Type, int Flags, int Size, byte[] Data);

/// <summary>The percentages of the pixels that differ next to an edge and away from any edge.</summary>
/// <param name="Edge">The percentage of differing edge pixels (anti-aliasing, sub-pixel placement).</param>
/// <param name="Solid">The percentage of differing pixels away from edges (something drawn differently).</param>
internal readonly record struct Difference(double Edge, double Solid)
{
	/// <inheritdoc/>
	public override string ToString()
		=> string.Create(CultureInfo.InvariantCulture, $"{this.Solid:0.00} % solid + {this.Edge:0.00} % edge");
}
