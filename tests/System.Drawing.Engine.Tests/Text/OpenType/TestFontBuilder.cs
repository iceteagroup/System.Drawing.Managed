// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.Text;

namespace System.Drawing.Engine.Tests.Text.OpenType;

/// <summary>Big-endian byte writer for building test font tables.</summary>
internal sealed class BeWriter
{
	private readonly List<byte> bytes = new();

	public int Length => this.bytes.Count;

	public BeWriter U8(int v)
	{
		this.bytes.Add((byte)v);
		return this;
	}

	public BeWriter U16(int v)
	{
		this.bytes.Add((byte)(v >> 8));
		this.bytes.Add((byte)v);
		return this;
	}

	public BeWriter I16(int v) => this.U16((ushort)(short)v);

	public BeWriter U24(int v) => this.U8(v >> 16).U8(v >> 8).U8(v);

	public BeWriter U32(uint v)
	{
		this.bytes.Add((byte)(v >> 24));
		this.bytes.Add((byte)(v >> 16));
		this.bytes.Add((byte)(v >> 8));
		this.bytes.Add((byte)v);
		return this;
	}

	public BeWriter U32(int v) => this.U32((uint)v);

	public BeWriter Tag(string tag)
	{
		foreach (char c in tag)
		{
			this.bytes.Add((byte)c);
		}

		return this;
	}

	public BeWriter Bytes(IEnumerable<byte> data)
	{
		this.bytes.AddRange(data);
		return this;
	}

	public BeWriter Pad(int alignment)
	{
		while (this.bytes.Count % alignment != 0)
		{
			this.bytes.Add(0);
		}

		return this;
	}

	public void PatchU16(int offset, int v)
	{
		this.bytes[offset] = (byte)(v >> 8);
		this.bytes[offset + 1] = (byte)v;
	}

	public void PatchU32(int offset, uint v)
	{
		this.bytes[offset] = (byte)(v >> 24);
		this.bytes[offset + 1] = (byte)(v >> 16);
		this.bytes[offset + 2] = (byte)(v >> 8);
		this.bytes[offset + 3] = (byte)v;
	}

	public byte[] ToArray() => this.bytes.ToArray();
}

/// <summary>A point of a test TrueType contour.</summary>
internal readonly record struct TtPoint(int X, int Y, bool On = true);

/// <summary>A component of a test composite glyph.</summary>
/// <param name="Glyph">The component glyph.</param>
/// <param name="Arg1">dx, or the parent point index when <paramref name="PointMatching"/>.</param>
/// <param name="Arg2">dy, or the child point index when <paramref name="PointMatching"/>.</param>
/// <param name="PointMatching">Whether the args are point indices.</param>
/// <param name="Scale">Optional 2x2 transform (a, b, c, d) in F2Dot14 range.</param>
/// <param name="ExtraFlags">Extra flag bits.</param>
internal sealed record TtComponent(int Glyph, int Arg1, int Arg2, bool PointMatching = false, float[]? Scale = null, int ExtraFlags = 0);

/// <summary>A test glyph: simple contours or composite components, with metrics.</summary>
internal sealed class TtGlyph
{
	public List<TtPoint[]> Contours { get; } = new();

	public List<TtComponent> Components { get; } = new();

	public int Advance { get; set; } = 500;

	public int? Lsb { get; set; }

	public byte[]? RawData { get; set; }

	public string? Name { get; set; }
}

/// <summary>
/// Builds minimal but complete TrueType (or CFF-flavoured) fonts from the OpenType specification, for edge cases
/// that installed fonts do not cover.
/// </summary>
internal sealed class TestFontBuilder
{
	public int UnitsPerEm { get; set; } = 1000;

	public List<TtGlyph> Glyphs { get; } = new() { new TtGlyph { Advance = 500 } };

	public SortedDictionary<int, int> CharMap { get; } = new();

	public string FamilyName { get; set; } = "Test Sans";

	public string SubfamilyName { get; set; } = "Regular";

	public string? TypographicFamilyName { get; set; }

	public Dictionary<int, string> LocalizedFamilyNames { get; } = new();

	public Dictionary<int, string> ExtraNames { get; } = new();

	public int Weight { get; set; } = 400;

	public int FsSelection { get; set; } = 0x40;

	public int MacStyle { get; set; }

	public int Ascender { get; set; } = 800;

	public int Descender { get; set; } = -200;

	public int LineGap { get; set; } = 90;

	public int WinAscent { get; set; } = 900;

	public int WinDescent { get; set; } = 250;

	public bool IncludeOs2 { get; set; } = true;

	public int UnderlinePosition { get; set; } = -100;

	public int UnderlineThickness { get; set; } = 50;

	public int StrikeoutPosition { get; set; } = 300;

	public int StrikeoutSize { get; set; } = 40;

	public int? NumberOfHMetrics { get; set; }

	public bool LongLoca { get; set; }

	public bool SymbolCmap { get; set; }

	public byte[]? CmapOverride { get; set; }

	public Dictionary<string, byte[]> ExtraTables { get; } = new();

	public HashSet<string> OmitTables { get; } = new();

	public byte[]? CffTable { get; set; }

	public bool Cff2 { get; set; }

	public int AddGlyph(TtGlyph glyph)
	{
		this.Glyphs.Add(glyph);
		return this.Glyphs.Count - 1;
	}

	public byte[] Build()
	{
		var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
		bool cff = this.CffTable is not null;
		byte[] glyf = [], loca = [];
		if (!cff)
		{
			(glyf, loca) = this.BuildGlyf();
			tables["glyf"] = glyf;
			tables["loca"] = loca;
		}
		else
		{
			tables[this.Cff2 ? "CFF2" : "CFF "] = this.CffTable!;
		}

		tables["head"] = this.BuildHead();
		tables["hhea"] = this.BuildHhea();
		tables["hmtx"] = this.BuildHmtx();
		tables["maxp"] = cff ? new BeWriter().U32(0x00005000).U16(this.Glyphs.Count).ToArray() : this.BuildMaxp();
		tables["cmap"] = this.CmapOverride ?? this.BuildCmap();
		tables["name"] = this.BuildName();
		tables["post"] = this.BuildPost();
		if (this.IncludeOs2)
		{
			tables["OS/2"] = this.BuildOs2();
		}

		foreach ((string tag, byte[] data) in this.ExtraTables)
		{
			tables[tag] = data;
		}

		foreach (string tag in this.OmitTables)
		{
			tables.Remove(tag);
		}

		return WriteSfnt(cff ? 0x4F54544Fu : 0x00010000u, tables);
	}

	public static byte[] WriteSfnt(uint version, IDictionary<string, byte[]> tables)
	{
		var w = new BeWriter();
		int n = tables.Count;
		int pow = 1, log = 0;
		while (pow * 2 <= n)
		{
			pow *= 2;
			log++;
		}

		w.U32(version).U16(n).U16(pow * 16).U16(log).U16((n - pow) * 16);
		int offset = 12 + (16 * n);
		var ordered = tables.OrderBy(x => x.Key, StringComparer.Ordinal).ToList();
		foreach ((string tag, byte[] data) in ordered)
		{
			w.Tag(tag).U32(Checksum(data)).U32(offset).U32(data.Length);
			offset += (data.Length + 3) & ~3;
		}

		foreach ((string _, byte[] data) in ordered)
		{
			w.Bytes(data).Pad(4);
		}

		return w.ToArray();
	}

	public static uint Checksum(byte[] data)
	{
		uint sum = 0;
		for (int i = 0; i < data.Length; i += 4)
		{
			uint v = 0;
			for (int k = 0; k < 4; k++)
			{
				v = (v << 8) | (i + k < data.Length ? data[i + k] : 0u);
			}

			sum = unchecked(sum + v);
		}

		return sum;
	}

	private byte[] BuildHead()
	{
		(int x0, int y0, int x1, int y1) = (0, this.Descender, 1000, this.Ascender);
		return new BeWriter()
			.U32(0x00010000).U32(0x00010000).U32(0).U32(0x5F0F3CF5).U16(0x000B).U16(this.UnitsPerEm)
			.U32(0).U32(0).U32(0).U32(0)
			.I16(x0).I16(y0).I16(x1).I16(y1)
			.U16(this.MacStyle).U16(8).I16(2).I16(this.LongLoca ? 1 : 0).I16(0)
			.ToArray();
	}

	private byte[] BuildHhea()
	{
		int hm = this.NumberOfHMetrics ?? this.Glyphs.Count;
		return new BeWriter()
			.U32(0x00010000).I16(this.Ascender).I16(this.Descender).I16(this.LineGap)
			.U16(this.Glyphs.Max(g => g.Advance)).I16(0).I16(0).I16(1000).I16(1).I16(0).I16(0)
			.I16(0).I16(0).I16(0).I16(0).I16(0).U16(hm)
			.ToArray();
	}

	private byte[] BuildHmtx()
	{
		int hm = this.NumberOfHMetrics ?? this.Glyphs.Count;
		var w = new BeWriter();
		for (int i = 0; i < this.Glyphs.Count; i++)
		{
			TtGlyph g = this.Glyphs[i];
			int lsb = g.Lsb ?? (g.Contours.Count > 0 ? g.Contours.SelectMany(c => c).Min(p => p.X) : 0);
			if (i < hm)
			{
				w.U16(g.Advance);
			}

			w.I16(lsb);
		}

		return w.ToArray();
	}

	private byte[] BuildMaxp()
		=> new BeWriter().U32(0x00010000).U16(this.Glyphs.Count).U16(256).U16(16).U16(256).U16(16).U16(2)
			.U16(0).U16(0).U16(0).U16(0).U16(0).U16(0).U16(16).U16(4).ToArray();

	private byte[] BuildOs2()
	{
		var w = new BeWriter();
		w.U16(4).I16(500).U16(this.Weight).U16(5).U16(0)
			.I16(650).I16(600).I16(0).I16(75).I16(650).I16(600).I16(0).I16(350)
			.I16(this.StrikeoutSize).I16(this.StrikeoutPosition).I16(0);
		w.Bytes(new byte[] { 2, 11, 6, 4, 2, 2, 2, 2, 2, 4 });
		w.U32(1).U32(0).U32(0).U32(0).Tag("TEST").U16(this.FsSelection).U16(0x20).U16(0xFFFF)
			.I16(this.Ascender).I16(this.Descender).I16(this.LineGap).U16(this.WinAscent).U16(this.WinDescent)
			.U32(1).U32(0).I16(500).I16(700).U16(0).U16(32).U16(2);
		return w.ToArray();
	}

	private byte[] BuildName()
	{
		var records = new List<(int Platform, int Encoding, int Language, int NameId, byte[] Data)>();
		void Add(int nameId, string value, int lang = 0x409)
		{
			records.Add((3, 1, lang, nameId, Encoding.BigEndianUnicode.GetBytes(value)));
		}

		Add(1, this.FamilyName);
		Add(2, this.SubfamilyName);
		Add(4, this.FamilyName + (this.SubfamilyName == "Regular" ? string.Empty : " " + this.SubfamilyName));
		Add(6, this.FamilyName.Replace(" ", string.Empty, StringComparison.Ordinal) + "-" + this.SubfamilyName.Replace(" ", string.Empty, StringComparison.Ordinal));
		if (this.TypographicFamilyName is not null)
		{
			Add(16, this.TypographicFamilyName);
		}

		foreach ((int lang, string name) in this.LocalizedFamilyNames)
		{
			Add(1, name, lang);
		}

		foreach ((int nameId, string name) in this.ExtraNames)
		{
			Add(nameId, name);
		}

		records.Add((1, 0, 0, 1, Encoding.Latin1.GetBytes(this.FamilyName)));
		records.Sort((a, b) => (a.Platform, a.Encoding, a.Language, a.NameId).CompareTo((b.Platform, b.Encoding, b.Language, b.NameId)));
		var w = new BeWriter();
		w.U16(0).U16(records.Count).U16(6 + (12 * records.Count));
		int offset = 0;
		foreach (var r in records)
		{
			w.U16(r.Platform).U16(r.Encoding).U16(r.Language).U16(r.NameId).U16(r.Data.Length).U16(offset);
			offset += r.Data.Length;
		}

		foreach (var r in records)
		{
			w.Bytes(r.Data);
		}

		return w.ToArray();
	}

	private byte[] BuildPost()
	{
		var w = new BeWriter();
		bool names = this.Glyphs.Any(g => g.Name is not null);
		w.U32(names ? 0x00020000u : 0x00030000u).U32(0).I16(this.UnderlinePosition).I16(this.UnderlineThickness).U32(0).U32(0).U32(0).U32(0).U32(0);
		if (names)
		{
			w.U16(this.Glyphs.Count);
			var custom = new List<string>();
			foreach (TtGlyph g in this.Glyphs)
			{
				if (g.Name is null)
				{
					w.U16(0);
				}
				else
				{
					w.U16(258 + custom.Count);
					custom.Add(g.Name);
				}
			}

			foreach (string s in custom)
			{
				w.U8(s.Length).Bytes(Encoding.ASCII.GetBytes(s));
			}
		}

		return w.ToArray();
	}

	private byte[] BuildCmap()
	{
		byte[] format4 = BuildFormat4(this.CharMap.Where(x => x.Key <= 0xFFFF).ToList());
		bool needs12 = this.CharMap.Keys.Any(k => k > 0xFFFF);
		var w = new BeWriter();
		int tables = needs12 ? 2 : 1;
		w.U16(0).U16(tables);
		int offset = 4 + (8 * tables);
		w.U16(3).U16(this.SymbolCmap ? 0 : 1).U32(offset);
		byte[]? format12 = null;
		if (needs12)
		{
			format12 = BuildFormat12(this.CharMap.ToList());
			w.U16(3).U16(10).U32(offset + format4.Length);
		}

		w.Bytes(format4);
		if (format12 is not null)
		{
			w.Bytes(format12);
		}

		return w.ToArray();
	}

	public static byte[] BuildFormat4(List<KeyValuePair<int, int>> map)
	{
		var segments = new List<(int Start, int End, int Delta)>();
		foreach ((int code, int glyph) in map.OrderBy(x => x.Key))
		{
			if (segments.Count > 0 && segments[^1].End == code - 1 && ((segments[^1].Delta + code) & 0xFFFF) == glyph)
			{
				segments[^1] = (segments[^1].Start, code, segments[^1].Delta);
			}
			else
			{
				segments.Add((code, code, (glyph - code) & 0xFFFF));
			}
		}

		segments.Add((0xFFFF, 0xFFFF, 1));
		int segCount = segments.Count;
		var w = new BeWriter();
		w.U16(4).U16(16 + (8 * segCount)).U16(0).U16(segCount * 2).U16(0).U16(0).U16(0);
		foreach (var s in segments)
		{
			w.U16(s.End);
		}

		w.U16(0);
		foreach (var s in segments)
		{
			w.U16(s.Start);
		}

		foreach (var s in segments)
		{
			w.U16(s.Delta);
		}

		foreach (var s in segments)
		{
			w.U16(0);
		}

		return w.ToArray();
	}

	public static byte[] BuildFormat12(List<KeyValuePair<int, int>> map, int format = 12)
	{
		var w = new BeWriter();
		w.U16(format).U16(0).U32(16 + (12 * map.Count)).U32(0).U32(map.Count);
		foreach ((int code, int glyph) in map.OrderBy(x => x.Key))
		{
			w.U32(code).U32(code).U32(glyph);
		}

		return w.ToArray();
	}

	private (byte[] Glyf, byte[] Loca) BuildGlyf()
	{
		var glyf = new BeWriter();
		var offsets = new List<int>();
		foreach (TtGlyph g in this.Glyphs)
		{
			offsets.Add(glyf.Length);
			if (g.RawData is not null)
			{
				glyf.Bytes(g.RawData);
			}
			else if (g.Components.Count > 0)
			{
				WriteComposite(glyf, g, this.Glyphs);
			}
			else if (g.Contours.Count > 0)
			{
				WriteSimple(glyf, g.Contours);
			}

			glyf.Pad(this.LongLoca ? 4 : 2);
		}

		offsets.Add(glyf.Length);
		var loca = new BeWriter();
		foreach (int o in offsets)
		{
			if (this.LongLoca)
			{
				loca.U32(o);
			}
			else
			{
				loca.U16(o / 2);
			}
		}

		return (glyf.ToArray(), loca.ToArray());
	}

	public static void WriteSimple(BeWriter w, List<TtPoint[]> contours)
	{
		TtPoint[] all = contours.SelectMany(c => c).ToArray();
		w.I16(contours.Count).I16(all.Min(p => p.X)).I16(all.Min(p => p.Y)).I16(all.Max(p => p.X)).I16(all.Max(p => p.Y));
		int end = -1;
		foreach (TtPoint[] c in contours)
		{
			end += c.Length;
			w.U16(end);
		}

		w.U16(0);
		var flags = new List<byte>();
		var xs = new BeWriter();
		var ys = new BeWriter();
		int px = 0, py = 0;
		foreach (TtPoint p in all)
		{
			int dx = p.X - px, dy = p.Y - py;
			px = p.X;
			py = p.Y;
			byte f = (byte)(p.On ? 1 : 0);
			if (dx == 0)
			{
				f |= 0x10;
			}
			else if (Math.Abs(dx) <= 255)
			{
				f |= (byte)(0x02 | (dx > 0 ? 0x10 : 0));
				xs.U8(Math.Abs(dx));
			}
			else
			{
				xs.I16(dx);
			}

			if (dy == 0)
			{
				f |= 0x20;
			}
			else if (Math.Abs(dy) <= 255)
			{
				f |= (byte)(0x04 | (dy > 0 ? 0x20 : 0));
				ys.U8(Math.Abs(dy));
			}
			else
			{
				ys.I16(dy);
			}

			flags.Add(f);
		}

		// Run-length encode the flags with REPEAT.
		for (int i = 0; i < flags.Count;)
		{
			int run = 1;
			while (i + run < flags.Count && flags[i + run] == flags[i] && run < 256)
			{
				run++;
			}

			if (run > 2)
			{
				w.U8(flags[i] | 0x08).U8(run - 1);
				i += run;
			}
			else
			{
				w.U8(flags[i]);
				i++;
			}
		}

		w.Bytes(xs.ToArray()).Bytes(ys.ToArray());
	}

	private static void WriteComposite(BeWriter w, TtGlyph g, List<TtGlyph> glyphs)
	{
		w.I16(-1).I16(0).I16(0).I16(0).I16(0);
		for (int i = 0; i < g.Components.Count; i++)
		{
			TtComponent c = g.Components[i];
			bool words = c.Arg1 is < -128 or > 127 || c.Arg2 is < -128 or > 127 || c.PointMatching;
			int flags = (words ? 0x0001 : 0) | (c.PointMatching ? 0 : 0x0002) | (i < g.Components.Count - 1 ? 0x0020 : 0) | c.ExtraFlags;
			if (c.Scale is { Length: 1 })
			{
				flags |= 0x0008;
			}
			else if (c.Scale is { Length: 2 })
			{
				flags |= 0x0040;
			}
			else if (c.Scale is { Length: 4 })
			{
				flags |= 0x0080;
			}

			w.U16(flags).U16(c.Glyph);
			if (words)
			{
				w.I16(c.Arg1).I16(c.Arg2);
			}
			else
			{
				w.U8((byte)(sbyte)c.Arg1).U8((byte)(sbyte)c.Arg2);
			}

			foreach (float s in c.Scale ?? [])
			{
				w.I16((int)Math.Round(s * 16384));
			}
		}
	}
}

/// <summary>A big-endian writer with labels and offset fix-ups, for hand-built OpenType Layout tables.</summary>
internal sealed class LabelWriter
{
	private readonly BeWriter w = new();
	private readonly Dictionary<string, int> labels = new();
	private readonly List<(int Position, string Target, string Base, bool Wide)> fixups = new();

	public BeWriter W => this.w;

	public LabelWriter Label(string name)
	{
		this.labels[name] = this.w.Length;
		return this;
	}

	public LabelWriter Off16(string target, string relativeTo)
	{
		this.fixups.Add((this.w.Length, target, relativeTo, false));
		this.w.U16(0);
		return this;
	}

	public LabelWriter Off32(string target, string relativeTo)
	{
		this.fixups.Add((this.w.Length, target, relativeTo, true));
		this.w.U32(0);
		return this;
	}

	public byte[] ToArray()
	{
		foreach ((int pos, string target, string relativeTo, bool wide) in this.fixups)
		{
			int value = this.labels[target] - this.labels[relativeTo];
			if (wide)
			{
				this.w.PatchU32(pos, (uint)value);
			}
			else
			{
				this.w.PatchU16(pos, value);
			}
		}

		return this.w.ToArray();
	}
}
