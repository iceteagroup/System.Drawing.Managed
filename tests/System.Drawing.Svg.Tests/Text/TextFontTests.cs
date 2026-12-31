// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Concurrency;
using System.Drawing.Svg.Styling;
using System.Drawing.Svg.Text;
using Xunit;

namespace System.Drawing.Svg.Tests.Text;

/// <summary>Font matching, coverage and per-character fallback (these depend on the installed fonts).</summary>
public class TextFontTests
{
	private const float Fs = 100f;

	private static bool IsInstalled(string name)
	{
		foreach (FontFamily family in FontFamily.Families)
		{
			if (string.Equals(family.Name, name, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}

		return false;
	}

	private static ComputedStyle Style(params string[] families) => TextFixture.BaseStyle() with { FontFamily = families };

	[Fact]
	public void CoverageRecognisesMissingGlyphs()
	{
		// A family installed on this system: DejaVu Sans on Linux, Segoe UI on Windows (both cover Latin and Cyrillic).
		string family = TestFamilies.WideSans;
		using var fonts = new SvgTextFonts(family);
		SvgFontFace face = fonts.GetFace(Style(family))!;
		Assert.Equal(family, face.Family.Name);

		Assert.True(fonts.Covers(face, 'A'));
		Assert.True(fonts.Covers(face, 0x0416)); // Cyrillic Zhe
		Assert.True(fonts.Covers(face, 0x00A0)); // white space always counts as covered
		Assert.False(fonts.Covers(face, 0x10FFFD)); // private use, plane 16
	}

	[Fact]
	public void FallbackFaceHasTheCharacter()
	{
		using var fonts = new SvgTextFonts("DejaVu Sans");
		ComputedStyle style = Style("DejaVu Sans");
		SvgFontFace face = fonts.GetFace(style)!;

		// A character the face has needs no fallback; one nobody has keeps the face (its missing glyph).
		Assert.Same(face, fonts.GetFallbackFace(face, style, 0x10FFFD));

		if (IsInstalled("WenQuanYi Zen Hei") || IsInstalled("Noto Sans CJK SC") || IsInstalled("Droid Sans Fallback"))
		{
			SvgFontFace cjk = fonts.GetFallbackFace(face, style, 0x6F22);
			Assert.NotSame(face, cjk);
			Assert.True(fonts.Covers(cjk, 0x6F22));
		}
	}

	[SkippableFact]
	public void LaterRequestedFamilyIsPreferredForMissingCharacters()
	{
		if (!IsInstalled("Liberation Sans"))
		{
			throw new SkipException("Liberation Sans is not installed.");
		}

		// Liberation Sans has no Arabic; the next family in the list does.
		using var fonts = new SvgTextFonts("DejaVu Sans");
		ComputedStyle style = Style("Liberation Sans", "DejaVu Sans");
		SvgFontFace face = fonts.GetFace(style)!;
		Assert.Equal("Liberation Sans", face.Family.Name);
		Assert.False(fonts.Covers(face, 0x0628));
		Assert.Equal("DejaVu Sans", fonts.GetFallbackFace(face, style, 0x0628).Family.Name);
	}

	[SkippableFact]
	public void TextWithoutAnyCoveredCharacterStillRenders()
	{
		if (!IsInstalled("Liberation Serif"))
		{
			throw new SkipException("Liberation Serif is not installed.");
		}

		// The font engine alone draws nothing for a string whose first character the font lacks.
		var f = new TextFixture();
		SvgTextRun run = Assert.Single(f.Layout("آلات", Style("Liberation Serif"), ("x", "10"), ("y", "200")));
		Assert.False(run.Glyphs.IsEmpty);
		RectangleF b = Geo.Bounds(run.Glyphs);
		Assert.InRange(b.Width, 0.5f * Fs, 3f * Fs);
		Assert.InRange(b.Bottom, 190f, 240f);
	}

	[SkippableFact]
	public void MixedScriptsKeepLogicalOrderAcrossFaces()
	{
		if (!IsInstalled("Liberation Serif"))
		{
			throw new SkipException("Liberation Serif is not installed.");
		}

		// "A" (Liberation Serif), then Arabic (fallback face) to its right.
		var f = new TextFixture();
		RectangleF latin = Geo.Bounds(f.Layout("A", Style("Liberation Serif"), ("x", "10"), ("y", "200")));
		RectangleF both = Geo.Bounds(f.Layout("Aبب", Style("Liberation Serif"), ("x", "10"), ("y", "200")));
		Assert.Equal(latin.Left, both.Left, 1);
		Assert.True(both.Right > latin.Right + (0.3f * Fs));
	}

	[SkippableFact]
	public void FontTheEngineCannotReadFallsBack()
	{
		if (!IsInstalled("Unifont"))
		{
			throw new SkipException("Unifont is not installed.");
		}

		// Unifont is a CID-keyed CFF font that the font engine throws on: the text falls back instead of failing.
		var f = new TextFixture();
		SvgTextRun run = Assert.Single(f.Layout("Ab", Style("Unifont"), ("x", "10"), ("y", "200")));
		Assert.False(run.Glyphs.IsEmpty);
	}

	[SkippableFact]
	public void VerdanaMapsToAVeraMetricFace()
	{
		if (IsInstalled("Verdana") || !IsInstalled("DejaVu Sans"))
		{
			throw new SkipException("Verdana is installed, or DejaVu Sans is not.");
		}

		using var fonts = new SvgTextFonts("Arial");
		Assert.Equal("DejaVu Sans", fonts.GetFace(Style("Verdana"))!.Family.Name);
	}
}
