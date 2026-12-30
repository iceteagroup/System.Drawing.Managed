// Copyright (c) Ice Tea Group LLC.

using System.Diagnostics;
using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.OpenType.Hinting;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Text.OpenType;

/// <summary>
/// The TrueType bytecode interpreter: advances checked against the <c>hdmx</c> tables the font vendors computed with
/// their rasterizer, determinism, limits and concurrency.
/// </summary>
public class HintingTests
{
	private readonly ITestOutputHelper output;

	public HintingTests(ITestOutputHelper output)
	{
		this.output = output;
	}

	/// <summary>Returns a font of the repository's Resources folder (the embedded Liberation Sans faces).</summary>
	internal static string? RepositoryFont(string name)
	{
		string? dir = AppContext.BaseDirectory;
		while (dir is not null)
		{
			string candidate = Path.Combine(dir, "Resources", name);
			if (File.Exists(candidate))
			{
				return candidate;
			}

			dir = Path.GetDirectoryName(dir);
		}

		return null;
	}

	internal static OpenTypeFace? LoadRepositoryFont(string name)
	{
		string? path = RepositoryFont(name);
		return path is null ? null : FontFile.Load(path).GetFace(0);
	}

	/// <summary>
	/// Returns an installed Arial file (Windows fonts folder, or the Microsoft core fonts on Linux) by its Windows file
	/// name, or null: the repository does not ship Arial, and Liberation Sans has no <c>hdmx</c> table.
	/// </summary>
	internal static OpenTypeFace? LoadInstalledArial(string windowsName, string coreFontsName)
	{
		string windows = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), windowsName);
		string? path = Environment.GetFolderPath(Environment.SpecialFolder.Fonts).Length > 0 && File.Exists(windows)
			? windows
			: TestFonts.Find(windowsName) ?? TestFonts.Find(coreFontsName);
		return path is null ? null : FontFile.Load(path).GetFace(0);
	}

	/// <summary>Parses <c>hdmx</c>: (ppem, widths per glyph).</summary>
	internal static List<(int Ppem, byte[] Widths)> ReadHdmx(OpenTypeFace face)
	{
		var result = new List<(int, byte[])>();
		ReadOnlySpan<byte> d = face.GetTable(0x68646D78);
		if (d.Length < 8)
		{
			return result;
		}

		int count = BigEndian.I16(d, 2);
		int recordSize = BigEndian.I32(d, 4);
		for (int i = 0; i < count; i++)
		{
			int at = 8 + (i * recordSize);
			if (at + 2 + face.GlyphCount > d.Length)
			{
				break;
			}

			result.Add((d[at], d.Slice(at + 2, face.GlyphCount).ToArray()));
		}

		return result;
	}

	/// <summary>
	/// Hinted advances equal the vendor's <c>hdmx</c> widths. Runs where Arial is installed (Windows, or Linux with the
	/// Microsoft core fonts): no font of the repository or of the Linux test machines has an <c>hdmx</c> table.
	/// </summary>
	[SkippableTheory]
	[InlineData("arial.ttf", "Arial.ttf", 0.99)]
	[InlineData("arialbd.ttf", "Arial_Bold.ttf", 0.99)]
	[InlineData("arialn.ttf", "arialn.ttf", 0.99)]
	public void AdvancesMatchHdmx(string file, string coreFontsFile, double minimum)
	{
		OpenTypeFace? face = LoadInstalledArial(file, coreFontsFile);
		if (face is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		long total = 0, equal = 0;
		var sw = Stopwatch.StartNew();
		var misses = new List<string>();
		foreach ((int ppem, byte[] widths) in ReadHdmx(face))
		{
			int sizeEqual = 0;
			for (int g = 0; g < face.GlyphCount; g++)
			{
				GlyphOutline outline = HintingFace.GetGridFittedOutline(face, g, ppem, HintingMode.Monochrome);
				total++;
				if (outline.HintedAdvance == widths[g])
				{
					equal++;
					sizeEqual++;
				}
				else if (misses.Count < 60)
				{
					misses.Add($"ppem {ppem} glyph {g}: {outline.HintedAdvance} vs {widths[g]} linear {face.GetAdvanceWidth(g) * ppem / (double)face.UnitsPerEm:F2} composite {face.Glyf!.IsComposite(g)} name {face.GetGlyphName(g)}");
				}
			}

			this.output.WriteLine($"ppem {ppem}: {sizeEqual}/{face.GlyphCount}");
		}

		this.output.WriteLine($"{file}: {equal}/{total} advances equal ({sw.Elapsed.TotalMilliseconds / Math.Max(1, total) * 1000:F1} us/glyph), failed {HintingFace.FailedGlyphs}");
		foreach (string m in misses)
		{
			this.output.WriteLine(m);
		}

		Assert.True(total == 0 || equal >= total * minimum, $"{equal}/{total}");
	}

	/// <summary>Every glyph of the installed instructed fonts hints without failing (or fails cleanly) and quickly.</summary>
	[SkippableTheory]
	[InlineData("LiberationSans-Regular.ttf")]
	[InlineData("LiberationSerif-Bold.ttf")]
	[InlineData("DejaVuSans.ttf")]
	[InlineData("Caladea-Regular.ttf")]
	[InlineData("Carlito-Italic.ttf")]
	[InlineData("JetBrainsMono-Regular.ttf")]
	[InlineData("FreeSerif.ttf")]
	[InlineData("opens___.ttf")]
	public void InstalledFontsHint(string file)
	{
		OpenTypeFace? face = TestFonts.Load(file);
		if (face is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		long failedBefore = HintingFace.FailedGlyphs;
		int count = Math.Min(face.GlyphCount, 600);
		var sw = Stopwatch.StartNew();
		int hinted = 0;
		foreach (float ppem in new[] { 9F, 13F, 16F })
		{
			foreach (HintingMode mode in new[] { HintingMode.Monochrome, HintingMode.Grayscale })
			{
				for (int g = 0; g < count; g++)
				{
					GlyphOutline outline = HintingFace.GetGridFittedOutline(face, g, ppem, mode);
					Assert.True(float.IsFinite(outline.HintedAdvance));
					hinted++;
				}
			}
		}

		long failed = HintingFace.FailedGlyphs - failedBefore;
		this.output.WriteLine($"{file}: {hinted} glyphs in {sw.ElapsedMilliseconds} ms ({sw.Elapsed.TotalMilliseconds * 1000 / hinted:F1} us/glyph), {failed} failed");
		Assert.True(failed <= hinted / 100, $"{failed} of {hinted} glyphs failed");
	}

	/// <summary>A glyph's hinted outline depends only on (glyph, size, mode), never on what was hinted before.</summary>
	[Fact]
	public void GlyphProgramsStartFromTheControlValueProgramState()
	{
		// Glyph 1 shifts point 2 by storage[0], then writes storage[0] + 64: hinted twice, it must not move further.
		byte[] program = [0xB0, 0x00, 0x43, 0x20, 0xB0, 0x02, 0x23, 0x38, 0xB0, 0x40, 0x60, 0xB0, 0x00, 0x23, 0x42];
		OpenTypeFace face = BuildFace(fpgm: [], prep: [], glyphProgram: program);
		GlyphOutline first = HintingFace.GetGridFittedOutline(face, 1, 20, HintingMode.Monochrome);
		GlyphOutline second = HintingFace.GetGridFittedOutline(face, 1, 20, HintingMode.Monochrome);
		Assert.Equal(Points(first), Points(second));
		Assert.Equal(0, face.Hinting!.GetSize(20, HintingMode.Monochrome).Storage[0]);
	}

	/// <summary>The stack limit is the face's own (maxp + slack), whatever face the thread's interpreter ran before.</summary>
	[Fact]
	public void StackLimitDoesNotDependOnEarlierFaces()
	{
		// 330 pushes: over this face's limit (64 + 256), under the array a large-stack face leaves behind.
		byte[] program = [0x40, 0xFF, .. new byte[255], 0x40, 0x4B, .. new byte[75], 0x22];
		OpenTypeFace face = BuildFace([], [], program);
		GlyphOutline before = HintingFace.GetGridFittedOutline(face, 1, 16, HintingMode.Monochrome);
		var big = new TestFontBuilder();
		big.ExtraTables["maxp"] = new BeWriter().U32(0x00010000).U16(1).U16(256).U16(16).U16(256).U16(16).U16(2)
			.U16(0).U16(0).U16(0).U16(0).U16(4000).U16(0).U16(0).U16(0).ToArray();
		_ = HintingFace.GetGridFittedOutline(FontFile.Load(big.Build()).GetFace(0), 0, 16, HintingMode.Monochrome);
		GlyphOutline after = HintingFace.GetGridFittedOutline(face, 1, 16, HintingMode.Monochrome);
		Assert.Equal(Points(Unhinted(face, 1, 16)), Points(before));
		Assert.Equal(Points(before), Points(after));
	}

	/// <summary>Hostile programs end within the limits and the glyph is drawn unhinted; nothing throws.</summary>
	[Theory]
	[InlineData("endless jump", "", "B8FFFD1C")]
	[InlineData("endless push", "", "B001B8FFFB1C")]
	[InlineData("recursion", "B0002CB0002B2D", "B0002B")]
	[InlineData("huge loopcall", "B0002C2D", "B87530B875306300B0002A")]
	[InlineData("fdef without endf", "B0002C", "")]
	[InlineData("if without eif", "", "B00058")]
	[InlineData("jump out of program", "", "B87FFF1C")]
	[InlineData("division by zero", "", "B001B00062")]
	[InlineData("undefined function", "", "B0052B")]
	[InlineData("invalid opcode", "", "28")]
	[InlineData("truncated push", "", "B8FF")]
	[InlineData("bad zone pointer", "", "B00513")]
	[InlineData("stack underflow", "", "21")]
	public void HostileControlValueProgramsFailCleanly(string name, string fpgm, string prep)
	{
		OpenTypeFace face = BuildFace(Convert.FromHexString(fpgm), Convert.FromHexString(prep), glyphProgram: [0xB0, 0x02, 0x2F]);
		var sw = Stopwatch.StartNew();
		GlyphOutline hinted = HintingFace.GetGridFittedOutline(face, 1, 16, HintingMode.Monochrome);
		this.output.WriteLine($"{name}: {sw.ElapsedMilliseconds} ms");
		Assert.False(face.Hinting!.GetSize(16, HintingMode.Monochrome).Usable);
		Assert.True(sw.ElapsedMilliseconds < 5000, name);
		Assert.Equal(Points(Unhinted(face, 1, 16)), Points(hinted));
	}

	[Theory]
	[InlineData("point out of range", "B0632F")]
	[InlineData("huge loop", "B8FFFF17B00038")]
	[InlineData("shift endless", "B87FFFB00A6317B00238")]
	[InlineData("fdef in glyph", "B0002C2D")]
	[InlineData("moved too far", "B87FFFB0023823B8400038")]
	[InlineData("contour out of range", "B00934")]
	public void HostileGlyphProgramsFailCleanly(string name, string program)
	{
		OpenTypeFace face = BuildFace([], [], Convert.FromHexString(program));
		var sw = Stopwatch.StartNew();
		GlyphOutline hinted = HintingFace.GetGridFittedOutline(face, 1, 16, HintingMode.Monochrome);
		this.output.WriteLine($"{name}: {sw.ElapsedMilliseconds} ms");
		Assert.True(face.Hinting!.GetSize(16, HintingMode.Monochrome).Usable);
		Assert.True(sw.ElapsedMilliseconds < 5000, name);
		Assert.Equal(Points(Unhinted(face, 1, 16)), Points(hinted));
	}

	/// <summary>A working glyph program: MDAP[r] rounds point 2 (500.3 font units at 16 ppem) to the grid.</summary>
	[Fact]
	public void SimpleGlyphProgramRoundsAPoint()
	{
		OpenTypeFace face = BuildFace([], [], [0xB0, 0x02, 0x2F, 0x00, 0xB0, 0x02, 0x2F]);
		GlyphOutline hinted = HintingFace.GetGridFittedOutline(face, 1, 15, HintingMode.Monochrome);

		// Point 2 is (510, 410) font units = (7.65, 6.15) px at 15 ppem: rounded to (8, 6).
		Assert.Contains(new PointF(8, -6), Points(hinted));
		Assert.Equal(9, hinted.HintedAdvance);
	}

	/// <summary>
	/// SHZ[a] pops its zone number (TrueType instruction set, SHZ: "Pops e: zone number") and shifts that zone, not
	/// zp2, by the distance the reference point moved.
	/// </summary>
	[Fact]
	public void ShiftZonePopsItsZoneArgument()
	{
		// MDAP[r] rounds point 2 along x (7.65 px at 15 ppem to 8) and makes it rp1; SHZ[1] then shifts a zone by
		// the distance rp1 moved.
		byte[] roundPoint2 = [0xB0, 0x02, 0x2F];
		GlyphOutline rounded = HintingFace.GetGridFittedOutline(BuildFace([], [], roundPoint2), 1, 15, HintingMode.Monochrome);

		// Zone 0 (twilight): the glyph outline is unchanged. Shifting zp2 (the glyph zone) instead would move it.
		GlyphOutline twilight = HintingFace.GetGridFittedOutline(BuildFace([], [], [.. roundPoint2, 0xB0, 0x00, 0x37]), 1, 15, HintingMode.Monochrome);
		Assert.Equal(Points(rounded), Points(twilight));

		// Zone 1 (glyph), with point 0 below it on the stack. SHZ must pop only the zone: SVTCA[y] MDAP[r] then rounds
		// point 0 along y (already on the grid). Had SHZ left the zone number, MDAP[r] would round point 1 (6.15 px).
		GlyphOutline glyph = HintingFace.GetGridFittedOutline(BuildFace([], [], [.. roundPoint2, 0xB1, 0x00, 0x01, 0x37, 0x00, 0x2F]), 1, 15, HintingMode.Monochrome);
		PointF[] before = Points(rounded);
		PointF[] after = Points(glyph);
		Assert.Equal(before.Length, after.Length);
		var shifts = new HashSet<float>();
		for (int i = 0; i < before.Length; i++)
		{
			Assert.Equal(before[i].Y, after[i].Y);
			shifts.Add(after[i].X - before[i].X);
		}

		// rp1 (point 2) stays, every other point moves by the distance rp1 moved.
		Assert.Contains(0f, shifts);
		Assert.Equal(2, shifts.Count);
		Assert.True(shifts.Max() > 0f);
	}

	/// <summary>
	/// The hinted outlines of "ag" are the same on a face that hinted nothing before and on one that first hinted other
	/// glyphs (at the same and other sizes, in both modes): hinting never depends on glyph order.
	/// </summary>
	[SkippableTheory]
	[InlineData("Arial.ttf", false)]
	[InlineData("ArialBold.ttf", false)]
	[InlineData("LiberationSans-Regular.ttf", true)]
	[InlineData("DejaVuSans.ttf", true)]
	public void HintedOutlinesDoNotDependOnGlyphOrder(string file, bool installed)
	{
		string? path = installed ? TestFonts.Find(file) : RepositoryFont(file);
		if (path is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		float[] sizes = [9, 12, 16, 27];
		HintingMode[] modes = [HintingMode.Monochrome, HintingMode.Grayscale];
		OpenTypeFace fresh = FontFile.Load(path).GetFace(0);
		int[] ag = [fresh.GetGlyphIndex('a'), fresh.GetGlyphIndex('g')];
		Assert.All(ag, g => Assert.NotEqual(0, g));

		// Fresh state: "ag" is the first text hinted at each size and mode of this face.
		var expected = new Dictionary<(float, HintingMode), string>();
		foreach (float size in sizes)
		{
			foreach (HintingMode mode in modes)
			{
				expected[(size, mode)] = string.Join("/", ag.Select(g => Describe(HintingFace.GetGridFittedOutline(fresh, g, size, mode))));
			}
		}

		// Used state: another face of the same file hints other glyphs first, then "ag", in reverse size order.
		OpenTypeFace used = FontFile.Load(path).GetFace(0);
		int[] others = "WMHO@%&Qqyjf0123456789".Select(c => used.GetGlyphIndex(c)).Where(g => g != 0).ToArray();
		foreach (float size in Enumerable.Reverse(sizes))
		{
			foreach (HintingMode mode in Enumerable.Reverse(modes))
			{
				foreach (int g in others)
				{
					_ = HintingFace.GetGridFittedOutline(used, g, size, mode);
					_ = HintingFace.GetGridFittedOutline(used, g, size + 1, mode);
				}

				string actual = string.Join("/", ag.Select(g => Describe(HintingFace.GetGridFittedOutline(used, g, size, mode))));
				Assert.Equal(expected[(size, mode)], actual);

				// And "ga": the order inside the text does not matter either.
				string reversed = string.Join("/", Enumerable.Reverse(Enumerable.Reverse(ag).Select(g => Describe(HintingFace.GetGridFittedOutline(used, g, size, mode))).ToArray()));
				Assert.Equal(expected[(size, mode)], reversed);
			}
		}
	}

	/// <summary>Many threads hint the same face at once: every result equals the single-threaded one.</summary>
	[SkippableFact]
	public void ConcurrentHintingIsDeterministic()
	{
		OpenTypeFace? face = LoadRepositoryFont("LiberationSans-Regular.ttf");
		if (face is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		int[] glyphs = Enumerable.Range(0, 140).Select(i => (i * 7) % face.GlyphCount).ToArray();
		float[] sizes = [9, 11, 13, 16, 27];
		HintingMode[] modes = [HintingMode.Monochrome, HintingMode.Grayscale];
		var reference = new Dictionary<(int, float, HintingMode), string>();
		OpenTypeFace referenceFace = FontFile.Load(RepositoryFont("LiberationSans-Regular.ttf")!).GetFace(0);
		foreach (float size in sizes)
		{
			foreach (HintingMode mode in modes)
			{
				foreach (int g in glyphs)
				{
					reference[(g, size, mode)] = Describe(HintingFace.GetGridFittedOutline(referenceFace, g, size, mode));
				}
			}
		}

		int mismatches = 0;
		Parallel.For(0, 16, new ParallelOptions { MaxDegreeOfParallelism = 16 }, t =>
		{
			var random = new Random(t);
			for (int i = 0; i < 400; i++)
			{
				int g = glyphs[random.Next(glyphs.Length)];
				float size = sizes[random.Next(sizes.Length)];
				HintingMode mode = modes[random.Next(modes.Length)];
				if (Describe(HintingFace.GetGridFittedOutline(face, g, size, mode)) != reference[(g, size, mode)])
				{
					Interlocked.Increment(ref mismatches);
				}
			}
		});

		Assert.Equal(0, mismatches);
	}

	/// <summary>Mutated instructed fonts: hinting never throws and never hangs.</summary>
	[SkippableTheory]
	[InlineData("LiberationSans-Regular.ttf", 120)]
	[InlineData("LiberationSans-BoldItalic.ttf", 120)]
	[InlineData("DejaVuSans.ttf", 80)]
	[InlineData("Caladea-Regular.ttf", 120)]
	[InlineData("JetBrainsMono-Regular.ttf", 80)]
	public void MutatedFontsHintWithoutThrowing(string file, int mutations)
	{
		string? path = RepositoryFont(file) ?? TestFonts.Find(file);
		if (path is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		byte[] original = File.ReadAllBytes(path);
		OpenTypeFace reference = FontFile.Load(original).GetFace(0);
		var ranges = new List<(int Offset, int Length)>();
		foreach (uint tag in new[] { Tags.Fpgm, Tags.Prep, Tags.Cvt, Tags.Glyf, Tags.Maxp })
		{
			if (reference.Directory.TryGet(tag, out TableRecord r) && r.Length > 0)
			{
				ranges.Add((r.Offset, tag == Tags.Glyf ? Math.Min(r.Length, 20000) : r.Length));
			}
		}

		var random = new Random(file.Length * 31);
		long slowest = 0;
		int rejected = 0;
		int[] glyphs = Enumerable.Range(0, 40).Concat("AOVgéß".Select(c => reference.GetGlyphIndex(c))).ToArray();
		for (int i = 0; i < mutations; i++)
		{
			byte[] data = (byte[])original.Clone();
			int edits = 1 + random.Next(8);
			for (int e = 0; e < edits; e++)
			{
				(int offset, int length) = ranges[random.Next(ranges.Count)];
				int at = offset + random.Next(length);
				data[at] = random.Next(3) switch
				{
					0 => (byte)random.Next(256),
					1 => (byte)(data[at] ^ (1 << random.Next(8))),
					_ => (byte)(random.Next(2) == 0 ? 0xFF : 0x00),
				};
			}

			OpenTypeFace face;
			try
			{
				face = FontFile.Load(data).GetFace(0);
			}
			catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
			{
				rejected++;
				continue;
			}

			var sw = Stopwatch.StartNew();
			foreach (float size in new[] { 9F, 13.333333F, 20F })
			{
				foreach (HintingMode mode in new[] { HintingMode.Monochrome, HintingMode.Grayscale })
				{
					foreach (int g in glyphs)
					{
						_ = HintingFace.GetGridFittedOutline(face, g, size, mode);
					}
				}
			}

			slowest = Math.Max(slowest, sw.ElapsedMilliseconds);
		}

		this.output.WriteLine($"{file}: {mutations} mutations, {rejected} rejected at load, slowest {slowest} ms");
		Assert.True(slowest < 20000);
	}

	internal static string Describe(GlyphOutline outline)
		=> $"{outline.HintedAdvance}|{outline.Dropout}|" + string.Join(';', Points(outline).Select(p => $"{p.X:R},{p.Y:R}"));

	private static PointF[] Points(GlyphOutline outline) => outline.Points.ToArray();

	private static GlyphOutline Unhinted(OpenTypeFace face, int glyph, float ppem)
		=> face.GetGlyphOutline(glyph).Transform(face.GetScaleTransform(ppem, PointF.Empty));

	/// <summary>
	/// Builds a font whose glyph 1 is a square (100,0)-(510,410) with <paramref name="glyphProgram"/> as its
	/// instructions, with the given font and control value programs, 4 control values and room for 16 functions,
	/// 8 storage locations and 4 twilight points.
	/// </summary>
	private static OpenTypeFace BuildFace(byte[] fpgm, byte[] prep, byte[] glyphProgram)
	{
		var b = new TestFontBuilder();
		var raw = new BeWriter()
			.I16(1).I16(100).I16(0).I16(510).I16(410)
			.U16(3)
			.U16(glyphProgram.Length).Bytes(glyphProgram)
			.U8(1).U8(1).U8(1).U8(1)
			.I16(100).I16(410).I16(0).I16(-410)
			.I16(0).I16(0).I16(410).I16(0);
		b.AddGlyph(new TtGlyph { Advance = 600, Lsb = 100, RawData = raw.ToArray() });
		if (fpgm.Length > 0)
		{
			b.ExtraTables["fpgm"] = fpgm;
		}

		if (prep.Length > 0)
		{
			b.ExtraTables["prep"] = prep;
		}

		b.ExtraTables["cvt "] = new BeWriter().I16(0).I16(100).I16(200).I16(-50).ToArray();
		b.ExtraTables["maxp"] = new BeWriter().U32(0x00010000).U16(b.Glyphs.Count).U16(256).U16(16).U16(256).U16(16).U16(2)
			.U16(4).U16(8).U16(16).U16(0).U16(64).U16(256).U16(4).U16(4).ToArray();
		return FontFile.Load(b.Build()).GetFace(0);
	}
}
