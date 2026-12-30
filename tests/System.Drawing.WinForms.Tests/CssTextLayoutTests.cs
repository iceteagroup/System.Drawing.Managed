// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Concurrency;
using System.Drawing.Drawing2D;
using System.Drawing.Engine.Text.OpenType;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Text.Json;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary>
/// The CSS text layout: <see cref="Graphics.TextLayoutMode"/> and <see cref="CssTextMeasurer"/> against Chromium
/// measurements (tools/CssTextCompare: the cases, the fonts and the golden results of Chromium on Windows and on Linux
/// without font hinting, and of Firefox on Windows and on Linux).
/// </summary>
/// <remarks>
/// The "liberation" family (Cmp Liberation: the Liberation Sans fonts SDM embeds, which replaced the Arial fonts of the
/// "arial" family) is measured in Chromium on Linux only: the other golden files leave its cases out
/// (<see cref="LiberationCases"/> fewer cases) until they are measured on those platforms. Liberation Sans has the
/// advance widths and vertical metrics of Arial, so the results of the other browsers with Arial hold in principle.
/// </remarks>
public class CssTextLayoutTests
{
	private const string Text = "The quick brown fox jumps over the lazy dog";

	private static readonly string[] OptionTexts =
	[
		Text,
		"two  spaces   and\ttabs",
		"  leading and trailing   ",
		"Supercalifragilisticexpialidocious and a long word",
		"line\nfeeds\n\nand  more \n",
		"\u65E5\u672C\u8A9E\u306E\u30C6\u30AD\u30B9\u30C8\u3092\u6298\u308A\u8FD4\u3059",
	];

	private static readonly Lazy<Harness> Data = new(() => new Harness());

	/// <summary>The cases of the "liberation" family, which only the chromium-linux golden file has.</summary>
	private const int LiberationCases = 368;

	/// <summary>The number of comparison cases (tools/CssTextCompare/cases.json).</summary>
	private const int AllCases = 2528;

	[Fact]
	public void ModeDefaultsToGdiAndFollowsTheSwitch()
	{
		TextLayoutMode saved = TextLayoutBridge.DefaultTextLayoutMode;
		try
		{
			using Bitmap bitmap = new(1, 1);
			using Graphics g = Graphics.FromImage(bitmap);
			Assert.Equal(TextLayoutMode.Gdi, saved);
			Assert.Equal(TextLayoutMode.Gdi, g.TextLayoutMode);
			TextLayoutBridge.DefaultTextLayoutMode = TextLayoutMode.Css;
			Assert.Equal(TextLayoutMode.Css, g.TextLayoutMode);
			g.TextLayoutMode = TextLayoutMode.Gdi;
			Assert.Equal(TextLayoutMode.Gdi, g.TextLayoutMode);
			Assert.Throws<ArgumentOutOfRangeException>(() => g.TextLayoutMode = (TextLayoutMode)7);
		}
		finally
		{
			TextLayoutBridge.DefaultTextLayoutMode = saved;
		}
	}

	[Fact]
	public void ModeIsSavedAndRestored()
	{
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		GraphicsState state = g.Save();
		g.TextLayoutMode = TextLayoutMode.Css;
		GraphicsContainer container = g.BeginContainer();
		Assert.Equal(TextLayoutMode.Css, g.TextLayoutMode);
		g.TextLayoutMode = TextLayoutMode.Gdi;
		g.EndContainer(container);
		Assert.Equal(TextLayoutMode.Css, g.TextLayoutMode);
		g.Restore(state);
		Assert.Equal(TextLayoutMode.Gdi, g.TextLayoutMode);

		// The restored value follows the switch again (not a copy of it).
		TextLayoutMode saved = TextLayoutBridge.DefaultTextLayoutMode;
		try
		{
			TextLayoutBridge.DefaultTextLayoutMode = TextLayoutMode.Css;
			Assert.Equal(TextLayoutMode.Css, g.TextLayoutMode);
		}
		finally
		{
			TextLayoutBridge.DefaultTextLayoutMode = saved;
		}
	}

	[Fact]
	public void GdiModeIsUnchanged()
	{
		using Font font = Data.Value.Font("Cmp Sans", 13.333F);
		using Bitmap bitmap = new(1, 1);
		using Graphics fresh = Graphics.FromImage(bitmap);
		using Graphics explicitGdi = Graphics.FromImage(bitmap);
		explicitGdi.TextLayoutMode = TextLayoutMode.Gdi;
		Assert.Equal(fresh.MeasureString(Text, font, 120), explicitGdi.MeasureString(Text, font, 120));

		// GDI+ pads the line by 1/6 em at each end and adds 1/8 em to the height; CSS does not.
		using Graphics css = Graphics.FromImage(bitmap);
		css.TextLayoutMode = TextLayoutMode.Css;
		SizeF gdi = fresh.MeasureString("Hello", font);
		SizeF browser = css.MeasureString("Hello", font);
		Assert.True(gdi.Width > browser.Width + (13.333F / 3F));
		Assert.Equal(15F, browser.Height); // Liberation Sans 13.333 px: round(12.07) + round(2.83) + round(0.44)
	}

	[Fact]
	public void GraphicsCssModeIsPreWrapBreakWord()
	{
		using Font font = Data.Value.Font("Cmp Sans", 16F);
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		g.PageUnit = GraphicsUnit.Pixel;
		g.TextLayoutMode = TextLayoutMode.Css;
		var options = new CssTextOptions { WhiteSpace = CssWhiteSpace.PreWrap, OverflowWrap = CssOverflowWrap.BreakWord };
		foreach (string text in new[] { Text, "  two  spaces\nand a line feed  ", "Supercalifragilisticexpialidocious" })
		{
			foreach (float width in new[] { 0F, 37.5F, 100F, 250F })
			{
				CssTextMetrics expected = CssTextMeasurer.Measure(text, font, width, options);
				SizeF size = g.MeasureString(text, font, new SizeF(width, 0), null, out int fitted, out int lines);
				Assert.Equal(expected.Height, size.Height);
				Assert.Equal(width > 0 ? MathF.Min(expected.Width, width) : expected.Width, size.Width);
				Assert.Equal(expected.Lines.Count, lines);
				Assert.Equal(text.Length, fitted);
			}
		}

		// NoWrap is white-space: pre (without trimming, which keeps its GDI+ meaning).
		using StringFormat noWrap = new(StringFormatFlags.NoWrap | StringFormatFlags.NoClip) { Trimming = StringTrimming.None };
		CssTextMetrics pre = CssTextMeasurer.Measure(Text, font, 0, new CssTextOptions { WhiteSpace = CssWhiteSpace.Pre });
		Assert.Equal(pre.Size, g.MeasureString(Text, font, new SizeF(50, 0), noWrap));
	}

	[Fact]
	public void PointFontsAreCssPixelsAtNinetySixDpi()
	{
		using Font points = Data.Value.Font("Cmp Sans", 10F, GraphicsUnit.Point);
		using Font pixels = Data.Value.Font("Cmp Sans", 10F * 96F / 72F);
		Assert.Equal(CssTextMeasurer.Measure(Text, pixels).Size, CssTextMeasurer.Measure(Text, points).Size);

		// The same layout in another page unit, scaled.
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TextLayoutMode = TextLayoutMode.Css;
		g.PageUnit = GraphicsUnit.Pixel;
		SizeF px = g.MeasureString(Text, points, 150);
		g.PageUnit = GraphicsUnit.Point;
		SizeF pt = g.MeasureString(Text, points, 150 * 72 / 96);
		Assert.Equal(px.Width * 72 / 96, pt.Width, 3);
		Assert.Equal(px.Height * 72 / 96, pt.Height, 3);
	}

	[Fact]
	public void MeasureCharacterRangesAndDrawStringFollowTheLayout()
	{
		using Font font = Data.Value.Font("Cmp Sans", 16F);
		using Bitmap bitmap = new(300, 100, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TextLayoutMode = TextLayoutMode.Css;
		using StringFormat format = new();
		format.SetMeasurableCharacterRanges([new CharacterRange(0, 3), new CharacterRange(16, 3)]);
		var layout = new RectangleF(0, 0, 100, 100);
		Region[] regions = g.MeasureCharacterRanges(Text, font, layout, format);
		CssTextMetrics m = CssTextMeasurer.Measure(Text, font, 100, new CssTextOptions { WhiteSpace = CssWhiteSpace.PreWrap, OverflowWrap = CssOverflowWrap.BreakWord });
		RectangleF the = regions[0].GetBounds(g);
		RectangleF fox = regions[1].GetBounds(g);
		Assert.Equal(0F, the.Left);
		Assert.Equal(m.Lines[0].Height, the.Height, 3);
		int foxLine = m.Lines.ToList().FindIndex(l => l.Start <= 16 && 16 < l.Start + l.Length);
		Assert.Equal(m.Lines[foxLine].Top, fox.Top, 3);
		Assert.True(fox.Left > 0 && fox.Right <= m.Lines[foxLine].Width + 0.01F);

		g.Clear(Color.White);
		g.DrawString(Text, font, Brushes.Black, layout);
		int lastInk = 0;
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				if (bitmap.GetPixel(x, y).R < 128)
				{
					lastInk = Math.Max(lastInk, y);
				}
			}
		}

		// The ink of the last line ends above its line box bottom.
		Assert.InRange(lastInk, m.Height - m.Lines[^1].Height, m.Height);
	}

	[Fact]
	public void CharacterRangesOfACssLayoutAreTheLineHeightAfterASimpleGdiMeasurement()
	{
		// The layout object of a thread is reused: a simple line measured in the GDI layout (ascent + descent) must not
		// give the character ranges of the next CSS layout, which has the line height of the CSS line box.
		using Font font = Data.Value.Font("Cmp Sans", 16F);
		using Font other = Data.Value.Font("Cmp Sans", 11F);
		using Bitmap bitmap = new(300, 100, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		using StringFormat format = new();
		format.SetMeasurableCharacterRanges([new CharacterRange(0, 3)]);

		g.TextLayoutMode = TextLayoutMode.Gdi;
		Assert.True(g.MeasureString("Hello", other).Height > 0);
		g.TextLayoutMode = TextLayoutMode.Css;
		CssTextMetrics m = CssTextMeasurer.Measure(Text, font, 100, new CssTextOptions { WhiteSpace = CssWhiteSpace.PreWrap, OverflowWrap = CssOverflowWrap.BreakWord });
		Region[] regions = g.MeasureCharacterRanges(Text, font, new RectangleF(0, 0, 100, 100), format);
		Assert.Equal(m.Lines[0].Height, regions[0].GetBounds(g).Height, 3);
	}

	[Fact]
	public void LineHeightParses()
	{
		Assert.True(CssLineHeight.Parse("normal").IsNormal);
		Assert.Equal(CssLineHeight.FromNumber(1.2F), CssLineHeight.Parse(" 1.2 "));
		Assert.Equal(CssLineHeight.FromNumber(1.5F), CssLineHeight.Parse("150%"));
		Assert.Equal(CssLineHeight.FromPixels(20F), CssLineHeight.Parse("20px"));
		Assert.Equal("20px", CssLineHeight.FromPixels(20).ToString());
		Assert.Throws<FormatException>(() => CssLineHeight.Parse("2em"));
		Assert.Throws<ArgumentOutOfRangeException>(() => CssLineHeight.FromNumber(-1));
	}

	[Fact]
	public void WhiteSpaceAndLineHeights()
	{
		using Font font = Data.Value.Font("Cmp Sans", 16F);
		CssTextMetrics normal = CssTextMeasurer.Measure("  a   b  ", font);
		CssTextMetrics single = CssTextMeasurer.Measure("a b", font);
		Assert.Equal(single.Size, normal.Size);
		CssTextMetrics pre = CssTextMeasurer.Measure("  a   b  ", font, 0, new CssTextOptions { WhiteSpace = CssWhiteSpace.Pre });
		Assert.True(pre.Width > normal.Width);
		CssTextMetrics lines = CssTextMeasurer.Measure("a\nb\nc", font, 0, new CssTextOptions { WhiteSpace = CssWhiteSpace.PreLine, LineHeight = CssLineHeight.FromNumber(1.2F) });
		Assert.Equal(3, lines.Lines.Count);
		Assert.Equal(3 * 19.1875F, lines.Height); // 16 x 1.2 = 19.2, truncated to 1/64 px
		Assert.Empty(CssTextMeasurer.Measure(string.Empty, font).Lines);
	}

	[Fact]
	public void ConcurrentMeasurementsAreIndependent()
	{
		using Font font = Data.Value.Font("Cmp Serif", 13.333F);
		float[] widths = [0, 60, 120, 240];
		SizeF[] cssExpected = new SizeF[widths.Length];
		SizeF[] gdiExpected = new SizeF[widths.Length];
		using (Bitmap bitmap = new(1, 1))
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			for (int i = 0; i < widths.Length; i++)
			{
				g.TextLayoutMode = TextLayoutMode.Css;
				cssExpected[i] = g.MeasureString(Text, font, new SizeF(widths[i], 0));
				g.TextLayoutMode = TextLayoutMode.Gdi;
				gdiExpected[i] = g.MeasureString(Text, font, new SizeF(widths[i], 0));
			}
		}

		Parallel.For(0, 64, new ParallelOptions { MaxDegreeOfParallelism = 8 }, k =>
		{
			using Font local = Data.Value.Font("Cmp Serif", 13.333F);
			using Bitmap bitmap = new(1, 1);
			using Graphics g = Graphics.FromImage(bitmap);
			g.TextLayoutMode = (k & 1) == 0 ? TextLayoutMode.Css : TextLayoutMode.Gdi;
			for (int round = 0; round < 20; round++)
			{
				int i = (k + round) % widths.Length;
				SizeF size = g.MeasureString(Text, local, new SizeF(widths[i], 0));
				Assert.Equal((k & 1) == 0 ? cssExpected[i] : gdiExpected[i], size);
				CssTextMetrics m = CssTextMeasurer.Measure(Text, local, widths[i], new CssTextOptions { WhiteSpace = CssWhiteSpace.PreWrap, OverflowWrap = CssOverflowWrap.BreakWord });
				Assert.Equal(cssExpected[i].Height, m.Height);
			}
		});
	}

	[Fact]
	public void GraphicsOptionsDefaultToPreWrapBreakWord()
	{
		using Font font = Data.Value.Font("Cmp Sans", 13.333F);
		using StringFormat noWrap = new(StringFormatFlags.NoWrap);
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		using Graphics explicitDefaults = Graphics.FromImage(bitmap);
		g.TextLayoutMode = TextLayoutMode.Css;
		explicitDefaults.TextLayoutMode = TextLayoutMode.Css;
		Assert.Null(g.CssTextOptions);
		explicitDefaults.CssTextOptions = new CssTextOptions
		{
			WhiteSpace = CssWhiteSpace.PreWrap,
			OverflowWrap = CssOverflowWrap.BreakWord,
			Platform = CssTextOptions.DefaultPlatform,
		};
		foreach (string text in OptionTexts)
		{
			foreach (float width in new[] { 0F, 37.5F, 100F })
			{
				Assert.Equal(g.MeasureString(text, font, new SizeF(width, 0)), explicitDefaults.MeasureString(text, font, new SizeF(width, 0)));
				Assert.Equal(g.MeasureString(text, font, new SizeF(width, 0), noWrap), explicitDefaults.MeasureString(text, font, new SizeF(width, 0), noWrap));
			}
		}

		// A new CssTextOptions has the CSS initial values (white-space: normal), which differ from null.
		g.CssTextOptions = new CssTextOptions();
		Assert.Equal(CssWhiteSpace.Normal, g.CssTextOptions!.WhiteSpace);
		Assert.NotEqual(explicitDefaults.MeasureString("  a  ", font), g.MeasureString("  a  ", font));
		g.CssTextOptions = null;
		Assert.Equal(explicitDefaults.MeasureString("  a  ", font), g.MeasureString("  a  ", font));
	}

	[Fact]
	public void GraphicsOptionsAreIgnoredInGdiMode()
	{
		using Font font = Data.Value.Font("Cmp Sans", 13.333F);
		using Bitmap bitmap = new(1, 1);
		using Graphics fresh = Graphics.FromImage(bitmap);
		using Graphics g = Graphics.FromImage(bitmap);
		g.CssTextOptions = new CssTextOptions { WhiteSpace = CssWhiteSpace.Normal, LineHeight = CssLineHeight.FromNumber(2F) };
		Assert.Equal(TextLayoutMode.Gdi, g.TextLayoutMode);
		foreach (string text in OptionTexts)
		{
			Assert.Equal(fresh.MeasureString(text, font, 100), g.MeasureString(text, font, 100));
		}
	}

	[Fact]
	public void GraphicsWithOptionsMatchesTheMeasurer()
	{
		using Font font = Data.Value.Font("Cmp Sans", 16F);
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		g.PageUnit = GraphicsUnit.Pixel;
		g.TextLayoutMode = TextLayoutMode.Css;

		// No StringFormat effects: no clipping, no trimming (the measurer's element).
		using StringFormat plain = new(StringFormatFlags.NoClip) { Trimming = StringTrimming.None };
		CssLineHeight[] lineHeights = [CssLineHeight.Normal, CssLineHeight.FromNumber(1.2F), CssLineHeight.FromPixels(23.5F)];
		int checkedCases = 0;
		foreach (CssWhiteSpace whiteSpace in Enum.GetValues(typeof(CssWhiteSpace)))
		{
			foreach (CssOverflowWrap overflowWrap in Enum.GetValues(typeof(CssOverflowWrap)))
			{
				foreach (CssLineHeight lineHeight in lineHeights)
				{
					var options = new CssTextOptions { WhiteSpace = whiteSpace, OverflowWrap = overflowWrap, LineHeight = lineHeight };
					g.CssTextOptions = options;
					foreach (string text in OptionTexts)
					{
						foreach (float width in new[] { 0F, 37.5F, 100F, 250F })
						{
							CssTextMetrics expected = CssTextMeasurer.Measure(text, font, width, options);
							SizeF size = g.MeasureString(text, font, new SizeF(width, 0), plain, out int fitted, out int lines);
							string id = $"{whiteSpace}/{overflowWrap}/{lineHeight} \"{text}\" in {width}";
							Assert.True(MathF.Abs(expected.Width - size.Width) <= 1E-3F, $"{id}: width {size.Width} != {expected.Width}");
							Assert.True(MathF.Abs(expected.Height - size.Height) <= 1E-3F, $"{id}: height {size.Height} != {expected.Height}");
							Assert.Equal(expected.Lines.Count, lines);
							Assert.Equal(text.Length, fitted);
							checkedCases++;
						}
					}
				}
			}
		}

		Assert.Equal(5 * 3 * 3 * OptionTexts.Length * 4, checkedCases);
	}

	[Fact]
	public void HotkeyPrefixIsRemovedBeforeWhiteSpaceCollapses()
	{
		using Font font = Data.Value.Font("Cmp Sans", 13.333F);
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TextLayoutMode = TextLayoutMode.Css;
		g.CssTextOptions = new CssTextOptions { WhiteSpace = CssWhiteSpace.Normal, LineHeight = CssLineHeight.FromNumber(1.2F) };
		using StringFormat show = new() { HotkeyPrefix = HotkeyPrefix.Show };
		using StringFormat hide = new() { HotkeyPrefix = HotkeyPrefix.Hide };
		SizeF expected = g.MeasureString("Save changes", font);
		Assert.Equal(expected, g.MeasureString("&Save  changes", font, PointF.Empty, show));
		Assert.Equal(expected, g.MeasureString(" &Save   changes ", font, PointF.Empty, hide));
		CssTextMetrics m = CssTextMeasurer.Measure("Save changes", font, 0, g.CssTextOptions);
		Assert.Equal(m.Width, expected.Width, 3);
		Assert.Equal(m.Height, expected.Height, 3);

		// Wrapped in a label's width: the same lines as the displayed text.
		SizeF wrapped = g.MeasureString("&Save  changes now", font, new SizeF(60, 0), show, out _, out int lines);
		CssTextMetrics wm = CssTextMeasurer.Measure("Save changes now", font, 60, g.CssTextOptions);
		Assert.Equal(wm.Lines.Count, lines);
		Assert.Equal(wm.Height, wrapped.Height, 3);
	}

	[Fact]
	public void NoWrapTurnsSoftWrappingOff()
	{
		using Font font = Data.Value.Font("Cmp Sans", 16F);
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		g.PageUnit = GraphicsUnit.Pixel;
		g.TextLayoutMode = TextLayoutMode.Css;
		using StringFormat noWrap = new(StringFormatFlags.NoWrap | StringFormatFlags.NoClip) { Trimming = StringTrimming.None };
		const string text = "  The quick  brown fox\n jumps over   the lazy dog  ";
		(CssWhiteSpace Option, CssWhiteSpace LaidOutAs)[] rules =
		[
			(CssWhiteSpace.Normal, CssWhiteSpace.NoWrap),
			(CssWhiteSpace.NoWrap, CssWhiteSpace.NoWrap),
			(CssWhiteSpace.PreWrap, CssWhiteSpace.Pre),
			(CssWhiteSpace.Pre, CssWhiteSpace.Pre),
			(CssWhiteSpace.PreLine, CssWhiteSpace.PreLine), // without soft wrapping: as in an unconstrained width
		];
		foreach ((CssWhiteSpace option, CssWhiteSpace laidOutAs) in rules)
		{
			g.CssTextOptions = new CssTextOptions { WhiteSpace = option, OverflowWrap = CssOverflowWrap.BreakWord };
			CssTextMetrics expected = CssTextMeasurer.Measure(text, font, 0, new CssTextOptions { WhiteSpace = laidOutAs });
			SizeF size = g.MeasureString(text, font, new SizeF(50, 0), noWrap, out _, out int lines);
			Assert.Equal(expected.Size, size);
			Assert.Equal(expected.Lines.Count, lines);
		}

		// Without the flag the same options wrap in 50 px.
		g.CssTextOptions = new CssTextOptions { WhiteSpace = CssWhiteSpace.PreLine };
		g.MeasureString(text, font, new SizeF(50, 0), null, out _, out int wrappedLines);
		Assert.True(wrappedLines > 2);
	}

	[Fact]
	public void OptionsAreCopiedSavedAndRestored()
	{
		using Font font = Data.Value.Font("Cmp Sans", 16F);
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TextLayoutMode = TextLayoutMode.Css;
		var normal = new CssTextOptions { WhiteSpace = CssWhiteSpace.Normal, LineHeight = CssLineHeight.FromNumber(1.2F) };
		g.CssTextOptions = normal;
		SizeF normalSize = g.MeasureString(Text, font, 100);

		// The setter and the getter copy: changing either instance does not change the graphics.
		normal.LineHeight = CssLineHeight.FromNumber(3F);
		g.CssTextOptions!.WhiteSpace = CssWhiteSpace.Pre;
		Assert.Equal(normalSize, g.MeasureString(Text, font, 100));
		Assert.Equal(CssWhiteSpace.Normal, g.CssTextOptions!.WhiteSpace);
		Assert.Equal(CssLineHeight.FromNumber(1.2F), g.CssTextOptions!.LineHeight);
		Assert.NotSame(g.CssTextOptions, g.CssTextOptions);

		GraphicsState state = g.Save();
		g.CssTextOptions = new CssTextOptions { WhiteSpace = CssWhiteSpace.Pre };
		SizeF preSize = g.MeasureString(Text, font, 100);
		Assert.NotEqual(normalSize, preSize);
		GraphicsContainer container = g.BeginContainer();
		Assert.Equal(CssWhiteSpace.Pre, g.CssTextOptions!.WhiteSpace);
		g.CssTextOptions = null;
		Assert.Null(g.CssTextOptions);
		g.EndContainer(container);
		Assert.Equal(CssWhiteSpace.Pre, g.CssTextOptions!.WhiteSpace);
		Assert.Equal(preSize, g.MeasureString(Text, font, 100));
		g.Restore(state);
		Assert.Equal(CssWhiteSpace.Normal, g.CssTextOptions!.WhiteSpace);
		Assert.Equal(normalSize, g.MeasureString(Text, font, 100));
	}

	[Fact]
	public void SharedOptionsAreThreadSafe()
	{
		var shared = new CssTextOptions { WhiteSpace = CssWhiteSpace.Normal, OverflowWrap = CssOverflowWrap.Anywhere, LineHeight = CssLineHeight.FromPixels(19F) };
		float[] widths = [0, 45, 120, 240];
		var expected = new SizeF[OptionTexts.Length, widths.Length];
		using (Font font = Data.Value.Font("Cmp Serif", 13.333F))
		using (Bitmap bitmap = new(1, 1))
		using (Graphics g = Graphics.FromImage(bitmap))
		{
			g.TextLayoutMode = TextLayoutMode.Css;
			g.CssTextOptions = shared;
			for (int t = 0; t < OptionTexts.Length; t++)
			{
				for (int i = 0; i < widths.Length; i++)
				{
					expected[t, i] = g.MeasureString(OptionTexts[t], font, new SizeF(widths[i], 0));
				}
			}
		}

		Parallel.For(0, 64, new ParallelOptions { MaxDegreeOfParallelism = 8 }, k =>
		{
			using Font local = Data.Value.Font("Cmp Serif", 13.333F);
			using Bitmap bitmap = new(1, 1);
			using Graphics g = Graphics.FromImage(bitmap);
			g.TextLayoutMode = TextLayoutMode.Css;
			for (int round = 0; round < 24; round++)
			{
				// Every thread assigns the same instance again; odd threads interleave the defaults.
				g.CssTextOptions = (k & 1) == 0 || (round & 1) == 0 ? shared : null;
				int t = (k + round) % OptionTexts.Length;
				int i = round % widths.Length;
				SizeF size = g.MeasureString(OptionTexts[t], local, new SizeF(widths[i], 0));
				if (g.CssTextOptions is not null)
				{
					Assert.Equal(expected[t, i], size);
				}

				CssTextMetrics m = CssTextMeasurer.Measure(OptionTexts[t], local, widths[i], shared);
				Assert.Equal(expected[t, i].Height, m.Height, 3);
			}
		});
	}

	[Fact]
	public void DrawStringWithOptionsFollowsTheLayout()
	{
		using Font font = Data.Value.Font("Cmp Sans", 16F);
		using Bitmap bitmap = new(200, 200, PixelFormat.Format32bppArgb);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TextLayoutMode = TextLayoutMode.Css;
		g.CssTextOptions = new CssTextOptions { WhiteSpace = CssWhiteSpace.Normal, LineHeight = CssLineHeight.FromNumber(1.75F) };
		const string text = "  The   quick brown   fox jumps  ";
		var layout = new RectangleF(0, 0, 100, 200);
		SizeF size = g.MeasureString(text, font, layout.Size, null, out _, out int lines);
		float lineHeight = MathF.Floor(16F * 1.75F * 64F) / 64F;
		Assert.Equal(lines * lineHeight, size.Height, 3);
		Assert.True(lines >= 2);

		g.Clear(Color.White);
		g.DrawString(text, font, Brushes.Black, layout);
		int inkLeft = int.MaxValue, inkRight = -1;
		var inkLines = new HashSet<int>();
		for (int y = 0; y < bitmap.Height; y++)
		{
			for (int x = 0; x < bitmap.Width; x++)
			{
				if (bitmap.GetPixel(x, y).R < 128)
				{
					inkLines.Add((int)(y / lineHeight));
					inkLeft = Math.Min(inkLeft, x);
					inkRight = Math.Max(inkRight, x);
				}
			}
		}

		// One run of ink per line box, the collapsed leading spaces removed, nothing beyond the measured width.
		Assert.Equal(Enumerable.Range(0, lines), inkLines.Order());
		Assert.InRange(inkLeft, 0, 2);
		Assert.True(inkRight <= MathF.Ceiling(size.Width), $"ink to {inkRight}, measured {size.Width}");
	}

	[Theory]
	[InlineData(CssTextPlatform.Windows, CssBrowser.Chromium)]
	[InlineData(CssTextPlatform.Linux, CssBrowser.Chromium)]
	[InlineData(CssTextPlatform.Windows, CssBrowser.Firefox)]
	[InlineData(CssTextPlatform.Linux, CssBrowser.Firefox)]
	public void GraphicsWithOptionsMatchesTheMeasurerOnTheComparisonCases(CssTextPlatform platform, CssBrowser browser)
	{
		Harness h = Data.Value;
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		g.PageUnit = GraphicsUnit.Pixel;
		g.TextLayoutMode = TextLayoutMode.Css;
		using StringFormat plain = new(StringFormatFlags.NoClip) { Trimming = StringTrimming.None };
		var failures = new List<string>();
		foreach (Case c in h.Cases.Values)
		{
			var options = new CssTextOptions { WhiteSpace = c.WhiteSpace, OverflowWrap = c.OverflowWrap, LineHeight = c.LineHeight, Platform = platform, Browser = browser };
			g.CssTextOptions = options;
			using Font font = h.Font(c.Family, c.Size, GraphicsUnit.Pixel, c.Style);
			CssTextMetrics m = CssTextMeasurer.Measure(c.Text, font, c.Width ?? 0, options);
			SizeF size = g.MeasureString(c.Text, font, new SizeF(c.Width ?? 0, 0), plain, out _, out int lines);
			if (MathF.Abs(m.Width - size.Width) > 1E-3F || MathF.Abs(m.Height - size.Height) > 1E-3F || m.Lines.Count != lines)
			{
				failures.Add($"{c.Id}: {size} != {m.Size}, {lines} != {m.Lines.Count} lines");
			}
		}

		Assert.True(h.Cases.Count > 2500);
		Assert.Empty(failures);
	}

	[Theory]
	[InlineData("chromium-windows", CssTextPlatform.Windows)]
	[InlineData("chromium-linux", CssTextPlatform.Linux)]
	public void MatchesChromium(string golden, CssTextPlatform platform)
	{
		(int total, int sameBreaks, int within, int exactSingle, int singles, _, List<string> failures) = CompareWithGolden(golden, platform, CssBrowser.Chromium);

		// The known differences: the font fallback of a character the font lacks, and breaks inside a ligature
		// (Chromium may break inside one with overflow-wrap and reshapes the parts).
		Assert.Equal(platform == CssTextPlatform.Linux ? AllCases : AllCases - LiberationCases, total);
		Assert.True(sameBreaks >= total * 0.99, $"{sameBreaks}/{total} same breaks: {string.Join("; ", failures)}");
		Assert.True(within >= total * 0.99, $"{within}/{total} within 0.5 px: {string.Join("; ", failures)}");
		Assert.True(exactSingle >= singles * 0.99, $"{exactSingle}/{singles} unwrapped cases exact to 1/64 px");
	}

	[Theory]
	[InlineData("firefox-windows", CssTextPlatform.Windows)]
	[InlineData("firefox-linux", CssTextPlatform.Linux)]
	public void MatchesFirefox(string golden, CssTextPlatform platform)
	{
		(int total, int sameBreaks, int within, int exactSingle, int singles, int exact, List<string> failures) = CompareWithGolden(golden, platform, CssBrowser.Firefox);

		// Measured (with the Arial cases, 2528): 2528/2528 same breaks on Windows and 2527/2528 on Linux (Firefox breaks
		// inside a ligature with overflow-wrap: anywhere), 2527/2528 exact (a character the font lacks is drawn with
		// another fallback font). The liberation cases are not measured in Firefox yet.
		Assert.Equal(AllCases - LiberationCases, total);
		string details = string.Join("; ", failures);
		Assert.True(sameBreaks >= total - 2, $"{sameBreaks}/{total} same breaks: {details}");
		Assert.True(within >= total - 2, $"{within}/{total} within 0.5 px: {details}");
		Assert.True(exact >= total - 3, $"{exact}/{total} exact (width to 1/64 px, height): {details}");
		Assert.True(exactSingle >= singles - 1, $"{exactSingle}/{singles} unwrapped cases exact to 1/64 px: {details}");
	}

	[Fact]
	public void BrowserDefaultsToChromiumAndIsCopied()
	{
		Assert.Equal(CssBrowser.Chromium, CssTextOptions.DefaultBrowser);
		Assert.Equal(CssBrowser.Chromium, new CssTextOptions().Browser);
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TextLayoutMode = TextLayoutMode.Css;
		g.CssTextOptions = new CssTextOptions { Browser = CssBrowser.Firefox };
		Assert.Equal(CssBrowser.Firefox, g.CssTextOptions!.Browser);
		GraphicsState state = g.Save();
		g.CssTextOptions = new CssTextOptions();
		Assert.Equal(CssBrowser.Chromium, g.CssTextOptions!.Browser);
		g.Restore(state);
		Assert.Equal(CssBrowser.Firefox, g.CssTextOptions!.Browser);
	}

	[Fact]
	public void DefaultBrowserAppliesToGraphicsWithoutOptions()
	{
		using Font font = Data.Value.Font("Cmp Liberation", 9F);
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		g.PageUnit = GraphicsUnit.Pixel;
		g.TextLayoutMode = TextLayoutMode.Css;
		using StringFormat format = new(StringFormatFlags.NoClip);
		CssBrowser saved = CssTextOptions.DefaultBrowser;
		try
		{
			SizeF chromium = g.MeasureString("eeeeeeeeee", font, PointF.Empty, format);
			CssTextOptions.DefaultBrowser = CssBrowser.Firefox;
			SizeF firefox = g.MeasureString("eeeeeeeeee", font, PointF.Empty, format);
			Assert.Equal(CssBrowser.Firefox, new CssTextOptions().Browser);
			Assert.Equal(new SizeF(50.0625F, 10F), chromium);
			Assert.Equal(new SizeF(50F, 11F), firefox);
		}
		finally
		{
			CssTextOptions.DefaultBrowser = saved;
		}
	}

	[Theory]
	[InlineData(CssTextPlatform.Windows)]
	[InlineData(CssTextPlatform.Linux)]
	public void FirefoxRoundsAdvancesToAppUnits(CssTextPlatform platform)
	{
		// Liberation Sans (like Arial) 9 px "e" is 1139 x 9 / 2048 = 5.00537 px: Firefox rounds each glyph to 1/60 px
		// (5), Chromium adds the exact advances and rounds the width up to 1/64 px.
		using Font font = Data.Value.Font("Cmp Liberation", 9F);
		CssTextMetrics firefox = CssTextMeasurer.Measure("eeeeeeeeee", font, 0, new CssTextOptions { Platform = platform, Browser = CssBrowser.Firefox });
		CssTextMetrics chromium = CssTextMeasurer.Measure("eeeeeeeeee", font, 0, new CssTextOptions { Platform = platform });
		Assert.Equal(50F, firefox.Width);
		Assert.Equal(50.0625F, chromium.Width);

		// 13.333 px: Firefox rounds the size to 1/60 px on Windows (800/60) and to 1/64 px on Linux (853/64); "n" is
		// 444.89/60 and 444.73/60 px, both 445/60 (measured).
		using Font tenPoint = Data.Value.Font("Cmp Sans", 13.333F);
		CssTextMetrics n = CssTextMeasurer.Measure("nnnnnn", tenPoint, 0, new CssTextOptions { Platform = platform, Browser = CssBrowser.Firefox });
		Assert.Equal(6 * 445F / 60F, n.Width, 3);
	}

	[Theory]
	[InlineData("Cmp Liberation", 9F, CssTextPlatform.Windows, 11F, 10F)]
	[InlineData("Cmp Liberation", 16F, CssTextPlatform.Windows, 18F, 18F)]
	[InlineData("Cmp Liberation", 16F, CssTextPlatform.Linux, 19F, 18F)]
	[InlineData("Cmp Caladea", 10F, CssTextPlatform.Windows, 12F, 12F)]
	[InlineData("Cmp Caladea", 10F, CssTextPlatform.Linux, 11F, 12F)]
	[InlineData("Cmp DejaVu", 28F, CssTextPlatform.Linux, 34F, 33F)]
	public void FirefoxLineHeightNormal(string family, float size, CssTextPlatform platform, float firefox, float chromium)
	{
		// Windows: ascent and descent rounded, the line gap rounded up (Arial 9 px: 8 + 2 + 1, Chromium 8 + 2 + 0).
		// Linux: the FreeType ascent and descent rounded up (Arial 16 px: 15 + 4), USE_TYPO_METRICS rounded (Caladea
		// 10 px: 9 + 2), at least the typo line height (DejaVu Sans 28 px: 26 + 7, typo 33.6 -> 34). Liberation Sans
		// has the vertical metrics of Arial.
		using Font font = Data.Value.Font(family, size);
		Assert.Equal(firefox, CssTextMeasurer.Measure("xH", font, 0, new CssTextOptions { Platform = platform, Browser = CssBrowser.Firefox }).Height);
		Assert.Equal(chromium, CssTextMeasurer.Measure("xH", font, 0, new CssTextOptions { Platform = platform }).Height);
	}

	[Fact]
	public void FirefoxLineHeightsAreAppUnits()
	{
		// 13.333 px x 1.2 = 800/60 x 1.2 = 960/60 = 16 px (Chromium truncates to 1/64 px: 15.984375); the half leading is
		// truncated to app units.
		using Font font = Data.Value.Font("Cmp Sans", 13.333F);
		var firefox = new CssTextOptions { Browser = CssBrowser.Firefox, LineHeight = CssLineHeight.FromNumber(1.2F) };
		CssTextMetrics m = CssTextMeasurer.Measure("one\ntwo", font, 0, new CssTextOptions { WhiteSpace = CssWhiteSpace.Pre, Browser = CssBrowser.Firefox, LineHeight = firefox.LineHeight });
		Assert.Equal(32F, m.Height);
		Assert.Equal(16F, m.Lines[1].Top);
		CssTextMetrics chromium = CssTextMeasurer.Measure("one\ntwo", font, 0, new CssTextOptions { WhiteSpace = CssWhiteSpace.Pre, LineHeight = firefox.LineHeight });
		Assert.Equal(2 * 15.984375F, chromium.Height);
	}

	[Theory]
	[InlineData(CssTextPlatform.Windows, 2F)]
	[InlineData(CssTextPlatform.Linux, 4 * 20F / 60F)]
	public void FirefoxSyntheticBoldWidensGlyphs(CssTextPlatform platform, float widening)
	{
		// Cmp Caladea has no bold face. Firefox on Windows adds 0.25 + 0.75 x 16 / 48 = 0.5 px to each glyph; on Linux
		// FreeType's 16 px / 48 = 21/64 px before the advance is rounded to app units ("i" 4.4375 + 0.328125 px ->
		// 286/60, 20/60 more than 266/60). Chromium does not change the advances.
		Harness h = Data.Value;
		using Font regular = h.Font("Cmp Caladea", 16F);
		using Font bold = h.Font("Cmp Caladea", 16F, GraphicsUnit.Pixel, FontStyle.Bold);
		var firefox = new CssTextOptions { Platform = platform, Browser = CssBrowser.Firefox };
		var chromium = new CssTextOptions { Platform = platform };
		Assert.Equal(widening, CssTextMeasurer.Measure("iiii", bold, 0, firefox).Width - CssTextMeasurer.Measure("iiii", regular, 0, firefox).Width, 3);
		Assert.Equal(CssTextMeasurer.Measure("iiii", regular, 0, chromium).Width, CssTextMeasurer.Measure("iiii", bold, 0, chromium).Width);
	}

	[Theory]
	[InlineData(CssTextPlatform.Windows, 0F, 0.5F)]
	[InlineData(CssTextPlatform.Linux, 20F / 60F, 20F / 60F)]
	public void FirefoxSyntheticBoldOfMonospacedFont(CssTextPlatform platform, float glyph, float space)
	{
		// Firefox on Windows does not widen the glyphs of a monospaced font (only the space); FreeType widens all.
		string dir = Path.GetDirectoryName(TestFontFiles.FindRepositoryFile(Path.Combine("tools", "CssTextCompare", "cases.json")))!;
		using var regularOnly = new PrivateFontCollection();
		regularOnly.AddFontFile(Path.Combine(dir, "fonts", "mono-r.ttf"));
		using Font regular = new(regularOnly.Families[0], 16F, FontStyle.Regular, GraphicsUnit.Pixel);
		using Font bold = new(regularOnly.Families[0], 16F, FontStyle.Bold, GraphicsUnit.Pixel);
		var options = new CssTextOptions { Platform = platform, Browser = CssBrowser.Firefox, WhiteSpace = CssWhiteSpace.Pre };
		Assert.Equal(3 * glyph, CssTextMeasurer.Measure("WiW", bold, 0, options).Width - CssTextMeasurer.Measure("WiW", regular, 0, options).Width, 3);
		Assert.Equal(space, CssTextMeasurer.Measure("W W", bold, 0, options).Width - CssTextMeasurer.Measure("W W", regular, 0, options).Width - (2 * glyph), 3);
	}

	[Theory]
	[InlineData("slash/separated/paths", 60F, "6,16", "")]
	[InlineData("https://example.com/path", 60F, "8,20", "")]
	[InlineData("a/1 b/2", 1F, "4", null)]
	[InlineData("2024-01-02", 1F, "5,8", null)]
	[InlineData("e-mail -5 -x", 1F, "2,7,10,11", null)]
	[InlineData("a!b C:\\Path", 1F, "2,4,6", null)]
	public void FirefoxBreaksAfterSolidus(string text, float width, string firefox, string? chromium)
	{
		// Firefox breaks after a solidus before a letter (Chromium keeps URLs and paths whole), not before a digit; after
		// a hyphen before a digit, but not at the start of a word ("-5"); and at the other UAX #14 opportunities.
		using Font font = Data.Value.Font("Cmp Sans", 16F);
		var options = new CssTextOptions { Browser = CssBrowser.Firefox };
		Assert.Equal(firefox, Breaks(text, CssTextMeasurer.Measure(text, font, width, options).Lines.Select(l => l.Start).ToList()));
		if (chromium is not null)
		{
			Assert.Equal(chromium, Breaks(text, CssTextMeasurer.Measure(text, font, width, new CssTextOptions()).Lines.Select(l => l.Start).ToList()));
		}
	}

	/// <summary>Lays the comparison cases out and compares them with a golden file of tools/CssTextCompare/golden.</summary>
	private static (int Total, int SameBreaks, int Within, int ExactSingle, int Singles, int Exact, List<string> Failures) CompareWithGolden(string golden, CssTextPlatform platform, CssBrowser browser)
	{
		Harness h = Data.Value;
		using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(TestFontFiles.FindRepositoryFile(Path.Combine("tools", "CssTextCompare", "golden", golden + ".json"))));
		int total = 0, sameBreaks = 0, within = 0, exactSingle = 0, singles = 0, exact = 0;
		var failures = new List<string>();
		foreach (JsonElement r in doc.RootElement.GetProperty("results").EnumerateArray())
		{
			Case c = h.Cases[r[0].GetString()!];
			float expectedWidth = r[1].GetSingle();
			float expectedHeight = r[2].GetSingle();
			JsonElement expectedLines = r[3];
			using Font font = h.Font(c.Family, c.Size, GraphicsUnit.Pixel, c.Style);
			CssTextMetrics m = CssTextMeasurer.Measure(c.Text, font, c.Width ?? 0, new CssTextOptions
			{
				WhiteSpace = c.WhiteSpace,
				OverflowWrap = c.OverflowWrap,
				LineHeight = c.LineHeight,
				Platform = platform,
				Browser = browser,
			});
			float width = c.Width is null ? m.Width : m.Lines.Count == 0 ? 0 : m.Lines.Max(l => l.Width);
			float dw = MathF.Abs(width - expectedWidth);
			float dh = MathF.Abs(m.Height - expectedHeight);
			bool breaks = Breaks(c.Text, m.Lines.Select(l => l.Start).ToList()) == Breaks(c.Text, expectedLines.EnumerateArray().Select(l => l[0].GetInt32()).ToList());
			total++;
			sameBreaks += breaks ? 1 : 0;
			// The golden values are rounded to 1/64 px (Firefox's are in 1/60 px): compare rounded values, to 1/64 px.
			bool exactSize = MathF.Abs(Round64(width) - expectedWidth) <= (1F / 64F) + 1E-4F && MathF.Abs(Round64(m.Height) - expectedHeight) <= (1F / 64F) + 1E-4F;
			exact += breaks && exactSize ? 1 : 0;
			within += breaks && dw <= 0.5F && dh <= 0.5F ? 1 : 0;
			if (c.Kind is "single" or "kern" or "lineheight" or "multiline")
			{
				singles++;
				exactSingle += browser == CssBrowser.Firefox ? (exactSize ? 1 : 0) : dw <= (1F / 64F) + 1E-4F && dh <= 1E-4F ? 1 : 0;
			}

			if (!breaks || !exactSize)
			{
				failures.Add($"{c.Id}: dW {dw:0.###} dH {dh:0.###} breaks {(breaks ? "same" : "differ")}");
			}
		}

		return (total, sameBreaks, within, exactSingle, singles, exact, failures);
	}

	/// <summary>Rounds to 1/64 px, as the comparison harness stores the browser measurements.</summary>
	private static float Round64(float value) => MathF.Round(value * 64F) / 64F;

	/// <summary>The offsets of the first non-white-space character of each line after the first.</summary>
	private static string Breaks(string text, List<int> starts)
	{
		var result = new List<int>();
		for (int k = 1; k < starts.Count; k++)
		{
			int s = starts[k];
			while (s < text.Length && char.IsWhiteSpace(text[s]))
			{
				s++;
			}

			result.Add(s);
		}

		return string.Join(",", result);
	}

	[SkippableFact]
	public void EmojiSequencesMeasureAsOneGlyphOfTheColorEmojiFont()
	{
		// Chromium on Linux (Noto Color Emoji, 16 px): each sequence is one glyph of the color emoji font, 19.97 px
		// (the font's hmtx advance gives 19.92 px), whatever the font of the text; text around it keeps its font.
		if (!HasNotoColorEmoji())
		{
			throw new SkipException("Noto Color Emoji is not installed.");
		}

		using Font font = new("Liberation Sans", 16F, FontStyle.Regular, GraphicsUnit.Pixel);
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TextLayoutMode = TextLayoutMode.Css;
		StringFormat format = (StringFormat)StringFormat.GenericTypographic.Clone();
		format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
		float Width(string text) => g.MeasureString(text, font, PointF.Empty, format).Width;

		float emoji = Width("\U0001F600");
		Assert.InRange(emoji, 19.4F, 20.5F);
		string[] sequences =
		[
			"\U0001F44D", // thumbs up: Liberation Sans and DejaVu Sans do not have it, Unifont Upper does (16 px)
			"\U0001F44D\U0001F3FD", // with a skin tone (two Unifont glyphs before: 32 px)
			"\U0001F468\u200D\U0001F469\u200D\U0001F467", // family (48 px)
			"\U0001F468\u200D\U0001F469\u200D\U0001F467\u200D\U0001F466",
			"\U0001F469\U0001F3FD\u200D\U0001F4BB", // technologist with a skin tone
			"\u2764\uFE0F", // red heart with VS16: the color font although DejaVu Sans has U+2764
			"\U0001F1E9\U0001F1EA", // flag
			"1\uFE0F\u20E3", // keycap
			"\U0001F3F3\uFE0F\u200D\U0001F308", // rainbow flag: VS16 inside the ligature
			"\U0001F468\U0001F3FB\u200D\u2764\uFE0F\u200D\U0001F468\U0001F3FF",
			"\U0001F3F4\U000E0067\U000E0062\U000E0065\U000E006E\U000E0067\U000E007F", // England
		];
		foreach (string sequence in sequences)
		{
			Assert.Equal(emoji, Width(sequence), 0.01F);
		}

		Assert.Equal(2 * emoji, Width("\U0001F1E9\U0001F1EA\U0001F1FA\U0001F1F8"), 0.01F);
		Assert.Equal(Width("ab") + emoji, Width("a\U0001F44D\U0001F3FDb"), 0.01F);
		Assert.Equal(Width("abcd") + emoji, Width("ab\U0001F468\u200D\U0001F469\u200D\U0001F467cd"), 0.01F);

		// VS15 asks for a text font; a lone regional indicator is text too.
		Assert.True(Width("\u263A\uFE0E") < 18F);
		Assert.True(Width("\U0001F1E9") < 18F);

		// A font that has a single emoji keeps it (Chromium: U+1F600 in DejaVu Sans is DejaVu's 16.69 px), but not
		// with VS16 when the font has no such variation sequence.
		using Font dejaVu = new("DejaVu Sans", 16F, FontStyle.Regular, GraphicsUnit.Pixel);
		if (dejaVu.Name == "DejaVu Sans")
		{
			Assert.Equal(16.69F, g.MeasureString("\U0001F600", dejaVu, PointF.Empty, format).Width, 0.01F);
			Assert.Equal(emoji, g.MeasureString("\U0001F600\uFE0F", dejaVu, PointF.Empty, format).Width, 0.01F);
			Assert.Equal(emoji, g.MeasureString("\U0001F44D\U0001F3FD", dejaVu, PointF.Empty, format).Width, 0.01F);
		}

		// The GDI+ layout keeps its per character fallback.
		g.TextLayoutMode = TextLayoutMode.Gdi;
		Assert.True(g.MeasureString("\U0001F468\u200D\U0001F469\u200D\U0001F467", font, PointF.Empty, format).Width > 2 * emoji);
	}

	private static bool HasNotoColorEmoji()
	{
		foreach (string root in new[] { "/usr/share/fonts", "/usr/local/share/fonts" })
		{
			if (Directory.Exists(root) && Directory.EnumerateFiles(root, "NotoColorEmoji.ttf", SearchOption.AllDirectories).Any())
			{
				return true;
			}
		}

		return false;
	}

	private sealed record Case(string Id, string Kind, string Family, FontStyle Style, float Size, string Text, float? Width, CssWhiteSpace WhiteSpace, CssOverflowWrap OverflowWrap, CssLineHeight LineHeight);

	/// <summary>The cases and fonts of tools/CssTextCompare.</summary>
	private sealed class Harness
	{
		private readonly PrivateFontCollection fonts = new();
		private readonly Dictionary<string, string> familyNames = [];

		public Harness()
		{
			string dir = Path.GetDirectoryName(TestFontFiles.FindRepositoryFile(Path.Combine("tools", "CssTextCompare", "cases.json")))!;
			foreach (string file in Directory.GetFiles(Path.Combine(dir, "fonts"), "*.ttf").Order(StringComparer.Ordinal))
			{
				this.fonts.AddFontFile(file);
			}

			using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, "cases.json")));
			foreach (JsonProperty f in doc.RootElement.GetProperty("families").EnumerateObject())
			{
				this.familyNames[f.Name] = f.Value.GetProperty("name").GetString()!;
			}

			foreach (JsonElement c in doc.RootElement.GetProperty("cases").EnumerateArray())
			{
				JsonElement lh = c.GetProperty("lineHeight");
				var item = new Case(
					c.GetProperty("id").GetString()!,
					c.GetProperty("kind").GetString()!,
					this.familyNames[c.GetProperty("family").GetString()!],
					(c.GetProperty("bold").GetBoolean() ? FontStyle.Bold : 0) | (c.GetProperty("italic").GetBoolean() ? FontStyle.Italic : 0),
					c.GetProperty("size").GetSingle(),
					c.GetProperty("text").GetString()!,
					c.GetProperty("width").ValueKind == JsonValueKind.Null ? null : c.GetProperty("width").GetSingle(),
					c.GetProperty("whiteSpace").GetString() switch
					{
						"nowrap" => CssWhiteSpace.NoWrap,
						"pre" => CssWhiteSpace.Pre,
						"pre-wrap" => CssWhiteSpace.PreWrap,
						"pre-line" => CssWhiteSpace.PreLine,
						_ => CssWhiteSpace.Normal,
					},
					c.GetProperty("overflowWrap").GetString() switch
					{
						"break-word" => CssOverflowWrap.BreakWord,
						"anywhere" => CssOverflowWrap.Anywhere,
						_ => CssOverflowWrap.Normal,
					},
					CssLineHeight.Parse(lh.ValueKind == JsonValueKind.Number ? lh.GetRawText() : lh.GetString()!));
				this.Cases[item.Id] = item;
			}
		}

		public Dictionary<string, Case> Cases { get; } = [];

		public Font Font(string family, float size, GraphicsUnit unit = GraphicsUnit.Pixel, FontStyle style = FontStyle.Regular)
			=> new(this.fonts.Families.First(f => f.Name == family), size, style, unit);
	}

	[Fact]
	public void SeparatorsLoneSurrogatesAndControlCharactersMeasureAsInChromium()
	{
		// Wisej QA #3106: Chromium does not break the line at U+2028, U+2029 or U+0085, draws a lone surrogate as U+FFFD
		// and, on Windows, every control character as the missing glyph of the font.
		using Font font = Data.Value.Font("Cmp Sans", 16F);
		var windows = new CssTextOptions { WhiteSpace = CssWhiteSpace.Pre, Platform = CssTextPlatform.Windows };
		var linux = new CssTextOptions { WhiteSpace = CssWhiteSpace.Pre, Platform = CssTextPlatform.Linux };
		CssTextMetrics Measure(string text, CssTextOptions options) => CssTextMeasurer.Measure(text, font, 0, options);

		foreach (CssTextOptions options in new[] { windows, linux })
		{
			CssTextMetrics spaced = Measure("a b", options);
			foreach (string separator in new[] { "\u2028", "\u2029" })
			{
				CssTextMetrics m = Measure("a" + separator + "b", options);
				Assert.Single(m.Lines);
				Assert.Equal(spaced.Width, m.Width);
			}

			Assert.Equal(Measure("a\uFFFDb", options).Width, Measure("a\uD83Db", options).Width);
			Assert.Equal(Measure("a\uFFFDb", options).Width, Measure("a\uDC00b", options).Width);
		}

		// Windows: each control character (U+0085 included) is a box as wide as the font's .notdef; with Gulim or PMingLiU
		// installed, Chromium draws a control character with the first of them that has it (the fonts of its kind in
		// FontScriptMap.GetChromiumWindowsCommonList, TextLayout.IsCssControlFont): the glyph of that font, with its advance
		// (which can be none). That advance is measured with the font as the primary font, which takes the glyph directly.
		float plain = Measure("ab", windows).Width;
		float box = Measure("a\0b", windows).Width - plain;
		Assert.True(box > 1F);
		static bool HasGlyph(string family, char c)
			=> InstalledFonts.Index.Match(FontRegistry.ApplyAlias(family), FontStyleFlags.Regular) is { } match
			&& match.Face.FamilyName == family
			&& InstalledFonts.GetLayoutFace(match)?.GetGlyph(c) is > 0;
		float ControlAdvance(char c)
		{
			string? family = FontScriptMap.GetChromiumWindowsCommonList(c)?.FirstOrDefault(n => n is "Gulim" or "PMingLiU" && HasGlyph(n, c));
			if (family is null)
			{
				return box;
			}

			using var controlFont = new Font(family, 16F, FontStyle.Regular, GraphicsUnit.Pixel);
			return CssTextMeasurer.Measure("a" + c + "b", controlFont, 0, windows).Width - CssTextMeasurer.Measure("ab", controlFont, 0, windows).Width;
		}

		void AssertControlBoxes(string controls)
		{
			float expected = plain;
			foreach (char c in controls)
			{
				expected += ControlAdvance(c);
			}

			Assert.Equal(expected, Measure("a" + controls + "b", windows).Width, 3);
		}

		AssertControlBoxes("\u000B");
		AssertControlBoxes("\u0085");
		AssertControlBoxes("\u0001\u0002\u001F");
		Assert.Single(Measure("a\u0085b", windows).Lines);

		// Linux: control characters keep no width, U+0085 measures as a space.
		Assert.Equal(plain, Measure("a\0b", linux).Width, 3);
		Assert.Single(Measure("a\u0085b", linux).Lines);
		Assert.Equal(Measure("a b", linux).Width, Measure("a\u0085b", linux).Width);

		// Windows: a private-use character the font does not have is its missing glyph, without fallback.
		Assert.Equal(plain + box, Measure("a\uE9A8b", windows).Width, 3);

		// Line feed and carriage return still break the line.
		Assert.Equal(2, Measure("a\nb", windows).Lines.Count);
		Assert.Equal(2, Measure("a\rb", windows).Lines.Count);
	}

	[Fact]
	public void UnicodeSpacesTheFontLacksMeasureAsInChromium()
	{
		// Wisej QA #3106, point 10: a space character the font does not have comes from a fallback font, else it is the
		// space glyph with the width HarfBuzz synthesizes (Chromium); it was the font's missing glyph. Liberation Sans
		// has neither U+205F (4/18 em) nor U+3000 (1 em); a fallback font that has them gives about the same widths.
		using Font font = Data.Value.Font("Cmp Sans", 16F);
		var options = new CssTextOptions { WhiteSpace = CssWhiteSpace.Pre };
		float Width(string text) => CssTextMeasurer.Measure(text, font, 0, options).Width;
		float plain = Width("ab");
		Assert.Equal(16F * 4F / 18F, Width("a\u205Fb") - plain, 0.05F);
		Assert.Equal(16F, Width("a\u3000b") - plain, 0.05F);

		// The spaces Liberation Sans has keep their own widths (U+2002 1024 and U+2003 2048 of 2048 units).
		Assert.Equal(8F, Width("a\u2002b") - plain, 0.01F);
		Assert.Equal(16F, Width("a\u2003b") - plain, 0.01F);
	}

	[Fact]
	public void ALineGrowsWithATallerFallbackFontAsInChromium()
	{
		// Wisej QA #3106, point 3: with line-height: normal, a line where a fallback font draws a character is as tall as
		// the boxes of all its fonts (Chromium); every line had the height of the primary font. The fallback font here
		// is built for the test: one glyph (U+E9A7), ascent 1500, descent 500 of 1000 units (24 + 8 px at 16 px).
		const char Tall = '\uE9A7';
		var builder = new System.Drawing.Engine.Tests.Text.OpenType.TestFontBuilder { FamilyName = "SDM Tall Fallback " + Guid.NewGuid().ToString("N"), Ascender = 1500, Descender = -500, LineGap = 0 };
		builder.Glyphs.Add(new System.Drawing.Engine.Tests.Text.OpenType.TtGlyph { Advance = 600, Contours = { new System.Drawing.Engine.Tests.Text.OpenType.TtPoint[] { new(50, 0), new(50, 1400), new(550, 1400), new(550, 0) } } });
		builder.CharMap[Tall] = 1;
		FontRegistry.AddMemoryFont(builder.Build());

		// (The Linux platform: on Windows a private-use character the font lacks takes no fallback font.)
		using Font font = Data.Value.Font("Cmp Sans", 16F);
		var options = new CssTextOptions { WhiteSpace = CssWhiteSpace.Pre, Platform = CssTextPlatform.Linux };
		CssTextMetrics plain = CssTextMeasurer.Measure("ab", font, 0, options);
		Assert.Equal(18F, plain.Height); // Liberation Sans 16 px: 14 above the baseline, 4 below

		CssTextMetrics tall = CssTextMeasurer.Measure("a" + Tall + "b", font, 0, options);
		Assert.Equal(24F + 8F, tall.Height);

		// Only the line with the fallback font grows; the next line starts below it.
		CssTextMetrics lines = CssTextMeasurer.Measure("a" + Tall + "\nb", font, 0, options);
		Assert.Equal(32F + 18F, lines.Height);
		Assert.Equal(2, lines.Lines.Count);

		// A line height that is not normal keeps every line at that height.
		CssTextMetrics fixedHeight = CssTextMeasurer.Measure("a" + Tall + "\nb", font, 0, new CssTextOptions { WhiteSpace = CssWhiteSpace.Pre, Platform = CssTextPlatform.Linux, LineHeight = CssLineHeight.FromPixels(20F) });
		Assert.Equal(40F, fixedHeight.Height);
	}

	[Fact]
	public void ChromiumOnWindowsTakesTheWindowsAscentAndDescent()
	{
		// Wisej QA #3106, point 6: Chromium on Windows (DirectWrite) takes the line from the OS/2 Windows ascent and descent,
		// FreeType (Linux) from hhea. Calibri's differ: hhea 1536 + 512 + 452, Windows 1950 + 550 of 2048 units. At 12 px
		// that is 9 + 3 + 3 = 15 px from hhea and 11 + 3 = 14 px in Chromium on Windows (Calibri lines were 1 px too high).
		string family = "SDM Calibri Metrics " + Guid.NewGuid().ToString("N");
		var builder = new System.Drawing.Engine.Tests.Text.OpenType.TestFontBuilder
		{
			FamilyName = family, UnitsPerEm = 2048, Ascender = 1536, Descender = -512, LineGap = 452, WinAscent = 1950, WinDescent = 550,
		};
		builder.Glyphs.Add(new System.Drawing.Engine.Tests.Text.OpenType.TtGlyph { Advance = 1000, Contours = { new System.Drawing.Engine.Tests.Text.OpenType.TtPoint[] { new(100, 0), new(100, 900), new(900, 900), new(900, 0) } } });
		builder.CharMap['x'] = 1;
		FontRegistry.AddMemoryFont(builder.Build());
		using Font font = new(family, 12F, GraphicsUnit.Pixel);
		float Height(CssTextPlatform platform) => CssTextMeasurer.Measure("x", font, 0, new CssTextOptions { WhiteSpace = CssWhiteSpace.Pre, Platform = platform }).Height;
		Assert.Equal(14F, Height(CssTextPlatform.Windows));
		Assert.Equal(15F, Height(CssTextPlatform.Linux));
	}

	[Fact]
	public void ChromiumOnWindowsFallbackFontsComeFirst()
	{
		// Wisej QA #3106, point 3 (fallback fonts): the fonts Chromium 153 on Windows Server 2025 reported for the QA
		// scripts. They lead the chain of the CSS layout with the Windows platform; the other lists follow, so
		// machines without these fonts fall back as before.
		Assert.Equal("Sylfaen", FontScriptMap.GetChromiumWindowsList(ScriptClass.Georgian)[0]);
		Assert.Equal("Tahoma", FontScriptMap.GetChromiumWindowsList(ScriptClass.Thai)[0]);
		Assert.Equal("Nirmala UI", FontScriptMap.GetChromiumWindowsList(ScriptClass.Devanagari)[0]);
		Assert.Equal("Leelawadee UI", FontScriptMap.GetChromiumWindowsList(ScriptClass.Khmer)[0]);
		Assert.Equal("Microsoft YaHei", FontScriptMap.GetChromiumWindowsList(ScriptClass.Han)[0]);
		Assert.Equal("Yu Gothic", FontScriptMap.GetChromiumWindowsList(ScriptClass.Hiragana)[0]);
		Assert.Equal("Malgun Gothic", FontScriptMap.GetChromiumWindowsList(ScriptClass.Hangul)[0]);
		Assert.Empty(FontScriptMap.GetChromiumWindowsList(ScriptClass.Latin));
		Assert.Equal("Microsoft YaHei", FontScriptMap.GetChromiumWindowsCommonList(0x3000)![0]);
		Assert.Equal("Cambria Math", FontScriptMap.GetChromiumWindowsCommonList(0x2192)![0]);
		Assert.Equal("Times New Roman", FontScriptMap.GetChromiumWindowsCommonList(0x2074)![0]);
		Assert.Null(FontScriptMap.GetChromiumWindowsCommonList('a'));
		Assert.Equal("SimSun-ExtB", FontScriptMap.GetChromiumWindowsCommonList(0x20BB7)![0]);
		Assert.Equal("Segoe UI Historic", FontScriptMap.GetChromiumWindowsList(ScriptClass.Gothic)[0]);

		// Control characters and the replacement character (Chromium 153: Gulim, PMingLiU and Tahoma); none for NUL, tab
		// and the line breaks.
		Assert.Equal("Gulim", FontScriptMap.GetChromiumWindowsCommonList(0x01)![0]);
		Assert.Equal("PMingLiU", FontScriptMap.GetChromiumWindowsCommonList(0x85)![0]);
		Assert.Equal("Tahoma", FontScriptMap.GetChromiumWindowsCommonList(0xFFFD)![0]);
		Assert.Null(FontScriptMap.GetChromiumWindowsCommonList(0));
		Assert.Null(FontScriptMap.GetChromiumWindowsCommonList('\t'));

		// GDI+ itself takes Segoe UI for Georgian and Armenian (Windows Server 2025), Chromium Sylfaen and Times New Roman.
		Assert.Equal("Segoe UI", FontScriptMap.GetSharedFallbackList(ScriptClass.Georgian)[0]);
		Assert.Equal("Segoe UI", FontScriptMap.GetSharedFallbackList(ScriptClass.Armenian)[0]);
	}

	[Theory]
	[InlineData(10F)]
	[InlineData(11F)]
	[InlineData(14F)]
	public void FractionalPixelSizesMeasureWholeLines(float points)
	{
		// Wisej QA #3109: 10 pt is 13.333333 world units but 13.333332 CSS px in float; the line measured 17.000002 and
		// Size.Ceiling made it one pixel too high. Lines are whole pixels and widths whole 1/64 px, as in Chromium.
		using var bitmap = new Bitmap(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TextLayoutMode = TextLayoutMode.Css;
		using var font = new Font(FontFamily.GenericSansSerif, points, FontStyle.Regular, GraphicsUnit.Point);
		SizeF size = g.MeasureString("Hello World", font);
		Assert.Equal(MathF.Round(size.Height), size.Height);
		Assert.Equal(MathF.Round(size.Width * 64F) / 64F, size.Width);
	}

	[Fact]
	public void ChromiumOnWindowsFallsBackToTimesNewRomanFirst()
	{
		// Chromium 153 on Windows Server 2025: Hebrew, Arabic and Armenian in a font without them, and Latin in Marlett or
		// Segoe MDL2 Assets, take Times New Roman (its standard font) before the platform fallback; Georgian takes Sylfaen
		// only because Times New Roman has no Georgian.
		FontRegistry.AddAlias("Times New Roman", "Liberation Serif");
		try
		{
			using var family = new FontFamily(GenericFontFamilies.SansSerif);
			Engine.Text.Layout.LayoutFace primary = family.GetLayoutFace(FontStyle.Regular);
			FontFallbackSource source = FontFallbackSource.Get(FontStyle.Regular);
			var chain = source.GetFallbackChain("\u05E9\u05DC\u05D5\u05DD", primary, chromiumWindows: true);
			if (chain.Count == 0 || chain[0].Face.FamilyName is not ("Times New Roman" or "Liberation Serif"))
			{
				Assert.DoesNotContain(chain, f => f.Face.FamilyName is "Times New Roman" or "Liberation Serif");
				return;
			}

			IReadOnlyList<Engine.Text.Layout.LayoutFace> gdi = source.GetFallbackChain("\u05E9\u05DC\u05D5\u05DD", primary);
			Assert.NotEqual(chain[0].Face.FamilyName, gdi.Count > 0 ? gdi[0].Face.FamilyName : null);
		}
		finally
		{
			FontRegistry.RemoveAlias("Times New Roman");
		}
	}
}
