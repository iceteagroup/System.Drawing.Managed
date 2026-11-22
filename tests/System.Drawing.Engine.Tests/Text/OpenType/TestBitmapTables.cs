// Copyright (c) Ice Tea Group LLC.

using System.Buffers.Binary;
using System.IO.Compression;

namespace System.Drawing.Engine.Tests.Text.OpenType;

/// <summary>An index subtable of a test bitmap strike (<c>EBLC</c>/<c>CBLC</c>) and the glyph images it locates.</summary>
/// <param name="IndexFormat">The index subtable format (1 to 5).</param>
/// <param name="ImageFormat">The image format of its glyphs.</param>
/// <param name="FirstGlyph">The first glyph.</param>
/// <param name="LastGlyph">The last glyph.</param>
/// <param name="Images">The glyph data, one per glyph of the range (formats 1 to 3; null or empty: missing) or per id of <paramref name="GlyphIds"/> (formats 4 and 5).</param>
/// <param name="GlyphIds">The glyph ids (formats 4 and 5).</param>
/// <param name="BigMetrics">The shared big glyph metrics (formats 2 and 5).</param>
internal sealed record TestIndexSubtable(int IndexFormat, int ImageFormat, int FirstGlyph, int LastGlyph, IReadOnlyList<byte[]?> Images, IReadOnlyList<int>? GlyphIds = null, byte[]? BigMetrics = null);

/// <summary>A test bitmap strike.</summary>
/// <param name="Ppem">The pixels per em (both axes).</param>
/// <param name="BitDepth">The bit depth (32 for color strikes).</param>
/// <param name="Subtables">The index subtables.</param>
/// <param name="Flags">The <c>BitmapSize</c> flags (1: horizontal metrics).</param>
internal sealed record TestStrike(int Ppem, int BitDepth, IReadOnlyList<TestIndexSubtable> Subtables, int Flags = 1);

/// <summary>Builds <c>EBLC</c>/<c>EBDT</c>, <c>CBLC</c>/<c>CBDT</c> and <c>sbix</c> tables and small PNG files for tests.</summary>
internal static class TestBitmapTables
{
	private static readonly uint[] CrcTable = MakeCrcTable();

	/// <summary>Builds a location table (<c>EBLC</c> 2.0 or <c>CBLC</c> 3.0) and its data table.</summary>
	public static (byte[] Location, byte[] Data) Build(bool color, IReadOnlyList<TestStrike> strikes)
	{
		var data = new BeWriter().U16(color ? 3 : 2).U16(0);
		var loc = new BeWriter().U16(color ? 3 : 2).U16(0).U32(strikes.Count);
		int sizesStart = loc.Length;
		for (int i = 0; i < strikes.Count; i++)
		{
			loc.Bytes(new byte[48]);
		}

		for (int s = 0; s < strikes.Count; s++)
		{
			TestStrike strike = strikes[s];
			int listOffset = loc.Length;
			int count = strike.Subtables.Count;
			int recordsStart = loc.Length;
			loc.Bytes(new byte[8 * count]);
			int start = int.MaxValue, end = 0;
			for (int k = 0; k < count; k++)
			{
				TestIndexSubtable t = strike.Subtables[k];
				start = Math.Min(start, t.FirstGlyph);
				end = Math.Max(end, t.LastGlyph);
				loc.Pad(4);
				int subOffset = loc.Length - listOffset;
				int imageDataOffset = data.Length;
				PatchU16(loc, recordsStart + (8 * k), t.FirstGlyph);
				PatchU16(loc, recordsStart + (8 * k) + 2, t.LastGlyph);
				loc.PatchU32(recordsStart + (8 * k) + 4, (uint)subOffset);
				loc.U16(t.IndexFormat).U16(t.ImageFormat).U32(imageDataOffset);
				switch (t.IndexFormat)
				{
					case 1:
					case 3:
					{
						int offset = 0;
						foreach (byte[]? image in t.Images)
						{
							_ = t.IndexFormat == 1 ? loc.U32(offset) : loc.U16(offset);
							offset += image?.Length ?? 0;
							data.Bytes(image ?? []);
						}

						_ = t.IndexFormat == 1 ? loc.U32(offset) : loc.U16(offset);
						break;
					}

					case 2:
						loc.U32(t.Images[0]!.Length).Bytes(t.BigMetrics!);
						foreach (byte[]? image in t.Images)
						{
							data.Bytes(image!);
						}

						break;
					case 4:
					{
						loc.U32(t.GlyphIds!.Count);
						int offset = 0;
						for (int i = 0; i < t.GlyphIds.Count; i++)
						{
							loc.U16(t.GlyphIds[i]).U16(offset);
							offset += t.Images[i]!.Length;
							data.Bytes(t.Images[i]!);
						}

						loc.U16(0).U16(offset);
						break;
					}

					case 5:
						loc.U32(t.Images[0]!.Length).Bytes(t.BigMetrics!).U32(t.GlyphIds!.Count);
						foreach (int id in t.GlyphIds)
						{
							loc.U16(id);
						}

						foreach (byte[]? image in t.Images)
						{
							data.Bytes(image!);
						}

						break;
				}
			}

			int r = sizesStart + (48 * s);
			loc.PatchU32(r, (uint)listOffset);
			loc.PatchU32(r + 4, (uint)(loc.Length - listOffset));
			loc.PatchU32(r + 8, (uint)count);

			// Horizontal line metrics: ascender = ppem, descender 0.
			PatchU16(loc, r + 40, start);
			PatchU16(loc, r + 42, end);
			PatchU16(loc, r + 16, strike.Ppem << 8);
			PatchU16(loc, r + 44, (strike.Ppem << 8) | strike.Ppem);
			PatchU16(loc, r + 46, (strike.BitDepth << 8) | strike.Flags);
		}

		return (loc.ToArray(), data.ToArray());
	}

	/// <summary>Builds an <c>sbix</c> table: one PNG (or null) per glyph and strike, with origin offsets.</summary>
	public static byte[] BuildSbix(int glyphCount, IReadOnlyList<(int Ppem, IReadOnlyList<(byte[]? Png, int OriginX, int OriginY, int Dupe)> Glyphs)> strikes)
	{
		var w = new BeWriter().U16(1).U16(1).U32(strikes.Count);
		int offsetsAt = w.Length;
		for (int s = 0; s < strikes.Count; s++)
		{
			w.U32(0);
		}

		for (int s = 0; s < strikes.Count; s++)
		{
			w.Pad(4);
			int strikeStart = w.Length;
			w.PatchU32(offsetsAt + (4 * s), (uint)strikeStart);
			w.U16(strikes[s].Ppem).U16(72);
			var glyphData = new List<byte[]>();
			int offset = 4 + (4 * (glyphCount + 1));
			for (int g = 0; g < glyphCount; g++)
			{
				w.U32(offset);
				byte[] d = [];
				if (g < strikes[s].Glyphs.Count)
				{
					var (png, ox, oy, dupe) = strikes[s].Glyphs[g];
					if (png is not null)
					{
						d = new BeWriter().I16(ox).I16(oy).Tag("png ").Bytes(png).ToArray();
					}
					else if (dupe >= 0)
					{
						d = new BeWriter().I16(0).I16(0).Tag("dupe").U16(dupe).ToArray();
					}
				}

				glyphData.Add(d);
				offset += d.Length;
			}

			w.U32(offset);
			foreach (byte[] d in glyphData)
			{
				w.Bytes(d);
			}
		}

		return w.ToArray();
	}

	/// <summary>Returns small glyph metrics (height, width, bearingX, bearingY, advance).</summary>
	public static byte[] Small(int height, int width, int bearingX, int bearingY, int advance)
		=> [(byte)height, (byte)width, (byte)(sbyte)bearingX, (byte)(sbyte)bearingY, (byte)advance];

	/// <summary>Returns big glyph metrics.</summary>
	public static byte[] Big(int height, int width, int bearingX, int bearingY, int advance, int vertBearingX = 0, int vertBearingY = 0, int vertAdvance = 0)
		=> [(byte)height, (byte)width, (byte)(sbyte)bearingX, (byte)(sbyte)bearingY, (byte)advance, (byte)(sbyte)vertBearingX, (byte)(sbyte)vertBearingY, (byte)vertAdvance];

	/// <summary>Returns a <c>CBDT</c> format 17 glyph: small metrics, the data length and the PNG.</summary>
	public static byte[] Format17(byte[] small, byte[] png) => new BeWriter().Bytes(small).U32(png.Length).Bytes(png).ToArray();

	/// <summary>Returns a <c>CBDT</c> format 18 glyph: big metrics, the data length and the PNG.</summary>
	public static byte[] Format18(byte[] big, byte[] png) => new BeWriter().Bytes(big).U32(png.Length).Bytes(png).ToArray();

	/// <summary>Returns a <c>CBDT</c> format 19 glyph: the data length and the PNG.</summary>
	public static byte[] Format19(byte[] png) => new BeWriter().U32(png.Length).Bytes(png).ToArray();

	/// <summary>Encodes straight RGBA pixels (row-major, 4 bytes per pixel) as an 8-bit RGBA PNG.</summary>
	public static byte[] Png(int width, int height, byte[] rgba)
	{
		using var raw = new MemoryStream();
		using (var z = new ZLibStream(raw, CompressionLevel.Fastest, leaveOpen: true))
		{
			for (int y = 0; y < height; y++)
			{
				z.WriteByte(0);
				z.Write(rgba, y * width * 4, width * 4);
			}
		}

		var png = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
		byte[] ihdr = new BeWriter().U32(width).U32(height).U8(8).U8(6).U8(0).U8(0).U8(0).ToArray();
		Chunk(png, "IHDR", ihdr);
		Chunk(png, "IDAT", raw.ToArray());
		Chunk(png, "IEND", []);
		return png.ToArray();
	}

	/// <summary>Returns a PNG filled with one straight RGBA color.</summary>
	public static byte[] SolidPng(int width, int height, byte r, byte g, byte b, byte a = 255)
	{
		byte[] rgba = new byte[width * height * 4];
		for (int i = 0; i < width * height; i++)
		{
			rgba[(4 * i) + 0] = r;
			rgba[(4 * i) + 1] = g;
			rgba[(4 * i) + 2] = b;
			rgba[(4 * i) + 3] = a;
		}

		return Png(width, height, rgba);
	}

	/// <summary>
	/// Returns a test font whose glyph 1 (mapped from 'A') has no outline but a color bitmap: <paramref name="size"/>
	/// pixels square of one color in a CBDT strike of <paramref name="size"/> ppem, standing on the baseline, advance
	/// one em; glyph 2 (mapped from 'B') is an outlined square.
	/// </summary>
	public static byte[] ColorBitmapFont(string family, int size = 8, byte r = 255, byte g = 0, byte b = 0)
	{
		var builder = new TestFontBuilder { FamilyName = family };
		int bitmapGlyph = builder.AddGlyph(new TtGlyph { Advance = 1000 });
		var square = new TtGlyph { Advance = 1000 };
		square.Contours.Add([new TtPoint(100, 0), new TtPoint(100, 700), new TtPoint(800, 700), new TtPoint(800, 0)]);
		int outlineGlyph = builder.AddGlyph(square);
		builder.CharMap['A'] = bitmapGlyph;
		builder.CharMap['B'] = outlineGlyph;
		byte[] png = SolidPng(size, size, r, g, b);
		var (cblc, cbdt) = Build(true, [new TestStrike(size, 32, [new TestIndexSubtable(1, 17, bitmapGlyph, bitmapGlyph, [Format17(Small(size, size, 0, size, size), png)])])]);
		builder.ExtraTables["CBLC"] = cblc;
		builder.ExtraTables["CBDT"] = cbdt;
		return builder.Build();
	}

	/// <summary>
	/// Returns a test font with a layered color glyph (COLR version 0, CPAL): glyph 1 (mapped from 'A') is an outlined
	/// square from x 100 to 900 and y 0 to 700 whose layers are glyph 2, the left half (100 to 500) in the palette color
	/// <paramref name="argb"/>, then glyph 3, the right half (500 to 900) in the text color (palette index 0xFFFF);
	/// 'B' maps to glyph 4, an ordinary square of the same size. Units per em 1000, advances one em.
	/// </summary>
	public static byte[] ColorLayerFont(string family, uint argb = 0xFFFF0000)
	{
		var builder = new TestFontBuilder { FamilyName = family };
		int baseGlyph = builder.AddGlyph(Rect(100, 900));
		int left = builder.AddGlyph(Rect(100, 500));
		int right = builder.AddGlyph(Rect(500, 900));
		int plain = builder.AddGlyph(Rect(100, 900));
		builder.CharMap['A'] = baseGlyph;
		builder.CharMap['B'] = plain;
		builder.ExtraTables["COLR"] = Colr([(baseGlyph, [(left, 0), (right, 0xFFFF)])]);
		builder.ExtraTables["CPAL"] = Cpal([argb]);
		return builder.Build();

		static TtGlyph Rect(int x0, int x1)
		{
			var glyph = new TtGlyph { Advance = 1000 };
			glyph.Contours.Add([new TtPoint(x0, 0), new TtPoint(x0, 700), new TtPoint(x1, 700), new TtPoint(x1, 0)]);
			return glyph;
		}
	}

	/// <summary>Builds a COLR version 0 table: base glyphs (sorted) with their layers (glyph, palette index).</summary>
	public static byte[] Colr(IReadOnlyList<(int Glyph, (int Glyph, int Palette)[] Layers)> bases)
	{
		int layerCount = bases.Sum(b => b.Layers.Length);
		var w = new BeWriter().U16(0).U16(bases.Count).U32(14).U32(14 + (6 * bases.Count)).U16(layerCount);
		int first = 0;
		foreach (var b in bases)
		{
			w.U16(b.Glyph).U16(first).U16(b.Layers.Length);
			first += b.Layers.Length;
		}

		foreach (var b in bases)
		{
			foreach (var (glyph, palette) in b.Layers)
			{
				w.U16(glyph).U16(palette);
			}
		}

		return w.ToArray();
	}

	/// <summary>Builds a CPAL version 0 table with one palette of straight ARGB colors.</summary>
	public static byte[] Cpal(IReadOnlyList<uint> colors)
	{
		var w = new BeWriter().U16(0).U16(colors.Count).U16(1).U16(colors.Count).U32(14).U16(0);
		foreach (uint c in colors)
		{
			w.U8((int)(c & 0xFF)).U8((int)((c >> 8) & 0xFF)).U8((int)((c >> 16) & 0xFF)).U8((int)(c >> 24));
		}

		return w.ToArray();
	}

	private static void PatchU16(BeWriter w, int offset, int value)
		=> w.PatchU16(offset, value);

	private static void Chunk(List<byte> png, string type, byte[] data)
	{
		byte[] head = new byte[8];
		BinaryPrimitives.WriteInt32BigEndian(head, data.Length);
		for (int i = 0; i < 4; i++)
		{
			head[4 + i] = (byte)type[i];
		}

		png.AddRange(head);
		png.AddRange(data);
		uint crc = 0xFFFFFFFF;
		for (int i = 4; i < 8; i++)
		{
			crc = CrcTable[(crc ^ head[i]) & 0xFF] ^ (crc >> 8);
		}

		foreach (byte d in data)
		{
			crc = CrcTable[(crc ^ d) & 0xFF] ^ (crc >> 8);
		}

		byte[] tail = new byte[4];
		BinaryPrimitives.WriteUInt32BigEndian(tail, crc ^ 0xFFFFFFFF);
		png.AddRange(tail);
	}

	private static uint[] MakeCrcTable()
	{
		uint[] table = new uint[256];
		for (uint n = 0; n < 256; n++)
		{
			uint c = n;
			for (int k = 0; k < 8; k++)
			{
				c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
			}

			table[n] = c;
		}

		return table;
	}
}
