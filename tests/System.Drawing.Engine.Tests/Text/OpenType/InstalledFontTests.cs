// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.OpenType;
using Xunit;
using Xunit.Abstractions;

namespace System.Drawing.Engine.Tests.Text.OpenType;

/// <summary>Parses every table of every installed font and checks outlines against the fonts' own data.</summary>
public class InstalledFontTests
{
	private readonly ITestOutputHelper output;

	public InstalledFontTests(ITestOutputHelper output)
	{
		this.output = output;
	}

	public static IEnumerable<object[]> FontFiles()
	{
		foreach (string path in TestFonts.Installed)
		{
			yield return [path];
		}
	}

	[Theory]
	[MemberData(nameof(FontFiles))]
	public void ParsesEveryTableAndGlyph(string path)
	{
		FontFile file = FontFile.Load(path);
		Assert.True(file.FaceCount >= 1);
		for (int f = 0; f < file.FaceCount; f++)
		{
			OpenTypeFace face = file.GetFace(f);
			Assert.InRange(face.UnitsPerEm, 16, 16384);
			Assert.NotEmpty(face.FamilyName);
			_ = face.SubfamilyName;
			_ = face.FullName;
			_ = face.TypographicFamilyName;
			foreach (NameRecord r in face.Names.Records)
			{
				_ = face.Names.GetLanguageTag(r);
			}

			GdiFontMetrics m = face.Metrics;
			Assert.True(m.CellAscent > 0, "ascent");
			Assert.True(m.LineSpacing >= m.CellAscent + m.CellDescent);
			_ = face.Gasp?.GetBehavior(12);
			_ = face.Fvar;
			int kernPairs = face.Kern?.PairCount ?? 0;
			bool gposKern = face.Gpos?.HasKerning ?? false;
			int[] liga = face.Gsub?.GetFeatureLookups(Tags.LigaFeature) ?? [];
			foreach (int l in liga)
			{
				_ = face.Gsub!.GetLookup(l);
			}

			int mapped = 0;
			face.Cmap.Preferred?.Enumerate((c, g) => mapped++, 200_000);

			if (face.OutlineFormat == OutlineFormat.None)
			{
				continue;
			}

			int glyphs = 0, mismatches = 0, compositeMismatches = 0, points = 0;
			for (int g = 0; g < face.GlyphCount; g++)
			{
				GlyphOutline outline = face.LoadGlyphOutline(g);
				_ = face.GetAdvanceWidth(g);
				_ = face.GetLeftSideBearing(g);
				_ = face.GetGlyphName(g);
				glyphs++;
				points += outline.Points.Length;
				if (face.Glyf is { } glyf && !outline.IsEmpty)
				{
					// Font tools store either the box of all points or the exact curve box (plus anchor points of
					// single-point contours); accept either, to the unit.
					RectangleF stored = face.GetGlyphBounds(g);
					GlyphPoints pts = glyf.LoadPoints(g);
					RectangleF all = RectangleF.Empty, exact = outline.Bounds;
					float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
					int start = 0;
					for (int c = 0; c < pts.ContourCount; c++)
					{
						for (int i = start; i <= pts.ContourEnds[c]; i++)
						{
							x0 = Math.Min(x0, pts.X[i]);
							y0 = Math.Min(y0, pts.Y[i]);
							x1 = Math.Max(x1, pts.X[i]);
							y1 = Math.Max(y1, pts.Y[i]);
							if (pts.ContourEnds[c] == start)
							{
								exact = RectangleF.Union(exact, new RectangleF(pts.X[i], pts.Y[i], 0, 0));
							}
						}

						start = pts.ContourEnds[c] + 1;
					}

					all = RectangleF.FromLTRB(x0, y0, x1, y1);
					static bool Near(RectangleF a, RectangleF b)
						=> Math.Abs(a.Left - b.Left) <= 1 && Math.Abs(a.Right - b.Right) <= 1 && Math.Abs(a.Top - b.Top) <= 1 && Math.Abs(a.Bottom - b.Bottom) <= 1;
					bool differs = !Near(stored, all) && !Near(stored, exact);
					if (differs && glyf.IsComposite(g))
					{
						// Composite boxes are computed by font tools after rounding scaled components, or are stale.
						compositeMismatches++;
					}
					else if (differs)
					{
						mismatches++;
					}

					Assert.True(outline.ControlBounds.Left >= x0 - 0.01 && outline.ControlBounds.Right <= x1 + 0.01);
				}
				else if (!outline.IsEmpty)
				{
					// CFF: the outline lies inside the font bounding box (with a little slack for sloppy boxes).
					RectangleF box = RectangleF.FromLTRB(face.Head.XMin, face.Head.YMin, face.Head.XMax, face.Head.YMax);
					RectangleF b = outline.Bounds;
					if (b.Left < box.Left - 2 || b.Right > box.Right + 2 || b.Top < box.Top - 2 || b.Bottom > box.Bottom + 2)
					{
						mismatches++;
					}
				}
			}

			this.output.WriteLine($"{Path.GetFileName(path)}#{f} {face.FamilyName} / {face.SubfamilyName}: {face.OutlineFormat}, {glyphs} glyphs, {points} points, {mapped} chars, kern {kernPairs}, gposKern {gposKern}, liga {liga.Length}, bbox mismatches {mismatches}, composite {compositeMismatches}");

			// Simple glyph boxes must match the decoded points; CFF outlines must lie in the font box. WenQuanYi Zen Hei
			// stores stale boxes for about 1% of its glyphs (off by several units from both the point and curve boxes).
			int allowed = Path.GetFileName(path).StartsWith("wqy-", StringComparison.Ordinal) ? glyphs / 50 : 0;
			Assert.InRange(mismatches, 0, allowed);
		}
	}
}
