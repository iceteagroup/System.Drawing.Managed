// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Tests.Text.OpenType;
using System.Drawing.Engine.Text.Layout;
using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Engine.Text.OpenType.Hinting;
using Xunit;

namespace System.Drawing.Engine.Tests.Layout;

/// <summary>
/// The GDI+ MeasureCharacterRanges rules (Wisej QA #3106 point 20), from GDI+ on Windows Server 2025: monospaced faces
/// keep their linear advances with grid fitting, range edges go up to whole pixels from the 1/16 px grid, and the
/// ranges of one simple line are ascent + descent high.
/// </summary>
public class CharacterRangeTests
{
	private static readonly Lazy<OpenTypeFace> Liberation = new(() =>
	{
		string dir = AppContext.BaseDirectory;
		while (dir is not null && !File.Exists(Path.Combine(dir, "Resources", "LiberationSans-Regular.ttf")))
		{
			dir = Path.GetDirectoryName(dir)!;
		}

		return FontFile.Load(Path.Combine(dir!, "Resources", "LiberationSans-Regular.ttf")).GetFace(0);
	});

	[Theory]
	[InlineData(7.2012F, 8F)]
	[InlineData(14.4023F, 15F)]
	[InlineData(108.0176F, 108F)]
	[InlineData(144.0234F, 144F)]
	[InlineData(192.03125F, 193F)]
	[InlineData(29.01F, 29F)]
	[InlineData(37.5F, 38F)]
	[InlineData(16.87F, 17F)]
	[InlineData(-0.5F, 0F)]
	public void RangeEdgesGoUpFromTheSixteenthPixelGrid(float edge, float expected)
	{
		// Courier New 9 pt (7.2012 px per character) and 12 pt (9.6016): 7.2 -> 8, 108.018 -> 108, 192.031 -> 193.
		RectangleF snapped = TextLayout.SnapRangeToPixels(RectangleF.FromLTRB(edge, edge, edge + 100, edge + 100));
		Assert.Equal(expected, snapped.Left);
		Assert.Equal(expected, snapped.Top);
	}

	[SkippableFact]
	public void MonospacedFacesKeepTheirLinearAdvancesWhenGridFitted()
	{
		OpenTypeFace? mono = TestFonts.Load("LiberationMono-Regular.ttf") ?? TestFonts.Load("DejaVuSansMono.ttf");
		if (mono is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		const float Em = 12F;
		float advance = mono.GetAdvanceWidth(mono.GetGlyphIndex('a')) * Em / mono.UnitsPerEm;
		ReadOnlySpan<PlacedGlyph> glyphs = Place(mono, Em, "aaaaaaaaaa").Glyphs;
		for (int i = 0; i < glyphs.Length; i++)
		{
			Assert.Equal(i * advance, glyphs[i].X, 0.01F);
		}

		// A proportional face steps by whole pixels.
		foreach (PlacedGlyph glyph in Place(Liberation.Value, Em, "Hello World").Glyphs)
		{
			Assert.Equal(MathF.Round(glyph.X), glyph.X, 0.001F);
		}
	}

	[Fact]
	public void RangesOfOneSimpleLineAreAscentPlusDescentHigh()
	{
		// GDI+ Arial 9 pt: 13.41 (ascent + descent), not the line spacing 13.80.
		TextLayout layout = Place(Liberation.Value, 12F, "Hello World");
		var bounds = new List<RectangleF>();
		layout.GetRangeBounds(0, 5, bounds);
		Assert.Equal((1854F + 434F) / 2048F * 12F, Assert.Single(bounds).Height, 0.001F);

		layout.Run("Hello\nWorld", new LayoutFont(new LayoutFace(Liberation.Value, false, false), 12F, false, false, null), RectangleF.Empty, TextLayoutFormat.Typographic);
		bounds.Clear();
		layout.GetRangeBounds(0, 5, bounds);
		Assert.Equal(2355F / 2048F * 12F, Assert.Single(bounds).Height, 0.01F);
	}

	private static TextLayout Place(OpenTypeFace face, float em, string text)
	{
		var layout = new TextLayout { GridFitScale = 1F, GridFit = GridFitMode.Grayscale };
		layout.Run(text, new LayoutFont(new LayoutFace(face, false, false), em, false, false, null), RectangleF.Empty, TextLayoutFormat.Typographic);
		return layout;
	}
}
