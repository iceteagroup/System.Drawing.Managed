// Copyright (c) Ice Tea Group LLC.

using System.Drawing.Concurrency;
using System.Drawing.Text;
using Xunit;

namespace System.Drawing.WinForms.Tests;

/// <summary><see cref="TextMeasurer"/> against <c>Graphics.MeasureString</c>.</summary>
public class TextMeasurerTests
{
	private static readonly string Family = RegisterFamily();

	private static readonly string?[] Texts =
	[
		null,
		string.Empty,
		"Hello",
		"The quick brown fox jumps over the lazy dog",
		"two  spaces\tand tabs  ",
		"line\nfeeds\r\n\n&more",
		"Supercalifragilisticexpialidocious",
	];

	public static TheoryData<float, float, GraphicsUnit> Cases()
	{
		TheoryData<float, float, GraphicsUnit> data = [];
		foreach (float dpi in new[] { 72F, 96F, 120F, 144F, 300F })
		{
			data.Add(dpi, 9F, GraphicsUnit.Point);
			data.Add(dpi, 13.5F, GraphicsUnit.Pixel);
			data.Add(dpi, 13.5F, GraphicsUnit.World);
			data.Add(dpi, 5F, GraphicsUnit.Millimeter);
			data.Add(dpi, 0.2F, GraphicsUnit.Inch);
			data.Add(dpi, 50F, GraphicsUnit.Document);
		}

		return data;
	}

	[Theory]
	[MemberData(nameof(Cases))]
	public void MeasuresLikeAGraphics(float dpi, float size, GraphicsUnit unit)
	{
		using Bitmap bitmap = new(1, 1);
		bitmap.SetResolution(dpi, dpi);
		using Graphics g = Graphics.FromImage(bitmap);
		using Font font = new(Family, size, FontStyle.Bold, unit);
		using StringFormat trimmed = new(StringFormatFlags.LineLimit) { Trimming = StringTrimming.EllipsisWord, HotkeyPrefix = HotkeyPrefix.Show };
		foreach (StringFormat? format in new[] { null, StringFormat.GenericTypographic, trimmed })
		{
			foreach (string? text in Texts)
			{
				Assert.Equal(g.MeasureString(text, font, 0, format), TextMeasurer.MeasureString(text, font, format: format, dpi: dpi));
				Assert.Equal(g.MeasureString(text, font, 90, format), TextMeasurer.MeasureString(text, font, 90, format, dpi));

				SizeF area = new(90.5F, 40);
				SizeF expected = g.MeasureString(text, font, area, format, out int characters, out int lines);
				Assert.Equal(expected, TextMeasurer.MeasureString(text, font, area, format, dpi));
				Assert.Equal(expected, TextMeasurer.MeasureString(text, font, area, format, out int fitted, out int filled, dpi));
				Assert.Equal((characters, lines), (fitted, filled));
			}
		}
	}

	[Theory]
	[MemberData(nameof(Cases))]
	public void OneSimpleLineMeasuresLikeTheLayout(float dpi, float size, GraphicsUnit unit)
	{
		// The default format as an object goes through the layout; null takes the short path for one line of ASCII.
		using StringFormat layout = new();
		string[] texts = ["W", "Lap 1: 1:23.456", "  lead", "trail   ", "   ", "A&B && C", "~!@#$%^*()_+{}|", "42.1\u00B0C", "e\u0301", "a\tb", "a\nb", "a\u007Fb"];
		foreach (FontStyle style in new[] { FontStyle.Regular, FontStyle.Bold, FontStyle.Italic })
		{
			using Font font = new(Family, size, style, unit);
			foreach (string text in texts)
			{
				SizeF expected = TextMeasurer.MeasureString(text, font, SizeF.Empty, layout, out int characters, out int lines, dpi);
				Assert.Equal(expected, TextMeasurer.MeasureString(text, font, SizeF.Empty, null, out int fitted, out int filled, dpi));
				Assert.Equal((characters, lines), (fitted, filled));
			}
		}
	}

	[Fact]
	public void DefaultsToTheResolutionOfANewBitmap()
	{
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		using Font font = new(Family, 9F);
		SizeF size = TextMeasurer.MeasureString("Hello", font);
		Assert.True(size.Width > 0 && size.Height > 0);
		Assert.Equal(g.MeasureString("Hello", font), size);
		Assert.NotEqual(size, TextMeasurer.MeasureString("Hello", font, dpi: 144));
	}

	[Fact]
	public void TheHintAndTheTransformationDoNotChangeMeasureString()
	{
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		using Font font = new(Family, 9F);
		g.ScaleTransform(1.37F, 1.37F);
		foreach (TextRenderingHint hint in Enum.GetValues<TextRenderingHint>())
		{
			g.TextRenderingHint = hint;
			Assert.Equal(g.MeasureString(Texts[3], font, 90), TextMeasurer.MeasureString(Texts[3], font, 90));
		}
	}

	public static TheoryData<string, StringFormat?> Formats()
	{
		static StringFormat Tabs(StringFormat format, float first, params float[] stops)
		{
			format.SetTabStops(first, stops);
			return format;
		}

		return new()
		{
			{ "default", null },
			{ "tab stops", Tabs(new StringFormat(), 0F, 50F, 80F, 30F) },
			{ "tab stops with an offset", Tabs(new StringFormat(), 12.5F, 40F) },
			{ "tab stops without wrapping", Tabs(new StringFormat(StringFormatFlags.NoWrap), 0F, 100F, 20F) },
			{ "typographic with tab stops", Tabs(new StringFormat(StringFormat.GenericTypographic), 0F, 70F) },
			{ "trailing spaces", new StringFormat(StringFormatFlags.MeasureTrailingSpaces) },
			{ "ellipsis", new StringFormat(StringFormatFlags.LineLimit) { Trimming = StringTrimming.EllipsisWord } },
			{ "path ellipsis", new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisPath } },
			{ "hotkey shown", new StringFormat { HotkeyPrefix = HotkeyPrefix.Show } },
			{ "hotkey hidden", new StringFormat { HotkeyPrefix = HotkeyPrefix.Hide } },
			{ "centered", new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Far } },
			{ "right to left", new StringFormat(StringFormatFlags.DirectionRightToLeft) },
			{ "vertical", Tabs(new StringFormat(StringFormatFlags.DirectionVertical), 0F, 60F) },
		};
	}

	[Theory]
	[MemberData(nameof(Formats))]
	public void CssMeasuresLikeAGraphicsWithAFormat(string name, StringFormat? format)
	{
		Assert.NotNull(name);
		using Bitmap bitmap = new(1, 1);
		using Graphics g = Graphics.FromImage(bitmap);
		g.TextLayoutMode = TextLayoutMode.Css;
		foreach (Font font in new[] { new Font(Family, 10F), new Font(Family, 13.5F, GraphicsUnit.Pixel) })
		{
			foreach (CssTextOptions options in new[] { new CssTextOptions(), new CssTextOptions { WhiteSpace = CssWhiteSpace.PreWrap, OverflowWrap = CssOverflowWrap.BreakWord, LineHeight = CssLineHeight.FromNumber(1.5F) } })
			{
				g.CssTextOptions = options;
				foreach (string? text in Texts.Append("a\tb\tccc\td\n\te"))
				{
					foreach (SizeF area in new[] { SizeF.Empty, new SizeF(90F, 0F), new SizeF(90.5F, 40F), new SizeF(400F, 30F) })
					{
						SizeF expected = g.MeasureString(text, font, area, format, out int characters, out int lines);
						CssTextMetrics actual = CssTextMeasurer.Measure(text, font, area, format, options);
						Assert.Equal(expected, actual.Size);
						Assert.Equal((characters, lines), (actual.CharactersFitted, actual.LinesFilled));
					}
				}
			}

			font.Dispose();
		}
	}

	[Fact]
	public void CssTabStopsMoveTheText()
	{
		using Font font = new(Family, 14F, GraphicsUnit.Pixel);
		using StringFormat format = new();
		format.SetTabStops(0F, [50F, 80F]);
		CssTextOptions options = new() { WhiteSpace = CssWhiteSpace.Pre };
		float letter = CssTextMeasurer.Measure("b", font).Width;
		Assert.Equal(50F + letter, CssTextMeasurer.Measure("a\tb", font, SizeF.Empty, format, options).Width, 0.05F);
		Assert.Equal(130F + letter, CssTextMeasurer.Measure("a\tb\tb", font, SizeF.Empty, format, options).Width, 0.05F);

		// White space that collapses has no tabs, and no format leaves the tabs of CSS.
		Assert.Equal(CssTextMeasurer.Measure("a b", font).Width, CssTextMeasurer.Measure("a\tb", font, SizeF.Empty, format).Width);
		Assert.Equal(CssTextMeasurer.Measure("a\tb", font, options: options).Width, CssTextMeasurer.Measure("a\tb", font, SizeF.Empty, null, options).Width);
	}

	[Fact]
	public void CssWithoutAFormatFitsAllTheText()
	{
		using Font font = new(Family, 14F, GraphicsUnit.Pixel);
		CssTextMetrics metrics = CssTextMeasurer.Measure(Texts[3], font, 90F);
		Assert.Equal((Texts[3]!.Length, metrics.Lines.Count), (metrics.CharactersFitted, metrics.LinesFilled));
		Assert.Equal((0, 0), (CssTextMeasurer.Measure(null, font).CharactersFitted, CssTextMeasurer.Measure(null, font, SizeF.Empty, null).LinesFilled));
		Assert.Throws<ArgumentNullException>(() => CssTextMeasurer.Measure("a", null!, SizeF.Empty, null));
	}

	[Fact]
	public void RejectsInvalidArguments()
	{
		using Font font = new(Family, 9F);
		Assert.Throws<ArgumentNullException>(() => TextMeasurer.MeasureString("a", null!));
		foreach (float dpi in new[] { 0F, -96F, float.NaN, float.PositiveInfinity })
		{
			Assert.Throws<ArgumentOutOfRangeException>(() => TextMeasurer.MeasureString("a", font, dpi: dpi));
		}
	}

	private static string RegisterFamily()
	{
		string family = "SDM TextMeasurer Test";
		FontRegistry.AddMemoryFont(TestFontFiles.LiberationSansAs(family));
		return family;
	}
}
