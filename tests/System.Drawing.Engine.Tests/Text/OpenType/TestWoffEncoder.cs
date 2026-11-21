// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.IO.Compression;

namespace System.Drawing.Engine.Tests.Text.OpenType;

/// <summary>
/// WOFF 1.0 and WOFF 2.0 encoders written from the W3C specifications, used to build test files from installed
/// fonts (WOFF2: Brotli, glyf/loca transform and hmtx transform).
/// </summary>
internal static class TestWoffEncoder
{
	private static readonly string[] KnownTags =
	[
		"cmap", "head", "hhea", "hmtx", "maxp", "name", "OS/2", "post", "cvt ", "fpgm", "glyf", "loca", "prep", "CFF ",
		"VORG", "EBDT", "EBLC", "gasp", "hdmx", "kern", "LTSH", "PCLT", "VDMX", "vhea", "vmtx", "BASE", "GDEF", "GPOS",
		"GSUB", "EBSC", "JSTF", "MATH", "CBDT", "CBLC", "COLR", "CPAL", "SVG ", "sbix", "acnt", "avar", "bdat", "bloc",
		"bsln", "cvar", "fdsc", "feat", "fmtx", "fvar", "gvar", "hsty", "just", "lcar", "mort", "morx", "opbd", "prop",
		"trak", "Zapf", "Silf", "Glat", "Gloc", "Feat", "Sill",
	];

	internal sealed record SfntTable(string Tag, byte[] Data, uint Checksum);

	internal static (uint Flavor, List<SfntTable> Tables) ReadSfnt(byte[] font, int offset = 0)
	{
		uint flavor = BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(offset));
		int n = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(offset + 4));
		var tables = new List<SfntTable>();
		for (int i = 0; i < n; i++)
		{
			int r = offset + 12 + (16 * i);
			string tag = System.Text.Encoding.Latin1.GetString(font, r, 4);
			uint sum = BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(r + 4));
			int o = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(r + 8));
			int l = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(r + 12));
			tables.Add(new SfntTable(tag, font.AsSpan(o, l).ToArray(), sum));
		}

		return (flavor, tables);
	}

	public static byte[] EncodeWoff(byte[] font)
	{
		(uint flavor, List<SfntTable> tables) = ReadSfnt(font);
		tables.Sort((a, b) => string.CompareOrdinal(a.Tag, b.Tag));
		var data = new List<(byte[] Bytes, int Orig)>();
		foreach (SfntTable t in tables)
		{
			using var ms = new MemoryStream();
			using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true))
			{
				z.Write(t.Data);
			}

			byte[] compressed = ms.ToArray();
			data.Add(compressed.Length < t.Data.Length ? (compressed, t.Data.Length) : (t.Data, t.Data.Length));
		}

		int headerSize = 44 + (20 * tables.Count);
		var body = new BeWriter();
		var offsets = new List<int>();
		foreach ((byte[] bytes, int _) in data)
		{
			offsets.Add(headerSize + body.Length);
			body.Bytes(bytes).Pad(4);
		}

		var w = new BeWriter();
		w.Tag("wOFF").U32(flavor).U32(headerSize + body.Length).U16(tables.Count).U16(0).U32(font.Length).U16(1).U16(0)
			.U32(0).U32(0).U32(0).U32(0).U32(0);
		for (int i = 0; i < tables.Count; i++)
		{
			w.Tag(tables[i].Tag).U32(offsets[i]).U32(data[i].Bytes.Length).U32(data[i].Orig).U32(tables[i].Checksum);
		}

		return w.Bytes(body.ToArray()).ToArray();
	}

	public static byte[] EncodeWoff2(byte[] font, bool transformGlyf = true, Func<byte[], byte[]>? mutateStream = null)
	{
		uint tag0 = BinaryPrimitives.ReadUInt32BigEndian(font);
		var fonts = new List<(uint Flavor, List<int> Indices)>();
		var tables = new List<SfntTable>();
		var tableIndex = new Dictionary<(string, int, int), int>();
		int[] faceOffsets = tag0 == 0x74746366
			? Enumerable.Range(0, (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(8))).Select(i => (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(12 + (4 * i)))).ToArray()
			: [0];
		foreach (int faceOffset in faceOffsets)
		{
			uint flavor = BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(faceOffset));
			int n = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(faceOffset + 4));
			var indices = new List<int>();
			for (int i = 0; i < n; i++)
			{
				int r = faceOffset + 12 + (16 * i);
				string tag = System.Text.Encoding.Latin1.GetString(font, r, 4);
				int o = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(r + 8));
				int l = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(r + 12));
				if (!tableIndex.TryGetValue((tag, o, l), out int index))
				{
					index = tables.Count;
					tables.Add(new SfntTable(tag, font.AsSpan(o, l).ToArray(), 0));
					tableIndex[(tag, o, l)] = index;
				}

				indices.Add(index);
			}

			fonts.Add((flavor, indices));
		}

		// Order: keep loca right after glyf (spec requirement); other tables sorted by tag.
		var order = Enumerable.Range(0, tables.Count).OrderBy(i => tables[i].Tag == "loca" ? "glyf\u0001" : tables[i].Tag, StringComparer.Ordinal).ThenBy(i => i).ToList();
		var remap = new int[tables.Count];
		for (int i = 0; i < order.Count; i++)
		{
			remap[order[i]] = i;
		}

		var transformed = new Dictionary<int, byte[]>();
		foreach ((uint _, List<int> indices) in fonts)
		{
			int glyf = indices.Find(i => tables[i].Tag == "glyf");
			int loca = indices.Find(i => tables[i].Tag == "loca");
			bool hasGlyf = indices.Any(i => tables[i].Tag == "glyf");
			if (!transformGlyf || !hasGlyf || transformed.ContainsKey(glyf))
			{
				continue;
			}

			byte[] head = tables[indices.Find(i => tables[i].Tag == "head")].Data;
			int indexFormat = BinaryPrimitives.ReadInt16BigEndian(head.AsSpan(50));
			(byte[] t, short[] xMins) = TransformGlyf(tables[glyf].Data, tables[loca].Data, indexFormat);
			transformed[glyf] = t;
			transformed[loca] = [];

			int hmtx = indices.Find(i => tables[i].Tag == "hmtx");
			int hhea = indices.Find(i => tables[i].Tag == "hhea");
			byte[]? hm = TransformHmtx(tables[hmtx].Data, BinaryPrimitives.ReadUInt16BigEndian(tables[hhea].Data.AsSpan(34)), xMins);
			if (hm is not null && !transformed.ContainsKey(hmtx))
			{
				transformed[hmtx] = hm;
			}
		}

		var stream = new BeWriter();
		var directory = new BeWriter();
		foreach (int i in order)
		{
			SfntTable t = tables[i];
			int known = Array.IndexOf(KnownTags, t.Tag);
			bool isTransformed = transformed.TryGetValue(i, out byte[]? data);
			int version = t.Tag is "glyf" or "loca" ? (isTransformed ? 0 : 3) : (isTransformed ? 1 : 0);
			directory.U8((known >= 0 ? known : 63) | (version << 6));
			if (known < 0)
			{
				directory.Tag(t.Tag);
			}

			Base128(directory, (uint)t.Data.Length);
			if (isTransformed)
			{
				Base128(directory, (uint)data!.Length);
			}

			stream.Bytes(isTransformed ? data! : t.Data);
		}

		if (fonts.Count > 1 || tag0 == 0x74746366)
		{
			directory.U32(0x00010000);
			UInt255(directory, fonts.Count);
			foreach ((uint flavor, List<int> indices) in fonts)
			{
				UInt255(directory, indices.Count);
				directory.U32(flavor);
				foreach (int i in indices)
				{
					UInt255(directory, remap[i]);
				}
			}
		}

		byte[] raw = stream.ToArray();
		if (mutateStream is not null)
		{
			raw = mutateStream(raw);
		}

		byte[] compressed = new byte[BrotliEncoder.GetMaxCompressedLength(raw.Length)];
		if (!BrotliEncoder.TryCompress(raw, compressed, out int written, 5, 22))
		{
			throw new InvalidOperationException("Brotli failed.");
		}

		byte[] dir = directory.ToArray();
		var w = new BeWriter();
		int total = 48 + dir.Length + written;
		w.Tag("wOF2").U32(tag0).U32((total + 3) & ~3).U16(tables.Count).U16(0).U32(font.Length).U32(written).U16(1).U16(0)
			.U32(0).U32(0).U32(0).U32(0).U32(0);
		w.Bytes(dir).Bytes(compressed.AsSpan(0, written).ToArray()).Pad(4);
		return w.ToArray();
	}

	private static void Base128(BeWriter w, uint v)
	{
		var groups = new List<byte>();
		do
		{
			groups.Insert(0, (byte)(v & 0x7F));
			v >>= 7;
		}
		while (v != 0);

		for (int i = 0; i < groups.Count; i++)
		{
			w.U8(groups[i] | (i < groups.Count - 1 ? 0x80 : 0));
		}
	}

	internal static void UInt255(BeWriter w, int v)
	{
		if (v < 253)
		{
			w.U8(v);
		}
		else if (v < 506)
		{
			w.U8(255).U8(v - 253);
		}
		else if (v < 762)
		{
			w.U8(254).U8(v - 506);
		}
		else
		{
			w.U8(253).U16(v);
		}
	}

	private static (byte[] Data, short[] XMins) TransformGlyf(byte[] glyf, byte[] loca, int indexFormat)
	{
		int numGlyphs = (loca.Length / (indexFormat == 0 ? 2 : 4)) - 1;
		int Loca(int i) => indexFormat == 0 ? 2 * BinaryPrimitives.ReadUInt16BigEndian(loca.AsSpan(2 * i)) : (int)BinaryPrimitives.ReadUInt32BigEndian(loca.AsSpan(4 * i));
		var nContours = new BeWriter();
		var nPoints = new BeWriter();
		var flags = new BeWriter();
		var glyphs = new BeWriter();
		var composites = new BeWriter();
		var bboxBitmap = new byte[4 * ((numGlyphs + 31) / 32)];
		var bboxes = new BeWriter();
		var instructions = new BeWriter();
		var xMins = new short[numGlyphs];
		for (int g = 0; g < numGlyphs; g++)
		{
			int start = Loca(g), end = Loca(g + 1);
			if (end <= start)
			{
				nContours.I16(0);
				continue;
			}

			ReadOnlySpan<byte> d = glyf.AsSpan(start, end - start);
			short contours = BinaryPrimitives.ReadInt16BigEndian(d);
			short[] box = [BinaryPrimitives.ReadInt16BigEndian(d.Slice(2)), BinaryPrimitives.ReadInt16BigEndian(d.Slice(4)), BinaryPrimitives.ReadInt16BigEndian(d.Slice(6)), BinaryPrimitives.ReadInt16BigEndian(d.Slice(8))];
			xMins[g] = box[0];
			nContours.I16(contours);
			if (contours < 0)
			{
				int p = 10;
				bool instr = false;
				int f;
				do
				{
					f = BinaryPrimitives.ReadUInt16BigEndian(d.Slice(p));
					instr |= (f & 0x100) != 0;
					int size = 4 + ((f & 1) != 0 ? 4 : 2) + ((f & 8) != 0 ? 2 : (f & 0x40) != 0 ? 4 : (f & 0x80) != 0 ? 8 : 0);
					composites.Bytes(d.Slice(p, size).ToArray());
					p += size;
				}
				while ((f & 0x20) != 0);

				if (instr)
				{
					int len = BinaryPrimitives.ReadUInt16BigEndian(d.Slice(p));
					UInt255(glyphs, len);
					instructions.Bytes(d.Slice(p + 2, len).ToArray());
				}

				SetBox(bboxBitmap, bboxes, g, box);
				continue;
			}

			if (contours == 0)
			{
				continue;
			}

			int pos = 10;
			var ends = new int[contours];
			for (int c = 0; c < contours; c++)
			{
				ends[c] = BinaryPrimitives.ReadUInt16BigEndian(d.Slice(pos));
				pos += 2;
			}

			int n = ends[^1] + 1;
			int il = BinaryPrimitives.ReadUInt16BigEndian(d.Slice(pos));
			byte[] code = d.Slice(pos + 2, il).ToArray();
			pos += 2 + il;
			var fl = new byte[n];
			for (int i = 0; i < n;)
			{
				byte b = d[pos++];
				fl[i++] = b;
				if ((b & 8) != 0)
				{
					int r = d[pos++];
					for (int k = 0; k < r; k++)
					{
						fl[i++] = b;
					}
				}
			}

			var xs = new int[n];
			var ys = new int[n];
			int x = 0, y = 0;
			for (int i = 0; i < n; i++)
			{
				if ((fl[i] & 2) != 0)
				{
					x += (fl[i] & 0x10) != 0 ? d[pos] : -d[pos];
					pos++;
				}
				else if ((fl[i] & 0x10) == 0)
				{
					x += BinaryPrimitives.ReadInt16BigEndian(d.Slice(pos));
					pos += 2;
				}

				xs[i] = x;
			}

			for (int i = 0; i < n; i++)
			{
				if ((fl[i] & 4) != 0)
				{
					y += (fl[i] & 0x20) != 0 ? d[pos] : -d[pos];
					pos++;
				}
				else if ((fl[i] & 0x20) == 0)
				{
					y += BinaryPrimitives.ReadInt16BigEndian(d.Slice(pos));
					pos += 2;
				}

				ys[i] = y;
			}

			int prevEnd = -1;
			foreach (int e in ends)
			{
				UInt255(nPoints, e - prevEnd);
				prevEnd = e;
			}

			int px = 0, py = 0;
			for (int i = 0; i < n; i++)
			{
				int dx = xs[i] - px, dy = ys[i] - py;
				px = xs[i];
				py = ys[i];
				WriteTriplet(flags, glyphs, dx, dy, (fl[i] & 1) != 0);
			}

			UInt255(glyphs, il);
			instructions.Bytes(code);
			if (box[0] != xs.Min() || box[1] != ys.Min() || box[2] != xs.Max() || box[3] != ys.Max())
			{
				SetBox(bboxBitmap, bboxes, g, box);
			}
		}

		byte[] bbox = new BeWriter().Bytes(bboxBitmap).Bytes(bboxes.ToArray()).ToArray();
		byte[][] streams = [nContours.ToArray(), nPoints.ToArray(), flags.ToArray(), glyphs.ToArray(), composites.ToArray(), bbox, instructions.ToArray()];
		var w = new BeWriter().U16(0).U16(0).U16(numGlyphs).U16(indexFormat);
		foreach (byte[] s in streams)
		{
			w.U32(s.Length);
		}

		foreach (byte[] s in streams)
		{
			w.Bytes(s);
		}

		return (w.ToArray(), xMins);
	}

	private static void SetBox(byte[] bitmap, BeWriter boxes, int g, short[] box)
	{
		bitmap[g >> 3] |= (byte)(0x80 >> (g & 7));
		foreach (short v in box)
		{
			boxes.I16(v);
		}
	}

	internal static void WriteTriplet(BeWriter flags, BeWriter glyphs, int dx, int dy, bool on)
	{
		int ax = Math.Abs(dx), ay = Math.Abs(dy);
		int signs = (dx >= 0 ? 1 : 0) | (dy >= 0 ? 2 : 0);
		int index;
		if (dx == 0 && ay < 1280)
		{
			index = ((ay >> 8) * 2) + (dy >= 0 ? 1 : 0);
			glyphs.U8(ay & 0xFF);
		}
		else if (dy == 0 && ax < 1280)
		{
			index = 10 + ((ax >> 8) * 2) + (dx >= 0 ? 1 : 0);
			glyphs.U8(ax & 0xFF);
		}
		else if (ax is >= 1 and <= 64 && ay is >= 1 and <= 64)
		{
			index = 20 + (((ax - 1) >> 4) * 16) + (((ay - 1) >> 4) * 4) + signs;
			glyphs.U8((((ax - 1) & 15) << 4) | ((ay - 1) & 15));
		}
		else if (ax is >= 1 and <= 768 && ay is >= 1 and <= 768)
		{
			index = 84 + (((ax - 1) >> 8) * 12) + (((ay - 1) >> 8) * 4) + signs;
			glyphs.U8((ax - 1) & 0xFF).U8((ay - 1) & 0xFF);
		}
		else if (ax < 4096 && ay < 4096)
		{
			index = 120 + signs;
			glyphs.U8(ax >> 4).U8(((ax & 15) << 4) | (ay >> 8)).U8(ay & 0xFF);
		}
		else
		{
			index = 124 + signs;
			glyphs.U16(ax).U16(ay);
		}

		flags.U8(index | (on ? 0 : 0x80));
	}

	private static byte[]? TransformHmtx(byte[] hmtx, int numHMetrics, short[] xMins)
	{
		int numGlyphs = xMins.Length;
		bool proportional = true, mono = true;
		for (int g = 0; g < numGlyphs; g++)
		{
			short lsb = g < numHMetrics ? BinaryPrimitives.ReadInt16BigEndian(hmtx.AsSpan((4 * g) + 2)) : BinaryPrimitives.ReadInt16BigEndian(hmtx.AsSpan((4 * numHMetrics) + (2 * (g - numHMetrics))));
			if (lsb != xMins[g])
			{
				if (g < numHMetrics)
				{
					proportional = false;
				}
				else
				{
					mono = false;
				}
			}
		}

		if (!proportional && !mono)
		{
			return null;
		}

		var w = new BeWriter().U8((proportional ? 1 : 0) | (mono ? 2 : 0));
		for (int g = 0; g < numHMetrics; g++)
		{
			w.U16(BinaryPrimitives.ReadUInt16BigEndian(hmtx.AsSpan(4 * g)));
		}

		if (!proportional)
		{
			for (int g = 0; g < numHMetrics; g++)
			{
				w.I16(BinaryPrimitives.ReadInt16BigEndian(hmtx.AsSpan((4 * g) + 2)));
			}
		}

		if (!mono)
		{
			for (int g = numHMetrics; g < numGlyphs; g++)
			{
				w.I16(BinaryPrimitives.ReadInt16BigEndian(hmtx.AsSpan((4 * numHMetrics) + (2 * (g - numHMetrics)))));
			}
		}

		return w.ToArray();
	}
}
