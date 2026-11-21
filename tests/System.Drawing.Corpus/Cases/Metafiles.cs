// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace DrawingCorpus.Cases;

/// <summary>
/// Metafiles: Graphics.EnumerateMetafile and Metafile.PlayRecord on WMF, EMF, EMF+ dual and EMF+ only metafiles
/// built here from [MS-WMF], [MS-EMF] and [MS-EMFPLUS]. The enumeration cases record the reported sequence
/// (type, flags, data size and a hash of the data of every record), so the goldens show what GDI+ reports; the
/// drawing cases compare DrawImage with enumerate + PlayRecord, with records skipped or changed.
/// </summary>
internal static class Metafiles
{
	/// <summary>
	/// Registers the cases.
	/// </summary>
	/// <param name="list">The list.</param>
	public static void Register(CaseList list)
	{
		var inputs = new (string Name, Func<byte[]> Make)[]
		{
			("wmf", Wmf),
			("emf", Emf),
			("emfplus-dual", () => EmfPlus(dual: true, getDC: false)),
			("emfplus-only", () => EmfPlus(dual: false, getDC: false)),
			("emfplus-getdc", () => EmfPlus(dual: true, getDC: true)),
		};

		foreach ((string name, Func<byte[]> make) in inputs)
		{
			list.Add($"metafiles/enum-{name}", c =>
			{
				using var metafile = new Metafile(new MemoryStream(make()));
				var records = new StringBuilder();
				int count = 0;
				c.G.EnumerateMetafile(metafile, new Rectangle(0, 0, 64, 64), (type, flags, size, data, callbackData) =>
				{
					byte[] bytes = Copy(data, size);
					records.Append(CultureInfo.InvariantCulture, $"{(int)type:X}:{flags:X}:{size}:{Fnv(bytes):X8};");
					count++;
					return true;
				});
				c.Record("count", count);
				c.Record("records", records.ToString());
				c.Info("types", Describe(metafile, c.G));
			});

			list.Add($"metafiles/drawimage-{name}", 120, 100, c => DrawImage(c.G, make()));

			list.Add($"metafiles/play-all-{name}", 120, 100, c => Play(c.G, make(), (type, data) => true));

			// Drop the ellipses (WMF, EMF and EMF+) and play the rest.
			list.Add($"metafiles/play-skip-ellipse-{name}", 120, 100, c => Play(
				c.G,
				make(),
				(type, data) => type is not (EmfPlusRecordType.WmfEllipse or EmfPlusRecordType.EmfEllipse or EmfPlusRecordType.FillEllipse)));
		}

		// Change the colour of the brushes before they are played.
		list.Add("metafiles/play-alter-brush-wmf", 120, 100, c => Play(c.G, Wmf(), (type, data) =>
		{
			if (type == EmfPlusRecordType.WmfCreateBrushIndirect)
			{
				BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(2), Rgb(0, 160, 0)); // LogBrush16 ColorRef
			}

			return true;
		}));
		list.Add("metafiles/play-alter-brush-emf", 120, 100, c => Play(c.G, Emf(), (type, data) =>
		{
			if (type == EmfPlusRecordType.EmfCreateBrushIndirect)
			{
				BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8), Rgb(0, 160, 0)); // ihBrush, LogBrush Style, Color
			}

			return true;
		}));
		list.Add("metafiles/play-alter-brush-emfplus", 120, 100, c => Play(c.G, EmfPlus(dual: true, getDC: false), (type, data) =>
		{
			if (type is EmfPlusRecordType.FillEllipse or EmfPlusRecordType.FillRects)
			{
				BinaryPrimitives.WriteInt32LittleEndian(data, Color.SeaGreen.ToArgb()); // BrushId (a solid colour)
			}

			return true;
		}));

		// Destinations, as DrawImage maps them.
		list.Add("metafiles/play-parallelogram-emf", 120, 100, c =>
		{
			using var metafile = new Metafile(new MemoryStream(Emf()));
			c.G.EnumerateMetafile(metafile, new[] { new PointF(10, 5), new PointF(110, 25), new PointF(20, 95) }, PlayAll(metafile));
		});
		list.Add("metafiles/play-srcrect-wmf", 120, 100, c =>
		{
			using var metafile = new Metafile(new MemoryStream(Wmf()));
			c.G.EnumerateMetafile(metafile, new Rectangle(10, 10, 100, 80), new Rectangle(0, 0, metafile.Width / 2, metafile.Height / 2), GraphicsUnit.Pixel, PlayAll(metafile));
		});
		list.Add("metafiles/play-point-emf", 120, 100, c =>
		{
			using var metafile = new Metafile(new MemoryStream(Emf()));
			c.G.EnumerateMetafile(metafile, new Point(10, 10), PlayAll(metafile));
		});

		// Stopping early: the callback count and what was drawn.
		list.Add("metafiles/enum-stop-early-emf", 120, 100, c =>
		{
			using var metafile = new Metafile(new MemoryStream(Emf()));
			int calls = 0;
			c.G.EnumerateMetafile(metafile, new Rectangle(0, 0, 120, 100), (type, flags, size, data, callbackData) =>
			{
				metafile.PlayRecord(type, flags, size, Copy(data, size));
				return ++calls < 8; // the eighth record is the first EMR_RECTANGLE
			});
			c.Record("calls", calls);
		});

		// PlayRecord without an enumeration, and a data size larger than the data.
		list.Add("metafiles/playrecord-outside-enumeration", c =>
		{
			using var metafile = new Metafile(new MemoryStream(Emf()));
			c.Throws("emf", () => metafile.PlayRecord(EmfPlusRecordType.EmfSetBkMode, 0, 4, new byte[] { 1, 0, 0, 0 }));
			c.Throws("emfplus", () => metafile.PlayRecord(EmfPlusRecordType.Clear, 0, 4, new byte[4]));
			c.Throws("null-data", () => metafile.PlayRecord(EmfPlusRecordType.EmfSaveDC, 0, 0, null!));
		});
		list.Add("metafiles/enum-null-data-for-empty-records", c =>
		{
			using var metafile = new Metafile(new MemoryStream(Emf()));
			var empty = new StringBuilder();
			c.G.EnumerateMetafile(metafile, new Rectangle(0, 0, 64, 64), (type, flags, size, data, callbackData) =>
			{
				if (size == 0)
				{
					empty.Append(CultureInfo.InvariantCulture, $"{(int)type:X}:{(data == IntPtr.Zero ? "null" : "ptr")};");
				}

				c.Record("callbackData", callbackData is null ? "null" : "delegate");
				return true;
			});
			c.Record("empty", empty.ToString());
		});
	}

	/// <summary>Records the type names of the records (information only).</summary>
	private static string Describe(Metafile metafile, Graphics g)
	{
		var names = new StringBuilder();
		g.EnumerateMetafile(metafile, new Rectangle(0, 0, 64, 64), (type, flags, size, data, callbackData) =>
		{
			names.Append(type).Append(' ');
			return true;
		});
		return names.ToString();
	}

	private static void DrawImage(Graphics g, byte[] data)
	{
		using var metafile = new Metafile(new MemoryStream(data));
		g.DrawImage(metafile, new Rectangle(10, 10, 100, 80));
	}

	/// <summary>Enumerates into (10, 10, 100, 80) and plays the records the filter accepts (it may change the data).</summary>
	private static void Play(Graphics g, byte[] data, Func<EmfPlusRecordType, byte[], bool> filter)
	{
		using var metafile = new Metafile(new MemoryStream(data));
		g.EnumerateMetafile(metafile, new Rectangle(10, 10, 100, 80), (type, flags, size, ptr, callbackData) =>
		{
			byte[] bytes = Copy(ptr, size);
			if (filter(type, bytes))
			{
				metafile.PlayRecord(type, flags, size, bytes);
			}

			return true;
		});
	}

	private static Graphics.EnumerateMetafileProc PlayAll(Metafile metafile)
		=> (type, flags, size, data, callbackData) =>
		{
			metafile.PlayRecord(type, flags, size, Copy(data, size));
			return true;
		};

	private static byte[] Copy(IntPtr data, int size)
	{
		byte[] bytes = new byte[size];
		if (size > 0 && data != IntPtr.Zero)
		{
			Marshal.Copy(data, bytes, 0, size);
		}

		return bytes;
	}

	private static uint Fnv(byte[] data)
	{
		uint hash = 2166136261;
		foreach (byte b in data)
		{
			hash = (hash ^ b) * 16777619;
		}

		return hash;
	}

	private static int Rgb(int r, int g, int b) => r | (g << 8) | (b << 16);

	/// <summary>
	/// A placeable WMF ([MS-WMF] 2.3.2.3 META_PLACEABLE, 2.3.2.2 META_HEADER): 100 x 80 units at 96 units per inch, with
	/// a pen, two brushes, a rectangle, an ellipse and a polygon.
	/// </summary>
	private static byte[] Wmf()
	{
		var records = new List<(ushort Function, short[] Parameters)>
		{
			(0x0103, new short[] { 8 }), // META_SETMAPMODE MM_ANISOTROPIC
			(0x020B, new short[] { 0, 0 }), // META_SETWINDOWORG y, x
			(0x020C, new short[] { 80, 100 }), // META_SETWINDOWEXT y, x
			(0x0102, new short[] { 1 }), // META_SETBKMODE TRANSPARENT
			(0x02FA, Concat(new short[] { 0, 3, 0 }, Color16(Rgb(0, 0, 128)))), // META_CREATEPENINDIRECT -> 0
			(0x02FC, Concat(new short[] { 0 }, Color16(Rgb(255, 160, 0)), new short[] { 0 })), // META_CREATEBRUSHINDIRECT -> 1
			(0x02FC, Concat(new short[] { 0 }, Color16(Rgb(30, 90, 220)), new short[] { 0 })), // -> 2
			(0x012D, new short[] { 0 }), // META_SELECTOBJECT pen
			(0x012D, new short[] { 1 }), // brush 1
			(0x041B, new short[] { 45, 50, 5, 5 }), // META_RECTANGLE bottom, right, top, left
			(0x012D, new short[] { 2 }),
			(0x0418, new short[] { 75, 95, 30, 45 }), // META_ELLIPSE
			(0x0324, new short[] { 3, 10, 75, 30, 50, 40, 75 }), // META_POLYGON count, (x, y)...
			(0x01F0, new short[] { 1 }), // META_DELETEOBJECT
		};

		var body = new MemoryStream();
		var w = new BinaryWriter(body);
		int maxRecord = 3;
		foreach ((ushort function, short[] parameters) in records)
		{
			w.Write((uint)(3 + parameters.Length));
			w.Write(function);
			foreach (short p in parameters)
			{
				w.Write(p);
			}

			maxRecord = Math.Max(maxRecord, 3 + parameters.Length);
		}

		w.Write(3u); // META_EOF
		w.Write((ushort)0);

		var file = new MemoryStream();
		var f = new BinaryWriter(file);
		ushort[] placeable = { 0xCDD7, 0x9AC6, 0, 0, 0, 100, 80, 96, 0, 0 };
		ushort checksum = 0;
		foreach (ushort word in placeable)
		{
			checksum ^= word;
			f.Write(word);
		}

		f.Write(checksum);
		f.Write((ushort)1); // MEMORYMETAFILE
		f.Write((ushort)9);
		f.Write((ushort)0x0300);
		f.Write((uint)(9 + (body.Length / 2)));
		f.Write((ushort)3); // objects
		f.Write((uint)maxRecord);
		f.Write((ushort)0);
		f.Write(body.ToArray());
		return file.ToArray();
	}

	private static short[] Color16(int colorRef) => new[] { (short)(colorRef & 0xFFFF), (short)(colorRef >> 16) };

	private static short[] Concat(params short[][] parts) => parts.SelectMany(p => p).ToArray();

	private static int[] Concat(params int[][] parts) => parts.SelectMany(p => p).ToArray();

	/// <summary>
	/// An EMF ([MS-EMF] 2.3) of 100 x 80 pixels at 100 dpi with the shapes of <see cref="Wmf"/>, plus a saved and
	/// restored clip.
	/// </summary>
	private static byte[] Emf()
	{
		var records = new List<int[]>();
		EmfDrawing(records);
		return BuildEmf(records);
	}

	private static void EmfDrawing(List<int[]> records)
	{
		records.Add(new[] { 18, 1 }); // EMR_SETBKMODE TRANSPARENT
		records.Add(new[] { 38, 1, 0, 3, 0, Rgb(0, 0, 128) }); // EMR_CREATEPEN ihPen, LogPen (style, width x, y, color)
		records.Add(new[] { 39, 2, 0, Rgb(255, 160, 0), 0 }); // EMR_CREATEBRUSHINDIRECT ihBrush, LogBrush
		records.Add(new[] { 39, 3, 0, Rgb(30, 90, 220), 0 });
		records.Add(new[] { 37, 1 }); // EMR_SELECTOBJECT
		records.Add(new[] { 37, 2 });
		records.Add(new[] { 43, 5, 5, 50, 45 }); // EMR_RECTANGLE
		records.Add(new[] { 33 }); // EMR_SAVEDC
		records.Add(new[] { 30, 0, 0, 80, 70 }); // EMR_INTERSECTCLIPRECT
		records.Add(new[] { 37, 3 });
		records.Add(new[] { 42, 45, 30, 95, 75 }); // EMR_ELLIPSE
		records.Add(new[] { 34, -1 }); // EMR_RESTOREDC
		records.Add(Concat(new[] { 86, 10, 50, 40, 75, 3 }, new[] { 10 | (75 << 16), 30 | (50 << 16), 40 | (75 << 16) })); // EMR_POLYGON16
		records.Add(new[] { 40, 2 }); // EMR_DELETEOBJECT
	}

	/// <summary>
	/// An EMF+ metafile ([MS-EMFPLUS] 2.3): the EMF+ records in EMR_COMMENT records; a dual one also carries the EMF
	/// drawing of <see cref="Emf"/> (whose records GDI+ does not play); with <paramref name="getDC"/> the EMF+ records
	/// end with EmfPlusGetDC and EMF records follow that GDI+ plays.
	/// </summary>
	private static byte[] EmfPlus(bool dual, bool getDC)
	{
		var records = new List<int[]>();
		int dpi = 100;
		records.Add(PlusComment(PlusRecord(0x4001, dual ? 1 : 0, unchecked((int)0xDBC01002), 1, dpi, dpi))); // EmfPlusHeader
		records.Add(PlusComment(
			PlusRecord(0x4009, 0, Color.FromArgb(255, 250, 250, 240).ToArgb()), // EmfPlusClear
			PlusRecord(0x400A, 0x8000, Color.FromArgb(255, 255, 160, 0).ToArgb(), 1, F(5), F(5), F(45), F(40)), // EmfPlusFillRects
			PlusRecord(0x400E, 0x8000, Color.FromArgb(200, 30, 90, 220).ToArgb(), F(45), F(30), F(50), F(45)))); // EmfPlusFillEllipse
		if (dual)
		{
			EmfDrawing(records);
		}

		if (getDC)
		{
			records.Add(PlusComment(PlusRecord(0x4004, 0))); // EmfPlusGetDC
			records.Add(new[] { 39, 4, 0, Rgb(200, 0, 0), 0 });
			records.Add(new[] { 37, 4 });
			records.Add(new[] { 43, 70, 5, 95, 25 }); // EMR_RECTANGLE, played after EmfPlusGetDC
		}

		records.Add(PlusComment(PlusRecord(0x4002, 0))); // EmfPlusEndOfFile
		return BuildEmf(records);
	}

	private static int F(float value) => BitConverter.SingleToInt32Bits(value);

	private static int[] PlusRecord(int type, int flags, params int[] data)
		=> Concat(new[] { type | (flags << 16), 12 + (data.Length * 4), data.Length * 4 }, data);

	private static int[] PlusComment(params int[][] plusRecords)
	{
		int[] payload = Concat(new[] { 0x2B464D45 }, Concat(plusRecords));
		return Concat(new[] { 70, payload.Length * 4 }, payload); // EMR_COMMENT: DataSize, "EMF+", records
	}

	/// <summary>Builds an EMF of 100 x 80 pixels at 100 dpi: EMR_HEADER, the records ({Type, fields...}), EMR_EOF.</summary>
	private static byte[] BuildEmf(List<int[]> records)
	{
		var all = new List<int[]>(records) { new[] { 14, 0, 16, 20 } }; // EMR_EOF nPalEntries, offPalEntries, nSizeLast
		int bytes = 88 + all.Sum(r => (r.Length + 1) * 4);
		var file = new MemoryStream();
		var w = new BinaryWriter(file);
		int[] header =
		{
			1, 88, 0, 0, 99, 79, // Type, Size, Bounds (inclusive device pixels)
			0, 0, 2540, 2032, // Frame (0.01 mm)
			0x464D4520, 0x10000, bytes, all.Count + 1, 5 | (0 << 16), // Signature, Version, Bytes, Records, Handles, Reserved
			0, 0, 0, // nDescription, offDescription, nPalEntries
			1000, 1000, 254, 254, // Device (pixels), Millimeters
		};
		foreach (int v in header)
		{
			w.Write(v);
		}

		foreach (int[] r in all)
		{
			// Type, Size, then the fields.
			w.Write(r[0]);
			w.Write((r.Length + 1) * 4);
			for (int i = 1; i < r.Length; i++)
			{
				w.Write(r[i]);
			}
		}

		return file.ToArray();
	}
}
