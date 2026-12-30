// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Geometry;
using System.Drawing.Engine.Text.OpenType;
using System.Globalization;
using System.Numerics;
using System.Text;
using Xunit;

namespace System.Drawing.Engine.Tests.Text.OpenType;

/// <summary>Records path commands as text, e.g. "M0,0 L10,0 Q... Z".</summary>
internal sealed class RecordingSink : IPathSink
{
	private readonly StringBuilder text = new();

	public int Moves { get; private set; }

	public int Lines { get; private set; }

	public int Quads { get; private set; }

	public int Cubics { get; private set; }

	public int Closes { get; private set; }

	public override string ToString() => this.text.ToString().Trim();

	public void MoveTo(PointF point)
	{
		this.Moves++;
		this.Append("M", point);
	}

	public void LineTo(PointF point)
	{
		this.Lines++;
		this.Append("L", point);
	}

	public void QuadraticTo(PointF control, PointF end)
	{
		this.Quads++;
		this.Append("Q", control, end);
	}

	public void CubicTo(PointF control1, PointF control2, PointF end)
	{
		this.Cubics++;
		this.Append("C", control1, control2, end);
	}

	public void Close()
	{
		this.Closes++;
		this.text.Append("Z ");
	}

	private void Append(string verb, params PointF[] points)
	{
		this.text.Append(verb);
		this.text.Append(string.Join(" ", points.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.X:0.##},{p.Y:0.##}"))));
		this.text.Append(' ');
	}
}

public class TrueTypeTests
{
	internal static TestFontBuilder Basic()
	{
		var b = new TestFontBuilder();

		// 1: a square (all on-curve).
		var square = new TtGlyph { Advance = 600 };
		square.Contours.Add([new(100, 0), new(500, 0), new(500, 400), new(100, 400)]);
		b.AddGlyph(square);

		// 2: a "circle" of four off-curve points only (implied on-curve midpoints, start at a midpoint).
		var circle = new TtGlyph { Advance = 700 };
		circle.Contours.Add([new(300, 0, false), new(600, 300, false), new(300, 600, false), new(0, 300, false)]);
		b.AddGlyph(circle);

		// 3: a contour that starts off-curve and ends on-curve.
		var offStart = new TtGlyph { Advance = 500 };
		offStart.Contours.Add([new(200, 400, false), new(400, 0), new(0, 0)]);
		b.AddGlyph(offStart);

		// 4: composite: square + square moved and scaled.
		var composite = new TtGlyph { Advance = 900 };
		composite.Components.Add(new TtComponent(1, 0, 0));
		composite.Components.Add(new TtComponent(1, 1000, -50, Scale: [0.5F]));
		b.AddGlyph(composite);

		// 5: composite with point matching: circle's point 1 (600,300) onto square's point 2 (500,400).
		var matched = new TtGlyph { Advance = 900 };
		matched.Components.Add(new TtComponent(1, 0, 0));
		matched.Components.Add(new TtComponent(2, 2, 1, PointMatching: true));
		b.AddGlyph(matched);

		// 6: a composite referencing itself (malformed).
		var loop = new TtGlyph { Advance = 500 };
		loop.Components.Add(new TtComponent(6, 0, 0));
		b.AddGlyph(loop);

		// 7: composite with a 2x2 transform (rotate 90 degrees).
		var rotated = new TtGlyph { Advance = 500 };
		rotated.Components.Add(new TtComponent(1, 0, 0, Scale: [0, 1, -1, 0]));
		b.AddGlyph(rotated);

		// 8: empty glyph (space).
		b.AddGlyph(new TtGlyph { Advance = 250, Name = "space" });

		b.CharMap['A'] = 1;
		b.CharMap['O'] = 2;
		b.CharMap['D'] = 3;
		b.CharMap['C'] = 4;
		b.CharMap['M'] = 5;
		b.CharMap['L'] = 6;
		b.CharMap['R'] = 7;
		b.CharMap[' '] = 8;
		b.CharMap[0x1F600] = 2;
		b.Glyphs[1].Name = "square";
		return b;
	}

	private static OpenTypeFace Face(TestFontBuilder b) => FontFile.Load(b.Build()).GetFace(0);

	private static string Outline(OpenTypeFace face, int glyph)
	{
		var sink = new RecordingSink();
		face.DecomposeGlyph(glyph, sink, Matrix3x2.Identity);
		return sink.ToString();
	}

	[Fact]
	public void SimpleGlyphIsEmittedWithLines()
	{
		Assert.Equal("M100,0 L500,0 L500,400 L100,400 Z", Outline(Face(Basic()), 1));
	}

	[Fact]
	public void AllOffCurveContourUsesImpliedMidpoints()
	{
		string path = Outline(Face(Basic()), 2);
		Assert.Equal("M150,150 Q300,0 450,150 Q600,300 450,450 Q300,600 150,450 Q0,300 150,150 Z", path);
	}

	[Fact]
	public void ContourStartingOffCurveStartsAtLastOnCurvePoint()
	{
		Assert.Equal("M0,0 Q200,400 400,0 Z", Outline(Face(Basic()), 3));
	}

	[Fact]
	public void CompositeAppliesOffsetAndScale()
	{
		OpenTypeFace face = Face(Basic());
		Assert.Equal("M100,0 L500,0 L500,400 L100,400 Z M1050,-50 L1250,-50 L1250,150 L1050,150 Z", Outline(face, 4));
		Assert.True(face.Glyf!.IsComposite(4));
	}

	[Fact]
	public void CompositePointMatchingAlignsPoints()
	{
		// Square point 2 is (500,400); circle point 1 is (600,300): the circle moves by (-100, +100).
		string path = Outline(Face(Basic()), 5);
		Assert.StartsWith("M100,0 L500,0 L500,400 L100,400 Z M50,250 Q200,100 350,250", path, StringComparison.Ordinal);
	}

	[Fact]
	public void TwoByTwoTransformRotates()
	{
		Assert.Equal("M0,100 L0,500 L-400,500 L-400,100 Z", Outline(Face(Basic()), 7));
	}

	[Fact]
	public void RecursiveCompositeIsRejectedAndRendersEmpty()
	{
		OpenTypeFace face = Face(Basic());
		Assert.Throws<InvalidDataException>(() => face.LoadGlyphOutline(6));
		Assert.True(face.GetGlyphOutline(6).IsEmpty);
		Assert.False(face.DecomposeGlyph(6, new RecordingSink(), Matrix3x2.Identity));
	}

	[Fact]
	public void DeepCompositeChainIsLimited()
	{
		TestFontBuilder b = Basic();
		int previous = 1;
		for (int i = 0; i < FontLimits.MaxCompositeDepth + 4; i++)
		{
			var g = new TtGlyph();
			g.Components.Add(new TtComponent(previous, 1, 0));
			previous = b.AddGlyph(g);
		}

		OpenTypeFace face = Face(b);
		Assert.False(face.GetGlyphOutline(previous - 6).IsEmpty);
		Assert.Throws<InvalidDataException>(() => face.LoadGlyphOutline(previous));
	}

	[Fact]
	public void EmptyGlyphHasNoOutline()
	{
		OpenTypeFace face = Face(Basic());
		Assert.True(face.GetGlyphOutline(8).IsEmpty);
		Assert.Equal(250, face.GetAdvanceWidth(8));
		Assert.Equal("space", face.GetGlyphName(8));
		Assert.Equal("square", face.GetGlyphName(1));
		Assert.Equal(".notdef", face.GetGlyphName(0));
	}

	[Fact]
	public void CharacterMappingUsesFormat4AndFormat12()
	{
		OpenTypeFace face = Face(Basic());
		Assert.Equal(1, face.GetGlyphIndex('A'));
		Assert.Equal(8, face.GetGlyphIndex(' '));
		Assert.Equal(0, face.GetGlyphIndex('Z'));
		Assert.Equal(2, face.GetGlyphIndex(0x1F600));
		Assert.Equal(12, face.Cmap.Preferred!.Format);
	}

	[Fact]
	public void SymbolFontMapsThroughF000()
	{
		var b = new TestFontBuilder { SymbolCmap = true };
		var g = new TtGlyph();
		g.Contours.Add([new(0, 0), new(10, 0), new(10, 10)]);
		b.AddGlyph(g);
		b.CharMap[0xF041] = 1;
		OpenTypeFace face = Face(b);
		Assert.True(face.IsSymbol);
		Assert.Equal(1, face.GetGlyphIndex('A'));
		Assert.Equal(1, face.GetGlyphIndex(0xF041));
		Assert.Equal(0, face.GetGlyphIndex('B'));
	}

	[Fact]
	public void HorizontalMetricsRepeatTheLastAdvance()
	{
		TestFontBuilder b = Basic();
		b.NumberOfHMetrics = 3;
		b.Glyphs[4].Lsb = 77;
		OpenTypeFace face = Face(b);
		Assert.Equal(700, face.GetAdvanceWidth(2));
		Assert.Equal(700, face.GetAdvanceWidth(5));
		Assert.Equal(100, face.GetLeftSideBearing(1));
		Assert.Equal(77, face.GetLeftSideBearing(4));
		Assert.Equal(0, face.GetAdvanceWidth(1000));
	}

	[Fact]
	public void LongLocaFormatWorks()
	{
		TestFontBuilder b = Basic();
		b.LongLoca = true;
		Assert.Equal("M100,0 L500,0 L500,400 L100,400 Z", Outline(Face(b), 1));
	}

	[Fact]
	public void NumGlyphsIsNotTrusted()
	{
		byte[] font = Basic().Build();
		OpenTypeFace original = FontFile.Load(font).GetFace(0);
		TableRecord maxp = original.Directory.Tables.First(t => t.Tag == Tags.Maxp);
		font[maxp.Offset + 4] = 0xFF;
		font[maxp.Offset + 5] = 0xFF;
		OpenTypeFace face = FontFile.Load(font).GetFace(0);
		Assert.Equal(original.GlyphCount, face.GlyphCount);
		Assert.True(face.GetGlyphOutline(5000).IsEmpty);
	}

	[Fact]
	public void TransformScalesToPixels()
	{
		OpenTypeFace face = Face(Basic());
		var sink = new RecordingSink();
		face.DecomposeGlyph(1, sink, face.GetScaleTransform(10, new PointF(5, 20)));
		Assert.Equal("M6,20 L10,20 L10,16 L6,16 Z", sink.ToString());
	}

	[Fact]
	public void NamesAndStyleAreRead()
	{
		TestFontBuilder b = Basic();
		b.FamilyName = "Builder Sans";
		b.SubfamilyName = "Bold";
		b.Weight = 700;
		b.FsSelection = 0x20;
		b.TypographicFamilyName = "Builder";
		b.LocalizedFamilyNames[0x407] = "Baukasten Sans";
		OpenTypeFace face = Face(b);
		Assert.Equal("Builder Sans", face.FamilyName);
		Assert.Equal("Bold", face.SubfamilyName);
		Assert.Equal("Builder Sans Bold", face.FullName);
		Assert.Equal("Builder", face.TypographicFamilyName);
		Assert.Equal("Baukasten Sans", face.Names.GetName(NameIds.FamilyName, 0x407));
		Assert.Equal("Baukasten Sans", face.Names.GetName(NameIds.FamilyName, 0x807));
		Assert.Equal("Builder Sans", face.Names.GetName(NameIds.FamilyName, 0x40C));
		Assert.Contains("Baukasten Sans", face.Names.GetAllNames(NameIds.FamilyName));
		Assert.True(face.IsBold);
		Assert.False(face.IsItalic);
		Assert.Equal(700, face.Weight);
	}

	[Fact]
	public void MissingRequiredTableIsInvalid()
	{
		TestFontBuilder b = Basic();
		b.OmitTables.Add("hhea");
		Assert.Throws<InvalidDataException>(() => Face(b));
	}

	[Fact]
	public void MissingOptionalTablesAreTolerated()
	{
		TestFontBuilder b = Basic();
		b.OmitTables.Add("name");
		b.OmitTables.Add("post");
		b.IncludeOs2 = false;
		OpenTypeFace face = Face(b);
		Assert.Equal(string.Empty, face.FamilyName);
		Assert.Null(face.Os2);
		Assert.Equal(800, face.Metrics.CellAscent);
		Assert.Equal(200, face.Metrics.CellDescent);
	}

	[Fact]
	public void ChecksumMismatchesAreReportedButTolerated()
	{
		byte[] font = Basic().Build();
		OpenTypeFace original = FontFile.Load(font).GetFace(0);
		Assert.Empty(original.Directory.FindChecksumMismatches(font));
		TableRecord post = original.Directory.Tables.First(t => t.Tag == Tags.Post);
		font[post.Offset + 4] ^= 0x55;
		OpenTypeFace face = FontFile.Load(font).GetFace(0);
		Assert.Contains(Tags.Post, face.Directory.FindChecksumMismatches(font));
	}

	[Fact]
	public void Type1InSfntIsNotSupported()
	{
		byte[] font = Basic().Build();
		font[0] = (byte)'t';
		font[1] = (byte)'y';
		font[2] = (byte)'p';
		font[3] = (byte)'1';
		Assert.Throws<NotSupportedException>(() => FontFile.Load(font));
	}

	[SkippableFact]
	public void CollectionsExposeEveryFace()
	{
		string? path = TestFonts.Find("wqy-zenhei.ttc");
		if (path is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		FontFile file = FontFile.Load(path);
		Assert.Equal(FontContainer.Collection, file.Container);
		Assert.True(file.FaceCount >= 2);
		Assert.NotEqual(file.GetFace(0).FamilyName, file.GetFace(1).FamilyName);
		Assert.Same(file.GetFace(1), file.GetFace(1));
		Assert.Throws<ArgumentOutOfRangeException>(() => file.GetFace(file.FaceCount));
	}

	[Fact]
	public void StandardMacGlyphNamesHave258Entries()
	{
		Assert.Equal(258, PostTable.StandardNames.Length);
		Assert.Equal("A", PostTable.StandardNames[36]);
		Assert.Equal("dcroat", PostTable.StandardNames[257]);
	}

	[SkippableFact]
	public void RealFontAdvancesAndNames()
	{
		OpenTypeFace? face = TestFonts.Load("DejaVuSans.ttf");
		if (face is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		Assert.Equal(2048, face.UnitsPerEm);
		int a = face.GetGlyphIndex('A');
		Assert.Equal("A", face.GetGlyphName(a));
		Assert.Equal(1401, face.GetAdvanceWidth(a));
		Assert.Equal(651, face.GetAdvanceWidth(face.GetGlyphIndex(' ')));
		Assert.Equal("DejaVu Sans", face.FamilyName);
		GlyphOutline o = face.GetGlyphOutline(face.GetGlyphIndex('o'));
		Assert.True(o.Verbs.ToArray().Count(v => v == OutlineVerb.QuadraticTo) > 4);
	}
}
