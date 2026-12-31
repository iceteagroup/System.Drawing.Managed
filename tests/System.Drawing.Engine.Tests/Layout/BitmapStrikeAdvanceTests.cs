// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Engine.Tests.Text.OpenType;
using System.Drawing.Engine.Text.Layout;
using System.Drawing.Engine.Text.OpenType;
using Xunit;

namespace System.Drawing.Engine.Tests.Layout;

/// <summary>
/// Chromium on Windows measures a face with GDI-compatible whole-pixel advances at the sizes of its bitmap strikes
/// (Wisej QA #3106 point 5: Cambria, SimSun and MS PGothic), with WenQuanYi Zen Hei Sharp (strikes of 12 to 16 px).
/// </summary>
public class BitmapStrikeAdvanceTests
{
	private const string Text = "The quick brown fox 0123456789";

	[SkippableTheory]
	[InlineData(12F)]
	[InlineData(13.333333F)]
	[InlineData(14.67F)]
	[InlineData(16F)]
	public void AdvancesAreWholePixelsAtTheStrikeSizes(float px)
	{
		OpenTypeFace? face = Load();
		if (face is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		var layoutFace = new LayoutFace(face, false, false);
		// The strike of the truncated size decides; the advances are those of the rounded size.
		int pixels = (int)MathF.Round(px);
		Assert.True(layoutFace.HasBitmapStrike((int)MathF.Floor(px)));
		float width = Measure(layoutFace, px);
		Assert.Equal(MathF.Round(width), width, 0.001F);

		int expected = 0;
		foreach (char c in Text)
		{
			expected += layoutFace.GetGdiAdvance(face.GetGlyphIndex(c), pixels);
		}

		Assert.Equal(expected, width, 0.001F);

		// Simulated bold: one pixel more per character, the spaces included.
		Assert.Equal(expected + Text.Length, Measure(new LayoutFace(face, true, false), px), 0.001F);
	}

	[SkippableTheory]
	[InlineData(11F)]
	[InlineData(11.67F)]
	[InlineData(17F)]
	public void AdvancesScaleOutsideTheStrikeSizes(float px)
	{
		OpenTypeFace? face = Load();
		if (face is null)
		{
			throw new SkipException("The font of the test is not installed.");
		}

		var layoutFace = new LayoutFace(face, false, false);
		float expected = 0;
		foreach (char c in Text)
		{
			expected += face.GetAdvanceWidth(face.GetGlyphIndex(c)) * px / face.UnitsPerEm;
		}

		Assert.Equal(expected, Measure(layoutFace, px), 0.01F);
	}

	private static OpenTypeFace? Load()
	{
		for (int i = 0; i < 4; i++)
		{
			OpenTypeFace? face = TestFonts.Load("wqy-zenhei.ttc", i);
			if (face?.Bitmaps is { HasMonochrome: true })
			{
				return face;
			}
		}

		return null;
	}

	private static float Measure(LayoutFace face, float px)
	{
		var format = new TextLayoutFormat { Css = new CssLayoutOptions { FontScaling = CssFontScaling.Exact } };
		var layout = new TextLayout();
		layout.Run(Text, new LayoutFont(face, px, false, false, null), RectangleF.Empty, format);
		return layout.Size.Width;
	}
}
