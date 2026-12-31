// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Tests.Text.OpenType;
using System.Drawing.Engine.Text.Layout;
using System.Drawing.Engine.Text.OpenType;
using Xunit;

namespace System.Drawing.Engine.Tests.Layout;

/// <summary>
/// The advances of simulated bold (a family without a bold face): GDI+ widens every glyph with an outline by 1/50 em
/// in whole font units, Chromium on Windows only the glyphs of monospaced faces.
/// </summary>
public class SimulatedBoldTests
{
	private const float Em = 16F;

	private static readonly Lazy<OpenTypeFace> Liberation = new(() =>
	{
		string dir = AppContext.BaseDirectory;
		while (dir is not null && !File.Exists(Path.Combine(dir, "Resources", "LiberationSans-Regular.ttf")))
		{
			dir = Path.GetDirectoryName(dir)!;
		}

		return FontFile.Load(Path.Combine(dir!, "Resources", "LiberationSans-Regular.ttf")).GetFace(0);
	});

	[Fact]
	public void BoldUnitsAreOneFiftiethEmForGlyphsWithAnOutline()
	{
		var face = new LayoutFace(Liberation.Value, simulateBold: true, simulateItalic: false);

		// 2048 / 50 = 40.96: 41 units; the space has no outline.
		Assert.Equal(41, face.GetBoldUnits(face.GetGlyph('a')));
		Assert.Equal(0, face.GetBoldUnits(face.GetGlyph(' ')));
		Assert.Equal(0, new LayoutFace(Liberation.Value, false, false).GetBoldUnits(face.GetGlyph('a')));
	}

	[Theory]
	[InlineData("0123456789", 10)]
	[InlineData("Hello World", 10)]
	[InlineData(" ", 0)]
	public void GdiPlusWidensEveryCharacterButTheSpace(string text, int widened)
	{
		// GDI+ MeasureString, Microsoft Sans Serif 12 px typographic: Bold "0123456789" is 10 x 41/2048 em wider.
		float regular = Measure(text, bold: false, TextLayoutFormat.Typographic);
		float bold = Measure(text, bold: true, TextLayoutFormat.Typographic);
		Assert.Equal(widened * 41F / 2048F * Em, bold - regular, 0.002F);
	}

	[Fact]
	public void GdiPlusWidensShapedGlyphs()
	{
		// Hebrew goes through the shaper: its glyphs widen as the simple ones do.
		const string Text = "שלום";
		float regular = Measure(Text, bold: false, TextLayoutFormat.Typographic);
		float bold = Measure(Text, bold: true, TextLayoutFormat.Typographic);
		Assert.Equal(4 * 41F / 2048F * Em, bold - regular, 0.002F);
	}

	[Fact]
	public void ChromiumOnWindowsKeepsTheAdvancesOfProportionalFaces()
	{
		var format = new TextLayoutFormat { Css = new CssLayoutOptions { FontScaling = CssFontScaling.Exact } };
		Assert.Equal(Measure("Hello World", false, format), Measure("Hello World", true, format), 0.001F);
	}

	[SkippableFact]
	public void ChromiumOnWindowsWidensMonospacedFaces()
	{
		// Chromium, Lucida Console 16 px: Bold "0" is ceil(64 x (617 / 64 + 16 / 50)) / 64 = 638 / 64 px (Regular 617 / 64).
		OpenTypeFace? mono = TestFonts.Load("DejaVuSansMono.ttf");
		if (mono is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		var format = new TextLayoutFormat { Css = new CssLayoutOptions { FontScaling = CssFontScaling.Exact } };
		float regular = Measure("0 0", false, format, mono);
		float bold = Measure("0 0", true, format, mono);
		float units = MathF.Round(mono.UnitsPerEm / 50F);
		Assert.Equal(2 * units / mono.UnitsPerEm * Em, bold - regular, 0.02F);

		// Firefox and Chromium on Linux are left as they were.
		var linux = new TextLayoutFormat { Css = new CssLayoutOptions { FontScaling = CssFontScaling.FreeType } };
		Assert.Equal(Measure("0 0", false, linux, mono), Measure("0 0", true, linux, mono), 0.001F);
	}

	private static float Measure(string text, bool bold, TextLayoutFormat format, OpenTypeFace? face = null)
	{
		var layout = new TextLayout();
		layout.Run(text, new LayoutFont(new LayoutFace(face ?? Liberation.Value, bold, false), Em, false, false, null), RectangleF.Empty, format);
		return layout.Size.Width;
	}
}
