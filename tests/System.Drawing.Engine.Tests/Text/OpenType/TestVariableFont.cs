// Copyright (c) Ice Tea Group LLC.

namespace System.Drawing.Engine.Tests.Text.OpenType;

/// <summary>
/// A hand-built TrueType variable font: a wght axis (100, default 400, 900), the named instances Light (300), Regular,
/// SemiBold (600), Bold (700) and Condensed Italic (400), and gvar deltas. Glyph 1 ("A") is the rectangle
/// (100, 0)-(400, 700) advancing 500, whose right side and advance grow by 100 at wght 900 and shrink by 50 at 100;
/// glyph 2 ("B") is glyph 1 as a component, moved 50 more at 900.
/// </summary>
/// <remarks>
/// The hinted flavour (<see cref="Build(string, bool)"/>) adds instructions: glyph 1 rounds points 0 and 2 to the
/// pixel grid in x (MDAP[r]) and interpolates the others (IUP[x]); glyph 3 ("C", the same rectangle without
/// variations) moves point 2 to the x of control value 0 (MIAP[]). The control values are (300, 50); cvar adds 200 to
/// value 0 at wght 900 (a tuple that lists only index 0) and (-40, -10) to both at wght 100. The control value
/// program stores <c>GETINFO</c>(8) (font variations) in storage location 0.
/// </remarks>
internal static class TestVariableFont
{
	/// <summary>Builds the font, named <paramref name="family"/>.</summary>
	public static byte[] Build(string family) => Build(family, hinted: false);

	/// <summary>Builds the font, named <paramref name="family"/>, with or without instructions.</summary>
	public static byte[] Build(string family, bool hinted)
	{
		var b = new TestFontBuilder { FamilyName = family, UnitsPerEm = 1000 };
		if (hinted)
		{
			// SVTCA[x], PUSHB 0 2, MDAP[r], MDAP[r], IUP[x].
			b.Glyphs.Add(new TtGlyph { Advance = 500, Lsb = 100, RawData = Rectangle([0x01, 0xB1, 0x00, 0x02, 0x2F, 0x2F, 0x31]) });
		}
		else
		{
			b.Glyphs.Add(new TtGlyph { Advance = 500, Contours = { new TtPoint[] { new(100, 0), new(100, 700), new(400, 700), new(400, 0) } } });
		}

		b.Glyphs.Add(new TtGlyph { Advance = 500, Components = { new TtComponent(1, 0, 0) } });
		b.CharMap['A'] = 1;
		b.CharMap['B'] = 2;
		if (hinted)
		{
			// SVTCA[x], PUSHB 2 0, MIAP[] (point 2 to control value 0), PUSHB 0, MDAP[] (touch point 0), IUP[x].
			b.Glyphs.Add(new TtGlyph { Advance = 500, Lsb = 100, RawData = Rectangle([0x01, 0xB1, 0x02, 0x00, 0x3E, 0xB0, 0x00, 0x2E, 0x31]) });
			b.CharMap['C'] = 3;
			b.ExtraTables["cvt "] = new BeWriter().I16(300).I16(50).ToArray();

			// cvar: two tuples with embedded peaks; +1 lists index 0 only (delta 200), -1 none (all: -40, -10).
			b.ExtraTables["cvar"] = new BeWriter().U16(1).U16(0).U16(2).U16(20)
				.U16(6).U16(0xA000).U16(0x4000)
				.U16(3).U16(0x8000).U16(0xC000)
				.U8(1).U8(0x00).U8(0).U8(0x40).I16(200)
				.U8(0x01).U8(unchecked((byte)-40)).U8(unchecked((byte)-10))
				.ToArray();

			// PUSHB 0 8, GETINFO, WS.
			b.ExtraTables["prep"] = [0xB1, 0x00, 0x08, 0x88, 0x42];
			b.ExtraTables["maxp"] = new BeWriter().U32(0x00010000).U16(b.Glyphs.Count).U16(256).U16(16).U16(256).U16(16).U16(2)
				.U16(4).U16(8).U16(16).U16(0).U16(64).U16(256).U16(4).U16(4).ToArray();
		}

		b.ExtraNames[256] = "Weight";
		b.ExtraNames[257] = "Light";
		b.ExtraNames[258] = "Regular";
		b.ExtraNames[259] = "SemiBold";
		b.ExtraNames[260] = "Bold";
		b.ExtraNames[261] = "Condensed Italic";

		// fvar: one axis, five instances (subfamily name ID, flags, wght).
		var fvar = new BeWriter().U16(1).U16(0).U16(16).U16(2).U16(1).U16(20).U16(5).U16(8);
		fvar.Tag("wght").U32(100 << 16).U32(400 << 16).U32(900 << 16).U16(0).U16(256);
		foreach ((int name, int wght) in new[] { (257, 300), (258, 400), (259, 600), (260, 700), (261, 400) })
		{
			fvar.U16(name).U16(0).U32(wght << 16);
		}

		b.ExtraTables["fvar"] = fvar.ToArray();

		// Glyph 1: a +1 tuple with private points {0, 2, 5}, dx {0, 100, 100}; a -1 tuple over all 8 points (4 + phantoms).
		byte[] glyph1 = new BeWriter().U16(2).U16(16)
			.U16(10).U16(0xA000).U16(0x4000)
			.U16(11).U16(0xA000).U16(0xC000)
			.U8(3).U8(0x02).U8(0).U8(2).U8(3).U8(0x02).U8(0).U8(100).U8(100).U8(0x82)
			.U8(0).U8(0x07).U8(0).U8(0).U8(0xCE).U8(0xCE).U8(0).U8(0xCE).U8(0).U8(0).U8(0x87)
			.Pad(2).ToArray();

		// Glyph 2: a +1 tuple over all 5 points (1 component + phantoms): the component's dx 50.
		byte[] glyph2 = new BeWriter().U16(1).U16(10)
			.U16(8).U16(0xA000).U16(0x4000)
			.U8(0).U8(0x04).U8(50).U8(0).U8(0).U8(0).U8(0).U8(0x84)
			.Pad(2).ToArray();

		int glyphCount = b.Glyphs.Count;
		int dataArray = 20 + (2 * (glyphCount + 1));
		var gvar = new BeWriter().U16(1).U16(0).U16(1).U16(0).U32(dataArray).U16(glyphCount).U16(0).U32(dataArray);
		gvar.U16(0).U16(0).U16(glyph1.Length / 2).U16((glyph1.Length + glyph2.Length) / 2);
		for (int g = 3; g < glyphCount; g++)
		{
			// Glyphs without variation data.
			gvar.U16((glyph1.Length + glyph2.Length) / 2);
		}

		gvar.Bytes(glyph1).Bytes(glyph2);
		b.ExtraTables["gvar"] = gvar.ToArray();
		return b.Build();
	}

	/// <summary>
	/// Builds a font with a wght (300, default 400, 700) and an opsz axis (12, default 12, 36), named
	/// <paramref name="family"/>, whose instance subfamilies put the weight first ("Light Display") while its STAT table
	/// orders the optical size first, with Regular elidable (as Segoe UI Variable). No glyph variations.
	/// </summary>
	public static byte[] BuildOptical(string family) => BuildOptical(family, italic: false);

	/// <summary>
	/// Builds the font of <see cref="BuildOptical(string)"/>; with <paramref name="italic"/> its STAT table has a third
	/// axis, ital, which the font does not vary, with the value "Italic" (as Sitka's italic file names its style).
	/// </summary>
	public static byte[] BuildOptical(string family, bool italic)
	{
		var b = new TestFontBuilder { FamilyName = family, UnitsPerEm = 1000 };
		b.Glyphs.Add(new TtGlyph { Advance = 500, Contours = { new TtPoint[] { new(100, 0), new(100, 700), new(400, 700), new(400, 0) } } });
		b.CharMap['A'] = 1;
		string[] strings = ["Weight", "Optical size", "Light", "Regular", "Semibold", "Bold", "Text", "Display", "Light Display", "Semibold Display", "Bold Display", "Light Text", "Italic"];
		for (int i = 0; i < strings.Length; i++)
		{
			b.ExtraNames[256 + i] = strings[i];
		}

		// fvar: wght, opsz; instances (subfamily name ID, wght, opsz).
		(int Name, int Wght, int Opsz)[] instances = [(264, 300, 36), (263, 400, 36), (265, 600, 36), (266, 700, 36), (262, 400, 12), (267, 300, 12)];
		var fvar = new BeWriter().U16(1).U16(0).U16(16).U16(2).U16(2).U16(20).U16(instances.Length).U16(12);
		fvar.Tag("wght").U32(300 << 16).U32(400 << 16).U32(700 << 16).U16(0).U16(256);
		fvar.Tag("opsz").U32(12 << 16).U32(12 << 16).U32(36 << 16).U16(0).U16(257);
		foreach ((int name, int wght, int opsz) in instances)
		{
			fvar.U16(name).U16(0).U32(wght << 16).U32(opsz << 16);
		}

		b.ExtraTables["fvar"] = fvar.ToArray();

		// STAT 1.1: design axes wght (ordering 1) and opsz (ordering 0); format 1 axis values.
		(int Axis, int Flags, int Name, int Value)[] values = [(0, 0, 258, 300), (0, 2, 259, 400), (0, 0, 260, 600), (0, 0, 261, 700), (1, 0, 262, 12), (1, 0, 263, 36)];
		if (italic)
		{
			values = [.. values, (2, 0, 268, 1)];
		}

		int axisCount = italic ? 3 : 2;
		var stat = new BeWriter().U16(1).U16(1).U16(8).U16(axisCount).U32(20).U16(values.Length).U32(20 + (8 * axisCount)).U16(259);
		stat.Tag("wght").U16(256).U16(1);
		stat.Tag("opsz").U16(257).U16(0);
		if (italic)
		{
			stat.Tag("ital").U16(268).U16(2);
		}

		for (int i = 0; i < values.Length; i++)
		{
			stat.U16((2 * values.Length) + (12 * i));
		}

		foreach ((int axis, int flags, int name, int value) in values)
		{
			stat.U16(1).U16(axis).U16(flags).U16(name).U32(value << 16);
		}

		b.ExtraTables["STAT"] = stat.ToArray();
		return b.Build();
	}

	/// <summary>The rectangle (100, 0)-(400, 700) as raw glyph data with <paramref name="program"/>.</summary>
	private static byte[] Rectangle(byte[] program)
		=> new BeWriter()
			.I16(1).I16(100).I16(0).I16(400).I16(700)
			.U16(3)
			.U16(program.Length).Bytes(program)
			.U8(1).U8(1).U8(1).U8(1)
			.I16(100).I16(0).I16(300).I16(0)
			.I16(0).I16(700).I16(0).I16(-700)
			.ToArray();
}
