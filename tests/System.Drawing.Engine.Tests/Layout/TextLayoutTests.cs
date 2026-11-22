// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Text.Layout;
using System.Drawing.Engine.Text.OpenType;
using Xunit;

namespace System.Drawing.Engine.Tests.Layout;

/// <summary>
/// The GDI+ StringFormat layout rules, checked with the Liberation Sans face embedded in the repository
/// (Resources/LiberationSans-Regular.ttf, the advance widths and vertical metrics of Windows Arial). Expected numbers
/// come from the GDI+ goldens made with Arial (corpus area <c>text</c>).
/// </summary>
public class TextLayoutTests
{
	private const string Sample = "The quick brown fox jumps over the lazy dog";

	// Arial (Liberation Sans) 10 pt at 96 DPI.
	private const float Em = 13.333333F;

	private static readonly Lazy<LayoutFace> Face = new(() =>
	{
		string dir = AppContext.BaseDirectory;
		while (dir is not null && !File.Exists(Path.Combine(dir, "Resources", "LiberationSans-Regular.ttf")))
		{
			dir = Path.GetDirectoryName(dir)!;
		}

		return new LayoutFace(FontFile.Load(Path.Combine(dir!, "Resources", "LiberationSans-Regular.ttf")).GetFace(0), false, false);
	});

	[Fact]
	public void DefaultLayoutPadsTracksAndMeasuresAscentPlusDescentForOneLine()
	{
		// GDI+: MeasureString("a", Arial 10) = 12.08 x 16.56.
		SizeF size = Measure("a", TextLayoutFormat.Default);
		Assert.Equal(12.08F, size.Width, 0.05F);
		Assert.Equal(16.5625F, size.Height, 0.01F);
	}

	[Fact]
	public void TypographicLayoutHasNoPadding()
	{
		SizeF size = Measure("a", TextLayoutFormat.Typographic);
		Assert.Equal(1139F / 2048F * Em, size.Width, 0.01F);
		Assert.Equal(0F, Measure(" ", TextLayoutFormat.Typographic).Width, 0.001F);
	}

	[Fact]
	public void TwoLinesMeasureTheLineSpacingTwice()
	{
		// GDI+: "line1\nline2" = 32.33 high; a trailing line break adds no line.
		Assert.Equal(32.33073F, Measure("line1\nline2", TextLayoutFormat.Default).Height, 0.01F);
		Assert.Equal(32.33073F, Measure("line1\r\nline2\r\n", TextLayoutFormat.Default).Height, 0.01F);
	}

	[Fact]
	public void DefaultTabStopsAreFourEm()
	{
		// GDI+: MeasureString("a\tb\tc\td", Arial 10) = 172.08.
		Assert.Equal(172.07681F, Measure("a\tb\tc\td", TextLayoutFormat.Default).Width, 0.05F);
	}

	[Fact]
	public void ExplicitTabStops()
	{
		var format = new TextLayoutFormat { TabStops = [60F, 40F, 80F] };
		Assert.Equal(192.07681F, Measure("a\tb\tc\td", format).Width, 0.05F);
	}

	[Theory]
	[InlineData(150, 149.47264F, 2)]
	[InlineData(1000, 276.18265F, 1)]
	public void WrapsAtWordBoundaries(int width, float expectedWidth, int expectedLines)
	{
		TextLayout layout = Run(Sample, new RectangleF(0, 0, width, 1000), TextLayoutFormat.Default);
		Assert.Equal(expectedWidth, layout.Size.Width, 0.05F);
		Assert.Equal(expectedLines, layout.LinesFilled);
	}

	[Fact]
	public void LastVisibleLineIsTrimmedToCharacters()
	{
		// GDI+: 100 x 20 with GenericDefault: 2 lines, 24 characters ("The quick " + "brown fox jump").
		TextLayout layout = Run(Sample, new RectangleF(0, 0, 100, 20), TextLayoutFormat.Default);
		Assert.Equal(2, layout.LinesFilled);
		Assert.Equal(24, layout.CharactersFitted);
	}

	[Fact]
	public void TrimmingNoneLaysOutEveryLine()
	{
		var format = new TextLayoutFormat { Trimming = TextTrimming.None };
		TextLayout layout = Run(Sample, new RectangleF(0, 0, 100, 20), format);
		Assert.Equal(Sample.Length, layout.CharactersFitted);
		Assert.True(layout.LinesFilled > 2);
	}

	[Fact]
	public void LineLimitLaysOutWholeLinesOnly()
	{
		var format = new TextLayoutFormat { Flags = TextLayoutFlags.LineLimit };
		TextLayout layout = Run(Sample, new RectangleF(0, 0, 100, 20), format);
		Assert.Equal(1, layout.LinesFilled);
	}

	[Fact]
	public void EllipsisCharacterAddsTheEllipsis()
	{
		var format = new TextLayoutFormat { Trimming = TextTrimming.EllipsisCharacter, Flags = TextLayoutFlags.NoWrap };
		TextLayout layout = Run(Sample, new RectangleF(0, 0, 100, 20), format);
		int ellipsis = Face.Value.GetGlyph('\u2026');
		Assert.Equal(ellipsis, layout.Glyphs[^1].Glyph);
		Assert.True(layout.Size.Width <= 100F);
	}

	[Theory]
	[InlineData((int)TextTrimming.EllipsisWord)]
	[InlineData((int)TextTrimming.EllipsisCharacter)]
	[InlineData((int)TextTrimming.EllipsisPath)]
	public void EllipsisTrimsAPartiallyVisibleLastLine(int trimming)
	{
		// GDI+ goldens text/trimming-ellipsis-*: a rectangle 1.96 lines high holds two lines, the second (partially
		// visible) one ending with the ellipsis; ellipsis trimming follows the quarter-line rule like the others.
		var format = new TextLayoutFormat { Trimming = (TextTrimming)trimming };
		float line = Run("A", RectangleF.Empty, format).Size.Height;
		TextLayout layout = Run(Sample + " " + Sample, new RectangleF(0, 0, 100, line * 1.96F), format);
		Assert.Equal(2, layout.LinesFilled);
		Assert.Equal(Face.Value.GetGlyph('\u2026'), layout.Glyphs[^1].Glyph);

		// Shorter than a line: the first line is laid out all the same.
		Assert.Equal(1, Run(Sample, new RectangleF(0, 0, 100, line / 3), format).LinesFilled);
	}

	[Fact]
	public void HotkeyPrefixShowRemovesAmpersandsAndUnderlines()
	{
		var format = new TextLayoutFormat { HotkeyPrefix = HotkeyPrefixMode.Show };
		TextLayout layout = Run("&File && &Edit", RectangleF.Empty, format);
		Assert.Equal(Measure("File & Edit", TextLayoutFormat.Default).Width, layout.Size.Width, 0.01F);
		Assert.Equal(2, layout.Decorations.Count);
		Assert.Equal(9, layout.Glyphs.Length); // spaces have no glyph
	}

	[Fact]
	public void UnderlineAndStrikeoutAreDecorations()
	{
		var font = new LayoutFont(Face.Value, Em, true, true, null);
		TextLayout layout = new();
		layout.Run("abc", font, RectangleF.Empty, TextLayoutFormat.Default);
		Assert.Equal(2, layout.Decorations.Count);
	}

	[Fact]
	public void VerticalSwapsTheAxes()
	{
		var format = new TextLayoutFormat { Flags = TextLayoutFlags.DirectionVertical };
		SizeF size = Measure("abc", format);
		Assert.Equal(18.69856F * 10F / 11F, size.Width, 0.05F);
		Assert.True(size.Height > size.Width);
	}

	[Fact]
	public void RightToLeftAlignsNearToTheRight()
	{
		var format = new TextLayoutFormat { Flags = TextLayoutFlags.DirectionRightToLeft };
		TextLayout layout = Run("abc", new RectangleF(0, 0, 200, 50), format);
		Assert.True(layout.Glyphs[0].X > 150F);
	}

	[Fact]
	public void HebrewIsDisplayedRightToLeft()
	{
		TextLayout layout = Run("\u05d0\u05d1\u05d2", RectangleF.Empty, TextLayoutFormat.Typographic);
		ReadOnlySpan<PlacedGlyph> glyphs = layout.Glyphs;
		Assert.Equal(3, glyphs.Length);
		Assert.True(glyphs[0].X < glyphs[1].X && glyphs[1].X < glyphs[2].X);
	}

	[Fact]
	public void CenterAlignmentCentersEachLine()
	{
		var format = new TextLayoutFormat { Alignment = TextAlignment.Center, IsTypographic = true };
		TextLayout layout = Run("ab", new RectangleF(0, 0, 100, 50), format);
		float width = layout.Size.Width;
		Assert.Equal((100F - width) / 2F, layout.Glyphs[0].X, 0.01F);
	}

	[Fact]
	public void RangesCoverTheirCharacters()
	{
		TextLayout layout = Run(Sample, new RectangleF(0, 0, 290, 50), TextLayoutFormat.Default);
		var rects = new List<RectangleF>();
		layout.GetRangeBounds(4, 5, rects);
		Assert.Single(rects);
		Assert.Equal((Em / 6F) + (4098F / 2048F * Em * 1.03F), rects[0].X, 0.1F);
	}

	[Fact]
	public void GeometryIsClippedToTheLayoutRectangle()
	{
		TextLayout layout = Run(Sample, new RectangleF(0, 0, 60, 10), TextLayoutFormat.Default);
		var geometry = new TextGeometry();
		geometry.BuildFill(layout, 1F, new RectangleF(0, 0, 60, 10));
		RectangleF bounds = TextGeometry.GetBounds(geometry.Glyphs);
		Assert.False(bounds.IsEmpty);
		Assert.True(bounds.Right <= 60.001F && bounds.Bottom <= 10.001F);
	}

	[Fact]
	public void RandomTextAndFormatsNeverThrow()
	{
		var random = new Random(1234);
		char[] alphabet = "ab c\t\n\r&\u05d0\u0627\u4e00\u0301\ud83d\ude00-/\\.\u00a0".ToCharArray();
		var layout = new TextLayout();
		var font = new LayoutFont(Face.Value, Em, true, false, null);
		for (int n = 0; n < 2000; n++)
		{
			int length = random.Next(1, 40);
			char[] text = new char[length];
			for (int i = 0; i < length; i++)
			{
				text[i] = alphabet[random.Next(alphabet.Length)];
			}

			var format = new TextLayoutFormat
			{
				Flags = (TextLayoutFlags)(random.Next(0x8000) & 0x7C27),
				Alignment = (TextAlignment)random.Next(3),
				LineAlignment = (TextAlignment)random.Next(3),
				Trimming = (TextTrimming)random.Next(6),
				HotkeyPrefix = (HotkeyPrefixMode)random.Next(3),
				IsTypographic = random.Next(2) == 0,
				TabStops = random.Next(3) == 0 ? [random.Next(0, 50)] : [],
			};
			var rect = new RectangleF(0, 0, random.Next(-5, 120), random.Next(-5, 60));
			layout.Run(new string(text), font, rect, format);
			Assert.True(float.IsFinite(layout.Size.Width) && float.IsFinite(layout.Size.Height));
			Assert.InRange(layout.CharactersFitted, 0, length);
		}
	}

	[Theory]
	[InlineData(28, 71, 2)]
	[InlineData(31, 71, 2)]
	[InlineData(32, 100, 3)]
	[InlineData(44, 100, 3)]
	[InlineData(45, 136, 4)]
	public void PartiallyVisibleLastLineNeedsAQuarterOfItsLineSpacing(int height, int expectedCharacters, int expectedLines)
	{
		// GDI+ MeasureString(paragraph, Arial 9 pt, new SizeF(200, height), GenericDefault, out charactersFitted, out
		// linesFilled): the line spacing is 13.80 px; the third line appears at 2.25 x 13.80 = 31.05 px, not 27.60.
		const string Paragraph = "The quick brown fox jumps over the lazy dog while the five boxing wizards jump quickly. Pack my box "
			+ "with five dozen liquor jugs, then measure how many characters fit in a narrow layout box. Sphinx of black quartz, "
			+ "judge my vow: a partially visible last line may or may not count when the text is wrapped and clipped.";
		var layout = new TextLayout();
		layout.Run(Paragraph, new LayoutFont(Face.Value, 12F, false, false, null), new RectangleF(0, 0, 200, height), TextLayoutFormat.Default);
		Assert.Equal(expectedCharacters, layout.CharactersFitted);
		Assert.Equal(expectedLines, layout.LinesFilled);
	}

	[Theory]
	[InlineData(0.5F)]
	[InlineData(3F)]
	[InlineData(6F)]
	public void FirstLineIsLaidOutInAnAreaShorterThanALine(float height)
	{
		// Windows Forms measures a button's text in the height left to it (FlowLayout): the width must not depend on it.
		var format = new TextLayoutFormat { Flags = TextLayoutFlags.NoWrap | TextLayoutFlags.MeasureTrailingSpaces };
		float width = Measure("Go", format).Width;
		TextLayout layout = Run("Go", new RectangleF(0, 0, 100000, height), format);
		Assert.Equal(1, layout.LinesFilled);
		Assert.Equal(2, layout.CharactersFitted);
		Assert.Equal(width, layout.Size.Width, 0.01F);
		Assert.Equal(height, layout.Size.Height, 0.01F);

		// With LineLimit only whole lines are laid out.
		format.Flags |= TextLayoutFlags.LineLimit;
		Assert.Equal(0, Run("Go", new RectangleF(0, 0, 100000, height), format).LinesFilled);
	}

	private static TextLayout Run(string text, RectangleF rect, TextLayoutFormat format)
	{
		var layout = new TextLayout();
		layout.Run(text, new LayoutFont(Face.Value, Em, false, false, null), rect, format);
		return layout;
	}

	private static SizeF Measure(string text, TextLayoutFormat format) => Run(text, RectangleF.Empty, format).Size;
}
